using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Core;
using Concessionaire.Game.Player;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// The end of the prologue, upstairs. Nadia stands at the head of the stair with a silver tray
/// and two tall flutes of champagne, one for Metwally and one for his guest. The office door, across
/// the west landing, is ajar; standing at it she overhears the two of them (<c>door.json</c>,
/// on the same overhearing rules and subtitles as the hall: she must hear every line in full).
/// Their conversation begins when she first reaches the door.
/// <list type="bullet">
/// <item>When the conversation is over she speaks up, and then the stumble: the user asked for this one
/// short cut-scene, so for this moment only the camera is taken. Her foot catches, the view dips and
/// tilts, the tray falls (<see cref="GlassFall"/>), the glasses break in front of her, and the screen
/// cuts to black. With reduced motion the view never moves: it goes dark, the glasses are heard to
/// break, and they are seen lying broken before it goes black.</item>
/// <item>Over black, Metwally's voice (<c>prologue.door.after1</c>). Then the card of the three
/// dead, then the card of the sealed house, then the <see cref="CaseWaitCard"/>, which hands
/// on to the investigation, waits for the case, or offers the way back to the menu.</item>
/// <item>The reception carries on below: the hall is seated as in the prologue. Invisible
/// stops at the stair heads and across the office doorway keep her on the landing.</item>
/// </list>
/// </summary>
public partial class DiscoveryScene : Node3D
{
    public const string ScenePath = "res://scenes/prologue/discovery.tscn";
    public const string DoorContentPath = "res://content/prologue/door.json";
    public const string DoorZone = "OverhearZone_door";
    public const string AfterLine = "prologue.door.after1";
    public const string MetwallyId = "scripted:metwally";
    public const string EarringScene = "res://art/characters/nawal/earring_single.tscn";

    /// <summary>Where she starts: just off the head of the west return flight, on the gallery.</summary>
    private static readonly Vector3 StartAt = new(-3.45f, 5.45f, -10.45f);

    /// <summary>The landing door she walks through, which she starts facing.</summary>
    private static readonly Vector3 LandingDoor = new(-6.75f, 5.4f, -9.0f);

    /// <summary>The office doorway (1.2 m wide), on the landing's north wall.</summary>
    private static readonly Vector3 OfficeDoor = new(-8.5f, 5.4f, -10.05f);

    private const float DoorWidth = 1.2f;
    private const float DoorHeight = 2.45f;
    private const float DoorAjarDegrees = 24f;
    private const float ZoneRadius = 0.95f;

    /// <summary>How long she has stood at the door before the first word comes through it, in seconds.</summary>
    private const double DoorLead = 1.5;

    /// <summary>How long it is quiet after a line of hers before the first word comes through the door, in seconds.</summary>
    private const double DoorBreath = 0.9;

    /// <summary>How long the broken glasses are seen before the screen cuts to black, in seconds.</summary>
    private const double SeenBroken = 1.05;

    /// <summary>How long the caption of the crash stays, in seconds.</summary>
    private const double CrashCaptionSeconds = 2.8;

    private readonly Glassware _glassware = new();
    private readonly ManualClock _clock = new();
    private CanvasLayer _hud = null!;
    private Control _hudRoot = null!;
    private SubtitleLayer _subtitles = null!;
    private ProgressCard _progress = null!;
    private ColorRect _black = null!;
    private CrashSounds _crash = null!;
    private PrologueContent _content = null!;
    private Phase _phase = Phase.Door;
    private bool _setOff;
    private IReadOnlyList<string> _stillToSay = [];
    private double? _atDoorSince;
    private double _lastSpeaking = double.NegativeInfinity;
    private RainAmbience? _rain;
    private Camera3D? _cardCamera;
    private Node3D[] _flutes = [];
    private Node3D? _droppedTray;
    private TrayCrash? _crashSeen;

    private enum Phase
    {
        Door,
        Stumble,
        Cards,
        Failed,
    }

    public static DiscoveryScene? Current { get; private set; }

    /// <summary>TEST TOOL (debug builds, <c>--test-drive --stumble-fault</c>): the cut-scene throws after the cut to black.</summary>
    public static bool DebugFaultStumble { get; set; }

    /// <summary>
    /// What Nadia had not finished saying in the hall when she came up: it is the first thing she says on the landing. The next
    /// discovery scene takes it.
    /// </summary>
    public static IReadOnlyList<string> StillToSay { get; set; } = [];

    public PrologueDirector Director { get; private set; } = null!;

