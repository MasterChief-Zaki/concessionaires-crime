using Concessionaire.Core.Flow;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The one quiet row that names the ways to skip, in the bottom end corner where every card puts its hints: key caps
/// and a few words in the hint bar's type.
/// <list type="bullet">
/// <item>For everyone, while the opening film runs: the key that leaves it.</item>
/// <item>For everyone, on the arrival: the key to hold to wait for the case on its card instead.</item>
/// <item>For everyone, in a scene that offers it (<see cref="ISkippable"/>): the key to hold to leave it.</item>
/// <item>For a player who has finished the prologue once: the key to hold to skip all of it. It keeps its place at the
/// end of the row from the loading card into the hall; over the film the other stands before it.</item>
/// </list>
/// It lives on the fader's layer, above the loading card, so it carries over from scene to scene. It takes no focus and
/// no click, handles no event and stops nothing. When the second is there, and what a press or a hold of its key does,
/// is <see cref="PrologueSkip"/>'s to say.
/// <para>
/// Holding lays the sign-painter's crimson stroke behind the words from the reading start; letting go takes it off.
/// With reduced motion the stroke moves in four whole steps. The key's state is read rather than its events, so nothing
/// on the screen has to give it up.
/// </para>
/// </summary>
public partial class SkipLine : Control
{
    public const string Action = "skip_prologue";

    private const float SideGap = 68f;
    private const float FootGap = 61f;
    private const float BandHeight = 46f;
    private const float KeyGap = 18f;
    private const float WordsGap = 22f;

    /// <summary>After the words of the first of two: with the next key's own gap, the hint bar's space between pairs.</summary>
    private const float BetweenGap = 12f;
    private const float RestAlpha = 0.82f;
    private const float DimAlpha = 0.6f;
    private const double FadeInSeconds = 0.14;
    private const double FadeOutSeconds = 0.6;
    private const double ReducedFadeSeconds = 0.08;

    /// <summary>While loading, the line follows the loading card rather than coming before it.</summary>
    private const double AfterBlackSeconds = 0.4;

    /// <summary>How long the finished stroke stays to be seen.</summary>
    private const double DoneSeconds = 0.35;

    private readonly PrologueSkip _skip = new();
    private Hint _film = null!;
    private Hint _hold = null!;
    private BrushGround _brush = null!;
    private bool _gamepad;
    private bool _painted;
    private bool _heard;
    private bool _besideHold;
    private double _black;
    private double _done;

    /// <summary>The scene on the screen that offers its own skip, if any.</summary>
    private ISkippable? _scene;

    /// <summary>A hold is under way: a scene change waits for it to be let go or completed.</summary>
    public bool IsHeld => _skip.Holding;

    /// <summary>How the line about the prologue is shown, and how much of the stroke is laid (the test drives read them).</summary>
    public SkipLight Light => _skip.Light;

    public double Paint => _skip.Paint;

    /// <summary>How far the line about the prologue has faded in, 0 to 1.</summary>
    public float Shown => _hold.Band.Modulate.A;

    /// <summary>Where the line about the prologue is on the screen.</summary>
    public Rect2 Band => _hold.Band.GetGlobalRect();

    /// <summary>The key named for leaving the film, or null while that is not shown.</summary>
    public string? FilmKey => _film.Band.Modulate.A > 0.5f ? _film.Key.Text : null;

    /// <summary>Where the way out of the film is named on the screen.</summary>
    public Rect2 FilmBand => _film.Band.GetGlobalRect();

    public override void _Ready()
    {
        Name = "SkipLine";
        MouseFilter = MouseFilterEnum.Ignore;
        LayoutDirection = LayoutDirectionEnum.Ltr;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _film = new Hint("FilmBand", "ui.hint.skip");
        AddChild(_film.Band);
        _brush = new BrushGround(BrushRole.Tag, ninePatch: false) { Name = "Stroke" };
        _hold = new Hint("Band", "ui.hint.skip_prologue", _brush);
        AddChild(_hold.Band);

        _film.Pair.MinimumSizeChanged += Arrange;
        _hold.Pair.MinimumSizeChanged += Arrange;
        Resized += Arrange;
        SettingsService.Instance.Changed += OnSettingsChanged;
        UiTheme.Changed += Restyle;
        Restyle();
    }

    public override void _ExitTree()
    {
        SettingsService.Instance.Changed -= OnSettingsChanged;
        UiTheme.Changed -= Restyle;
    }

    public override void _Input(InputEvent @event)
    {
        var pad = InputDevice.IsPad(@event, _gamepad);
        if (pad != _gamepad)
        {
            _gamepad = pad;
            NameKeys();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationWMWindowFocusOut)
        {
            _skip.Forget();
        }
    }

