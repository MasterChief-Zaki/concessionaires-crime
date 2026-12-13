using System;
using System.Collections.Generic;
using System.Threading;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Save;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The title screen, painted straight on the hall over the scrim: the title lockup and its
/// strapline tag, the five menu entries with the cream brush selection, the hint bar, and
/// the Options and Credits cards. Mirrors to the right for RTL locales.
/// <para>
/// Campaign goes straight in when no save of its own is waiting. Tutorial opens the <see cref="OfflineCasePicker"/>,
/// the offline cases listed in the content's index; a case goes straight in when no save of its own is waiting.
/// When one is, they open the <see cref="CampaignChoiceCard"/>: Continue (a Campaign case checks the model answers
/// first) or New case. Back from an offline case's card returns to the picker.
/// </para>
/// </summary>
public partial class MainMenu : Control
{
    public const string PlaceholderScene = "res://scenes/chapter_placeholder.tscn";
    public const string PrologueScene = "res://scenes/prologue/prologue.tscn";
    public const string TopicScene = "res://scenes/topic_select.tscn";
    public const string InvestigationScene = "res://scenes/investigation/investigation.tscn";

    private const float SideMargin = 150f;
    private const float MenuTop = 590f;
    private const float MenuColumn = 560f;
    private const int FrenchFallbackSize = 38;

    private readonly List<MenuItemButton> _items = [];
    private Scrim _scrimLayer = null!;
    private TitleLockup _title = null!;
    private VBoxContainer _menu = null!;
    private InputHints _hints = null!;
    private ColorRect _dim = null!;
    private Control _catcher = null!;
    private OptionsPanel _options = null!;
    private CreditsPanel _credits = null!;
    private CampaignChoiceCard _choice = null!;
    private OfflineCasePicker _picker = null!;
    private SaveLoad? _choiceLoad;
    private string? _choiceCaseId;
    private CancellationTokenSource? _check;
    private MenuPanel? _openPanel;
    private MenuItemButton? _selected;
    private bool _rtl;
    private Tween? _dimTween;

    public static MainMenu? Current { get; private set; }

    /// <summary>TEST TOOL (debug builds): Continue's model check fails at once, as if the model did not answer.</summary>
    public static bool DebugModelUnreachable { get; set; }

    /// <summary>The Continue / New case card (shown only while it is the open panel).</summary>
    public CampaignChoiceCard Choice => _choice;

    /// <summary>Whether the Continue / New case card is up.</summary>
    public bool ChoiceOpen => _openPanel == _choice;

    /// <summary>The Tutorial's list of offline cases (shown only while it is the open panel).</summary>
    public OfflineCasePicker Picker => _picker;

