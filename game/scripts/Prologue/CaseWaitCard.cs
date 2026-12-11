using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// The prologue's hand-off to the investigation, decided by the case being written in the
/// background (<see cref="CaseHandoff"/>):
/// <list type="bullet">
/// <item>Ready: straight on to <see cref="InvestigationScene"/>. Should that scene be missing, the
/// chapter placeholder card stands in for it and returns to the menu.</item>
/// <item>Still being written: "Preparing the case…" with the current stage on a row of pips; it
/// goes on by itself the moment the case is ready. A slow model can take minutes, so Back to
/// menu (or Esc) is offered here too: it stops the case and abandons the run.</item>
/// <item>Failed, or no case at all: the error card and Back to menu (or Esc), which abandons the run. When a
/// model call failed it, a second line says why (no credit, a rate limit and how long to wait...). When the case can
/// be tried again (<see cref="CaseGenerationService.CanRetry"/>), Try again comes first and has the focus: it resumes
/// the generation from its last checkpoint, keeping what was already written, and the waiting card returns.</item>
/// <item>With <see cref="OpenFailed"/>, the investigation could not open the case it was handed: the error card,
/// saying so, whatever the case's state.</item>
/// </list>
/// Laid out like the prologue's other cards, flush to the reading start and mirrored in Arabic.
/// </summary>
public partial class CaseWaitCard : Control
{
    /// <summary>The investigation (<c>Investigation.InvestigationScene</c>). The hand-off tolerates it being missing.</summary>
    public const string InvestigationScene = "res://scenes/investigation/investigation.tscn";

    public const string MenuScene = "res://scenes/main_menu.tscn";

    private VBoxContainer _column = null!;
    private Label? _stage;
    private PipRow? _pips;
    private Tween? _pulse;
    private HandoffStep? _shown;
    private bool _leaving;

    /// <summary>True when the run's case was being written and failed or gave up.</summary>
    public static bool HasFailed => CaseGenerationService.Instance.Job is { State: JobState.Failed or JobState.Cancelled };

    /// <summary>The investigation could not open its case: only the error card is shown, and it never hands on.</summary>
    public bool OpenFailed { get; init; }

    /// <summary>Back to menu, on the waiting card and the error card alike.</summary>
    public MenuItemButton? BackButton { get; private set; }

    /// <summary>Try again, on the error card when the case can be tried again; otherwise null.</summary>
    public MenuItemButton? RetryButton { get; private set; }

    /// <summary>True while the error card is up.</summary>
    public bool ShowsFailure => _shown == HandoffStep.Fail;

    public override void _Ready()
    {
        Name = "CaseWaitCard";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;

        var ground = new ColorRect { Color = UiTheme.Palette("scrim"), MouseFilter = MouseFilterEnum.Ignore };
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
        _column.OffsetTop = _column.OffsetBottom = -40f;

        var hints = new InputHints { Name = "Hints", LayoutDirection = _column.LayoutDirection };
        AddChild(hints);
        hints.AnchorLeft = hints.AnchorRight = 1f;
        hints.AnchorTop = hints.AnchorBottom = 1f;
        hints.GrowHorizontal = GrowDirection.Begin;
        hints.GrowVertical = GrowDirection.Begin;
        hints.OffsetLeft = hints.OffsetRight = -90f;
        hints.OffsetTop = hints.OffsetBottom = -70f;

        Modulate = new Color(1, 1, 1, 0);
        CreateTween().TweenProperty(this, "modulate:a", 1f, 0.8).SetTrans(Tween.TransitionType.Sine);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Refresh();
    }

    public override void _Process(double delta) => Refresh();

