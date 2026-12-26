using Concessionaire.Core.Flow;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The one quiet line that names the key to skip the prologue, for a player who has finished it once: a key cap and a
/// few words in the hint bar's type, in the bottom end corner where every card puts its hints. It lives on the fader's
/// layer, above the loading card, so it carries over into the hall. It takes no focus and no click, handles no event
/// and stops nothing; when it shows, and what a hold does, is <see cref="PrologueSkip"/>'s to say.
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
    private Control _band = null!;
    private Panel _ground = null!;
    private BrushGround _brush = null!;
    private HBoxContainer _pair = null!;
    private Label _key = null!;
    private Label _words = null!;
    private bool _gamepad;
    private bool _painted;
    private bool _heard;
    private double _black;
    private double _done;

    /// <summary>A hold is under way: a scene change waits for it to be let go or completed.</summary>
    public bool IsHeld => _skip.Holding;

    /// <summary>How the line is shown, and how much of the stroke is laid (the test drives read them).</summary>
    public SkipLight Light => _skip.Light;

    public double Paint => _skip.Paint;

    /// <summary>How far the line has faded in, 0 to 1.</summary>
    public float Shown => _band.Modulate.A;

    /// <summary>Where the line is on the screen.</summary>
    public Rect2 Band => _band.GetGlobalRect();

    public override void _Ready()
    {
        Name = "SkipLine";
        MouseFilter = MouseFilterEnum.Ignore;
        LayoutDirection = LayoutDirectionEnum.Ltr;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _band = new Control { Name = "Band", MouseFilter = MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0) };
        AddChild(_band);
        _ground = new Panel { Name = "Ground", MouseFilter = MouseFilterEnum.Ignore };
        _ground.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = UiTheme.Palette("scrim") with { A = 0.72f } });
        _band.AddChild(_ground);
        _brush = new BrushGround(BrushRole.Tag, ninePatch: false) { Name = "Stroke" };
        _band.AddChild(_brush);
        _pair = new HBoxContainer { Name = "Pair", MouseFilter = MouseFilterEnum.Ignore };
        _pair.AddThemeConstantOverride("separation", 10);
        _band.AddChild(_pair);
        _key = new Label
        {
            Name = "Key",
            ThemeTypeVariation = "HintKey",
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            TextDirection = TextDirection.Ltr,
        };
        _pair.AddChild(_key);
        _words = new Label
        {
            Name = "Words",
            Text = "ui.hint.skip_prologue",
            ThemeTypeVariation = "HintLabel",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _pair.AddChild(_words);

        _pair.MinimumSizeChanged += Arrange;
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
            RefreshKey();
        }
    }

    /// <summary>A new run begins: the line is there from its loading on.</summary>
    public void Restart()
    {
        _skip.Reset();
        _black = _done = 0;
        _heard = false;
    }

    public override void _Process(double delta)
    {
        var moment = Moment();
        _black = moment == SkipMoment.Loading && SceneFader.Instance.IsDark ? _black + delta : 0;
        if (_skip.Tick(delta, moment, Input.IsActionPressed(Action)))
        {
            _done = DoneSeconds;
            UiSounds.Stamp();
            GameFlow.SkipPrologue();
        }

        ShowPaint();
        ShowLine(moment, delta);
        if (moment == SkipMoment.None && _skip.Done && Shown <= 0)
        {
            // Skipped, and the prologue is behind: ready for the next one.
            Restart();
        }
    }

    /// <summary>What is on the screen now.</summary>
    private SkipMoment Moment()
    {
        if (!GameFlow.CanSkip)
        {
            return SkipMoment.None;
        }

        var fader = SceneFader.Instance;
        if (fader.IsBusy)
        {
            return fader.IsSwapping ? SkipMoment.Frozen : SkipMoment.Loading;
        }

        if (PrologueScene.Current is { IsOver: true } || DiscoveryScene.Current is { IsOver: true })
        {
            return SkipMoment.None;
        }

        return GetTree().Paused || GetViewport().GuiGetFocusOwner() is not null ? SkipMoment.Covered : SkipMoment.Playing;
    }

    private void ShowPaint()
    {
        if (_skip.Paint > 0)
        {
            _painted = true;
            _brush.ShowTo((float)(UiTheme.ReducedMotion ? PrologueSkip.InSteps(_skip.Paint) : _skip.Paint));
            _words.Modulate = Colors.White;
        }
        else if (_painted)
        {
            _painted = false;
            _brush.Fade();
            _words.Modulate = new Color(1, 1, 1, RestAlpha);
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

        var alpha = _band.Modulate.A;
        if (moment is SkipMoment.Frozen or SkipMoment.Covered)
        {
            // The next frame may stand for seconds, or a card has just gone up in the same corner: no fading here.
            alpha = Mathf.Min(alpha, target);
        }
        else
        {
            var seconds = UiTheme.ReducedMotion ? ReducedFadeSeconds : target > alpha ? FadeInSeconds : FadeOutSeconds;
            alpha = Mathf.MoveToward(alpha, target, (float)(delta / seconds));
        }

        _band.Modulate = new Color(1, 1, 1, alpha);
    }

    private void OnSettingsChanged(GameSettings settings) => Restyle();

    private void Restyle()
    {
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        _pair.LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        _brush.SetRtl(rtl);
        _words.Modulate = new Color(1, 1, 1, _painted ? 1f : RestAlpha);
        RefreshKey();
        Callable.From(Arrange).CallDeferred();
    }

    private void RefreshKey() => _key.Text = _gamepad ? "Y" : Tr("ui.key.enter").ToUpperInvariant();

    /// <summary>Places the band by its words, in screen terms: the end side is the left one in Arabic.</summary>
    private void Arrange()
    {
        var rtl = _pair.LayoutDirection == LayoutDirectionEnum.Rtl;
        var words = _pair.GetCombinedMinimumSize();
        var size = new Vector2(KeyGap + words.X + WordsGap, BandHeight);
        _band.Size = size;
        _band.Position = new Vector2(rtl ? SideGap : Size.X - SideGap - size.X, Size.Y - FootGap - size.Y);
        _ground.Size = size;
        _pair.Size = words;
        _pair.Position = new Vector2(rtl ? WordsGap : KeyGap, (size.Y - words.Y) / 2f);

        // The stroke bleeds past the band's start and edges, as a painter's does.
        _brush.Size = new Vector2(size.X + 4f, size.Y + 6f);
        _brush.Position = new Vector2(rtl ? 2f : -6f, -3f);
    }
}
