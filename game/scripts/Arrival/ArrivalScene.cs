using System;
using System.Linq;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Levels.Villa.Exterior;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Arrival;

/// <summary>
/// The arrival: while the case is being written the investigator stands on the pavement before the gate, in the rain,
/// and walks where they like: the forecourt, the garden, the terrace, the yard. Nothing takes the view or the walk from
/// them. The house's rooms are there behind its windows, and none of the case is out here.
/// <list type="bullet">
/// <item>The front door shows the ordinary prompt. Before the house is ready it answers with one line, the stage and
/// the time; ready, it opens the investigation, which is read ahead meanwhile.</item>
/// <item>The lamp over the door is out until the case is ready. Then it comes on, with one soft sound, and stays on.</item>
/// <item>A case that fails is told by one line. The door, or Esc, then puts up the error card; Try again puts it down
/// and the walk goes on.</item>
/// <item>Esc puts up the pause card, from which the topic can be changed. The skip key, held, leads to the waiting
/// card (<see cref="Wait"/>).</item>
/// </list>
/// </summary>
public partial class ArrivalScene : Node3D
{
    public const string ScenePath = "res://scenes/arrival/arrival.tscn";

    private const double AnswerSeconds = 5;
    private const float LampDb = -20f;

    private Node3D _world = null!;
    private VillaExterior _outside = null!;
    private ExteriorLamp _lamp = null!;
    private MeshInstance3D _lantern = null!;
    private CanvasLayer _hud = null!;
    private ulong _since;
    private bool _failed;

    public static ArrivalScene? Current { get; private set; }

    public InvestigatorController Player { get; private set; } = null!;

    public InteractPrompt Prompt { get; private set; } = null!;

    public ArrivalDoor Door { get; private set; } = null!;

    /// <summary>The line at the foot of the screen.</summary>
    public ArrivalLine Line { get; private set; } = null!;

    /// <summary>The pause card, while it is up.</summary>
    public PauseCard? Pause { get; private set; }

    /// <summary>The waiting card once the walk is skipped, or the error card of a failed case; else null.</summary>
    public CaseWaitCard? Card { get; private set; }

    /// <summary>The walk was skipped: the case is waited for on its card.</summary>
    public bool Skipped { get; private set; }

    /// <summary>The lamp over the door burns: the house is ready.</summary>
    public bool LampLit => _lamp.Lit;

    /// <summary>Whether a point is inside the house (the test drives ask).</summary>
    public bool InHouse(Vector3 point) => _outside.HouseMin.Zip(_outside.HouseMax)
        .Any(box => new Aabb(box.First, box.Second - box.First).Grow(-0.3f).HasPoint(point));

    private static CaseGenerationService Cases => CaseGenerationService.Instance;