    public NadiaController Player { get; private set; } = null!;

    /// <summary>What Nadia says herself, on the landing and at the door.</summary>
    public NadiaAsides Asides { get; private set; } = null!;

    /// <summary>Clock time of the door conversation, in seconds.</summary>
    public double Now => _clock.Now;

    /// <summary>The door's hearing zone: where it is and how far it reaches.</summary>
    public (Vector3 Centre, float Radius) Zone { get; private set; }

    /// <summary>The card on screen at the end (the three dead, the sealed house), if any.</summary>
    public PrologueEndCard? Card { get; private set; }

    /// <summary>The pause card, while it is up.</summary>
    public PauseCard? Pause { get; private set; }

    /// <summary>The hand-off card, once it is up.</summary>
    public CaseWaitCard? WaitCard { get; private set; }

    /// <summary>Whether Esc may pause: only at the door, while she has the walk; never in the cut-scene or the cards.</summary>
    private bool CanPause => _phase == Phase.Door && Pause is null && Player.InputEnabled && !SceneFader.Instance.IsBusy;

    /// <summary>Raised as the cut-scene goes: she speaks up, stumbles, the first glass breaks, the cut to black, his voice.</summary>
    public event Action<string>? Beat;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        SettingsService.Instance.Changed -= OnSettingsChanged;
        if (AudioMix.Instance is { } mix)
        {
            mix.SpeechPresence = null;
        }

