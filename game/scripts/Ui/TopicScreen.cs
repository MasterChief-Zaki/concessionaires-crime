using System;
using System.Threading;
using Concessionaire.Core.Save;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Arrival;
using Concessionaire.Game.Core;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// What do you want to learn? The question after the prologue, painted on the hall over the scrim like the main menu.
/// In the Campaign it is a card for the topic and the investigator's name: Begin checks that the model still answers
/// and starts the case; if it does not, the card says why (no key, no credit, a rate limit...) and stays. In the
/// Tutorial it is the list of offline cases. Either way the case is then waited for on this same screen, on the
/// <see cref="CaseWaitCard"/>, which goes on to the investigation or offers the way back to the topic.
/// Back (or Esc, B, right-click) returns to the menu. Mirrors for RTL locales.
/// </summary>
public partial class TopicScreen : Control
{
    public const string MenuScene = "res://scenes/main_menu.tscn";
    public const int TopicLimit = 80;
    public const int NameLimit = 40;

    private const float SideMargin = 150f;
    private const float CardTop = -230f;

    private Scrim _scrim = null!;
    private MenuPanel _card = null!;
    private TopicCard? _topic;
    private InputHints _hints = null!;
    private CancellationTokenSource? _check;
    private bool _keyDown;
    private bool _readAhead;

    public static TopicScreen? Current { get; private set; }

    /// <summary>The topic and the name, in the Campaign; null in the Tutorial.</summary>
    public TopicCard? Topic => _topic;

    /// <summary>The offline cases, in the Tutorial; null in the Campaign.</summary>
    public OfflineCasePicker? Picker { get; private set; }

    /// <summary>The card the case is waited for on, once a topic is chosen; null while it is being chosen.</summary>
    public CaseWaitCard? WaitCard { get; private set; }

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
        Input.MouseMode = Input.MouseModeEnum.Visible;

        _scrim = new Scrim { Name = "Scrim" };
        AddChild(_scrim);
        if (CaseGenerationService.Instance.Mode == SaveMode.Tutorial)
        {
            BuildPicker();
        }
        else
        {
            BuildTopic();
        }

        _card.CloseRequested += GoBack;
        _card.AnchorLeft = _card.AnchorRight = 0f;
        _card.AnchorTop = _card.AnchorBottom = 0.5f;
        _card.GrowHorizontal = GrowDirection.End;
        _card.OffsetLeft = _card.OffsetRight = SideMargin;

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

