using System;
using System.Collections.Generic;
using System.Globalization;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Closing;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Settings;
using Concessionaire.Core.Voice;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Chapter;

/// <summary>
/// A closed case as a chapter of the case book: a desk at first light, the book that opens, and two double pages
/// (<see cref="ChapterPages"/>), then the one with the report and an empty one. The film (<see cref="ChapterFilm"/>) runs by
/// its own clock and can be skipped by holding the key; after it the player turns the pages. With reduced motion the book
/// lies open and written from the start, and no leaf is seen to turn.
/// <para>The case is <see cref="GameFlow.Closing"/>, or in a debug build a sample (<see cref="ChapterSample"/>).</para>
/// </summary>
public partial class ChapterScene : Node, ISkippable
{
    public const double TurnSeconds = 1.25;

    /// <summary>From the press that turns the last leaf to the menu.</summary>
    public const double LastSeconds = 10.2;

    /// <summary>The camera has come to stand over the page a little after the last leaf has passed.</summary>
    private const double SinkSeconds = 7;

    private const int ShadowQuarters = 4;
    private const double HintSeconds = 0.4;
    private const float Fov = 30f;

    /// <summary>How high the pages of the open book lie above the desk, near enough.</summary>
    private const float Paper = BookShape.Board + BookShape.WrittenStack + 0.006f;

    /// <summary>How far above the middle of the screen the open book lies, in metres of paper: the skip line stands below it.</summary>
    private const float Raised = 0.0105f;

    // The last picture: the pair of glasses comes over the empty page, looks at it, then up, speaks, and turns away.
    private const double GlassesCome = 2.1;
    private const double GlassesLookUp = 3.9;
    private const double GlassesSpeak = 4.4;
    private const double GlassesTurn = 8.2;
    private const double GlassesTurned = 9.8;
    private static readonly Vector3 GlassesPlace = new(0, 0.125f, 0.045f);

    /// <summary>What the glasses' own shadow is kept out of: they throw none.</summary>
    private const uint Shadowless = 1 << 9;

    private readonly ChapterCanvas?[] _pages = new ChapterCanvas?[2];
    private readonly List<WrittenPage> _written = [];
    private readonly List<Viewport.PositionalShadowAtlasQuadrantSubdiv> _shadowRooms = [];
    private ChapterSample? _sample;
    private ClosedCase? _closed;
    private ChapterStage _stage;
    private double _clock;
    private double _heard;
    private double? _turning;
    private double _hintShown;
    private (PageFace First, PageFace Second) _next;
    private (IReadOnlyList<Writing> First, IReadOnlyList<Writing> Second) _writings;
    private ChapterCanvas? _past;
    private ChapterCanvas? _pastToo;
    private ChapterCanvas? _report;
    private ReportSheet? _sheet;
    private TurnHint? _hint;
    private string _locale = string.Empty;
    private ChapterBook _book = null!;
    private Camera3D _camera = null!;
    private GhostGlasses _glasses = null!;
    private GlassesVoice _voice = null!;
    private bool _warm;
    private bool _spoken;
    private bool _gone;

    /// <summary>What the chapter shows.</summary>
    public enum ChapterStage
    {
        Film,

        /// <summary>The first double page, written, then the second.</summary>
        First,
        Second,
        Report,
        Last,
    }

    public static ChapterScene? Current { get; private set; }

    public ChapterStage Stage => _stage;

    /// <summary>A leaf is in the air.</summary>
    public bool IsTurning => _turning is not null;

    /// <summary>The clock of the film, or of the last picture.</summary>
    public double Clock
    {
        get => _clock;
        internal set => _clock = value;
    }

    /// <summary>The report, while its page lies open.</summary>
    public ReportSheet? Report => _sheet;

    public GhostGlasses Glasses => _glasses;

    /// <summary>The pages as they were set, first to fourth.</summary>
    public IReadOnlyList<WrittenPage> Written => _written;

    public PauseCard? Pause { get; private set; }

    public bool CanSkip => _stage == ChapterStage.Film && _closed is not null;

    public bool NamedFromStart => true;

    public string HintKey => "ui.closing.hold_skip";