        if (Current == this)
        {
            Current = null;
        }
    }

    public override void _Ready()
    {
        // The stair gate was opened downstairs; the reception carries on below.
        FindChild("PrologueStairGate", recursive: true, owned: false)?.QueueFree();
        var npcs = new Node3D { Name = "Npcs" };
        AddChild(npcs);
        PrologueScene.PopulateHall(this, npcs, PrologueScene.LoadContent(PrologueScene.ContentPath));

        BuildOfficeDoor();
        BuildStops();
        var zone = BuildZone();

        _content = PrologueScene.LoadContent(DoorContentPath);
        var text = new GodotLineText();
        Director = new PrologueDirector(_content, _clock, text, new NoGate(), new ScriptedAgentChatter(_content.AgentChatter, text))
        {
            Locale = SettingsService.Instance.CurrentLocale.Code,
            Voices = AudioMix.Instance?.Voices,
        };
        AudioMix.Instance?.Voices.Follow(Director, OfficeDoor + (Vector3.Up * 1.5f), Audibility);

        SpawnPlayer();
        BuildHud();
        Asides = new NadiaAsides(_clock, text, _subtitles) { Locale = Director.Locale };
        Asides.BrokeOff += _subtitles.BreakOff;
        if (AudioMix.Instance?.Voices is { } voices)
        {
            Asides.Voices = voices;
            Asides.Spoke += line => voices.Say(line.LineId!, line.Locale);
            Asides.BrokeOff += line =>
            {
                // What broke her off may already be speaking: only her own line is cut.
                if (voices.Speaking == line.LineId)
                {
                    voices.Hush();
                }
            };
        }

        (_stillToSay, StillToSay) = (StillToSay, []);
        Director.Listener = Asides;
        Director.BeatHeard += e =>
        {
            PrologueScene.Remember(_content, e);
            _progress.SetProgress(Director.Progress);
            _progress.Pulse();
        };
        Director.AllComplete += OnConversationOver;
        zone.BodyEntered += body =>
        {
            if (body == Player)
            {
                _atDoorSince = _clock.Now;
            }
        };
        zone.BodyExited += body =>
        {
            if (body == Player)
            {
                _atDoorSince = null;
                Director.PlayerExitedZone(DoorZone);
            }
        };

        _crash = new CrashSounds();
        AddChild(_crash);
        _rain = new RainAmbience(RainAmbience.FindWindows(this));
        AddChild(_rain);
        if (AudioMix.Instance is { } mix)
        {
            mix.SpeechPresence = () => _subtitles.SpeechPresence;
        }

        SettingsService.Instance.Changed += OnSettingsChanged;
    }

    public override void _Process(double delta)
    {
        if (_phase is Phase.Door or Phase.Stumble)
        {
            _clock.Advance(delta);
            Director.Update();
        }

        if (_phase == Phase.Door)
        {
            ListenAtDoor();
            Player.Listening = Director.FocusedGroupId is not null;
            if (CaseWaitCard.HasFailed)
            {
                ShowCaseFailure();
            }
        }
    }

    /// <summary>
    /// The first word comes through the door a moment after she has reached it, and a breath after she has finished what
    /// she is saying to herself: what was left over from the hall, and the two glasses, as she sets off.
    /// </summary>
    private void ListenAtDoor()
    {
        if (!_setOff && Player.InputEnabled && !SceneFader.Instance.IsBusy)
        {
            _setOff = true;
            Asides.Think([.. _stillToSay, NadiaEvening.TwoGlassesLine], after: NadiaEvening.StartAfter, staleAfter: 6);
        }

        if (Asides.IsSpeaking)
        {
            _lastSpeaking = _clock.Now;
        }

        if (_atDoorSince is { } since && _clock.Now >= Math.Max(since + DoorLead, _lastSpeaking + DoorBreath))
        {
            _atDoorSince = null;
            Director.PlayerEnteredZone(DoorZone);
        }

        Asides.Update(Director.FocusedGroupId, Director.FocusedGroupId is { } group && Director.HasUnheard(group));
    }

    /// <summary>Esc (or the pad's Start) while she has the walk puts the pause card up.</summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (PauseCard.IsRequest(@event) && CanPause)
        {
            GetViewport().SetInputAsHandled();
            OpenPause();
        }
    }

    /// <summary>Puts the pause card up: the scene stops, she stands still and the mouse is free, until Resume.</summary>
    public void OpenPause()
    {
        if (!CanPause)
        {
            return;
        }

        var walking = Player.InputEnabled;
        Player.InputEnabled = false;
        Pause = new PauseCard();
        Pause.Resumed += () =>
        {
            Pause = null;
            Player.InputEnabled = walking;
            Input.MouseMode = Input.MouseModeEnum.Captured;
        };
        _hud.AddChild(Pause);
    }

    private static Control.LayoutDirectionEnum Direction(bool rtl) =>
        rtl ? Control.LayoutDirectionEnum.Rtl : Control.LayoutDirectionEnum.Ltr;

    private static Vector3 Marker(Node scene, string name, Vector3 fallback) =>
        scene.FindChild(name, recursive: true, owned: false) is Node3D marker ? marker.GlobalPosition : fallback;

    private void SpawnPlayer()
    {
        Player = new NadiaController { Name = "Nadia" };
        AddChild(Player);
        Player.GlobalPosition = StartAt;
        var forward = LandingDoor - StartAt;
        Player.Rotation = new Vector3(0, Mathf.Atan2(-forward.X, -forward.Z), 0);

        // Two flutes of champagne in place of the hall's tray, one for the host and one for his guest.
        _flutes = _glassware.Serve(Player.Tray, ("Flute_guest", new Vector2(0.065f, -0.035f)), ("Flute_host", new Vector2(-0.07f, 0.02f)));
    }

    /// <summary>The office door, a dark panelled leaf, standing a hand's breadth open into the office, with a stop across the doorway.</summary>
    private void BuildOfficeDoor()
    {
        var doorway = Marker(this, "Door_landing_office", OfficeDoor);
        var wood = GD.Load<Material>("res://art/rooms/materials/M_Wood.tres");
        var brass = GD.Load<Material>("res://art/rooms/materials/M_Brass.tres");

        // Hinged on the west jamb; it opens into the office (towards -Z).
        var hinge = new Node3D
        {
            Name = "OfficeDoor",
            Position = doorway + new Vector3(-DoorWidth / 2 + 0.02f, 0, -0.06f),
            RotationDegrees = new Vector3(0, DoorAjarDegrees, 0),
        };
        AddChild(hinge);
        var leafWidth = DoorWidth - 0.04f;
        void Box(string name, Vector3 size, Vector3 at, Material material) =>
            hinge.AddChild(new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = size, Material = material }, Position = at });

        Box("Leaf", new Vector3(leafWidth, DoorHeight, 0.045f), new Vector3(leafWidth / 2, DoorHeight / 2, 0), wood);
        foreach (var side in new[] { 1f, -1f })
        {
            // Two tall raised panels and a short one above, on each face.
            foreach (var (x, y, w, h) in new[] { (0.29f, 0.62f, 0.4f, 0.92f), (0.29f, 1.6f, 0.4f, 0.92f), (0.29f, 2.22f, 0.4f, 0.26f) })
            {
                Box("Panel", new Vector3(w, h, 0.012f), new Vector3(x, y, side * 0.027f), wood);
                Box("Panel", new Vector3(w, h, 0.012f), new Vector3(leafWidth - x, y, side * 0.027f), wood);
            }

            hinge.AddChild(new MeshInstance3D
            {
                Name = "Knob",
                Mesh = new SphereMesh { Radius = 0.028f, Height = 0.05f, Material = brass },
                Position = new Vector3(leafWidth - 0.07f, 1.02f, side * 0.05f),
            });
        }

        // She stops at the threshold: the stop runs across the doorway, just on the landing side.
        var stop = new StaticBody3D { Name = "OfficeDoorStop", Position = doorway + new Vector3(0, DoorHeight / 2, 0.06f) };
        stop.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(DoorWidth + 0.1f, DoorHeight, 0.12f) } });
        AddChild(stop);
    }

    /// <summary>
    /// Invisible stops at the top of both return flights, for the way down is closed now, and in the library arch below:
    /// this scene loads the hall for its light and its guests, but not the library behind it.
    /// </summary>
    private void BuildStops()
    {
        PrologueScene.StopOpening(this, PrologueScene.LibraryArchMarker);
        foreach (var x in new[] { -2.625f, 2.625f })
        {
            var stop = new StaticBody3D { Name = "StairStop", Position = new Vector3(x, 6.6f, -11.25f) };
            stop.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.6f, 2.4f, 0.2f) } });
            AddChild(stop);
        }
    }

    /// <summary>The hearing zone on the landing side of the office door.</summary>
    private Area3D BuildZone()
    {
        var centre = Marker(this, "Entry_upper_to_office", OfficeDoor + new Vector3(0, 0, 0.75f));
        var zone = new Area3D
        {
            Name = DoorZone,
            Position = centre,
            CollisionLayer = 0,
            CollisionMask = 1,
            Monitorable = false,
            Monitoring = true,
        };
        zone.AddChild(new CollisionShape3D
        {
            Shape = new CylinderShape3D { Radius = ZoneRadius, Height = 2.4f },
            Position = new Vector3(0, 1.2f, 0),
        });
        AddChild(zone);
        Zone = (centre, ZoneRadius);
        return zone;
    }

    private void BuildHud()
    {
        _hud = new CanvasLayer { Name = "Hud", Layer = 10 };
        AddChild(_hud);
        var root = _hudRoot = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.LayoutDirection = Direction(SettingsService.Instance.CurrentLocale.IsRightToLeft);
        _hud.AddChild(root);

        _black = new ColorRect { Name = "Black", Color = new Color("17110e"), Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _black.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_black);

        _subtitles = new SubtitleLayer(() => _clock.Now, Audibility, _content.SpeakerNames);
        root.AddChild(_subtitles);

        // The same order card as in the hall: one conversation, its pip filling line by line.
        _progress = new ProgressCard();
        root.AddChild(_progress);
        _progress.AnchorLeft = _progress.AnchorRight = 0;
        _progress.AnchorTop = _progress.AnchorBottom = 0;
        _progress.OffsetLeft = _progress.OffsetRight = 64;
        _progress.OffsetTop = _progress.OffsetBottom = 56;
        _progress.SetProgress(Director.Progress);
    }

    /// <summary>The door is heard fully near it and fades to the zone's edge; the voice over black, and her own, are always clear.</summary>
    private float Audibility(string? groupId)
    {
        if (groupId is null or NadiaAsides.GroupId || _phase != Phase.Door)
        {
            return 1f;
        }

        if (Director.FocusedGroupId != groupId)
        {
            return 0f;
        }

        var offset = Player.GlobalPosition - Zone.Centre;
        var distance = new Vector2(offset.X, offset.Z).Length();
        return Mathf.Lerp(1f, 0.85f, Mathf.SmoothStep(Zone.Radius * 0.7f, Zone.Radius, distance));
    }

    private void OnSettingsChanged(GameSettings settings)
    {
        var locale = SettingsService.Instance.CurrentLocale;
        Director.Locale = Asides.Locale = locale.Code;
        _hudRoot.LayoutDirection = Direction(locale.IsRightToLeft);
    }

    /// <summary>
    /// The door conversation is over. Fire and forget, but never silently: whatever goes wrong
    /// in the cut-scene is logged and the player still reaches the cards on black, never a
    /// dead screen.
    /// </summary>
    private async void OnConversationOver()
    {
        // Left for the menu on the last line: the scene runs on until the menu has loaded, but nothing falls any more.
        if (SceneFader.Instance.IsBusy)
        {
            return;
        }

        _progress.Visible = false;
        try
        {
            await Stumble();
        }
        catch (Exception exception)
        {
            Recover(exception);
        }
    }

    /// <summary>The cut-scene failed: black, no control, and on to the cards (or straight to the hand-off).</summary>
    private void Recover(Exception exception)
    {
        GD.PushError($"[discovery] the end of the prologue failed; going on to the cards: {exception}");
        if (!Alive)
        {
            return;
        }

        Player.InputEnabled = false;
        Player.Listening = false;
        _black.Visible = true;
        _black.Modulate = Colors.White;
        if (_phase == Phase.Failed || Card is not null || WaitCard is not null)
        {
            return;
        }

        _phase = Phase.Cards;
        _ = ShowCardsSafely(staged: false);
    }

    /// <summary>False once the scene has been freed or left the tree (the player quit mid-sequence).</summary>
    private bool Alive => IsInstanceValid(this) && IsInsideTree();

    /// <summary>She speaks up, the stumble, the crash, black, his voice, then the cards.</summary>
    private async Task Stumble()
    {
        if (_phase != Phase.Door)
        {
            return;
        }

        _phase = Phase.Stumble;
        Player.InputEnabled = false;
        Player.Listening = false;
        await Seconds(0.4);
        if (!Alive)
        {
            return;
        }

        // Aloud, to the two behind the door.
        Beat?.Invoke("order");
        await Seconds(Asides.SayNow(NadiaEvening.OrderLine));
        if (!Alive)
        {
            return;
        }

        Beat?.Invoke("stumble");
        if (!await (UiTheme.ReducedMotion ? CrashInTheDark() : CrashInView()))
        {
            return;
        }

        Beat?.Invoke("black");
        if (OS.IsDebugBuild() && DebugFaultStumble)
        {
            throw new InvalidOperationException("Test drive: a fault injected into the cut-scene after the cut to black.");
        }

        await Seconds(1.6);
        if (!Alive)
        {
            return;
        }

        // His voice in the dark.
        var text = new GodotLineText().Resolve(AfterLine, Director.Locale);
        var seconds = AudioMix.Instance?.Voices.SecondsFor(AfterLine, Director.Locale) ?? 5.0;

        // The caption stays on over the silence that follows: a translated one takes longer to read than he takes to say it.
        _subtitles.Overhear(new OverheardLine(null, MetwallyId, AfterLine, text, Director.Locale, false, _clock.Now, _clock.Now + seconds + 1.0, 0));
        AudioMix.Instance?.Voices.Say(AfterLine, Director.Locale);
        Beat?.Invoke("voice");

        // The scene's clock stops at the cards: by then the caption must have faded right out, or its ghost stays on them.
        await Seconds(seconds + 1.5);
        if (!Alive)
        {
            return;
        }

        _phase = Phase.Cards;
        await ShowCardsSafely(staged: true);
    }

    /// <summary>Her foot catches: the view dips and rolls after the tray, the glasses break where she can see them, and black. False once the scene has gone.</summary>
    private async Task<bool> CrashInView()
    {
        var (at, look) = OverTheGlasses();
        var camera = Player.Camera;
        var dip = CreateTween().SetParallel();
        dip.TweenProperty(camera, "position", at, 0.6).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.InOut);
        dip.TweenProperty(camera, "rotation", look, 0.65).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        await Seconds(0.1);
        if (!Alive)
        {
            return false;
        }

        var crash = LetGo();

        // Her empty hands sink out of the way of what she has dropped. She stands still, so nothing else moves them now.
        Player.SetPhysicsProcess(false);
        if (camera.GetChildOrNull<Node3D>(0) is { } arms)
        {
            var sink = CreateTween();
            sink.TweenInterval(0.2);
            sink.TweenProperty(arms, "position", arms.Position + new Vector3(0, -0.2f, 0.1f), 0.5).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        }

        var broken = false;
        crash.GlassBroke += () =>
        {
            _crash.Glass();
            if (!broken)
            {
                broken = true;
                _subtitles.Caption("ui.caption.tray_crash", CrashCaptionSeconds);
                Beat?.Invoke("falling");
            }
        };
        crash.TrayLanded += _crash.Tray;
        crash.Play();
        await Seconds(crash.FirstBreakAfter + SeenBroken);
        if (!Alive)
        {
            return false;
        }

        _black.Visible = true;
        return true;
    }

    /// <summary>The same with reduced motion: dark, the crash heard and captioned, then the glasses lying broken in a still view, and black.</summary>
    private async Task<bool> CrashInTheDark()
    {
        _black.Modulate = Colors.White with { A = 0 };
        await FadeBlack(toBlack: true, 0.3);
        if (!Alive)
        {
            return false;
        }

        var (at, look) = OverTheGlasses();
        var crash = LetGo();
        crash.ShowSettled();
        Player.Visible = false;
        Player.Camera.Position = at;
        Player.Camera.Rotation = look with { Y = 0, Z = 0 };
        _crash.Glass();
        _subtitles.Caption("ui.caption.tray_crash", CrashCaptionSeconds);
        await Seconds(0.12);
        if (!Alive)
        {
            return false;
        }

        _crash.Glass();
        _crash.Tray();
        await Seconds(0.9);
        if (!Alive)
        {
            return false;
        }

        await FadeBlack(toBlack: false, 0.4);
        if (!Alive)
        {
            return false;
        }

        Beat?.Invoke("falling");
        await Seconds(1.8);
        if (!Alive)
        {
            return false;
        }

        await FadeBlack(toBlack: true, 0.3);
        return Alive;
    }

    /// <summary>Where the glasses can land ahead of her: how far, given the wall or the door in front.</summary>
    private float RoomAhead()
    {
        const float Wanted = 0.84f, Margin = 0.12f;
        var room = Wanted;
        foreach (var side in new[] { -0.18f, 0f, 0.18f })
        {
            var from = Player.GlobalPosition + (Vector3.Up * 0.3f) + (Player.GlobalBasis.X * side);
            var query = PhysicsRayQueryParameters3D.Create(from, from - (Player.GlobalBasis.Z * (Wanted + Margin)), 1u, [Player.GetRid()]);
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
            if (hit.Count > 0)
            {
                room = Mathf.Min(room, from.DistanceTo(hit["position"].AsVector3()) - Margin);
            }
        }

        return Mathf.Max(room, 0.22f);
    }

    /// <summary>Her view bent over the spot where the glasses land: the camera's place on her and its turn. She keeps the way she faces.</summary>
    private (Vector3 At, Vector3 Look) OverTheGlasses()
    {
        // Wherever she was looking up or down, which is on her head: the view ends up the same.
        var head = Player.Camera.GetParent<Node3D>();
        var at = head.GlobalPosition + (Player.GlobalBasis * new Vector3(0.03f, -0.5f, -0.1f));
        var down = Mathf.Atan2(at.Y - FloorY, RoomAhead() * 0.86f);
        return (head.ToLocal(at), new Vector3(-Mathf.Min(down, Mathf.DegToRad(66f)) - head.Rotation.X, Mathf.DegToRad(3f), Mathf.DegToRad(-9f)));
    }

    private float FloorY => Marker(this, "Door_landing_office", OfficeDoor).Y;

    /// <summary>She lets go: the tray and the flutes leave her hands, and their fall is worked out from there to the floor ahead of her.</summary>
    private TrayCrash LetGo()
    {
        var tray = _droppedTray = Player.DropTray(this);
        foreach (var flute in _flutes)
        {
            flute.Reparent(this, keepGlobalTransform: true);
        }

        var room = RoomAhead();
        System.Numerics.Vector3 Floor(float ahead, float aside)
        {
            var on = Player.GlobalPosition - (Player.GlobalBasis.Z * ahead) + (Player.GlobalBasis.X * aside);
            return new(on.X, FloorY + RugAt(on), on.Z);
        }

        var fall = new GlassFall(
            [
                new GlassDrop(TrayCrash.PoseOf(_flutes[0].Transform), Floor(room * 0.86f, -0.17f), -0.25f),
                new GlassDrop(TrayCrash.PoseOf(_flutes[1].Transform), Floor(room, 0.15f), 0.3f),
            ],
            new TrayDrop(TrayCrash.PoseOf(tray.Transform), Floor(room * 0.5f, 0.1f), 0.1f, 0.186f, Player.Rotation.Y + 0.5f),
            seed: 23);
        var crash = _crashSeen = new TrayCrash(_glassware, fall, tray, _flutes);
        AddChild(crash);
        return crash;
    }

    /// <summary>How thick the rug at a spot is; 0 on the bare floor.</summary>
    private float RugAt(Vector3 at)
    {
        foreach (var rug in FindChildren("damask_runner*", "MeshInstance3D", recursive: true, owned: false).OfType<MeshInstance3D>())
        {
            var bounds = rug.GlobalTransform * rug.GetAabb();
            if (Mathf.Abs(bounds.Position.Y - FloorY) < 0.1f && bounds.Grow(0.05f).HasPoint(at with { Y = bounds.GetCenter().Y }))
            {
                return bounds.End.Y - FloorY;
            }
        }

        return 0;
    }

    /// <summary>The cards, with a fall-back: if they cannot be shown, the hand-off still comes up.</summary>
    private async Task ShowCardsSafely(bool staged)
    {
        try
        {
            await ShowCards(staged);
        }
        catch (Exception exception)
        {
            GD.PushError($"[discovery] the cards failed; going on to the hand-off: {exception}");
            if (Alive && WaitCard is null)
            {
                _black.Visible = true;
                _black.Modulate = Colors.White;
                Card?.QueueFree();
                Card = null;
                ShowHandoff();
            }
        }
    }

    /// <summary>
    /// The two cards, each over a held shot set while the screen is black: the landing at the
    /// office door, then the hall in the rain. Without <paramref name="staged"/> (after a fault)
    /// they stand on plain black.
    /// </summary>
    private async Task ShowCards(bool staged)
    {
        var discovery = staged && Stage(StageDiscoveryShot);
        await Present(new PrologueEndCard("ui.prologue.end_title", "prologue.discovery.three_dead", null, overScene: discovery), discovery);
        if (!Alive)
        {
            return;
        }

        await FadeBlack(toBlack: true, 0.9);
        if (!Alive)
        {
            return;
        }

        var hall = staged && Stage(StageSealedShot);
        await Present(new PrologueEndCard(null, "ui.case.sealed_title", "ui.case.sealed_body", overScene: hall, brushHeadline: true), hall);
        if (!Alive)
        {
            return;
        }

        await FadeBlack(toBlack: true, 0.9);
        if (Alive)
        {
            ShowHandoff();
        }
    }

    /// <summary>Sets a shot up; a failure is logged and the card stands on black instead.</summary>
    private bool Stage(Action stage)
    {
        try
        {
            stage();
            return true;
        }
        catch (Exception exception)
        {
            GD.PushError($"[discovery] a held shot could not be set; the card stands on black: {exception}");
            return false;
        }
    }

    /// <summary>Shows a card, lifting the black off its shot, and waits for Continue.</summary>
    private async Task Present(PrologueEndCard card, bool overScene)
    {
        var pressed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        card.Continued += () => pressed.TrySetResult();
        Card = card;
        _hudRoot.AddChild(card);
        if (overScene)
        {
            _ = FadeBlack(toBlack: false, UiTheme.ReducedMotion ? 0.6 : 2.6);
        }

        await pressed.Task;
        if (!Alive)
        {
            return;
        }

        card.Dismiss();
        Card = null;
    }

    private async Task FadeBlack(bool toBlack, double seconds)
    {
        _black.Visible = true;
        var tween = CreateTween();
        tween.TweenProperty(_black, "modulate:a", toBlack ? 1f : 0f, seconds).SetTrans(Tween.TransitionType.Sine);
        await ToSignal(tween, Tween.SignalName.Finished);
    }

    /// <summary>
    /// After the crash. Metwally has opened the door wide; on the landing lie the tray and the two
    /// flutes, broken in a little champagne (<see cref="FallenTray"/>), and just inside the threshold a
    /// single earring catches the office lamp. No one is in the frame. Graded down and pushing in slowly.
    /// </summary>
    private void StageDiscoveryShot()
    {
        var door = Marker(this, "Door_landing_office", OfficeDoor);
        if (GetNodeOrNull<Node3D>("OfficeDoor") is { } leaf)
        {
            leaf.RotationDegrees = new Vector3(0, 82f, 0);
        }

        Player.Visible = false;
        if (_droppedTray is { } tray && IsInstanceValid(tray))
        {
            tray.Visible = false;
        }

        _crashSeen?.QueueFree();
        var fallen = new FallenTray { Name = "FallenTray" };
        AddChild(fallen);
        fallen.GlobalPosition = door;

        // The earring she had pocketed: it fell from her apron in the doorway.
        var earringAt = door + FallenTray.Earring + new Vector3(0, 0.006f, 0);
        if (GD.Load<PackedScene>(EarringScene)?.Instantiate<Node3D>() is { } earring)
        {
            earring.Name = "Earring";
            AddChild(earring);
            earring.GlobalPosition = earringAt;
            earring.GlobalRotation = new Vector3(-Mathf.Pi / 2, 0.6f, 0);
        }

        // The office lamp through the open door, falling across the threshold; and the glint on the earring.
        AddChild(new SpotLight3D
        {
            Name = "OfficeSpill",
            Position = door + new Vector3(-0.2f, 2.1f, -1.4f),
            RotationDegrees = new Vector3(-48f, 0, 0),
            LightColor = new Color(1f, 0.78f, 0.5f),
            LightEnergy = 2.4f,
            SpotRange = 4.5f,
            SpotAngle = 32f,
            SpotAngleAttenuation = 1.6f,
            ShadowEnabled = true,
        });
        var glint = new SpotLight3D
        {
            Name = "EarringGlint",
            LightColor = new Color(1f, 0.86f, 0.66f),
            LightEnergy = 2.2f,
            SpotRange = 1.2f,
            SpotAngle = 5f,
            SpotAngleAttenuation = 2f,
            ShadowEnabled = false,
        };
        AddChild(glint);
        glint.GlobalPosition = earringAt + new Vector3(-0.15f, 0.7f, -0.25f);
        glint.LookAt(earringAt, Vector3.Up);

        // Down over the broken flutes and the tray to the threshold and the earring, which keep clear of the words: to
        // their right, and to their left in Arabic.
        var from = door + new Vector3(0.9f, 0.62f, 1.35f);
        var look = door + (SettingsService.Instance.CurrentLocale.IsRightToLeft ? new Vector3(0.35f, 0f, -0.39f) : new Vector3(-0.42f, 0f, 0.05f));
        HoldShot("DiscoveryCamera", from, look, 32f, new GradeSettings(0.95f, 1.12f, 0.62f), push: 0.12f);
    }

    /// <summary>
    /// The hall from the foot of the house, the guests still at their tables, the stair and the
    /// tall window black with rain beyond. The rain comes up: no one is leaving tonight.
    /// </summary>
    private void StageSealedShot()
    {
        HoldShot("SealedCamera", new Vector3(0f, 2.3f, -1.0f), new Vector3(0f, 3.3f, -15f), 50f, new GradeSettings(0.84f, 1.08f, 0.64f), push: 0.6f);
        _rain?.Swell(6f, 4.0);
    }

    /// <summary>A still camera at <paramref name="from"/>, graded, easing slowly forward unless motion is reduced.</summary>
    private void HoldShot(string name, Vector3 from, Vector3 look, float fov, GradeSettings grade, float push)
    {
        _cardCamera?.QueueFree();
        var camera = _cardCamera = new Camera3D { Name = name, Fov = fov, Environment = Graded(grade) };
        AddChild(camera);
        camera.GlobalPosition = from;
        camera.LookAt(look, Vector3.Up);
        camera.MakeCurrent();
        if (!UiTheme.ReducedMotion)
        {
            var to = from + ((look - from).Normalized() * push);
            camera.CreateTween().TweenProperty(camera, "global_position", to, 16.0).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        }
    }

    /// <summary>The villa's own environment, dimmed and drained a little: the night has turned.</summary>
    private Godot.Environment? Graded(GradeSettings grade)
    {
        if (FindChild("WorldEnvironment", recursive: true, owned: false) is not WorldEnvironment { Environment: { } world })
        {
            return null;
        }

        var environment = (Godot.Environment)world.Duplicate();
        environment.AdjustmentEnabled = true;
        environment.AdjustmentBrightness = grade.Brightness;
        environment.AdjustmentContrast = grade.Contrast;
        environment.AdjustmentSaturation = grade.Saturation;
        return environment;
    }

    private void ShowHandoff()
    {
        WaitCard = new CaseWaitCard();
        _hudRoot.AddChild(WaitCard);
    }

    /// <summary>The case being written failed while she was still at the door: the error card stops the scene.</summary>
    private void ShowCaseFailure()
    {
        _phase = Phase.Failed;
        Player.InputEnabled = false;
        AudioMix.Instance?.Voices.Hush();
        _subtitles.Visible = false;
        _progress.Visible = false;
        ShowHandoff();
    }

    private async Task Seconds(double seconds) =>
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    /// <summary>How a held shot is graded: brightness, contrast and saturation of the villa's environment.</summary>
    private readonly record struct GradeSettings(float Brightness, float Contrast, float Saturation);

    /// <summary>Upstairs there is no gate to open.</summary>
    private sealed class NoGate : IStairGate
    {
        public void Open()
        {
        }
    }
}