    private double Waited => (Time.GetTicksMsec() - _since) / 1000.0;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this)
        {
            Current = null;
        }
    }

    public override void _Ready()
    {
        _since = Time.GetTicksMsec();
        _world = GetNode<Node3D>("World");
        _outside = _world.GetNode<VillaExterior>("Outside");
        var house = _outside.GetNode<Node3D>("House");
        _lamp = house.GetNode<ExteriorLamp>("HouseLamps/PorchLantern");
        _lantern = house.GetNode<MeshInstance3D>("PorchLantern");
        ShowLamp(false);

        AddChild(new RainAmbience(RainAmbience.FindWindows(_outside)) { Outdoors = true });

        _hud = new CanvasLayer { Name = "Hud", Layer = 10 };
        AddChild(_hud);
        Prompt = new InteractPrompt();
        _hud.AddChild(Prompt);
        Line = new ArrivalLine();
        _hud.AddChild(Line);

        Door = new ArrivalDoor(LeafBounds(house, "FrontDoor_L").Merge(LeafBounds(house, "FrontDoor_R")));
        AddChild(Door);
        Door.Activated += _ => UseDoor();

        Player = new InvestigatorController { Name = "Player", Outdoors = true };
        AddChild(Player);
        var start = GetNode<Marker3D>("PlayerStart_street");
        Player.PlaceAt(start.GlobalPosition, start.GlobalRotation.Y);
        Player.OfferChanged += () => Prompt.Show(Player.InReach?.VerbKey, dimmed: Player.Focus is null);
    }

    public override void _Process(double delta)
    {
        // Under the black nothing would be seen or heard; and once it leaves, a case called off is no failed one.
        if (SceneFader.Instance.IsBusy)
        {
            return;
        }

        var step = CaseHandoff.Next(Cases.Job?.State);
        if (step != HandoffStep.Fail)
        {
            SceneFader.Instance.Preload(CaseWaitCard.InvestigationScene);
        }

        if (step == HandoffStep.Investigate && !LampLit)
        {
            Line.Clear();
            ShowLamp(true);
            SoundLamp();
            GD.Print($"[arrival] the house is ready after {Waited:0.0} s");
        }

        if (step == HandoffStep.Fail != _failed)
        {
            _failed = !_failed;
            if (_failed)
            {
                Line.Say("ui.arrival.failed");
            }
            else
            {
                Line.Clear();
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Card is not null || Pause is not null || SceneFader.Instance.IsBusy || !PauseCard.IsRequest(@event))
        {
            return;
        }

        GetViewport().SetInputAsHandled();
        if (CaseHandoff.Next(Cases.Job?.State) == HandoffStep.Fail)
        {
            ShowFailure();
        }
        else
        {
            OpenPause();
        }
    }

    /// <summary>The walk is skipped: the case is waited for on its card, which goes on by itself.</summary>
    public void Wait()
    {
        if (Card is not null || SceneFader.Instance.IsBusy)
        {
            return;
        }

        Skipped = true;
        Line.Visible = false;
        PutUp(new CaseWaitCard { ChangeTopic = GameFlow.AskTopicAgain, AlreadyWaited = Waited });

        // The card covers the screen: the garden behind it need not be drawn.
        _world.Visible = false;
    }

    private static Aabb LeafBounds(Node3D house, string name)
    {
        var leaf = house.GetNode<MeshInstance3D>(name);
        return leaf.GlobalTransform * leaf.GetAabb();
    }

    private void UseDoor()
    {
        if (Card is not null || SceneFader.Instance.IsBusy)
        {
            return;
        }

        switch (CaseHandoff.Next(Cases.Job?.State))
        {
            case HandoffStep.Investigate:
                Player.InputEnabled = false;
                Prompt.Show(null);
                GameFlow.OpenCase();
                break;
            case HandoffStep.Wait:
                var (stage, waited) = (CaseHandoff.StageKey(Cases.LastStage), Waited);
                Line.Say(
                    () => Tr("ui.arrival.not_yet")
                        .Replace("{stage}", Tr(stage), StringComparison.Ordinal)
                        .Replace("{time}", NumberFormat.MinutesSeconds(waited, SettingsService.Instance.CurrentLocale), StringComparison.Ordinal),
                    AnswerSeconds);
                break;
            default:
                ShowFailure();
                break;
        }
    }

    private void ShowFailure() => PutUp(new CaseWaitCard { ChangeTopic = GameFlow.AskTopicAgain, WalkOn = WalkOn });

    private void PutUp(CaseWaitCard card)
    {
        SetCovered(true);
        Card = card;
        _hud.AddChild(card);
    }

    /// <summary>The error card is put down, with the case tried again or as it was: the walk goes on.</summary>
    private void WalkOn()
    {
        Card?.QueueFree();
        Card = null;
        if (CaseHandoff.Next(Cases.Job?.State) == HandoffStep.Wait)
        {
            _since = Time.GetTicksMsec();
        }

        SetCovered(false);
    }

    private void OpenPause()
    {
        SetCovered(true);
        Pause = new PauseCard { ChangeTopic = GameFlow.AskTopicAgain };
        Pause.Resumed += () =>
        {
            Pause = null;
            SetCovered(false);
        };
        _hud.AddChild(Pause);
    }

    private void SetCovered(bool covered)
    {
        Player.InputEnabled = !covered;
        if (covered)
        {
            Player.Velocity = Player.Velocity with { X = 0, Z = 0 };
        }

        Input.MouseMode = covered ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        Prompt.Visible = !covered;
    }

    private void ShowLamp(bool lit)
    {
        _lamp.Lit = lit;
        _outside.PushLights();
        for (var s = 0; s < _lantern.Mesh.GetSurfaceCount(); s++)
        {
            if (_lantern.Mesh.SurfaceGetMaterial(s) is { ResourceName: "X_GlassColour" })
            {
                _lantern.SetSurfaceOverrideMaterial(s, lit ? null : new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.07f, 0.055f, 0.04f),
                    Roughness = 0.15f,
                });
            }
        }
    }

    private void SoundLamp()
    {
        var sound = new AudioStreamPlayer { Name = "LampLit", Stream = Wav.From(Synth.LampLit()), Bus = AudioMix.SfxBus, VolumeDb = LampDb };
        AddChild(sound);
        sound.Finished += sound.QueueFree;
        sound.Play();
    }
}
