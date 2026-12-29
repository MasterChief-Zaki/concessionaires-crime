using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Animation;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Voice;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Player;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Levels.Annex;

/// <summary>
/// The annex as the last of the closing steps: <see cref="AnnexScene"/> adds it when a case is being closed there, and
/// only then. It holds the black at the start, stands the visitor at its own place and hour, brings the spectacles twice,
/// and takes the picture away at the far end of the yard. When things come is <see cref="VisitCourse"/>'s to say; here
/// they are shown. The view and the walk are the player's from the first picture to the last.
/// </summary>
public partial class AnnexVisit : Node3D, ISkippable
{
    private const string GlassesScene = "res://art/props/ghost_glasses/ghost_glasses.tscn";
    private const double LiftSeconds = 0.9;
    private const double CalmLiftSeconds = 0.3;

    /// <summary>How far the pair in the yard hangs from the ground, and how far he sees: that is where it looks.</summary>
    private const float YardHeight = 1.5f;
    private const float Sight = 8f;

    /// <summary>He has to look along the yard, not back to its door, for the pair to come where he can see it.</summary>
    private const float AlongTheYard = 0.75f;

    /// <summary>
    /// How low in the lens the light on the wall stands: a little under its middle, clear of the brow; and as they go, in
    /// the very place of the glint, which goes last.
    /// </summary>
    private const float LightInLens = -0.0025f;
    private const float GlintInLens = -0.0078f;

    /// <summary>How firmly the pair is kept before the lights while it hovers (per second).</summary>
    private const float Keep = 4f;

    /// <summary>The aim dot stays away from the first picture until he walks, or this long after they are gone.</summary>
    private const double DotAfter = 4;
    private const float DotAfterMetres = 0.3f;

    /// <summary>Walked into, the pair goes at once: nobody looks through it.</summary>
    private const float TooNear = 0.24f;

    /// <summary>The same black as the fader's, which this one takes over from and gives back to.</summary>
    private static readonly Color Black = new(0.02f, 0.016f, 0.012f);

    private readonly VisitCourse _course = new();
    private AnnexScene _annex = null!;
    private AnnexDoor _door = null!;
    private ColorRect _dark = null!;
    private BrushTag _line = null!;
    private SubtitleLayer _captions = null!;
    private CanvasLayer _cards = null!;
    private GlassesVoice _voice = null!;
    private AnnexWater _water = null!;
    private PauseCard? _pause;
    private MeshInstance3D[] _lenses = [];
    private Vector3 _betweenLights;
    private float _low = LightInLens;
    private double _sinceFirst;
    private double _clock;
    private double _sinceComing;
    private double _lineSeconds = double.PositiveInfinity;
    private bool _doorOpened;
    private bool _blinked;
    private bool _leaving;

    public VisitCourse Course => _course;

    public AnnexWater Water => _water;

    /// <summary>The pair before him at the start, until it has gone.</summary>
    public GhostGlasses? First { get; private set; }

    /// <summary>The pair in the yard, once it comes.</summary>
    public GhostGlasses? Second { get; private set; }

    /// <summary>The voice that has no place, for the check.</summary>
    public GlassesVoice Voice => _voice;

    /// <summary>How black the picture is, 0 to 1.</summary>
    public float Darkness => _dark.Color.A;

    public bool CanSkip => !_leaving && _course.Part is not (VisitPart.Ending or VisitPart.Over);

    public bool NamedFromStart => false;

    public string HintKey => "ui.closing.hold_leave";

    private InvestigatorController Visitor => _annex.Investigator;

    /// <summary>Seen through: the menu comes, and nothing of the case is kept.</summary>
    public void Skip() => _leaving = true;

