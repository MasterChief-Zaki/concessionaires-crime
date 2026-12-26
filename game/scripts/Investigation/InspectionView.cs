using System;
using System.Linq;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// Examining a piece of scene evidence, inside the examine close-up (the camera move the user allowed: E, the close-up,
/// and back to exactly where the eyes were). The object is in the hand: the player works its details one at a time, each
/// with its action (<see cref="InspectionAction"/>), as the pure <see cref="InspectionTracker"/> keeps score.
/// <list type="bullet">
/// <item>Mouse: drag with the left button. Keys: WASD or the arrows. Pad: either stick.</item>
/// <item>Reveal (the key in Q's place, or the pad's Y), held: the detail comes round by itself, for a player who cannot
/// make the fine movement. The card says so in the player's language.</item>
/// <item>Esc (or the pad's B) puts it down: the object goes back exactly as it lay.</item>
/// </list>
/// A detail held on target is found: a crimson ring is painted round it for a moment, its line takes the card, and once
/// every detail of the object is found its evidence is found (<see cref="InvestigationSession.DiscoverSceneEvidence"/>)
/// and pinned to the board.
/// </summary>
public partial class InspectionView : Control
{
    /// <summary>How near the close-up may come to so small a thing, in metres.</summary>
    public const float NearestFraming = 0.07f;

    /// <summary>By its place on a British keyboard, as the walking keys are, so that it never falls on one of them.</summary>
    private const Key RevealKey = Key.Q;

    private const double RingSeconds = 1.6;
    private const double NextDetailSeconds = 1.4;

    private Label _line = null!;
    private Label _assistNote = null!;
    private Control _cue = null!;
    private Label _pinned = null!;
    private BrushTag? _name;
    private Control _nameHolder = null!;
    private HBoxContainer _hints = null!;
    private Label _steerKey = null!;
    private Label _steerVerb = null!;
    private Label _revealKey = null!;
    private Label _backKey = null!;
    private Control _revealPair = null!;
    private Control _steerPair = null!;

    private InvestigationSession? _session;
    private ExamineCloseUp? _closeUp;
    private InspectionStudio? _studio;
    private Transform3D _rest;
    private Transform3D _modelStart;
    private Vector3 _centreLocal;
    private float _radius;
    private Basis _view;
    private SpotLight3D? _lamp;
    private Node3D? _overlay;
    private AnimationPlayer? _unfold;
    private string _unfoldAnimation = string.Empty;
    private bool _started;
    private bool _assist;
    private bool _gamepad;
    private int _detailIndex;
    private double _ring = -1;
    private double _nextIn = -1;

    /// <summary>Whether an object is up for examining (from E until it is put down).</summary>
    public bool IsOpen { get; private set; }

    /// <summary>The object being examined, while open.</summary>
    public InspectableProp? Prop { get; private set; }

    /// <summary>The detail being looked for, once the close-up has arrived.</summary>
    public InspectionTracker? Tracker { get; private set; }

    /// <summary>Whether the close-up has arrived and the object can be worked.</summary>
    public bool Started => _started;

    /// <summary>Whether Reveal is held down.</summary>
    public bool Revealing => _assist;

    /// <summary>The line on the card now (translated).</summary>
    public string Line => _line?.Text ?? string.Empty;

    /// <summary>Whether the evidence was pinned while this object was up.</summary>
    public bool Pinned => _pinned?.Visible == true;

    /// <summary>Where the ring is painted, while it shows: the detail on the screen.</summary>
    public Vector2? RingAt { get; private set; }

    /// <summary>Raised when it is put down (the close-up still has to ease back).</summary>
    public event Action? Closed;

    /// <summary>Raised when a detail is found: its <c>object.detail</c> id.</summary>
    public event Action<string>? DetailFound;

