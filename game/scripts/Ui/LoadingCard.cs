using System;
using Concessionaire.Core.Save;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The card shown on the veil while a heavy scene loads: a chapter title on the crimson sign-painter's band, as on the
/// prologue's cards. The band is laid from the reading start as the scene comes in, the painter lettering the title;
/// under it the current step breathes, with the order-card pips of the case's waiting card filling one per step. No
/// percentage and no bar: the band is the progress. Mirrored in Arabic. With reduced motion the band moves in whole
/// steps and nothing breathes. Before the new scene's first frame (which can hold the screen still for seconds) the
/// card is shown finished, so a still frame reads as done rather than stuck.
/// <para>
/// When the scene cannot be loaded, the card turns into the error card, laid out like the case's, with one way on.
/// </para>
/// </summary>
public partial class LoadingCard : Control
{
    /// <summary>The headline against the theme's heading size: as large as the sealed-house card's.</summary>
    private const float HeadlineScale = 2f;

    /// <summary>
    /// The band's length, whatever the title: a sign-painter's board, long enough that the paint is seen to travel
    /// even behind a one-word title.
    /// </summary>
    private const float BandWidth = 980f;

    /// <summary>How far the band is laid before anything has loaded, so the title never sits on a bare start.</summary>
    private const float FirstReveal = 0.06f;

    /// <summary>How much of the card the load itself fills; the rest is laid when the scene is handed over.</summary>
    private const float LoadedShare = 0.85f;

    /// <summary>How quickly the band catches up with the progress it is told about, per second.</summary>
    private const float Catch = 6f;

    private static readonly string[] StepKeys = ["ui.loading.step.rooms", "ui.loading.step.curtain", "ui.loading.step.lamps"];

    private readonly string _titleKey;
    private readonly bool _firstTime;
    private VBoxContainer _column = null!;
    private BrushTag? _title;
    private Label? _step;
    private PipRow? _pips;
    private Tween? _pulse;
    private float _target;
    private float _shown;
    private int _index = -1;

    /// <param name="titleKey">The card's title.</param>
    /// <param name="firstTime">Adds the line that only the first load is this long.</param>
    public LoadingCard(string titleKey, bool firstTime = false)
    {
        _titleKey = titleKey;
        _firstTime = firstTime;
    }

    public LoadingCard()
        : this("ui.loading.menu")
    {
    }

    /// <summary>True once the card has become the error card.</summary>
    public bool ShowsFailure { get; private set; }

    /// <summary>The error card's one way on, while it is up.</summary>
    public MenuItemButton? Button { get; private set; }

    /// <summary>
    /// The card's title for a scene change to <paramref name="path"/>, or null when the change is part of the story
    /// (the discovery, the debrief, the topic screen): those hold on black and show no card.
    /// </summary>
    public static string? TitleFor(string path)
    {
        var cases = CaseGenerationService.Instance;
        return path switch
        {
            MainMenu.PrologueScene => cases.Mode == SaveMode.Tutorial ? "ui.menu.tutorial" : "ui.loading.prologue",
            Arrival.ArrivalScene.ScenePath => "ui.loading.arrival",
            MainMenu.InvestigationScene => cases.Tutorial is not null ? "ui.menu.tutorial" : "ui.case.investigation",
            Prologue.CaseWaitCard.MenuScene => "ui.loading.menu",
            _ => null,
        };
    }

    public override void _Ready()
    {
        Name = "LoadingCard";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;

        var ground = new ColorRect { Name = "Ground", Color = UiTheme.Palette("scrim"), MouseFilter = MouseFilterEnum.Ignore };
        ground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(ground);

        _column = new VBoxContainer { Name = "Column", LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr };
        _column.AddThemeConstantOverride("separation", 0);
        AddChild(_column);
        _column.AnchorLeft = _column.AnchorRight = 0f;
        _column.AnchorTop = _column.AnchorBottom = 0.5f;
        _column.GrowHorizontal = GrowDirection.End;
        _column.GrowVertical = GrowDirection.Both;
        _column.OffsetLeft = _column.OffsetRight = 150f - 34f;
        _column.OffsetTop = _column.OffsetBottom = -20f;

        _title = new BrushTag(_titleKey, "PanelHeader", HeadlineScale)
        {
            Name = "Title",
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            CustomMinimumSize = new Vector2(BandWidth, 0),
        };
        _column.AddChild(_title);
        _column.AddChild(Spacer(30));

        var line = new VBoxContainer { Name = "Progress", MouseFilter = MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 18);
        _step = new Label { Name = "Step", ThemeTypeVariation = "Subtitle", MouseFilter = MouseFilterEnum.Ignore };
        _step.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(GetThemeFontSize("font_size", "Subtitle") * 1.3f));
        line.AddChild(_step);
        _pips = new PipRow { Name = "Pips", RingColour = "text", SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        line.AddChild(_pips);
        if (_firstTime)
        {
            line.AddChild(new Label { Name = "FirstTime", Text = "ui.loading.first_time", ThemeTypeVariation = "Subtitle", MouseFilter = MouseFilterEnum.Ignore });
        }

        _column.AddChild(Indented(line));

        _shown = _target = FirstReveal;
        _title.Brush?.ShowTo(_shown);
        Show(0f);

        if (!UiTheme.ReducedMotion)
        {
            // The same slow breath as the case's waiting card: still working, never frantic.
            _pulse = _step.CreateTween().SetLoops();
            _pulse.TweenProperty(_step, "modulate:a", 0.55f, 1.3).SetTrans(Tween.TransitionType.Sine);
            _pulse.TweenProperty(_step, "modulate:a", 1f, 1.3).SetTrans(Tween.TransitionType.Sine);
        }

        Modulate = new Color(1, 1, 1, 0);
        CreateTween().TweenProperty(this, "modulate:a", 1f, UiTheme.ReducedMotion ? 0.08 : 0.25).SetTrans(Tween.TransitionType.Sine);
    }