    public override void _UnhandledInput(InputEvent @event)
    {
        if (BackButton is not { } back)
        {
            return;
        }

        if (@event.IsActionPressed("ui_cancel"))
        {
            BackToMenu();
            GetViewport().SetInputAsHandled();
        }
        else if (ShowsFailure && GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            // Only on the error card, where Back is the one way on. While waiting, a stray
            // Enter left over from the cards before must not abandon a case about to be ready.
            (RetryButton ?? back).GrabFocus();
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

    private void Refresh()
    {
        if (_leaving)
        {
            return;
        }

        var cases = CaseGenerationService.Instance;
        var step = OpenFailed ? HandoffStep.Fail : CaseHandoff.Next(cases.Job?.State);
        switch (step)
        {
            case HandoffStep.Investigate:
                Leave();
                return;
            case HandoffStep.Wait when _shown != HandoffStep.Wait:
                ShowWaiting();
                break;
            case HandoffStep.Fail when _shown != HandoffStep.Fail:
                ShowFailure(cases.Job?.Error, OpenFailed ? null : cases.Job?.FailureKind);
                break;
            default:
                break;
        }

        if (step == HandoffStep.Wait && _stage is not null && _pips is not null)
        {
            _stage.Text = CaseHandoff.StageKey(cases.LastStage);
            _pips.Set(CaseHandoff.StageStep(cases.LastStage), CaseHandoff.StageSteps);
        }
    }

    private void Clear()
    {
        _pulse?.Kill();
        _pulse = null;
        _stage = null;
        _pips = null;
        BackButton = null;
        RetryButton = null;
        foreach (var child in _column.GetChildren())
        {
            child.QueueFree();
        }
    }

    private void ShowWaiting()
    {
        Clear();
        _shown = HandoffStep.Wait;
        _column.AddChild(new BrushTag("ui.case.waiting", "PanelHeader") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        _column.AddChild(Spacer(30));
        var line = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 18);
        _stage = new Label { Name = "Stage", ThemeTypeVariation = "Subtitle", MouseFilter = MouseFilterEnum.Ignore };
        line.AddChild(_stage);
        _pips = new PipRow { Name = "Pips", RingColour = "text", SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        line.AddChild(_pips);
        _column.AddChild(Indented(line));

        if (!UiTheme.ReducedMotion)
        {
            // A slow breath on the stage line: still working, never frantic.
            _pulse = _stage.CreateTween().SetLoops();
            _pulse.TweenProperty(_stage, "modulate:a", 0.55f, 1.3).SetTrans(Tween.TransitionType.Sine);
            _pulse.TweenProperty(_stage, "modulate:a", 1f, 1.3).SetTrans(Tween.TransitionType.Sine);
        }

        // The way out, should the wait be too long; the card still goes on by itself when the case is ready.
        _column.AddChild(Spacer(56));
        AddBack();
    }

    private void AddBack()
    {
        var back = BackButton = new MenuItemButton("ui.case.back_to_menu") { Name = "BackButton" };
        _column.AddChild(Indented(back));
        back.Pressed += BackToMenu;
    }

    private void ShowFailure(string? detail, Concessionaire.Core.Agents.ChatErrorKind? kind)
    {
        Clear();
        _shown = HandoffStep.Fail;
        GD.PushWarning(OpenFailed
            ? "[investigation] the error card is up: the case could not be opened"
            : $"[cases] the prologue cannot hand on: {detail ?? "there is no case"}");
        var retry = !OpenFailed && CaseGenerationService.Instance.CanRetry;
        _column.AddChild(new BrushTag("ui.case.failed_title", "PanelHeader") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        _column.AddChild(Spacer(30));
        _column.AddChild(Indented(new Label
        {
            Name = "Body",
            Text = OpenFailed ? "ui.case.open_failed" : retry ? "ui.case.failed_retry" : "ui.case.failed",
            ThemeTypeVariation = "Subtitle",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(980, 0),
        }));
        if (kind is not null)
        {
            var cases = CaseGenerationService.Instance;
            var wait = cases.Job?.FailureRetryAfter;
            var key = ModelFailureText.KeyFor(kind, noKey: false, cases.UsesFreeModels, wait, cases.UsesOpenRouter);
            _column.AddChild(Spacer(18));
            _column.AddChild(Indented(new Label
            {
                Name = "Reason",
                Text = ModelFailureText.Format(Tr(key), wait, SettingsService.Instance.CurrentLocale),
                ThemeTypeVariation = "Subtitle",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(980, 0),
            }));
        }

        _column.AddChild(Spacer(56));
        if (retry)
        {
            var again = RetryButton = new MenuItemButton("ui.case.retry") { Name = "RetryButton" };
            _column.AddChild(Indented(again));
            again.Pressed += Retry;
        }

        AddBack();
        Callable.From(() => (RetryButton ?? BackButton)?.GrabFocus()).CallDeferred();
    }

    private void Retry()
    {
        if (_leaving || SceneFader.Instance.IsBusy)
        {
            return;
        }

        // The job is Running again: the next refresh puts the waiting card back up.
        CaseGenerationService.Instance.RetryCase();
    }

    private void Leave()
    {
        // Mid-fade the fader ignores a change: try again next frame.
        if (SceneFader.Instance.IsBusy)
        {
            return;
        }

        _leaving = true;
        var cases = CaseGenerationService.Instance;
        cases.MarkHandedOff();
        if (ResourceLoader.Exists(InvestigationScene))
        {
            SceneFader.Instance.ChangeScene(InvestigationScene);
            return;
        }

        GD.Print($"[cases] {InvestigationScene} is not built yet; showing the chapter placeholder.");
        ChapterPlaceholder.ChapterKey = "ui.case.investigation";
        SceneFader.Instance.ChangeScene(MainMenu.PlaceholderScene);
    }

    private void BackToMenu()
    {
        if (SceneFader.Instance.IsBusy)
        {
            return;
        }

        _leaving = true;
        CaseGenerationService.Instance.Cancel();
        SceneFader.Instance.ChangeScene(MenuScene);
    }
}