    public override void _Ready()
    {
        Name = "InspectionView";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Visible = false;

        // The object's name, painted on a brush at the top.
        _nameHolder = new CenterContainer { Name = "NameHolder", MouseFilter = MouseFilterEnum.Ignore };
        _nameHolder.AnchorLeft = 0;
        _nameHolder.AnchorRight = 1;
        _nameHolder.OffsetTop = 40;
        _nameHolder.OffsetBottom = 110;
        AddChild(_nameHolder);

        // A lamp-black band along the foot, for the card and the hint bar to sit on over the house.
        var band = new ColorRect
        {
            Name = "Band",
            Color = UiTheme.Palette("scrim") with { A = 0.62f },
            MouseFilter = MouseFilterEnum.Ignore,
        };
        band.AnchorLeft = 0;
        band.AnchorRight = 1;
        band.AnchorTop = band.AnchorBottom = 1;
        band.OffsetTop = -78;
        AddChild(band);

        var foot = new VBoxContainer { Name = "Foot", MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        foot.AddThemeConstantOverride("separation", 18);
        foot.AnchorLeft = 0.5f;
        foot.AnchorRight = 0.5f;
        foot.AnchorTop = foot.AnchorBottom = 1;
        foot.GrowHorizontal = GrowDirection.Both;
        foot.GrowVertical = GrowDirection.Begin;
        foot.OffsetLeft = -510;
        foot.OffsetRight = 510;
        foot.OffsetBottom = -22;
        AddChild(foot);

        var card = new PanelContainer { Name = "Card", MouseFilter = MouseFilterEnum.Ignore };
        card.AddThemeStyleboxOverride("panel", PanelKit.Slip(26, 16));
        foot.AddChild(card);
        var text = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        text.AddThemeConstantOverride("separation", 6);
        card.AddChild(text);
        _pinned = PanelKit.Section("ui.inspect.found");
        _pinned.Name = "Pinned";
        _pinned.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
        _pinned.Visible = false;
        text.AddChild(_pinned);
        _line = PanelKit.Text(string.Empty);
        _line.Name = "Line";
        PanelType.Reading(_line, 2);
        _line.HorizontalAlignment = HorizontalAlignment.Center;
        text.AddChild(_line);
        _cue = new Control
        {
            CustomMinimumSize = new Vector2(240, 14),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _cue.Draw += DrawCue;
        text.AddChild(_cue);
        _assistNote = PanelKit.Text("ui.inspect.assist", translate: true);
        _assistNote.Name = "AssistNote";
        PanelType.Reading(_assistNote, -6);
        _assistNote.HorizontalAlignment = HorizontalAlignment.Center;
        _assistNote.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.66f });
        text.AddChild(_assistNote);

        _hints = new HBoxContainer { Name = "Hints", MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        _hints.AddThemeConstantOverride("separation", 30);
        foot.AddChild(_hints);
        (_steerPair, _steerKey, _steerVerb) = Pair("ui.hint.inspect.turn");
        (_revealPair, _revealKey, _) = Pair("ui.hint.inspect.reveal");
        (_, _backKey, _) = Pair("ui.hint.back");
        RefreshKeys();
    }

    /// <summary>Takes up <paramref name="prop"/>: the close-up is already easing to it; the object can be worked once it arrives.</summary>
    public void Open(InspectableProp prop, InvestigationSession session, ExamineCloseUp closeUp)
    {
        ArgumentNullException.ThrowIfNull(prop);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(closeUp);
        Prop = prop;
        _session = session;
        _closeUp = closeUp;
        _started = false;
        _assist = false;
        _ring = -1;
        _nextIn = -1;
        RingAt = null;
        Tracker = null;
        IsOpen = true;
        Visible = true;
        LayoutDirection = SettingsService.Instance.CurrentLocale.IsRightToLeft ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        _name?.QueueFree();
        _name = new BrushTag(prop.Definition.NameKey, "PanelHeader", 0.8f) { Name = "Name", HugsText = true };
        _nameHolder.AddChild(_name);
        RefreshKeys();
        _pinned.Visible = false;
        _line.Text = string.Empty;
        _cue.Visible = _assistNote.Visible = false;
        _hints.Visible = false;
        QueueRedraw();
    }

    /// <summary>Puts it down: the object goes back exactly as it lay, and <see cref="Closed"/> is raised.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        if (_started && Prop is { } prop && IsInstanceValid(prop))
        {
            ResetFold();
            if (prop.FixedPose)
            {
                _studio!.PutBack(prop);
            }

            prop.Model.GlobalTransform = _rest;
            foreach (var node in prop.DetailNodes.Values)
            {
                Fade(node, 1f);
            }
        }

        _lamp?.QueueFree();
        _lamp = null;
        _overlay?.QueueFree();
        _overlay = null;
        _unfold = null;
        _started = false;
        IsOpen = false;
        Visible = false;
        Tracker = null;
        RingAt = null;
        Prop = null;
        Closed?.Invoke();
    }