    /// <summary>A new run begins: the line is there from its loading on.</summary>
    public void Restart()
    {
        _skip.Reset(_scene?.NamedFromStart ?? true);
        _black = _done = 0;
        _heard = false;
    }

    public override void _Process(double delta)
    {
        var film = PrologueScene.Current?.Film;
        FollowScene();
        var moment = Moment(film);
        if (moment != SkipMoment.None)
        {
            _hold.Words.Text = _scene?.HintKey ?? (GameFlow.Step == RunStep.Arrival ? "ui.hint.skip_arrival" : "ui.hint.skip_prologue");
        }

        _black = moment == SkipMoment.Loading && SceneFader.Instance.IsDark ? _black + delta : 0;

        // A tap between two frames is up again by now, and still counts.
        if (_skip.Tick(delta, moment, Input.IsActionPressed(Action) || Input.IsActionJustPressed(Action)))
        {
            _done = DoneSeconds;
            UiSounds.Stamp();
            if (_scene is { } scene)
            {
                scene.Skip();
            }
            else
            {
                GameFlow.Skip();
            }
        }
        else if (_skip.Tapped)
        {
            film?.Skip();
        }

        ShowPaint();
        ShowLine(moment, delta);
        ShowFilmKey(film, delta);
        if (moment == SkipMoment.None && _skip.Done && Shown <= 0)
        {
            // Skipped, and the prologue is behind: ready for the next one.
            Restart();
        }
    }

    /// <summary>Takes up a scene that offers its own skip as it comes, and starts the line afresh for it.</summary>
    private void FollowScene()
    {
        var scene = GetTree().GetFirstNodeInGroup(ISkippable.Group) as ISkippable;
        if (ReferenceEquals(scene, _scene))
        {
            return;
        }

        _scene = scene;
        Restart();
    }

    /// <summary>What is on the screen now, for a player who may skip it.</summary>
    private SkipMoment Moment(OpeningFilm? film)
    {
        var fader = SceneFader.Instance;
        if (_scene is { } scene)
        {
            return fader.IsBusy || !scene.CanSkip ? SkipMoment.None : IsCovered ? SkipMoment.Covered : SkipMoment.Playing;
        }

        if (!GameFlow.CanSkip)
        {
            return SkipMoment.None;
        }

        if (fader.IsBusy && GameFlow.Step == RunStep.Arrival)
        {
            // The street is there first: its waiting card is put up in it.
            return SkipMoment.None;
        }

        if (fader.IsBusy)
        {
            return fader.IsSwapping ? SkipMoment.Frozen : SkipMoment.Loading;
        }

        if (PrologueScene.Current is { IsOver: true } || DiscoveryScene.Current is { IsOver: true })
        {
            return SkipMoment.None;
        }

        if (IsCovered)
        {
            return SkipMoment.Covered;
        }

        return film is { Running: true } ? SkipMoment.Film : SkipMoment.Playing;
    }

    /// <summary>A card lies over the scene, or something in it takes the keys.</summary>
    private bool IsCovered => GetTree().Paused || GetViewport().GuiGetFocusOwner() is not null;

    private void ShowPaint()
    {
        if (_skip.Paint > 0)
        {
            _painted = true;
            _brush.ShowTo((float)(UiTheme.ReducedMotion ? PrologueSkip.InSteps(_skip.Paint) : _skip.Paint));
            _hold.Words.Modulate = Colors.White;
        }
        else if (_painted)
        {
            _painted = false;
            _brush.Fade();
            _hold.Words.Modulate = new Color(1, 1, 1, RestAlpha);
        }

        if (_skip.Meant && !_heard)
        {
            UiSounds.Swish();
        }

        _heard = _skip.Meant;
    }

    private void ShowLine(SkipMoment moment, double delta)
    {
        var target = 0f;
        if (_skip.Done)
        {
            _done -= delta;
            target = _done > 0 ? 1f : 0f;
        }
        else if (moment != SkipMoment.Loading || _black > AfterBlackSeconds || (_skip.Paint > 0 && SceneFader.Instance.IsDark))
        {
            target = _skip.Light switch
            {
                SkipLight.Lit => 1f,
                SkipLight.Dimmed => DimAlpha,
                _ => 0f,
            };
        }

        var alpha = _hold.Band.Modulate.A;
        if (moment is SkipMoment.Frozen or SkipMoment.Covered)
        {
            // The next frame may stand for seconds, or a card has just gone up in the same corner: no fading here.
            alpha = Mathf.Min(alpha, target);
        }
        else
        {
            alpha = Fade(alpha, target, delta);
        }

        _hold.Band.Modulate = new Color(1, 1, 1, alpha);
    }