    public override void _Ready()
    {
        Name = "Visit";
        _annex = GetParent<AnnexScene>();
        _door = _annex.Doors["small_room"];
        _annex.Sun.Hour = VisitCourse.StartHour;
        _annex.Sun.Held = true;

        // He looks up a little, to the middle between the two lights.
        var eye = AnnexScene.FromPlan(VisitCourse.StartX, VisitCourse.StartY, FirstPersonWalker.EyeHeight);
        var lights = (_annex.Sun.LightOnWall(0) + _annex.Sun.LightOnWall(1)) / 2f;
        var to = eye.DirectionTo(lights);
        Visitor.PlaceAt(eye + (Vector3.Down * FirstPersonWalker.EyeHeight), Mathf.DegToRad((float)VisitCourse.StartHeading), Mathf.Asin(to.Y));
        Visitor.InputEnabled = false;
        _betweenLights = eye + (to * (float)VisitCourse.StartDistance);
        First = Bring(_betweenLights, eye, present: true);
        _lenses = [.. new[] { "Lens_L", "Lens_R" }.Select(l => First.GetNode<MeshInstance3D>("Neck/Model/" + l))];
        _annex.Prompt.Visible = false;

        var black = new CanvasLayer { Name = "Black", Layer = 15 };
        AddChild(black);
        _dark = new ColorRect { Name = "Ground", Color = Black, MouseFilter = Control.MouseFilterEnum.Ignore };
        _dark.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        black.AddChild(_dark);
        var middle = new CenterContainer { Name = "Middle", MouseFilter = Control.MouseFilterEnum.Ignore };
        middle.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        black.AddChild(middle);
        _line = new BrushTag("ui.closing.later", "PanelHeader", 1.15f) { Modulate = Colors.Transparent };
        middle.AddChild(_line);
        _captions = new SubtitleLayer(() => _clock, _ => 1f, new Dictionary<string, string>());
        black.AddChild(_captions);

        _voice = new GlassesVoice();
        AddChild(_voice);
        _water = new AnnexWater();
        AddChild(_water);
        _cards = new CanvasLayer { Name = "Cards", Layer = 30 };
        AddChild(_cards);
        AddToGroup(ISkippable.Group);
    }

    public override void _Process(double delta)
    {
        // Taken again until the fader has it: nothing else leads out of here.
        if (_leaving && !GameFlow.NextClosing())
        {
            return;
        }

        if (_leaving)
        {
            SetProcess(false);
            return;
        }

        // The fader puts the scene up first; until then nothing has begun.
        if (SceneFader.Instance.IsBusy)
        {
            return;
        }

        _clock += delta;
        var (x, y) = Plan(Visitor.GlobalPosition);
        _doorOpened |= _door.IsOpen;
        var before = (_course.Part, _course.Seconds);
        _course.Advance(delta, x, y, _doorOpened, Second is not null && _sinceComing >= _lineSeconds);
        if (_course.Part != before.Part)
        {
            Enter(_course.Part);
        }

        if (_course.Part == VisitPart.Dark || before.Part == VisitPart.Dark)
        {
            ShowBlack(before.Part == VisitPart.Dark ? before.Seconds : 0);
        }
        else if (_course.Part is VisitPart.Ending or VisitPart.Over)
        {
            SetDark(Ramp(_course.Seconds, 0, VisitCourse.PictureOutSeconds));
            if (_course.Seconds >= VisitCourse.WaterOutFrom)
            {
                _water.Leave(VisitCourse.EndingSeconds - VisitCourse.WaterOutFrom - 0.3);
            }
        }
        else
        {
            SetDark(1f - Ramp(_course.Seconds, 0, UiTheme.ReducedMotion ? CalmLiftSeconds : LiftSeconds));
        }

        LeadFirst(delta);
        LeadSecond(delta, x, y);
        ShowKey();
        var inRoom = y < -2.9 && x is > 4 and < 7.8;
        _water.Hear(Visitor.Camera.GlobalPosition, inRoom, _door.Openness, VisitCourse.IsInYard(x, y), cups: _course.Part is VisitPart.Walk or VisitPart.Yard && !inRoom);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_pause is not null || _leaving || _course.Part == VisitPart.Over || SceneFader.Instance.IsBusy || !PauseCard.IsRequest(@event))
        {
            return;
        }

