using System;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// The hand-off to the investigation once the topic is chosen, decided by the case being written
/// (<see cref="CaseHandoff"/>):
/// <list type="bullet">
/// <item>Ready: straight on to <see cref="InvestigationScene"/>. Should that scene be missing, the
/// chapter placeholder card stands in for it and returns to the menu.</item>
/// <item>Still being written: "Preparing the case…" with the current stage, a row of pips and the time waited, and a
/// line that says it can take minutes and goes on by itself, which it does the moment the case is ready. The
/// investigation is read meanwhile, so it opens the sooner. Back (or Esc) stops the case and returns to the topic, or
/// to the menu when there is no topic to return to.</item>
/// <item>Failed, or no case at all: the error card and Back to menu (or Esc), which abandons the run. When a
/// model call failed it, a second line says why (no credit, a rate limit and how long to wait...). When the case can
/// be tried again (<see cref="CaseGenerationService.CanRetry"/>), Try again comes first and has the focus: it resumes
/// the generation from its last checkpoint, keeping what was already written, and the waiting card returns. With
/// <see cref="ChangeTopic"/>, the topic can be changed too, and that comes first when the provider refused it.</item>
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
    private InputHints _hints = null!;
    private Label? _stage;
    private Label? _time;
    private Label? _note;
    private PipRow? _pips;
    private double _waited;
    private Tween? _pulse;
    private HandoffStep? _shown;
    private bool _leaving;
    private bool _refused;

    /// <summary>The investigation could not open its case: only the error card is shown, and it never hands on.</summary>
    public bool OpenFailed { get; init; }

    /// <summary>
    /// Goes back to the topic, with this card taken down and the case called off; null where there is no topic to go
    /// back to (the investigation).
    /// </summary>
    public Action? ChangeTopic { get; init; }

    /// <summary>
    /// Puts this card down with the case as it is, for a player who was walking when it failed: Esc does it, and Try
    /// again once the case is under way again. Null where there is nothing to go back to under the card.
    /// </summary>
    public Action? WalkOn { get; init; }

    /// <summary>How long the case has been waited for already, in seconds, when the card goes up.</summary>
    public double AlreadyWaited { get; init; }

    /// <summary>The last button: on the waiting card Back (to the topic, when there is one), on the error card Back to menu.</summary>
    public MenuItemButton? BackButton { get; private set; }

    /// <summary>Change the topic, on the error card when there is one to go back to; otherwise null.</summary>
    public MenuItemButton? TopicButton { get; private set; }

    /// <summary>What the card says about the wait: a translation key, or null when it is not waiting.</summary>
    public string? WaitNote => _note?.Text;

    /// <summary>The time waited, as the card shows it, or null when it is not waiting.</summary>
    public string? WaitTime => _time?.Text;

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

        var hints = _hints = new InputHints { Name = "Hints", LayoutDirection = _column.LayoutDirection };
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

    public override void _ExitTree()
    {
        if (!_leaving && WalkOn is null)
        {
            SceneFader.Instance.DropPreload();
        }
    }

    public override void _Process(double delta)
    {
        _waited += delta;
        Refresh();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (BackButton is not { } back)
        {
            return;
        }

        if (@event.IsActionPressed("ui_cancel"))
        {
            (WalkOn ?? GoBack)();
            GetViewport().SetInputAsHandled();
        }
        else if (ShowsFailure && GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            // Only on the error card, where Back is the one way on. While waiting, a stray
            // Enter left over from the cards before must not abandon a case about to be ready.
            FocusFirst(back);
        }
    }

    private void FocusFirst(Control back) => ((_refused ? TopicButton : RetryButton) ?? TopicButton ?? back).GrabFocus();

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
            _time!.Text = NumberFormat.MinutesSeconds(_waited, SettingsService.Instance.CurrentLocale);
            _note!.Text = CaseHandoff.WaitKey(_waited);
        }
    }

    private void Clear()
    {
        _pulse?.Kill();
        _pulse = null;
        _stage = null;
        _time = null;
        _note = null;
        _pips = null;
        TopicButton = null;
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
        _waited = _shown is null ? AlreadyWaited : 0;
        _shown = HandoffStep.Wait;
        _hints.ShowSelect(false);
        SceneFader.Instance.Preload(InvestigationScene);
        _column.AddChild(new BrushTag("ui.case.waiting", "PanelHeader") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        _column.AddChild(Spacer(30));
        var line = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 18);
        _stage = new Label { Name = "Stage", ThemeTypeVariation = "Subtitle", MouseFilter = MouseFilterEnum.Ignore };
        line.AddChild(_stage);
        var progress = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        progress.AddThemeConstantOverride("separation", 26);
        _pips = new PipRow { Name = "Pips", RingColour = "text", SizeFlagsVertical = SizeFlags.ShrinkCenter };
        progress.AddChild(_pips);

        // The clock moves with reduced motion too, so a long wait never looks like a game that has stopped.
        _time = new Label
        {
            Name = "Time",
            ThemeTypeVariation = "HintLabel",
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            TextDirection = TextDirection.Ltr,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        progress.AddChild(_time);
        line.AddChild(progress);
        _note = new Label { Name = "Note", ThemeTypeVariation = "HintLabel", MouseFilter = MouseFilterEnum.Ignore };
        line.AddChild(_note);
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
        BackButton = AddButton(ChangeTopic is null ? "ui.case.back_to_menu" : "ui.common.back", "BackButton", GoBack);
    }

    private MenuItemButton AddButton(string key, string name, Action pressed)
    {
        var button = new MenuItemButton(key) { Name = name };
        _column.AddChild(Indented(button));
        button.Pressed += pressed;
        return button;
    }

    private void ShowFailure(string? detail, Concessionaire.Core.Agents.ChatErrorKind? kind)
    {
        Clear();
        _shown = HandoffStep.Fail;
        _hints.ShowSelect(true);
        if (WalkOn is null)
        {
            SceneFader.Instance.DropPreload();
        }

        GD.PushWarning(OpenFailed
            ? "[investigation] the error card is up: the case could not be opened"
            : $"[cases] the case cannot be handed on: {detail ?? "there is no case"}");
        var retry = !OpenFailed && CaseGenerationService.Instance.CanRetry;
        _column.AddChild(new BrushTag("ui.case.failed_title", "PanelHeader") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        _column.AddChild(Spacer(30));

        // A refused topic would only be refused again: the card says so and nothing else, and changing it comes first.
        _refused = kind == Concessionaire.Core.Agents.ChatErrorKind.Moderated && ChangeTopic is not null;
        if (!_refused)
        {
            _column.AddChild(Indented(new Label
            {
                Name = "Body",
                Text = OpenFailed ? "ui.case.open_failed" : retry ? "ui.case.failed_retry" : "ui.case.failed",
                ThemeTypeVariation = "Subtitle",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(980, 0),
            }));
        }

        if (kind is not null)
        {
            var cases = CaseGenerationService.Instance;
            var wait = cases.Job?.FailureRetryAfter;
            var key = ModelFailureText.KeyFor(kind, noKey: false, cases.UsesFreeModels, wait, cases.UsesOpenRouter);
            if (!_refused)
            {
                _column.AddChild(Spacer(18));
            }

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
        if (_refused)
        {
            TopicButton = AddButton("ui.case.change_topic", "TopicButton", BackToTopic);
        }

        if (retry)
        {
            RetryButton = AddButton("ui.case.retry", "RetryButton", Retry);
        }

        if (!_refused && ChangeTopic is not null)
        {
            TopicButton = AddButton("ui.case.change_topic", "TopicButton", BackToTopic);
        }

        var back = BackButton = AddButton("ui.case.back_to_menu", "BackButton", BackToMenu);
        Callable.From(() =>
        {
            if (BackButton == back)
            {
                FocusFirst(back);
            }
        }).CallDeferred();
    }

    private void Retry()
    {
        if (_leaving || SceneFader.Instance.IsBusy)
        {
            return;
        }

        // The job is Running again: the next refresh puts the waiting card back up.
        if (CaseGenerationService.Instance.RetryCase())
        {
            WalkOn?.Invoke();
        }
    }

    private void Leave()
    {
        // Mid-fade the fader ignores a change: try again next frame.
        if (SceneFader.Instance.IsBusy)
        {
            return;
        }

        _leaving = true;
        GameFlow.OpenCase();
    }

    /// <summary>One step back: to the topic when there is one, else to the menu.</summary>
    private void GoBack()
    {
        if (ChangeTopic is null)
        {
            BackToMenu();
        }
        else
        {
            BackToTopic();
        }
    }

    private void BackToTopic()
    {
        if (_leaving || SceneFader.Instance.IsBusy)
        {
            return;
        }

        // The card may stay up while the screen goes: the case called off is no failure to report.
        _leaving = true;
        SceneFader.Instance.DropPreload();
        CaseGenerationService.Instance.Cancel();
        ChangeTopic?.Invoke();
    }

    private void BackToMenu()
    {
        if (SceneFader.Instance.IsBusy)
        {
            return;
        }

        _leaving = true;
        SceneFader.Instance.DropPreload();
        CaseGenerationService.Instance.Cancel();
        SceneFader.Instance.ChangeScene(MenuScene);
    }
}