    /// <summary>The first two pages are there at once.</summary>
    public void Skip()
    {
        if (_stage == ChapterStage.Film)
        {
            _heard = _clock = ChapterFilm.Seconds;
        }
    }

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        SettingsService.Instance.Changed -= OnSettingsChanged;
        for (var i = 0; i < _shadowRooms.Count; i++)
        {
            GetViewport().SetPositionalShadowAtlasQuadrantSubdiv(i, _shadowRooms[i]);
        }

        Current = Current == this ? null : Current;
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Pausable;
        _book = GetNode<ChapterBook>("World/Book");
        _camera = GetNode<Camera3D>("World/Camera");
        _glasses = GetNode<GhostGlasses>("World/Glasses");
        GetNode<Light3D>("World/Morning").LookAtFromPosition(new Vector3(-1.25f, 1.5f, -1.05f), new Vector3(0.02f, 0, 0.02f), Vector3.Up);
        GetNode<Light3D>("World/Panes").LookAtFromPosition(new Vector3(-1.9f, 1.25f, -1.5f), new Vector3(-0.5f, 0, -0.2f), Vector3.Up);
        GetNode<Light3D>("World/Pool").LookAtFromPosition(GetNode<Node3D>("World/Lamp/Light").GlobalPosition, new Vector3(0.04f, 0, 0), Vector3.Up);
        _voice = new GlassesVoice();
        AddChild(_voice);
        _sample = GameFlow.Closing is null ? ChapterSample.FromArguments() : null;
        _closed = Case();
        if (_closed is null)
        {
            GD.PushWarning("[chapter] there is no closed case to tell; back to the menu.");
            Callable.From(() => SceneFader.Instance.ChangeScene(PauseCard.MenuScene)).CallDeferred();
            return;
        }

        SettingsService.Instance.Changed += OnSettingsChanged;
        SharpenShadows();
        AddToGroup(ISkippable.Group);
        _glasses.Position = GlassesPlace;
        _glasses.Rotation = new Vector3(0, Mathf.Pi, 0);
        foreach (var node in _glasses.FindChildren("*", nameof(GeometryInstance3D), true, false))
        {
            ((GeometryInstance3D)node).Layers = Shadowless;
        }

        foreach (var node in GetNode("World").FindChildren("*", nameof(Light3D), true, false))
        {
            ((Light3D)node).ShadowCasterMask = ~Shadowless;
        }

        Write();
        Input.MouseMode = Input.MouseModeEnum.Visible;
        if (UiTheme.ReducedMotion)
        {
            _heard = _clock = ChapterFilm.Seconds;
        }