    public override void _Input(InputEvent @event)
    {
        var pad = InputDevice.IsPad(@event, _gamepad);
        if (pad != _gamepad)
        {
            _gamepad = pad;
            RefreshKeys();
        }

        if (!IsOpen)
        {
            return;
        }

        if (@event.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
        else if (@event is InputEventKey { PhysicalKeycode: RevealKey, Echo: false } key)
        {
            GetViewport().SetInputAsHandled();
            _assist = key.Pressed;
        }
        else if (@event is InputEventJoypadButton { ButtonIndex: JoyButton.Y } button)
        {
            GetViewport().SetInputAsHandled();
            _assist = button.Pressed;
        }
        else if (@event is InputEventMouseMotion motion && (motion.ButtonMask & MouseButtonMask.Left) != 0)
        {
            GetViewport().SetInputAsHandled();
            Tracker?.Drag(motion.Relative.X, motion.Relative.Y);
        }
    }

    public override void _Process(double delta)
    {
        if (!IsOpen || Prop is not { } prop || _session is not { } session)
        {
            return;
        }

        if (!_started)
        {
            if (_closeUp is { Arrived: true })
            {
                Begin(prop, session);
            }

            return;
        }

        var seconds = (float)delta;
        if (Tracker is { Found: false } tracker)
        {
            var steer = Input.GetVector("move_left", "move_right", "move_forward", "move_back")
                + Input.GetVector("look_left", "look_right", "look_up", "look_down");
            if (steer.LengthSquared() > 0f)
            {
                tracker.Steer(steer.X, steer.Y, seconds);
            }

            if (_assist)
            {
                tracker.Assist(seconds);
            }

            Show(prop, tracker);
            if (tracker.Update(seconds))
            {
                Found(prop, session, tracker);
            }
            else
            {
                _assistNote.Text = tracker.OnTarget ? "ui.inspect.steady" : "ui.inspect.assist";
                _cue.QueueRedraw();
            }
        }

        if (_nextIn >= 0)
        {
            _nextIn -= delta;
            if (_nextIn < 0)
            {
                NextDetail(prop, session);
            }
        }

        if (_ring >= 0)
        {
            _ring += delta;
            RingAt = _ring <= RingSeconds && Tracker is not null ? Project(prop, Tracker.Detail) : null;
            if (_ring > RingSeconds)
            {
                _ring = -1;
            }

            QueueRedraw();
        }
    }

    private void DrawCue()
    {
        if (Tracker is not { Found: false } tracker)
        {
            return;
        }

        // Two ink strokes converge on the centre. The dot fills as the player holds the detail still.
        var midpoint = _cue.Size * 0.5f;
        var ink = UiTheme.Palette("ink") with { A = 0.4f };
        var accent = UiTheme.Palette("accent");
        var reach = midpoint.X - 6;
        var amount = tracker.OnTarget ? 0 : reach * (1 - tracker.Nearness);
        foreach (var direction in new[] { Vector2.Left, Vector2.Right })
        {
            var start = midpoint + (direction * reach);
            var tip = midpoint + (direction * amount);
            _cue.DrawLine(start, midpoint, ink, 2, true);
            _cue.DrawLine(start, tip, accent, 4, true);
            _cue.DrawCircle(tip, 4, accent);
        }

        _cue.DrawCircle(midpoint, 6, ink, false, 2, true);
        if (tracker.OnTarget)
        {
            _cue.DrawArc(midpoint, 7, -Mathf.Pi / 2, (-Mathf.Pi / 2) + (Mathf.Tau * tracker.Held / tracker.Detail.Hold), 32, accent, 3, true);
        }
    }

    public override void _Draw()
    {
        if (_ring < 0 || RingAt is not { } at)
        {
            return;
        }

        // A crimson ring painted round the detail: it lands a little wide and draws in, then fades.
        var t = (float)(_ring / RingSeconds);
        var grow = UiTheme.ReducedMotion ? 1f : 1f + (0.5f * Mathf.Pow(1f - Mathf.Min(t * 3f, 1f), 2f));
        var alpha = t < 0.7f ? 1f : Mathf.Max(0f, 1f - ((t - 0.7f) / 0.3f));
        var accent = UiTheme.Palette("accent") with { A = alpha };
        var radius = 46f * grow;
        DrawArc(at, radius, 0.3f, Mathf.Tau + 0.1f, 64, accent, 5f, antialiased: true);
        DrawArc(at + new Vector2(1.5f, -1f), radius + 3f, 1.1f, Mathf.Tau - 0.6f, 48, accent with { A = alpha * 0.55f }, 2.5f, antialiased: true);
    }

    /// <summary>The close-up has arrived: the object's resting pose and the view's frame are read, and the first detail still to find is taken up.</summary>
    private void Begin(InspectableProp prop, InvestigationSession session)
    {
        _started = true;
        _rest = _modelStart = prop.Model.GlobalTransform;
        if (prop.FixedPose)
        {
            if (_studio is null)
            {
                _studio = new InspectionStudio();
                AddChild(_studio);
            }

            _studio.Take(prop.Model);
        }

        _view = (prop.FixedPose ? _studio!.Camera : _closeUp!.Camera).GlobalBasis.Orthonormalized();
        var bounds = Interactable.Bounds(prop.Model);
        _centreLocal = bounds.GetCenter();
        _radius = Mathf.Max(bounds.Size.Length() * 0.5f * prop.Model.Scale.X, 0.01f);
        var detail = prop.Definition.Details.FirstOrDefault(d => !session.IsDetailFound(prop.Definition.DetailId(d)));
        _detailIndex = detail is null ? prop.Definition.Details.Count - 1 : prop.Definition.Details.ToList().IndexOf(detail);
        _hints.Visible = true;
        StartDetail(prop, session, alreadyFound: detail is null);
        GD.Print($"[investigation] examining {prop.Definition.Id}: {(detail is null ? "everything already found" : $"looking for {detail.Id} ({detail.Action})")}");
    }

    private void StartDetail(InspectableProp prop, InvestigationSession session, bool alreadyFound)
    {
        var detail = prop.Definition.Details[_detailIndex];
        SetUpAction(prop, detail);
        if (prop.FixedPose)
        {
            HoldUp(prop, detail);
        }

        var target = detail.Action switch
        {
            InspectionAction.Rotate => InView(detail.Facing),
            InspectionAction.Light => InView(detail.LightFrom),
            _ => NVector3.Zero,
        };
        Tracker = new InspectionTracker(detail, target, alreadyFound);
        _steerVerb.Text = detail.Action == InspectionAction.Rotate ? "ui.hint.inspect.turn" : "ui.hint.inspect.move";
        _steerPair.Visible = !alreadyFound;
        _revealPair.Visible = !alreadyFound;
        _cue.Visible = _assistNote.Visible = !alreadyFound;
        _assistNote.Text = "ui.inspect.assist";
        _line.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _line.Text = alreadyFound
            ? $"{Tr(detail.LineKey)}\n{Tr("ui.inspect.already")}"
            : Tr("ui.inspect.action." + detail.Action.ToString().ToLowerInvariant());
        Show(prop, Tracker);
        if (alreadyFound)
        {
            _pinned.Visible = session.Evidence.Any(e => e.EvidenceId == prop.Definition.Evidence);
        }
    }

    // These models share their furniture's origin. Hold the paper up square to the eye so that it can be
    // read even if approached from the far side of the desk. Frame the full spread, including the opened flap.
    private void HoldUp(InspectableProp prop, InspectionDetail detail)
    {
        var camera = _studio!.Camera;
        var face = detail.Action == InspectionAction.Rotate ? -Mathf.Pi / 2f : Mathf.Pi / 2f;
        var basis = _view * new Basis(Vector3.Right, face);
        var box = Interactable.Bounds(prop.Model);
        if (_unfold is { } fold)
        {
            fold.Seek(fold.GetAnimation(_unfoldAnimation).Length, update: true);
            box = box.Merge(Interactable.Bounds(prop.Model));
            fold.Seek(0, update: true);
        }

        // The fibre hanging from the cabinet is authored vertically.
        if (box.Size.Y > box.Size.Z)
        {
            basis = _view;
        }

        _centreLocal = box.GetCenter();
        var distance = camera.GlobalPosition.Z;
        var height = 2f * Mathf.Tan(Mathf.DegToRad(camera.Fov) / 2f) * distance;
        var size = box.Size;
        var scale = Mathf.Min(height * 0.82f / Mathf.Max(size.Y, size.Z), height * 1.28f / size.X);
        basis = basis.Scaled(Vector3.One * scale);
        var centre = Vector3.Zero;
        _modelStart = new Transform3D(basis, centre - (basis * _centreLocal));
        _radius = size.Length() * scale * 0.5f;
    }

    private void ResetFold()
    {
        if (_unfold is { } fold)
        {
            fold.Seek(0, update: true);
            fold.Stop();
            _unfold = null;
        }
    }

    /// <summary>The lamp, the second item or the fold the action needs, set up round the object.</summary>
    private void SetUpAction(InspectableProp prop, InspectionDetail detail)
    {
        _lamp?.QueueFree();
        _lamp = null;
        _overlay?.QueueFree();
        _overlay = null;
        ResetFold();
        var stage = prop.FixedPose ? _studio!.Stand : prop;
        switch (detail.Action)
        {
            case InspectionAction.Light:
                _lamp = new SpotLight3D
                {
                    Name = "InspectLamp",
                    LightColor = new Color(1f, 0.86f, 0.64f),
                    LightEnergy = 2f,
                    SpotRange = 2f,
                    SpotAngle = 30f,
                    ShadowEnabled = true,
                };
                stage.AddChild(_lamp);
                break;
            case InspectionAction.Compare when detail.With is { } with:
                _overlay = ResourceLoader.Load<PackedScene>(with)?.Instantiate<Node3D>();
                if (_overlay is not null)
                {
                    _overlay.Name = "CompareWith";
                    stage.AddChild(_overlay);
                }

                break;
            case InspectionAction.Unfold:
                _unfold = prop.Model.FindChildren("*", "AnimationPlayer", recursive: true, owned: false).OfType<AnimationPlayer>()
                    .FirstOrDefault(p => p.HasAnimation("unfold"));
                if (_unfold is not null)
                {
                    _unfoldAnimation = "unfold";
                    _unfold.Play(_unfoldAnimation);
                    _unfold.Pause();
                }

                break;
        }
    }

    /// <summary>Puts the object, and what the action set round it, where the tracker says.</summary>
    private void Show(InspectableProp prop, InspectionTracker tracker)
    {
        var centre = _modelStart * _centreLocal;
        var start = _modelStart.Basis;
        var inverse = _view.Inverse();
        var basis = start;
        switch (tracker.Action)
        {
            case InspectionAction.Rotate:
                var q = tracker.Orientation;
                basis = _view * new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)) * inverse * start;
                break;
            case InspectionAction.Light when _lamp is { } lamp:
                var from = tracker.Pose;
                var direction = InspectionTracker.LampDirection(from.X, from.Y);
                lamp.SpotRange = Mathf.Max(_radius * 14f, 0.5f);
                lamp.GlobalPosition = centre + (_view * new Vector3(direction.X, direction.Y, direction.Z) * _radius * 6f);
                lamp.LookAt(centre, Mathf.Abs(direction.Y) > 0.95f ? _view.Z : Vector3.Up);
                break;
            case InspectionAction.Mirror:
                // The reflection turns the writing round as the mirror comes to the angle, and back past it.
                var angle = tracker.Detail.Angle ?? 45f;
                var t = tracker.Pose.X / Mathf.Max(angle, 1f);
                var flip = Mathf.Cos(Mathf.Pi * Mathf.Clamp(t <= 1f ? t : 2f - t, 0f, 1f));
                flip = MathF.CopySign(Mathf.Max(Mathf.Abs(flip), 0.03f), flip);
                basis = _view * Basis.FromScale(new Vector3(flip, 1, 1)) * inverse * start;
                break;
            case InspectionAction.Unfold:
                if (_unfold is { } player)
                {
                    player.Seek(tracker.Pose.X * player.GetAnimation(_unfoldAnimation).Length, update: true);
                }
                else
                {
                    var open = Mathf.Lerp(0.12f, 1f, tracker.Pose.X);
                    basis = _view * Basis.FromScale(new Vector3(1, open, 1)) * inverse * start;
                }

                break;
            case InspectionAction.Compare when _overlay is { } overlay:
                var gap = tracker.Pose - (tracker.Detail.Offset ?? System.Numerics.Vector2.Zero);
                overlay.GlobalTransform = new Transform3D(start, centre + (_view * new Vector3(gap.X, gap.Y, 0.25f) * _radius * 2f));
                break;
        }