        // The key that skipped the prologue may still be down: it must not write in the line, nor choose a case.
        _keyDown = Input.IsActionPressed(SkipLine.Action);
        Callable.From(() => _card.Open(focus: !_keyDown)).CallDeferred();
    }

    public override void _Process(double delta)
    {
        if (!_readAhead && _topic is not null && WaitCard is null && GameFlow.ShowsHouse && !SceneFader.Instance.IsBusy)
        {
            // The street is read while the topic is thought about; going back lets it go. Not before the scene that was
            // left is gone: the same resources would be let go and taken up again at once, on two threads.
            _readAhead = true;
            SceneFader.Instance.Preload(ArrivalScene.ScenePath);
        }

        if (!_keyDown || Input.IsActionPressed(SkipLine.Action))
        {
            return;
        }

        _keyDown = false;
        if (WaitCard is null && GetViewport().GuiGetFocusOwner() is null)
        {
            _card.FocusFirst();
        }
    }

    /// <summary>Debug captures: fills both lines and moves focus to Begin.</summary>
    public void DebugFill(string topic, string name) => _topic?.Fill(topic, name);

    /// <summary>
    /// Waits for the case on its card, with the question put aside: nothing on it answers meanwhile. Only
    /// <see cref="GameFlow.CaseChosen"/> decides that this is what comes after the topic.
    /// </summary>
    public void ShowCase()
    {
        if (WaitCard is not null)
        {
            return;
        }

        GetViewport().GuiReleaseFocus();
        _card.Visible = false;
        _hints.Visible = false;
        WaitCard = new CaseWaitCard { ChangeTopic = AskAgain };
        AddChild(WaitCard);
    }

    public override void _Input(InputEvent @event)
    {
        if (WaitCard is null && @event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
        {
            GoBack();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (WaitCard is not null)
        {
            return;
        }

        if (@event.IsActionPressed("ui_cancel"))
        {
            GoBack();
            GetViewport().SetInputAsHandled();
        }
        else if (!_keyDown && GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            _card.FocusFirst();
            GetViewport().SetInputAsHandled();
        }
    }

    private void BuildTopic()
    {
        _card = _topic = new TopicCard { Name = "TopicCard" };
        AddChild(_topic);
        _topic.BeginRequested += Begin;
        if (GameFlow.TakeWritten() is { } written)
        {
            _topic.Fill(written.Topic, written.Name);
        }

        // Start side, about centred on the screen's height; Godot mirrors the anchors for RTL.
        // The top edge stays put and the card grows down, so a status line does not move it.
        _card.GrowVertical = GrowDirection.End;
        _card.OffsetTop = _card.OffsetBottom = CardTop;
    }

    private void BuildPicker()
    {
        _card = Picker = new OfflineCasePicker { Name = "OfflineCasePicker" };
        AddChild(Picker);
        if (!TutorialCaseLoader.TryIndex(out var index, out var problem))
        {
            GD.PushError($"[cases] the offline cases could not be read: {problem}");
        }

        Picker.Fill(index);
        Picker.CaseChosen += Choose;
        _card.GrowVertical = GrowDirection.Both;
        _card.OffsetTop = _card.OffsetBottom = 0f;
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

    /// <summary>An offline case was chosen: ready at once, with its killer drawn at random.</summary>
    private void Choose(string caseId)
    {
        var cases = CaseGenerationService.Instance;
        if (SceneFader.Instance.IsBusy || WaitCard is not null)
        {
            return;
        }

        try
        {
            // A debug run's case is kept, with the killer it was started with.
            if (!cases.IsDebugCase || cases.Tutorial?.Info.Id != caseId)
            {
                cases.StartTutorial(caseId);
            }
        }
        catch (Exception e) when (e is Concessionaire.Core.Case.CaseGenerationException or InvalidOperationException or FormatException
            or ArgumentException or System.Text.Json.JsonException)
        {
            GD.PushError($"[cases] the offline case could not be loaded: {e.Message}");
            Picker?.ShowStatus("ui.topic.start_failed");
            return;
        }

        GameFlow.CaseChosen(this);
    }

    private async void Begin(string topic, string name)
    {
        if (SceneFader.Instance.IsBusy || _check is not null || WaitCard is not null || _topic is not { } card)
        {
            return;
        }

        card.SetBusy(true);
        card.ShowStatus("ui.topic.checking", TopicCard.StatusKind.Working);
        var check = _check = new CancellationTokenSource();
        CampaignGate.Verdict verdict;
        try
        {
            verdict = await CampaignGate.CheckAsync("ui.topic.model_unreachable", newCase: true, check.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            if (_check == check)
            {
                _check = null;
            }

            check.Dispose();
        }

        // The player may have backed out, or the screen gone, while the check ran. A check that
        // finished anyway must not start a paid generation behind the player's back.
        if (!IsInstanceValid(this) || !IsInsideTree() || SceneFader.Instance.IsBusy)
        {
            return;
        }

        card.SetBusy(false);
        if (!verdict.Passed)
        {
            Refuse(card, verdict.Message);
            return;
        }

        var cases = CaseGenerationService.Instance;
        try
        {
            // A --case= debug run already holds its case.
            if (!cases.IsDebugCase && !cases.StartCase(topic, name))
            {
                Refuse(card, "ui.topic.model_unreachable");
                return;
            }
        }
        catch (Exception exception)
        {
            // A broken template or settings file: the model may be fine, the case could not start.
            GD.PushError($"[cases] could not start the case: {exception}");
            Refuse(card, "ui.topic.start_failed");
            return;
        }

        card.ShowStatus(string.Empty, TopicCard.StatusKind.None);
        GameFlow.CaseChosen(this);
    }

    private static void Refuse(TopicCard card, string message)
    {
        card.ShowStatus(message, TopicCard.StatusKind.Error);
        card.FocusBegin();
    }

    /// <summary>Back from the waiting card: the question again, with what was written still in it.</summary>
    private void AskAgain()
    {
        WaitCard?.QueueFree();
        WaitCard = null;
        _hints.Visible = true;
        _card.Open();
        _topic?.FocusTopic();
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