    public override void _Process(double delta)
    {
        if (_title?.Brush is not { } brush || Mathf.IsEqualApprox(_shown, _target))
        {
            return;
        }

        // The painter's hand never jumps: the band eases after the progress it is given.
        _shown = UiTheme.ReducedMotion ? _target : Mathf.MoveToward(_shown, _target, (float)delta * Catch * Mathf.Max(0.05f, _target - _shown));
        brush.ShowTo(_shown);
    }

    /// <summary>
    /// Shows <paramref name="loaded"/> (0 to 1) of the scene read: the band, the step line and the pips all follow it,
    /// a step and a pip a third of the way at a time. Never goes back.
    /// </summary>
    public void Show(float loaded) => ShowProgress(Mathf.Clamp(loaded, 0f, 1f) * LoadedShare);

    /// <summary>
    /// TEST TOOL: shows exactly what a player sees with <paramref name="loaded"/> of the scene read, or the finished
    /// card at 1, even if more was done, so the card can be captured part way.
    /// </summary>
    public void HoldAt(float loaded)
    {
        _target = _shown = FirstReveal;
        _index = -1;
        if (loaded >= 1f)
        {
            Complete();
            return;
        }

        Show(loaded);
        _shown = _target;
        _title?.Brush?.ShowTo(_shown);
    }

    /// <summary>
    /// The finished card: the band laid in full, the last step and every pip filled, and the line still. Shown before
    /// the new scene's first frame, which can hold the screen for seconds.
    /// </summary>
    public void Complete()
    {
        ShowProgress(1f);
        _target = _shown = 1f;
        _title?.Brush?.ShowTo(1f);
        _pulse?.Kill();
        _pulse = null;
        if (_step is not null)
        {
            _step.Modulate = Colors.White;
        }
    }

    private void ShowProgress(float progress)
    {
        if (ShowsFailure || _step is null || _pips is null)
        {
            return;
        }

        var steps = StepKeys.Length;
        var index = Mathf.Clamp((int)(progress * steps), 0, steps - 1);
        if (index < _index)
        {
            return;
        }

        _index = index;
        _step.Text = StepKeys[index];
        _pips.Set(index + 1, steps);
        var target = UiTheme.ReducedMotion
            ? progress >= 1f ? 1f : Mathf.Max(FirstReveal, (float)index / steps + 0.5f / steps)
            : Mathf.Lerp(FirstReveal, 1f, progress);
        _target = Mathf.Max(_target, target);
    }

    /// <summary>
    /// The scene could not be loaded: the error card, laid out like the case's, with Back to menu (or Quit, when the
    /// menu itself is what failed) as the one way on.
    /// </summary>
    public void ShowFailure(bool menuFailed, Action onButton)
    {
        ShowsFailure = true;
        _pulse?.Kill();
        foreach (var child in _column.GetChildren())
        {
            child.QueueFree();
        }

        _title = null;
        _step = null;
        _pips = null;
        _column.AddChild(new BrushTag("ui.loading.failed_title", "PanelHeader") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        _column.AddChild(Spacer(30));
        _column.AddChild(Indented(new Label
        {
            Name = "Body",
            Text = menuFailed ? "ui.loading.failed_menu" : "ui.loading.failed",
            ThemeTypeVariation = "Subtitle",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(980, 0),
        }));
        _column.AddChild(Spacer(56));
        var button = Button = new MenuItemButton(menuFailed ? "ui.menu.quit" : "ui.case.back_to_menu") { Name = "Button" };
        _column.AddChild(Indented(button));
        button.Pressed += onButton;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Callable.From(() => Button?.GrabFocus()).CallDeferred();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!ShowsFailure || Button is not { } button)
        {
            return;
        }

        if (@event.IsActionPressed("ui_cancel"))
        {
            button.EmitSignal(BaseButton.SignalName.Pressed);
            GetViewport().SetInputAsHandled();
        }
        else if (GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            button.GrabFocus();
        }
    }

    private static Control Spacer(float height) => new() { CustomMinimumSize = new Vector2(0, height), MouseFilter = MouseFilterEnum.Ignore };

    private static MarginContainer Indented(Control child)
    {
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 34);
        margin.AddThemeConstantOverride("margin_right", 34);
        child.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        margin.AddChild(child);
        return margin;
    }
}