    /// <summary>The way out of the film is named while there is one, and goes with the film.</summary>
    private void ShowFilmKey(OpeningFilm? film, double delta)
    {
        var shown = film is { ShowsWayOut: true };
        if (shown && _besideHold != GameFlow.CanSkip)
        {
            _besideHold = GameFlow.CanSkip;
            Arrange();
        }

        _film.Band.Modulate = new Color(1, 1, 1, Fade(_film.Band.Modulate.A, shown ? 1f : 0f, delta));
    }

    private static float Fade(float alpha, float target, double delta)
    {
        var seconds = UiTheme.ReducedMotion ? ReducedFadeSeconds : target > alpha ? FadeInSeconds : FadeOutSeconds;
        return Mathf.MoveToward(alpha, target, (float)(delta / seconds));
    }

    private void OnSettingsChanged(GameSettings settings) => Restyle();

    private void Restyle()
    {
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        _film.Pair.LayoutDirection = _hold.Pair.LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        _brush.SetRtl(rtl);
        _film.Words.Modulate = new Color(1, 1, 1, RestAlpha);
        _hold.Words.Modulate = new Color(1, 1, 1, _painted ? 1f : RestAlpha);
        NameKeys();
        Callable.From(Arrange).CallDeferred();
    }

    private void NameKeys()
    {
        _film.Key.Text = _gamepad ? "B" : Tr("ui.key.esc").ToUpperInvariant();
        _hold.Key.Text = _gamepad ? "Y" : Tr("ui.key.enter").ToUpperInvariant();
    }

    /// <summary>
    /// Places the row by its words, from the end of the screen inwards, in screen terms: the end side is the left one in
    /// Arabic. What stands beside each other touches, so the two grounds are one band.
    /// </summary>
    private void Arrange()
    {
        var hold = Place(_hold, SideGap, WordsGap);
        Place(_film, _besideHold ? SideGap + hold.X : SideGap, _besideHold ? BetweenGap : WordsGap);

        // The stroke bleeds past the band's start and edges, as a painter's does.
        _brush.Size = new Vector2(hold.X + 4f, hold.Y + 6f);
        _brush.Position = new Vector2(_brush.Rtl ? 2f : -6f, -3f);
    }

    /// <summary>Puts <paramref name="hint"/> so far from the screen's end side, and returns its size.</summary>
    private Vector2 Place(Hint hint, float fromEnd, float afterWords)
    {
        var rtl = hint.Pair.LayoutDirection == LayoutDirectionEnum.Rtl;
        var words = hint.Pair.GetCombinedMinimumSize();
        var size = new Vector2(Mathf.Ceil(KeyGap + words.X + afterWords), BandHeight);
        hint.Band.Size = hint.Ground.Size = size;
        hint.Band.Position = new Vector2(rtl ? fromEnd : Size.X - fromEnd - size.X, Size.Y - FootGap - size.Y);
        hint.Pair.Size = words;
        hint.Pair.Position = new Vector2(rtl ? size.X - KeyGap - words.X : KeyGap, (size.Y - words.Y) / 2f);
        return size;
    }

    /// <summary>One key cap and what it does, on its piece of the row's ground, with the stroke between if it has one.</summary>
    private sealed class Hint
    {
        public Hint(string name, string words, BrushGround? stroke = null)
        {
            Band = new Control { Name = name, MouseFilter = MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0) };
            Ground = new Panel { Name = "Ground", MouseFilter = MouseFilterEnum.Ignore };
            Ground.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = UiTheme.Palette("scrim") with { A = 0.72f } });
            Band.AddChild(Ground);
            if (stroke is not null)
            {
                Band.AddChild(stroke);
            }

            Pair = new HBoxContainer { Name = "Pair", MouseFilter = MouseFilterEnum.Ignore };
            Pair.AddThemeConstantOverride("separation", 10);
            Band.AddChild(Pair);
            Key = new Label
            {
                Name = "Key",
                ThemeTypeVariation = "HintKey",
                AutoTranslateMode = AutoTranslateModeEnum.Disabled,
                VerticalAlignment = VerticalAlignment.Center,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                TextDirection = TextDirection.Ltr,
            };
            Pair.AddChild(Key);
            Words = new Label
            {
                Name = "Words",
                Text = words,
                ThemeTypeVariation = "HintLabel",
                VerticalAlignment = VerticalAlignment.Center,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            Pair.AddChild(Words);
        }

        public Control Band { get; }

        public Panel Ground { get; }

        public HBoxContainer Pair { get; }

        public Label Key { get; }

        public Label Words { get; }
    }
}