        GetViewport().SetInputAsHandled();
        Visitor.InputEnabled = false;
        Visitor.Velocity = Visitor.Velocity with { X = 0, Z = 0 };
        _pause = new PauseCard { Leaving = GameFlow.LeaveClosing };
        _pause.Resumed += () =>
        {
            _pause = null;
            Visitor.InputEnabled = _course.IsFree;
            Input.MouseMode = Input.MouseModeEnum.Captured;
        };
        _cards.AddChild(_pause);
    }

    private static (double X, double Y) Plan(Vector3 at) => (at.X, -at.Z);

    /// <summary>0 before <paramref name="from"/>, 1 after <paramref name="to"/>, eased between.</summary>
    private static float Ramp(double at, double from, double to) => Mathf.SmoothStep(0f, 1f, (float)Math.Clamp((at - from) / (to - from), 0, 1));

    private void Enter(VisitPart part)
    {
        GD.Print($"[visit] {part}");
        switch (part)
        {
            case VisitPart.Room:
                Visitor.InputEnabled = _course.IsFree;
                break;
            case VisitPart.Walk:
                _annex.Sun.Held = false;
                break;
            case VisitPart.Over:
                Visitor.InputEnabled = false;
                _leaving = true;
                break;
        }
    }

    /// <summary>The black and what is heard and read in it. <paramref name="before"/> is where it stood a frame ago.</summary>
    private void ShowBlack(double before)
    {
        var now = _course.Part == VisitPart.Dark ? _course.Seconds : VisitCourse.DarkSeconds;
        bool Comes(double at) => before < at && now >= at;
        if (Comes(VisitCourse.RainCaptionFrom))
        {
            _captions.Caption("ui.caption.rain", VisitCourse.RainCaptionUntil - VisitCourse.RainCaptionFrom);
        }

        if (Comes(VisitCourse.TurnFrom))
        {
            _water.Turn(VisitCourse.TurnSeconds);
        }

        if (Comes(VisitCourse.WaterCaptionFrom))
        {
            _captions.Caption("ui.caption.water", VisitCourse.WaterCaptionUntil - VisitCourse.WaterCaptionFrom);
        }

        _line.Modulate = Colors.White with { A = Ramp(now, VisitCourse.LineFrom, VisitCourse.LineFrom + 0.4) * (1f - Ramp(now, VisitCourse.LineUntil, VisitCourse.LineUntil + 0.4)) };
    }

    private void SetDark(float amount) => _dark.Color = Black with { A = amount };

    /// <summary>The pair at the start: it looks at him, blinks and goes. What stood in its lenses stays where it was.</summary>
    private void LeadFirst(double delta)
    {
        if (First is not { } pair)
        {
            _sinceFirst += delta;
            if (!_annex.Prompt.Visible)
            {
                var start = AnnexScene.FromPlan(VisitCourse.StartX, VisitCourse.StartY);
                _annex.Prompt.Visible = _sinceFirst >= DotAfter || (Visitor.GlobalPosition - start).Length() > DotAfterMetres;
            }

            return;
        }

        // It hovers, but about the lights: they stay in its lenses until the last glint is out.
        _low = Mathf.MoveToward(_low, pair.IsPresent ? LightInLens : GlintInLens, 0.01f * (float)delta);
        var between = _lenses.Aggregate(Vector3.Zero, (sum, lens) => sum + (lens.GlobalTransform * new Vector3(0, _low, 0))) / _lenses.Length;
        pair.GlobalPosition += (_betweenLights - between) * (1f - Mathf.Exp(-Keep * (float)delta));
        if (_course.Part == VisitPart.Dark)
        {
            return;
        }

        var seen = _course.Seconds;
        if (!_blinked && seen >= VisitCourse.BlinkAt)
        {
            _blinked = true;
            pair.Play(GhostGesture.Blink);
        }

        if (pair.IsPresent && (seen >= VisitCourse.GoAt || pair.GlobalPosition.DistanceTo(Visitor.Camera.GlobalPosition) < TooNear))
        {
            pair.Vanish();
        }
    }

    /// <summary>The pair in the yard: it comes beside his way, says its line, and then looks where he looks and goes with him.</summary>
    private void LeadSecond(double delta, double x, double y)
    {
        if (_course.Part is not (VisitPart.Yard or VisitPart.Ending))
        {
            return;
        }

        var camera = Visitor.Camera;
        var ahead = -camera.GlobalBasis.Z;
        if (Second is not { } pair)
        {
            if (!VisitCourse.IsInYard(x, y) || -ahead.Z < AlongTheYard)
            {
                return;
            }

            var (px, py) = VisitCourse.PlaceBeside(x, y);
            Second = Bring(AnnexScene.FromPlan(px, py, YardHeight), camera.GlobalPosition, present: false);
            Second.Appear();
            _lineSeconds = double.PositiveInfinity;
            return;
        }

        _sinceComing += delta;
        if (double.IsPositiveInfinity(_lineSeconds) && _sinceComing >= GhostPresence.AppearSeconds)
        {
            _lineSeconds = _sinceComing + _voice.Say(pair, GlassesLines.Wait);
        }

        if (_sinceComing >= _lineSeconds)
        {
            pair.LookAtPoint(camera.GlobalPosition + (ahead * Sight));
        }

        var place = -pair.GlobalPosition.Z;
        pair.GlobalPosition = pair.GlobalPosition with { Z = -(float)VisitCourse.DriftFrom(place, y, delta) };
    }

    private GhostGlasses Bring(Vector3 at, Vector3 eye, bool present)
    {
        var pair = GD.Load<PackedScene>(GlassesScene).Instantiate<GhostGlasses>();
        pair.StartsPresent = present;
        AddChild(pair);
        pair.LookAtFromPosition(at, present ? eye : eye with { Y = at.Y });
        pair.Watch(Visitor.Camera);
        if (present)
        {
            pair.Vanished += () =>
            {
                pair.QueueFree();
                First = null;
            };
        }

        return pair;
    }

    /// <summary>After a while at a shut door its key stands beside the aim dot, brighter with the door in reach. No words.</summary>
    private void ShowKey() => _annex.Prompt.Show(_course.NamesKey ? string.Empty : null, dimmed: Visitor.Focus != _door);
}