        Pose();
        GD.Print($"[chapter] {_closed.Debrief.KillerId}, {(_closed.Debrief.Solved ? "sound" : "thin")} reasons, {_locale}");
    }

    /// <summary>
    /// The page is seen from so near that a shadow drawn for a room shows its steps. The three lamps here get a quarter
    /// of the shadow picture each, which costs no memory, and the next scene gets its many small ones back.
    /// </summary>
    private void SharpenShadows()
    {
        var viewport = GetViewport();
        for (var i = 0; i < ShadowQuarters; i++)
        {
            _shadowRooms.Add(viewport.GetPositionalShadowAtlasQuadrantSubdiv(i));
            viewport.SetPositionalShadowAtlasQuadrantSubdiv(i, Viewport.PositionalShadowAtlasQuadrantSubdiv.Subdiv1);
        }
    }

    public override void _Process(double delta)
    {
        if (_closed is null)
        {
            return;
        }

        var fader = SceneFader.Instance;
        if (!_warm && !fader.IsSwapping && !fader.IsDark)
        {
            // Everything has been drawn once under the black, the glasses too, so nothing stutters later.
            _warm = true;
            _glasses.Snap(false);
        }

        if (_warm)
        {
            // A frame that took long holds the film up rather than making it jump.
            Advance(Math.Min(delta, 0.1));
        }

        Pose();
    }

    public override void _Input(InputEvent @event) => _hint?.Follow(@event);

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_closed is null || _gone || SceneFader.Instance.IsBusy)
        {
            return;
        }

        if (_sheet is not null && _turning is null && _report is not null)
        {
            // The report has the keys while its page lies open: what it leaves alone is the pause card's.
            _report.PushInput(OnPaper(@event), inLocalCoords: true);
            if (_report.IsInputHandled())
            {
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (PauseCard.IsRequest(@event))
        {
            GetViewport().SetInputAsHandled();
            OpenPause();
        }
        else if (IsOnward(@event) && _stage is not (ChapterStage.Film or ChapterStage.Report) && _turning is null)
        {
            GetViewport().SetInputAsHandled();
            GoOn();
        }
    }

    /// <summary>The next page: a press of the key named at the foot, the arrow in the reading direction, or a click on the page.</summary>
    private bool IsOnward(InputEvent @event) => @event switch
    {
        InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click =>
            _stage == ChapterStage.Last || (PaperAt(click.Position).X - ChapterCanvas.PageWidth) * _book.Onward > 0,
        InputEventKey { Echo: true } => false,
        _ => @event.IsActionPressed("ui_accept") || @event.IsActionPressed(_book.BoundOnRight ? "ui_left" : "ui_right"),
    };

    private void GoOn()
    {
        switch (_stage)
        {
            case ChapterStage.First:
                TurnTo(ChapterStage.Second, _pages[1]);
                break;
            case ChapterStage.Second when ReachReport():
                _report = Sheet("Report");
                PutReport();
                TurnTo(ChapterStage.Report, _report);
                break;
            case ChapterStage.Last:
                Leave();
                break;
        }
    }

    /// <summary>
    /// The report's page is the next step of the closing: it is told before the leaf turns, and may not be free yet. A
    /// sample has no steps.
    /// </summary>
    private bool ReachReport()
    {
        if (_sample is not null)
        {
            return true;
        }

        if (!GameFlow.NextClosing())
        {
            return false;
        }

        _closed = GameFlow.Closing;
        return true;
    }

    private void TurnTo(ChapterStage stage, ChapterCanvas? canvas)
    {
        if (_stage == ChapterStage.First)
        {
            _hint?.Hide();
        }

        var leaving = Open(_stage);
        _stage = stage;
        _next = Open(stage);
        if (UiTheme.ReducedMotion)
        {
            _book.Lay(_next.First, _next.Second);
            Land();
            return;
        }

        canvas?.KeepDrawing(true);
        _book.Lay(leaving.First, _next.Second);
        _book.Print(0, leaving.Second, _next.First);
        _turning = 0;
        AudioMix.Instance?.Handling.Play(HandlingSound.Paper);
    }

    /// <summary>The leaf lies: its page is the one that is open now.</summary>
    private void Land()
    {
        _turning = null;
        _book.Turn(0, 1, null);
        _book.Lay(_next.First, _next.Second);
        foreach (var canvas in new[] { _pages[0], _pages[1], _report })
        {
            // Only the page that lies open is drawn again and again.
            canvas?.KeepDrawing(canvas == _next.First.Canvas);
        }

        switch (_stage)
        {
            case ChapterStage.Second:
                PutHint(_pages[1]!);
                break;
            case ChapterStage.Report:
                _sheet!.GrabFocus();
                break;
            case ChapterStage.Last:
                _sheet = null;
                break;
        }
    }

    /// <summary>What lies open at a stage, on either side of the binding.</summary>
    private (PageFace First, PageFace Second) Open(ChapterStage stage)
    {
        var canvas = stage switch
        {
            ChapterStage.Film or ChapterStage.First => _pages[0],
            ChapterStage.Second => _pages[1],
            ChapterStage.Report => _report,
            _ => null,
        };
        return canvas is null ? (PageFace.Empty, PageFace.Empty) : (new PageFace(canvas, true), new PageFace(canvas, false));
    }

    private void Advance(double delta)
    {
        if (_turning is { } turned)
        {
            _turning = turned + (delta / TurnSeconds);
            if (_turning >= 1)
            {
                Land();
            }
        }

        if (_stage == ChapterStage.Film)
        {
            _clock += delta;
            PlayFilmSounds();
            if (_clock >= ChapterFilm.Seconds)
            {
                _clock = ChapterFilm.Seconds;
                PoseFilm();
                _stage = ChapterStage.First;
                PutHint(_pages[0]!);
            }
        }
        else if (_stage == ChapterStage.Last)
        {
            _clock += delta;
            PlayLast();
        }

        if (_hint is not null && _hintShown < 1)
        {
            _hintShown = Math.Min(1, _hintShown + (delta / HintSeconds));
            _hint.Modulate = new Color(1, 1, 1, (float)_hintShown);
        }
    }

    private void PlayFilmSounds()
    {
        if (Passed(ChapterFilm.Opens))
        {
            AudioMix.Instance?.Handling.Play(HandlingSound.Book);
        }

        for (var i = 0; i < ChapterFilm.Leaves; i++)
        {
            if (Passed(ChapterFilm.LeafFrom(i) + 0.05))
            {
                AudioMix.Instance?.Handling.Play(HandlingSound.Paper);
            }
        }

        _heard = _clock;

        bool Passed(double time) => _heard < time && _clock >= time;
    }

    /// <summary>
    /// The glasses come over the empty page. They look at it, then at the reader, say their line, and turn to look ahead.
    /// They are still there as the picture goes.
    /// </summary>
    private void PlayLast()
    {
        if (_clock >= GlassesCome && !_glasses.IsPresent)
        {
            _glasses.LookAtPoint(new Vector3(0, 0, 0.13f));
            _glasses.Appear();
        }

        if (_clock >= GlassesLookUp && _clock < GlassesTurn)
        {
            _glasses.Watch(_camera);
        }

        if (_clock >= GlassesSpeak && !_spoken)
        {
            _spoken = _voice.Say(_glasses, GlassesLines.Look) > 0;
        }

        if (_clock >= GlassesTurn)
        {
            _glasses.LookAhead();
            var turned = (float)Mathf.Clamp((_clock - GlassesTurn) / (GlassesTurned - GlassesTurn), 0, 1);
            _glasses.Rotation = new Vector3(0, Mathf.Pi - (Mathf.SmoothStep(0f, 1f, turned) * 2.2f), 0);
        }

        if (_clock >= LastSeconds)
        {
            Leave();
        }
    }

    /// <summary>To the menu, with the closing seen through. Asked again in the next frame while the screen is not free.</summary>
    private void Leave()
    {
        if (_gone)
        {
            return;
        }

        if (_sample is null)
        {
            _gone = GameFlow.NextClosing();
        }
        else if (!SceneFader.Instance.IsBusy)
        {
            _gone = true;
            SceneFader.Instance.ChangeScene(PauseCard.MenuScene);
        }
    }

    // ------------------------------------------------------------- the picture at this moment

    private void Pose()
    {
        if (_stage == ChapterStage.Film)
        {
            PoseFilm();
        }
        else if (_turning is { } turned)
        {
            _book.Turn(0, 1, (float)Ease(turned));
        }

        Look();
    }

    private void PoseFilm()
    {
        _book.Opened = (float)Ease((_clock - ChapterFilm.Opens) / (ChapterFilm.Open - ChapterFilm.Opens));
        var passing = _clock >= ChapterFilm.Open && _clock < ChapterFilm.LeavesPassed;
        for (var i = 0; i < ChapterFilm.Leaves; i++)
        {
            _book.Turn(i, ChapterFilm.Leaves, passing ? (float)Ease((_clock - ChapterFilm.LeafFrom(i)) / ChapterFilm.LeafSeconds) : null);
        }

        if (_clock < ChapterFilm.LeavesPassed && _past is not null)
        {
            _book.Lay(new PageFace(_past, true), passing ? PageFace.Empty : new PageFace(_past, false));
        }
        else
        {
            var (first, second) = Open(ChapterStage.First);
            _book.Lay(first, second);
        }

        _written[0].Show(_writings.First, _clock);
        _written[1].Show(_writings.Second, _clock);
    }

    /// <summary>The camera sinks towards the shut book, comes to stand over the open one, and leans back for the last picture.</summary>
    private void Look()
    {
        var film = _stage == ChapterStage.Film ? _clock : ChapterFilm.Seconds;
        var sunk = Mathf.SmoothStep(0, 1, Mathf.Clamp(film / SinkSeconds, 0, 1));
        var opened = Mathf.SmoothStep(0, 1, Mathf.Clamp((film - ChapterFilm.Opens + 0.6) / 1.9, 0, 1));

        var aspect = _camera.GetViewport().GetVisibleRect().Size.Aspect();
        var tall = Mathf.Max(1080, (ChapterCanvas.PageWidth + 40) * 2 / aspect) / ChapterCanvas.PixelsPerMetre;
        var reading = tall / 2 / Mathf.Tan(Mathf.DegToRad(Fov / 2));
        var shut = new Vector3((BookShape.Spine + BookShape.PageWidth) / 2 * _book.Onward, BookShape.Spine, -0.085f);
        var place = shut.Lerp(new Vector3(0, Paper, Raised), (float)opened);
        var pitch = Mathf.Lerp(-64f, -90f, (float)sunk);
        var away = Mathf.Lerp(1.52f, reading, (float)sunk);

        if (_stage == ChapterStage.Last)
        {
            var back = UiTheme.ReducedMotion ? 1 : (float)Mathf.SmoothStep(0, 1, Mathf.Clamp(_clock / 2.6, 0, 1));
            place = place.Lerp(new Vector3(0, 0.105f, -0.02f), back);
            pitch = Mathf.Lerp(pitch, -47f, back);
            away = Mathf.Lerp(away, 0.66f * Mathf.Max(1, 1.5f / aspect), back);
        }

        _camera.Fov = Fov;
        var basis = Basis.FromEuler(new Vector3(Mathf.DegToRad(pitch), 0, 0));
        _camera.Transform = new Transform3D(basis, place + (basis.Z * away));
    }

    private static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * t * ((t * ((t * 6) - 15)) + 10);
    }

    // ------------------------------------------------------------- the pages

    private ClosedCase? Case()
    {
        _locale = SettingsService.Instance.CurrentLocale.Code;
        return _sample is null ? GameFlow.Closing : _sample.Closed(_locale);
    }

    /// <summary>Writes the pages in the player's language, and binds the book on its side.</summary>
    private void Write()
    {
        _book.BoundOnRight = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        _written.Clear();
        var spreads = ChapterPages.Of(_closed!);
        for (var i = 0; i < _pages.Length; i++)
        {
            var canvas = _pages[i] = Sheet($"Pages{i + 1}");
            _written.Add(new WrittenPage(canvas, spreads[i].First, first: true, Words));
            _written.Add(new WrittenPage(canvas, spreads[i].Second, first: false, Words));
            canvas.KeepDrawing(true);
        }

        foreach (var page in _written)
        {
            if (page.Room < 0)
            {
                GD.PushWarning($"[chapter] page {_written.IndexOf(page) + 1} runs {-page.Room:0} pixels over in {_locale}.");
            }
        }

        _writings = ChapterFilm.Written(_written[0].Letters, _written[1].Letters);
        if (_stage != ChapterStage.Film)
        {
            return;
        }

        _past = Past("Past", 11);
        _pastToo = Past("PastToo", 47);
        _book.Print(0, new PageFace(_past, false), new PageFace(_pastToo, true));
        _book.Print(1, new PageFace(_pastToo, false), new PageFace(_past, true));
        _book.Print(2, new PageFace(_past, false), PageFace.Empty);
    }

    private ChapterCanvas Past(string name, ulong seed)
    {
        var canvas = Sheet(name);
        foreach (var first in new[] { true, false })
        {
            canvas.Sheet.AddChild(new Scrawl(WrittenPage.Area(first, _book.BoundOnRight), first ? seed : seed * 3, _book.BoundOnRight));
        }

        canvas.KeepDrawing(false);
        return canvas;
    }

    private ChapterCanvas Sheet(string name)
    {
        var canvas = new ChapterCanvas(name, ChapterCanvas.DetailFor(GetWindow().Size.Y));
        AddChild(canvas);
        return canvas;
    }

    /// <summary>The words of a piece: the case's own, or the game's in the player's language.</summary>
    private string Words(ChapterPiece piece)
    {
        if (piece.Key is not { } key)
        {
            return piece.Text ?? string.Empty;
        }

        var line = Tr(key);
        return piece.Name is not { } name ? line : string.Format(CultureInfo.InvariantCulture, line, piece.NameIsKey ? Tr(name) : name);
    }

    /// <summary>The report lies on the whole double page and brings its own way on, which turns the last leaf.</summary>
    private void PutReport()
    {
        _sheet = ReportSheet.Create(_closed!, SheetFace.Book, "ui.closing.turn_page", () =>
        {
            if (_stage == ChapterStage.Report && _turning is null)
            {
                _clock = 0;
                TurnTo(ChapterStage.Last, null);
            }
        });
        _report!.Sheet.AddChild(_sheet);
        _report.KeepDrawing(true);
    }

    /// <summary>"Turn the page" and its key, printed at the foot of the facing page.</summary>
    private void PutHint(ChapterCanvas canvas)
    {
        _hint = new TurnHint(WrittenPage.Area(first: false, _book.BoundOnRight));
        canvas.Sheet.AddChild(_hint);
        _hintShown = UiTheme.ReducedMotion ? 1 : 0;
        _hint.Modulate = new Color(1, 1, 1, (float)_hintShown);
    }

    // ------------------------------------------------------------- the pointer, the pause card, the language

    /// <summary>Where on the double page a place on the screen lies.</summary>
    private Vector2 PaperAt(Vector2 screen)
    {
        var from = _camera.ProjectRayOrigin(screen);
        var ray = _camera.ProjectRayNormal(screen);
        var at = from + (ray * ((Paper - from.Y) / Mathf.Min(ray.Y, -0.001f)));
        return new Vector2(ChapterCanvas.PageWidth, ChapterCanvas.PageHeight / 2f) + (new Vector2(at.X, at.Z) * ChapterCanvas.PixelsPerMetre);
    }

    /// <summary>Where on the screen a place on the double page is seen, for the check of the pointer.</summary>
    internal Vector2 ScreenAt(Vector2 onPaper)
    {
        var at = (onPaper - new Vector2(ChapterCanvas.PageWidth, ChapterCanvas.PageHeight / 2f)) / ChapterCanvas.PixelsPerMetre;
        return _camera.UnprojectPosition(new Vector3(at.X, Paper, at.Y));
    }

    /// <summary>The event as the paper meets it: the pointer at its place on the page.</summary>
    private InputEvent OnPaper(InputEvent @event)
    {
        if (@event is not InputEventMouse)
        {
            return @event;
        }

        var mouse = (InputEventMouse)@event.Duplicate();
        mouse.Position = mouse.GlobalPosition = PaperAt(((InputEventMouse)@event).Position);
        return mouse;
    }

    private void OpenPause()
    {
        Pause = new PauseCard { Leaving = _sample is null ? GameFlow.LeaveClosing : null };
        Pause.Resumed += () =>
        {
            Pause = null;
            Input.MouseMode = Input.MouseModeEnum.Visible;
        };
        GetNode("Hud").AddChild(Pause);
    }

    private void OnSettingsChanged(GameSettings settings)
    {
        if (settings.Locale != _locale)
        {
            Callable.From(Rewrite).CallDeferred();
        }
    }

    /// <summary>The player changed the language on the pause card: the same page, written again.</summary>
    private void Rewrite()
    {
        if (!IsInsideTree() || SettingsService.Instance.CurrentLocale.Code == _locale)
        {
            return;
        }

        _closed = Case() ?? _closed;
        foreach (var canvas in new[] { _pages[0], _pages[1], _past, _pastToo, _report })
        {
            canvas?.QueueFree();
        }

        _past = _pastToo = _report = null;
        var reading = _sheet is not null;
        _sheet = null;
        _hint = null;
        _turning = null;
        _book.Turn(0, 1, null);
        Write();
        if (reading)
        {
            _report = Sheet("Report");
            PutReport();
            _sheet!.GrabFocus();
        }

        if (_stage is ChapterStage.First or ChapterStage.Second)
        {
            PutHint(_pages[_stage == ChapterStage.First ? 0 : 1]!);
        }

        var (first, second) = Open(_stage);
        _book.Lay(first, second);
        Pose();
    }
}
