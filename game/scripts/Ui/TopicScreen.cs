using System;
using System.Threading;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Llm;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// Campaign's first screen, painted on the hall over the scrim like the main menu: a card
/// asking what the player wants to learn and their investigator's name. Begin checks the
/// model answers, starts the case generating in the background and goes into the prologue;
/// if the model cannot be reached the card says why (no key, no credit, a rate limit...) and stays. The game's own
/// files come first: with one missing or broken the card says so before anything is asked of the model.
/// On free models with fewer free requests left today than a case needs, the first Begin only
/// warns and the second goes ahead. Back (or Esc, B, right-click)
/// returns to the menu. Mirrors for RTL locales.
/// </summary>
public partial class TopicScreen : Control
{
    public const string MenuScene = "res://scenes/main_menu.tscn";
    public const int TopicLimit = 80;
    public const int NameLimit = 40;

    private const float SideMargin = 150f;
    private const float CardTop = -230f;

    private Scrim _scrim = null!;
    private TopicCard _card = null!;
    private InputHints _hints = null!;
    private CancellationTokenSource? _check;
    private bool _freeWarningShown;

    public static TopicScreen? Current { get; private set; }

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this)
        {
            Current = null;
        }

        CancelCheck();
        SettingsService.Instance.Changed -= OnSettingsChanged;
    }

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        LayoutDirection = LayoutDirectionEnum.Ltr;

        _scrim = new Scrim { Name = "Scrim" };
        AddChild(_scrim);

        _card = new TopicCard { Name = "TopicCard" };
        AddChild(_card);
        _card.CloseRequested += GoBack;
        _card.BeginRequested += Begin;
        // Start side, about centred on the screen's height; Godot mirrors the anchors for RTL.
        // The top edge stays put and the card grows down, so a status line does not move it.
        _card.AnchorLeft = _card.AnchorRight = 0f;
        _card.AnchorTop = _card.AnchorBottom = 0.5f;
        _card.GrowHorizontal = GrowDirection.End;
        _card.GrowVertical = GrowDirection.End;
        _card.OffsetLeft = _card.OffsetRight = SideMargin;
        _card.OffsetTop = _card.OffsetBottom = CardTop;

        _hints = new InputHints { Name = "Hints" };
        AddChild(_hints);
        _hints.AnchorLeft = _hints.AnchorRight = 1f;
        _hints.AnchorTop = _hints.AnchorBottom = 1f;
        _hints.GrowHorizontal = GrowDirection.Begin;
        _hints.GrowVertical = GrowDirection.Begin;
        _hints.OffsetLeft = _hints.OffsetRight = -90f;
        _hints.OffsetTop = _hints.OffsetBottom = -70f;

        AddChild(new UiFlicker { Name = "Flicker" });

        SettingsService.Instance.Changed += OnSettingsChanged;
        ApplyLocale();
        Callable.From(_card.Open).CallDeferred();
    }

    /// <summary>Debug captures: fills both lines and moves focus to Begin.</summary>
    public void DebugFill(string topic, string name) => _card.Fill(topic, name);

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
        {
            GoBack();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            GoBack();
            GetViewport().SetInputAsHandled();
        }
        else if (GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            _card.FocusFirst();
            GetViewport().SetInputAsHandled();
        }
    }

    private void OnSettingsChanged(GameSettings settings) => ApplyLocale();

    private void ApplyLocale()
    {
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var dir = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        _card.LayoutDirection = dir;
        _hints.LayoutDirection = dir;
        _scrim.SetRtl(rtl);
    }

    private async void Begin(string topic, string name)
    {
        if (SceneFader.Instance.IsBusy || _check is not null)
        {
            return;
        }

        var cases = CaseGenerationService.Instance;
        if (cases.IsDebugCase)
        {
            // A --case= debug run already holds a Ready case: no model, no network.
            SceneFader.Instance.ChangeScene(MainMenu.PrologueScene);
            return;
        }

        try
        {
            // Unread until now, a bad file would only show once the case was written and the prologue played.
            InvestigationScene.LoadContent();
        }
        catch (Exception exception)
        {
            GD.PushError($"[cases] the Campaign's files are not usable: {exception.Message}");
            ShowNotStarted("ui.topic.start_failed");
            return;
        }

        _card.SetBusy(true);
        _card.ShowStatus("ui.topic.checking", TopicCard.StatusKind.Working);
        var check = _check = new CancellationTokenSource();
        ModelCheck result;
        bool cancelled;
        try
        {
            result = await ModelHealth.CheckAsync(check.Token);
            GD.Print($"[cases] model check: {(result.Ok ? "ok" : "failed")}, {result.Detail}" +
                (result.FreeRequestsLeft is { } left ? $", {left} free requests left today" : string.Empty));
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            cancelled = check.IsCancellationRequested;
            if (_check == check)
            {
                _check = null;
            }

            check.Dispose();
        }

        // The player may have backed out, or the screen gone, while the check ran. A check that
        // finished anyway must not start a paid generation behind the player's back.
        if (cancelled || !IsInstanceValid(this) || !IsInsideTree() || SceneFader.Instance.IsBusy)
        {
            return;
        }

        if (!result.Ok)
        {
            ShowFailure(result);
            return;
        }

        if (result.FreeRequestsLeft is { } freeLeft && freeLeft < OpenRouterAccount.RequestsPerCase && !_freeWarningShown)
        {
            // A warning, not a refusal: the next Begin goes ahead.
            _freeWarningShown = true;
            var locale = SettingsService.Instance.CurrentLocale;
            _card.SetBusy(false);
            var warning = Tr("ui.topic.free_requests_left")
                .Replace("{0}", NumberFormat.Integer(freeLeft, locale), StringComparison.Ordinal)
                .Replace("{1}", NumberFormat.Integer(OpenRouterAccount.RequestsPerCase, locale), StringComparison.Ordinal);
            _card.ShowStatusText(warning, TopicCard.StatusKind.Error);
            _card.FocusBegin();
            return;
        }

        bool started;
        var status = "ui.topic.model_unreachable";
        try
        {
            started = cases.StartCase(topic, name);
        }
        catch (Exception exception)
        {
            // A broken template or settings file: the model may be fine, the case could not start.
            GD.PushError($"[cases] could not start the case: {exception}");
            started = false;
            status = "ui.topic.start_failed";
        }

        if (started)
        {
            SceneFader.Instance.ChangeScene(MainMenu.PrologueScene);
            return;
        }

        ShowNotStarted(status);
    }

    private void ShowNotStarted(string key)
    {
        _card.SetBusy(false);
        _card.ShowStatus(key, TopicCard.StatusKind.Error);
        _card.FocusBegin();
    }

    /// <summary>Why the check failed, in the player's language: the wait after a rate limit is in its digits.</summary>
    private void ShowFailure(ModelCheck result)
    {
        var key = ModelFailureText.KeyFor(result.Kind, result.NoKey, result.FreeModels, result.RetryAfter, result.OpenRouter);
        var text = ModelFailureText.Format(Tr(key), result.RetryAfter, SettingsService.Instance.CurrentLocale);
        _card.SetBusy(false);
        _card.ShowStatusText(text, TopicCard.StatusKind.Error);
        _card.FocusBegin();
    }

    private void CancelCheck()
    {
        if (_check is { } check)
        {
            _check = null;
            check.Cancel();
        }
    }

    private void GoBack()
    {
        if (SceneFader.Instance.IsBusy)
        {
            return;
        }

        CancelCheck();
        SceneFader.Instance.ChangeScene(MenuScene);
    }
}