        prop.Model.GlobalTransform = new Transform3D(basis, centre - (basis * _centreLocal));
        if (tracker.Action != InspectionAction.Rotate && prop.DetailNodes.TryGetValue(tracker.Detail.Id, out var node))
        {
            Fade(node, tracker.Found ? 1f : tracker.Nearness * tracker.Nearness);
        }
    }

    private void Found(InspectableProp prop, InvestigationSession session, InspectionTracker tracker)
    {
        Show(prop, tracker);
        var id = prop.Definition.DetailId(tracker.Detail);
        session.RecordDetail(id);
        DetailFound?.Invoke(id);
        _ring = 0;
        RingAt = Project(prop, tracker.Detail);
        _line.Text = Tr(tracker.Detail.LineKey);
        _steerPair.Visible = false;
        _revealPair.Visible = false;
        _cue.Visible = _assistNote.Visible = false;
        UiSounds.Stamp();
        GD.Print($"[investigation] found {id}{(tracker.Detail.Provisional ? " (provisional detail)" : string.Empty)}");
        if (_detailIndex < prop.Definition.Details.Count - 1)
        {
            _nextIn = NextDetailSeconds;
            return;
        }

        if (session.DiscoverSceneEvidence(prop.Definition.Evidence))
        {
            _pinned.Visible = true;
            GD.Print($"[investigation] scene evidence {prop.Definition.Evidence} found and pinned");
        }
    }

    private void NextDetail(InspectableProp prop, InvestigationSession session)
    {
        _modelStart = prop.Model.GlobalTransform;
        _detailIndex++;
        StartDetail(prop, session, alreadyFound: false);
    }

    /// <summary>A direction in the model's own space, as the view sees it with the object as it lay.</summary>
    private NVector3 InView(NVector3? local)
    {
        var v = local ?? NVector3.UnitZ;
        var world = _modelStart.Basis.Orthonormalized() * new Vector3(v.X, v.Y, v.Z);
        var view = _view.Inverse() * world;
        return new NVector3(view.X, view.Y, view.Z);
    }

    private Vector2? Project(InspectableProp prop, InspectionDetail detail)
    {
        if (_closeUp?.Camera is not { } camera)
        {
            return null;
        }

        var point = prop.ModelPoint(detail.At);
        if (prop.FixedPose)
        {
            return _studio!.Project(point);
        }

        return camera.IsPositionBehind(point) ? null : camera.UnprojectPosition(point);
    }

    private static void Fade(Node3D node, float shown)
    {
        foreach (var geometry in node.FindChildren("*", "GeometryInstance3D", recursive: true, owned: false).OfType<GeometryInstance3D>().Append(node as GeometryInstance3D))
        {
            if (geometry is not null)
            {
                geometry.Transparency = 1f - Mathf.Clamp(shown, 0f, 1f);
            }
        }
    }

    private (Control Pair, Label Key, Label Verb) Pair(string verbKey)
    {
        var pair = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        pair.AddThemeConstantOverride("separation", 10);
        _hints.AddChild(pair);
        var key = new Label
        {
            ThemeTypeVariation = "HintKey",
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            TextDirection = TextDirection.Ltr,
        };
        pair.AddChild(key);
        var verb = new Label
        {
            Text = verbKey,
            ThemeTypeVariation = "HintLabel",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        pair.AddChild(verb);
        return (pair, key, verb);
    }

    /// <summary>Key names stay Latin, in capitals, as the player's keyboard has them; a pad's when a pad was the last thing used.</summary>
    private void RefreshKeys()
    {
        if (_steerKey is null)
        {
            return;
        }

        _steerKey.Text = _gamepad ? "STICK" : $"MOUSE / {KeyLetters.At(Key.W, Key.A, Key.S, Key.D)}";
        _revealKey.Text = _gamepad ? "Y" : KeyLetters.At(RevealKey);
        _backKey.Text = _gamepad ? "B" : Tr("ui.key.esc").ToUpperInvariant();
    }
}