    /// <summary>Whether the list of offline cases is up.</summary>
    public bool PickerOpen => _openPanel == _picker;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this)
        {
            Current = null;
        }

        CancelCheck();
        SettingsService.Instance.Changed -= OnSettingsChanged;
        UiTheme.Changed -= OnUiThemeChanged;
    }

    public override void _Ready()
    {
        // Back at the menu without the prologue having handed the case on, the run is abandoned:
        // a case still generating is cancelled and its late result dropped. A case the prologue
        // handed on (to the investigation, or its stand-in card) is kept.
        var cases = CaseGenerationService.Instance;
        if (!cases.HandedOff)
        {
            cases.Cancel();
        }
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        LayoutDirection = LayoutDirectionEnum.Ltr;

        _scrimLayer = new Scrim { Name = "Scrim" };
        AddChild(_scrimLayer);

        _title = new TitleLockup { Name = "Title" };
        _title.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_title);

        _menu = new VBoxContainer { Name = "Menu" };
        _menu.AddThemeConstantOverride("separation", 0);
        AddChild(_menu);
        AddItem("ui.menu.campaign", () => OpenSaved(SaveMode.Campaign));
        AddItem("ui.menu.tutorial", OpenPicker);
        AddItem("ui.menu.options", () => OpenPanel(_options));
        AddItem("ui.menu.credits", () => OpenPanel(_credits));
        AddItem("ui.menu.quit", () => SceneFader.Instance.QuitGame());
        for (var i = 0; i < _items.Count; i++)
        {
            // Lists stop at their ends; they do not wrap.
            var prev = _items[Mathf.Max(i - 1, 0)];
            var next = _items[Mathf.Min(i + 1, _items.Count - 1)];
            _items[i].FocusNeighborTop = _items[i].GetPathTo(prev);
            _items[i].FocusNeighborBottom = _items[i].GetPathTo(next);
            _items[i].FocusPrevious = _items[i].GetPathTo(prev);
            _items[i].FocusNext = _items[i].GetPathTo(next);
            _items[i].FocusNeighborLeft = _items[i].GetPathTo(_items[i]);
            _items[i].FocusNeighborRight = _items[i].GetPathTo(_items[i]);
        }

        _hints = new InputHints { Name = "Hints" };
        AddChild(_hints);

        _dim = new ColorRect { Name = "Dim", MouseFilter = MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0) };
        _dim.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_dim);

        _catcher = new Control { Name = "ClickCatcher", MouseFilter = MouseFilterEnum.Ignore };
        _catcher.SetAnchorsPreset(LayoutPreset.FullRect);
        _catcher.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true } && _openPanel is not null)
            {
                ClosePanel();
            }
        };
        AddChild(_catcher);

        _options = new OptionsPanel();
        _credits = new CreditsPanel();
        _choice = new CampaignChoiceCard { Name = "CampaignChoice" };
        _picker = new OfflineCasePicker { Name = "OfflineCasePicker" };
        AddChild(_options);
        AddChild(_credits);
        AddChild(_choice);
        AddChild(_picker);
        _options.CloseRequested += ClosePanel;
        _credits.CloseRequested += ClosePanel;
        _choice.CloseRequested += BackFromChoice;
        _picker.CloseRequested += ClosePanel;
        _picker.CaseChosen += OpenOfflineCase;
        _choice.ContinueRequested += Continue;
        _choice.NewCaseRequested += NewCase;

        AddChild(new UiFlicker { Name = "Flicker" });

        SettingsService.Instance.Changed += OnSettingsChanged;
        UiTheme.Changed += OnUiThemeChanged;
        ApplyLocale();
        PlayIntro();
    }

    /// <summary>Opens a panel by name ("options" or "credits"); used by the debug capture path.</summary>
    public void OpenPanelByName(string name)
    {
        switch (name)
        {
            case "options":
                _items[2].GrabFocus();
                OpenPanel(_options);
                break;
            case "credits":
                _items[3].GrabFocus();
                OpenPanel(_credits);
                break;
            case "tutorial":
                _items[1].GrabFocus();
                OpenPicker();
                break;
            default:
                break;
        }
    }

    public void FocusItem(int index)
    {
        if (index >= 0 && index < _items.Count)
        {
            _items[index].GrabFocus();
        }
    }

    public override void _Input(InputEvent @event)
    {
        // Right-click backs out, wherever the pointer is.
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
        {
            Back();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            Back();
            GetViewport().SetInputAsHandled();
            return;
        }

        // Never leave keyboard or pad users without a visible selection.
        if (GetViewport().GuiGetFocusOwner() is null &&
            (@event.IsActionPressed("ui_up") || @event.IsActionPressed("ui_down") ||
             @event.IsActionPressed("ui_left") || @event.IsActionPressed("ui_right") ||
             @event.IsActionPressed("ui_accept")))
        {
            if (_openPanel is not null)
            {
                _openPanel.FocusFirst();
            }
            else
            {
                (_selected ?? _items[0]).GrabFocus();
            }

            GetViewport().SetInputAsHandled();
        }
    }

    private void Back()
    {
        if (_openPanel == _choice)
        {
            BackFromChoice();
        }
        else if (_openPanel is not null)
        {
            ClosePanel();
        }
        else
        {
            _items[^1].GrabFocus();
        }
    }

    private void AddItem(string key, System.Action action)
    {
        var item = new MenuItemButton(key);
        _menu.AddChild(item);
        item.Pressed += () =>
        {
            if (_openPanel is null && !SceneFader.Instance.IsBusy)
            {
                action();
            }
        };
        item.FocusEntered += () => _selected = item;
        _items.Add(item);
    }

    /// <summary>
    /// Campaign or Tutorial: straight in with no save of its own waiting, else the Continue / New case card, which
    /// also says why a save cannot be read.
    /// </summary>
    private void OpenSaved(SaveMode mode)
    {
        var load = SaveService.Instance.Load(mode);
        if (load.Status == SaveLoadStatus.Missing)
        {
            Begin(mode);
            return;
        }

        _choiceLoad = load;
        _choiceCaseId = null;
        _choice.Fill(mode, load);
        OpenPanel(_choice);
    }

    /// <summary>Tutorial: the list of offline cases, read from the content's index.</summary>
    private void OpenPicker()
    {
        if (!TutorialCaseLoader.TryIndex(out var index, out var problem))
        {
            GD.PushError($"[menu] the offline cases could not be read: {problem}");
        }

        _picker.Fill(index);
        OpenPanel(_picker);
    }

    /// <summary>
    /// An offline case was chosen: straight in with no save of its own waiting, else its Continue / New case card.
    /// Public as a TEST TOOL too, so a drive can choose a case as the picker does.
    /// </summary>
    public void OpenOfflineCase(string caseId)
    {
        if (SceneFader.Instance.IsBusy)
        {
            return;
        }

        var load = SaveService.Instance.Load(SaveMode.Tutorial, caseId);
        if (load.Status == SaveLoadStatus.Missing)
        {
            StartTutorial(caseId);
            return;
        }

        _choiceLoad = load;
        _choiceCaseId = caseId;
        _choice.Fill(SaveMode.Tutorial, load, TutorialCaseLoader.Index.Find(caseId)?.TitleKey);
        OpenPanel(_choice);
    }

    /// <summary>Back from the Continue / New case card: to the list of offline cases for one of them, else to the menu.</summary>
    private void BackFromChoice()
    {
        if (_openPanel == _choice && _choice.Mode == SaveMode.Tutorial)
        {
            CancelCheck();
            OpenPicker();
            return;
        }

        ClosePanel();
    }

    /// <summary>A new case: the topic screen for the Campaign, the prologue for the Tutorial.</summary>
    private void Begin(SaveMode mode)
    {
        if (mode == SaveMode.Tutorial)
        {
            StartTutorial(_choiceCaseId);
        }
        else
        {
            SceneFader.Instance.ChangeScene(TopicScene);
        }
    }

    private void NewCase()
    {
        if (SceneFader.Instance.IsBusy || _check is not null)
        {
            return;
        }

        Begin(_choice.Mode);
    }

    /// <summary>
    /// Continue: a Campaign case first checks the model answers (a debug case plays on the debug model and skips it),
    /// then the save is set up and the investigation resumes it. The Tutorial needs no model.
    /// </summary>
    private async void Continue()
    {
        if (SceneFader.Instance.IsBusy || _check is not null || _choiceLoad is not { } load)
        {
            return;
        }

        var mode = _choice.Mode;
        var unreachable = DebugModelUnreachable && OS.IsDebugBuild();
        if (mode == SaveMode.Campaign && (!CaseGenerationService.Instance.IsDebugCase || unreachable))
        {
            _choice.SetBusy(true);
            _choice.ShowStatus("ui.topic.checking", error: false);
            var check = _check = new CancellationTokenSource();
            ModelCheck result;
            try
            {
                result = unreachable
                    ? new ModelCheck(false, null, false, false, null, "test: the model is unreachable", OpenRouter: false)
                    : await ModelHealth.CheckAsync(check.Token);
                GD.Print($"[menu] model check for Continue: {(result.Ok ? "ok" : "failed")}, {result.Detail}");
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

            // The card may have been put away, or the menu left, while the check ran.
            if (!IsInstanceValid(this) || !IsInsideTree() || _openPanel != _choice || SceneFader.Instance.IsBusy)
            {
                return;
            }

            _choice.SetBusy(false);
            if (!result.Ok)
            {
                // A failure the player can name and fix (no key, no credit...) says so; otherwise the general line.
                var key = ModelFailureText.KeyFor(result.Kind, result.NoKey, result.FreeModels, result.RetryAfter, result.OpenRouter);
                _choice.ShowStatus(
                    key == ModelFailureText.Unreachable
                        ? "ui.campaign.model_unreachable"
                        : ModelFailureText.Format(Tr(key), result.RetryAfter, SettingsService.Instance.CurrentLocale),
                    error: true);
                _choice.FocusFirst();
                return;
            }
        }

        if (SaveService.Instance.Continue(load) is { } problem)
        {
            _choice.ShowStatus(problem, error: true);
            return;
        }

        SceneFader.Instance.ChangeScene(InvestigationScene);
    }

    private void CancelCheck()
    {
        if (_check is { } check)
        {
            _check = null;
            check.Cancel();
        }
    }

    /// <summary>
    /// An offline case from the Tutorial's list (the Game Development case when null), played from the prologue on,
    /// with its killer drawn at random. It needs no model and no network, so the whole game can be played without an
    /// API key.
    /// </summary>
    private void StartTutorial(string? caseId)
    {
        if (SceneFader.Instance.IsBusy)
        {
            return;
        }

        try
        {
            CaseGenerationService.Instance.StartTutorial(caseId);
        }
        catch (Exception e) when (e is Concessionaire.Core.Case.CaseGenerationException or InvalidOperationException or FormatException
            or ArgumentException or System.Text.Json.JsonException)
        {
            GD.PushError($"[menu] the offline case could not be loaded: {e.Message}");
            return;
        }

        SceneFader.Instance.ChangeScene(PrologueScene);
    }


    private void OpenPanel(MenuPanel panel)
    {
        if (_openPanel == panel)
        {
            return;
        }

        _openPanel?.Close();
        _openPanel = panel;
        foreach (var item in _items)
        {
            item.FocusMode = FocusModeEnum.None;
            item.MouseFilter = MouseFilterEnum.Ignore;
        }

        _catcher.MouseFilter = MouseFilterEnum.Stop;
        Dim(true);
        panel.Open();
    }

    private void ClosePanel()
    {
        if (_openPanel is null)
        {
            return;
        }

        CancelCheck();
        _openPanel.Close();
        _openPanel = null;
        foreach (var item in _items)
        {
            item.FocusMode = FocusModeEnum.All;
            item.MouseFilter = MouseFilterEnum.Stop;
        }

        _catcher.MouseFilter = MouseFilterEnum.Ignore;
        Dim(false);
        (_selected ?? _items[0]).GrabFocus();
    }

    private void Dim(bool on)
    {
        _dimTween?.Kill();
        _dimTween = CreateTween().SetParallel();
        _dimTween.TweenProperty(_dim, "modulate:a", on ? 1f : 0f, 0.2);
        _dimTween.TweenProperty(_menu, "modulate:a", on ? 0.5f : 1f, 0.2);
        _dimTween.TweenProperty(_title, "modulate:a", on ? 0.35f : 1f, 0.2);
        _dimTween.TweenProperty(_hints, "modulate:a", on ? 0.5f : 1f, 0.2);
    }

    private void OnSettingsChanged(GameSettings settings) => ApplyLocale();

    private void OnUiThemeChanged() => Callable.From(Relayout).CallDeferred();

    private void ApplyLocale()
    {
        var locale = SettingsService.Instance.CurrentLocale;
        _rtl = locale.IsRightToLeft;
        var dir = _rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        foreach (var c in new Control[] { _menu, _hints, _options, _credits, _choice, _picker })
        {
            c.LayoutDirection = dir;
        }

        _scrimLayer.SetRtl(_rtl);
        _title.Rtl = _rtl;
        Relayout();
    }

    private void Relayout()
    {
        if (!IsInsideTree())
        {
            return;
        }

        _dim.Color = UiTheme.Palette("dim");
        FitMenuColumn();
        Pin(_menu, top: true, SideMargin, MenuTop);
        Pin(_hints, top: false, 90f, 70f, endSide: true);
        PinPanel(_options);
        PinPanel(_credits);
        PinPanel(_choice);
        PinPanel(_picker);
        _title.Layout();
    }

    /// <summary>
    /// Every item must fit one line in the 560 px column; if any does not (French runs ~30%
    /// longer), the whole list drops to 38 px. One item is never shrunk alone.
    /// </summary>
    private void FitMenuColumn()
    {
        foreach (var item in _items)
        {
            item.RemoveThemeFontSizeOverride("font_size");
        }

        var tooWide = false;
        foreach (var item in _items)
        {
            var font = item.GetThemeFont("font");
            var size = item.GetThemeFontSize("font_size");
            tooWide |= font.GetStringSize(Tr(item.Key), HorizontalAlignment.Left, -1, size).X > MenuColumn;
        }

        if (tooWide)
        {
            foreach (var item in _items)
            {
                item.AddThemeFontSizeOverride("font_size", FrenchFallbackSize);
            }
        }
    }

    /// <summary>
    /// Anchors a control to the start (or end) side, top or bottom. Anchors are written in
    /// left-to-right terms: Godot mirrors them itself for controls whose layout is RTL.
    /// </summary>
    private static void Pin(Control c, bool top, float side, float vertical, bool endSide = false)
    {
        c.AnchorLeft = c.AnchorRight = endSide ? 1f : 0f;
        c.AnchorTop = c.AnchorBottom = top ? 0f : 1f;
        c.GrowHorizontal = endSide ? GrowDirection.Begin : GrowDirection.End;
        c.GrowVertical = top ? GrowDirection.End : GrowDirection.Begin;
        c.OffsetLeft = c.OffsetRight = endSide ? -side : side;
        c.OffsetTop = c.OffsetBottom = top ? vertical : -vertical;
        c.ResetSize();
    }

    private static void PinPanel(Control panel)
    {
        // The end side (Godot mirrors this for RTL), centred on the screen's height.
        panel.AnchorLeft = panel.AnchorRight = 1f;
        panel.AnchorTop = panel.AnchorBottom = 0.5f;
        panel.GrowHorizontal = GrowDirection.Begin;
        panel.GrowVertical = GrowDirection.Both;
        panel.OffsetLeft = panel.OffsetRight = -170f;
        panel.OffsetTop = panel.OffsetBottom = 0f;
    }

    private void PlayIntro()
    {
        _title.Modulate = new Color(1, 1, 1, 0);
        _hints.Modulate = new Color(1, 1, 1, 0);
        var tween = CreateTween().SetParallel();
        tween.TweenProperty(_title, "modulate:a", 1f, 1.6).SetDelay(0.6).SetTrans(Tween.TransitionType.Sine);
        for (var i = 0; i < _items.Count; i++)
        {
            _items[i].Modulate = new Color(1, 1, 1, 0);
            tween.TweenProperty(_items[i], "modulate:a", 1f, 0.6).SetDelay(1.2 + i * 0.09).SetTrans(Tween.TransitionType.Sine);
        }

        tween.TweenProperty(_hints, "modulate:a", 1f, 0.8).SetDelay(1.9);
        var focusTween = CreateTween();
        focusTween.TweenInterval(1.3);
        focusTween.TweenCallback(Callable.From(() =>
        {
            if (GetViewport().GuiGetFocusOwner() is null)
            {
                _items[0].GrabFocus();
            }
        }));
    }
}
