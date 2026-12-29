using System;
using System.Collections.Generic;
using System.Threading;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The one accusation, on a card over the dimmed house:
/// <list type="number">
/// <item>Choose: the suspects as studio portraits on buff mounts, and a box to say how the
/// evidence connects.</item>
/// <item>Confirm: "You accuse …", and the warning that there is only one accusation.</item>
/// <item>Judging: ink blots while the verdict is reached.</item>
/// </list>
/// A judge failure comes back to the confirm step with Try again: it does not use the
/// accusation up (<see cref="InvestigationSession.AccuseAsync"/> marks it made only once
/// judged). Esc, or Not yet, goes back to the board; while judging it withdraws the accusation,
/// which is then not used either. The choice and the words are kept for next time.
/// Mirrors for Arabic.
/// </summary>
public partial class AccusationPanel : Control
{
    public const string ScenePath = "res://scenes/investigation/accusation_panel.tscn";

    private const float CardWidth = 1460f;
    private const float CardHeight = 720f;
    /// <summary>The print on the choice; the confirm step shows it larger, and the studio renders at that size.</summary>
    private static readonly Vector2I PortraitSize = new(300, 380);
    private static readonly Vector2I LargePortraitSize = new(380, 482);

    private readonly Dictionary<string, SuspectPortrait> _portraits = new(StringComparer.Ordinal);
    private InvestigationSession _session = null!;
    private Func<string, string> _nameOf = id => id;
    private Tween? _fade;
    private bool _open;
    private string? _chosen;
    private CancellationTokenSource? _judging;
    private bool _finished;
    private bool _retryWhenUnwound;

    private PaperCard _card = null!;
    private Control _choose = null!;
    private HBoxContainer _row = null!;
    private TextEdit _explanation = null!;
    private Label _chooseError = null!;
    private Control _confirm = null!;
    private TextureRect _confirmPortrait = null!;
    private Label _youAccuse = null!;
    private Label _quoted = null!;
    private VBoxContainer _confirmStatus = null!;
    private HBoxContainer _chooseButtons = null!;
    private HBoxContainer _confirmButtons = null!;
    private CardButton _notYet = null!;
    private CardButton _next = null!;
    private CardButton _back = null!;
    private CardButton _make = null!;
    private InputHints _hints = null!;

    /// <summary>
    /// The panel was put away without an accusation: the board comes back. True when an accusation
    /// being judged was withdrawn (and so not used).
    /// </summary>
    public event Action<bool>? Closed;

    /// <summary>The accusation was judged and the case is over.</summary>
    public event Action<DebriefData>? Judged;

    /// <summary>The confirm step is up: a suspect is chosen and only the last button is left.</summary>
    public event Action? ConfirmShown;

    public bool IsOpen => _open;

    /// <summary>Whether the accusation is being judged.</summary>
    public bool IsJudging => _judging is not null;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddChild(PanelKit.Dim());

        var centre = new CenterContainer { Name = "Centre", MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        centre.OffsetTop = -20;
        AddChild(centre);
        _card = new PaperCard { Name = "Card", CustomMinimumSize = new Vector2(CardWidth, CardHeight) };
        centre.AddChild(_card);
        _card.Body.AddChild(new PanelTitleBand("ui.accuse.title") { Name = "Title" });

        var stages = new MarginContainer { Name = "Stages", SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        stages.AddThemeConstantOverride("margin_left", 30);
        stages.AddThemeConstantOverride("margin_right", 30);
        _card.Body.AddChild(stages);
        BuildChoose(stages);
        BuildConfirm(stages);

        _card.Body.AddChild(PanelKit.Spacer(12));
        _chooseButtons = Buttons("ui.accuse.not_yet", "ui.accuse.next", out _notYet, out _next);
        _notYet.Pressed += Close;
        _next.Pressed += ToConfirm;
        _confirmButtons = Buttons("ui.accuse.back", "ui.accuse.confirm", out _back, out _make);
        _back.Pressed += ToChoose;
        _make.Pressed += Accuse;
        _card.Body.AddChild(PanelKit.Spacer(10));

        _hints = PanelKit.Hints(this, submit: true);
    }

    public override void _ExitTree()
    {
        _judging?.Cancel();
        _judging?.Dispose();
        _judging = null;
    }

    /// <summary>Connects the panel to the session. <paramref name="nameOf"/> gives a suspect's name (a key or text).</summary>
    public void Attach(InvestigationSession session, Func<string, string> nameOf)
    {
        _session = session;
        _nameOf = nameOf;
        foreach (var id in session.Suspects)
        {
            var studio = new PortraitStudio(id, LargePortraitSize);
            AddChild(studio);
            var portrait = new SuspectPortrait(id, nameOf(id), studio);
            portrait.Pressed += () => Choose(id);
            _portraits[id] = portrait;
            _row.AddChild(portrait);
        }
    }

    /// <summary>Opens on the choice, with whatever was chosen and written before.</summary>
    public void Open()
    {
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var direction = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        _card.LayoutDirection = direction;
        _hints.LayoutDirection = direction;
        StyleExplanation(UiTheme.IsArabic);
        _open = true;
        Visible = true;
        foreach (var portrait in _portraits.Values)
        {
            portrait.Studio.Active = true;
        }

        _fade?.Kill();
        Modulate = new Color(1, 1, 1, 0);
        _fade = CreateTween();
        _fade.TweenProperty(this, "modulate:a", 1f, 0.18).SetTrans(Tween.TransitionType.Sine);
        UiSounds.Swish();
        ToChoose();
    }

    /// <summary>Puts the panel away, back to the board. While judging, the accusation is withdrawn and not used.</summary>
    public void Close()
    {
        if (!_open || _finished)
        {
            return;
        }

        var withdrawn = _judging is { IsCancellationRequested: false };
        _judging?.Cancel();
        _retryWhenUnwound = false;
        _open = false;
        foreach (var portrait in _portraits.Values)
        {
            portrait.Studio.Active = false;
        }

        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(this, "modulate:a", 0f, 0.12);
        _fade.TweenCallback(Callable.From(() =>
        {
            Visible = false;
            foreach (var portrait in _portraits.Values)
            {
                portrait.Studio.Release();
            }
        }));
        GetViewport().GuiReleaseFocus();
        if (withdrawn)
        {
            GD.Print("[accusation] withdrawn while being judged: not used");
        }

        Closed?.Invoke(withdrawn);
    }

    public override void _Input(InputEvent @event)
    {
        if (_open && !_finished && @event.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
        else if (_open && !_finished && @event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start })
        {
            // The pad's Ctrl+Enter: on from the explanation to the confirm step.
            GetViewport().SetInputAsHandled();
            if (_choose.Visible)
            {
                ToConfirm();
            }
        }
    }

    /// <summary>TEST TOOL: chooses a suspect and writes the explanation, as the player would.</summary>
    public void DebugChoose(string suspectId, string explanation)
    {
        Choose(suspectId);
        _explanation.Text = explanation;
    }

    /// <summary>TEST TOOL: presses Accuse (to the confirm step), then, if <paramref name="make"/>, makes the accusation.</summary>
    public void DebugConfirm(bool make)
    {
        ToConfirm();
        if (make && _confirm.Visible)
        {
            Accuse();
        }
    }

    private HBoxContainer Buttons(string startKey, string endKey, out CardButton start, out CardButton end)
    {
        var buttons = new HBoxContainer { Name = "Buttons_" + endKey.Replace('.', '_') };
        _card.Body.AddChild(buttons);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        start = new CardButton(startKey);
        buttons.AddChild(start);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        end = new CardButton(endKey);
        buttons.AddChild(end);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        return buttons;
    }

    private void BuildChoose(Control parent)
    {
        var row = new HBoxContainer { Name = "Choose", MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 56);
        parent.AddChild(row);
        _choose = row;

        var left = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        left.AddThemeConstantOverride("separation", 18);
        row.AddChild(left);
        left.AddChild(PanelKit.Section("ui.accuse.who"));
        _row = new HBoxContainer { Name = "Suspects", MouseFilter = MouseFilterEnum.Ignore };
        _row.AddThemeConstantOverride("separation", 34);
        left.AddChild(_row);

        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        right.AddThemeConstantOverride("separation", 14);
        row.AddChild(right);
        right.AddChild(PanelKit.Section("ui.accuse.explain"));
        _explanation = new TextEdit
        {
            Name = "Explanation",
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            ContextMenuEnabled = false,
            EmojiMenuEnabled = false,
            CaretBlink = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        // Enter writes a new line, and Tab and the arrows stay in the box, so Ctrl+Enter goes on, as it submits a puzzle's answer.
        _explanation.GuiInput += @event =>
        {
            if (@event is InputEventKey { Pressed: true, Keycode: Key.Enter or Key.KpEnter, CtrlPressed: true })
            {
                _explanation.AcceptEvent();
                ToConfirm();
            }
        };
        right.AddChild(_explanation);
        _chooseError = PanelKit.Text(string.Empty);
        _chooseError.Name = "Error";
        _chooseError.TextDirection = TextDirection.Inherited;
        PanelType.Reading(_chooseError);
        _chooseError.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
        _chooseError.CustomMinimumSize = new Vector2(0, 34);
        right.AddChild(_chooseError);
    }

    private void BuildConfirm(Control parent)
    {
        var row = new HBoxContainer { Name = "Confirm", MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 56);
        parent.AddChild(row);
        _confirm = row;

        var mount = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        mount.AddThemeStyleboxOverride("panel", SuspectPortrait.Mount(UiTheme.Palette("accent"), 6));
        mount.AddChild(SuspectPortrait.Print(null, LargePortraitSize, out _confirmPortrait));
        row.AddChild(mount);

        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 18);
        row.AddChild(column);
        _youAccuse = PanelKit.Text(string.Empty);
        _youAccuse.Name = "YouAccuse";
        _youAccuse.TextDirection = TextDirection.Inherited;
        _youAccuse.ThemeTypeVariation = "PanelHeader";
        _youAccuse.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        column.AddChild(_youAccuse);

        var quote = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var slip = PanelKit.Slip(24, 16);
        quote.AddThemeStyleboxOverride("panel", slip);
        _quoted = PanelKit.Text(string.Empty);
        _quoted.Name = "Quoted";
        PanelType.Reading(_quoted);
        _quoted.MaxLinesVisible = 7;
        _quoted.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        quote.AddChild(_quoted);
        column.AddChild(quote);

        column.AddChild(PanelKit.Spacer(6));
        _confirmStatus = new VBoxContainer { Name = "Status", MouseFilter = MouseFilterEnum.Ignore };
        _confirmStatus.AddThemeConstantOverride("separation", 14);
        column.AddChild(_confirmStatus);
    }

    /// <summary>The explanation box takes the card field's look, as the puzzle's answer box does.</summary>
    private void StyleExplanation(bool arabic)
    {
        foreach (var style in new[] { "normal", "focus", "read_only" })
        {
            _explanation.AddThemeStyleboxOverride(style, UiTheme.Shared.GetStylebox(style, "CardField"));
        }

        var ink = UiTheme.Palette("ink");
        _explanation.AddThemeColorOverride("font_color", ink);
        _explanation.AddThemeColorOverride("font_readonly_color", ink with { A = 0.55f });
        _explanation.AddThemeColorOverride("font_placeholder_color", ink with { A = 0.45f });
        _explanation.AddThemeColorOverride("font_selected_color", ink);
        _explanation.AddThemeColorOverride("selection_color", UiTheme.Palette("accent") with { A = 0.28f });
        _explanation.AddThemeColorOverride("caret_color", UiTheme.Palette("accent"));
        _explanation.AddThemeColorOverride("background_color", Colors.Transparent);
        _explanation.AddThemeConstantOverride("caret_width", 2);
        _explanation.AddThemeConstantOverride("line_spacing", arabic ? 2 : 6);
        _explanation.AddThemeFontOverride("font", UiTheme.Shared.GetFont("font", "OptionLabel"));
        _explanation.AddThemeFontSizeOverride("font_size", UiTheme.Shared.GetFontSize("font_size", "OptionLabel") + 2);
        _explanation.TextDirection = arabic ? TextDirection.Rtl : TextDirection.Auto;
        _explanation.PlaceholderText = Tr("ui.accuse.placeholder");
    }

    private void Choose(string suspectId)
    {
        _chosen = suspectId;
        foreach (var (id, portrait) in _portraits)
        {
            portrait.Chosen = id == suspectId;
        }

        if (_chooseError.Text == Tr("ui.accuse.pick"))
        {
            _chooseError.Text = string.Empty;
        }
    }

    private void ToChoose()
    {
        _hints.ShowSubmit(true);
        _choose.Visible = true;
        _chooseButtons.Visible = true;
        _confirm.Visible = false;
        _confirmButtons.Visible = false;
        _chooseError.Text = string.Empty;
        _explanation.Editable = true;
        Callable.From(() =>
        {
            if (!_open)
            {
                return;
            }

            if (_chosen is not null && _portraits.TryGetValue(_chosen, out var chosen))
            {
                chosen.Chosen = true;
                _explanation.GrabFocus();
            }
            else if (_row.GetChildCount() > 0 && _row.GetChild(0) is Control first)
            {
                first.GrabFocus();
            }
        }).CallDeferred();
    }

    /// <summary>On to the confirm step, once a suspect is chosen and the explanation passes the precheck.</summary>
    private void ToConfirm()
    {
        if (_chosen is null)
        {
            _chooseError.Text = Tr("ui.accuse.pick");
            return;
        }

        switch (LearningEvaluator.Precheck(_explanation.Text))
        {
            case AnswerRejection.Blank:
                _chooseError.Text = Tr("ui.accuse.blank");
                _explanation.GrabFocus();
                return;
            case AnswerRejection.TooLong:
                _chooseError.Text = PanelKit.Format(
                    this, "ui.puzzle.too_long", NumberFormat.Integer(LearningEvaluator.MaxAnswerLength, SettingsService.Instance.CurrentLocale));
                _explanation.GrabFocus();
                return;
        }

        _hints.ShowSubmit(false);
        _choose.Visible = false;
        _chooseButtons.Visible = false;
        _confirm.Visible = true;
        _confirmButtons.Visible = true;
        _confirmPortrait.Texture = _portraits[_chosen].Studio.Texture;
        _youAccuse.Text = PanelKit.Format(this, "ui.accuse.you_accuse", Tr(_nameOf(_chosen)));
        _quoted.Text = _explanation.Text.Trim();
        ShowWarning();
        Callable.From(() => _back.GrabFocus()).CallDeferred();
        ConfirmShown?.Invoke();
    }

    private void ClearStatus()
    {
        foreach (var child in _confirmStatus.GetChildren())
        {
            _confirmStatus.RemoveChild(child);
            child.QueueFree();
        }
    }

    /// <summary>The one warning that matters, painted on a crimson brush.</summary>
    private void ShowWarning()
    {
        ClearStatus();
        _confirmStatus.AddChild(new BrushTag("ui.accuse.once", "PanelHeader", 0.9f) { Name = "Once", SizeFlagsHorizontal = SizeFlags.ShrinkBegin, HugsText = true });
        _make.Text = "ui.accuse.confirm";
        _confirmButtons.Visible = true;
        SetMakeEnabled(true);
    }

    private void SetMakeEnabled(bool enabled)
    {
        _make.Disabled = !enabled;
        _make.FocusMode = enabled ? FocusModeEnum.All : FocusModeEnum.None;
        _back.Disabled = !enabled;
        _back.FocusMode = enabled ? FocusModeEnum.All : FocusModeEnum.None;
    }

    private void ShowThinking()
    {
        ClearStatus();
        _confirmButtons.Visible = false;
        var row = new HBoxContainer { Name = "Thinking", MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 16);
        row.AddChild(new InkBlotSpinner { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        var label = new Label { Text = "ui.accuse.thinking", MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        PanelType.Reading(label, 2);
        label.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.78f });
        row.AddChild(label);
        _confirmStatus.AddChild(row);
        GetViewport().GuiReleaseFocus();
    }

    private void ShowFailed()
    {
        ClearStatus();
        var label = PanelKit.Text("ui.accuse.judge_failed", translate: true);
        label.Name = "Failed";
        PanelType.Reading(label, 2);
        label.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
        _confirmStatus.AddChild(label);
        _make.Text = "ui.accuse.retry";
        _confirmButtons.Visible = true;
        SetMakeEnabled(true);
        Callable.From(() => _make.GrabFocus()).CallDeferred();
    }

    private async void Accuse()
    {
        if (_chosen is null || _session.AccusationMade)
        {
            return;
        }

        if (_judging is { IsCancellationRequested: true })
        {
            // A withdrawn accusation is still unwinding: wait for it, then make this one.
            ShowThinking();
            _retryWhenUnwound = true;
            return;
        }

        if (_judging is not null)
        {
            return;
        }

        var accused = _chosen;

        var judging = _judging = new CancellationTokenSource();
        ShowThinking();
        AccusationResult result;
        try
        {
            result = await _session.AccuseAsync(accused, _explanation.Text, judging.Token);
        }
        catch (OperationCanceledException)
        {
            // Withdrawn (the panel was put away) or the house was left: nothing was used.
            if (_retryWhenUnwound && IsInstanceValid(this) && _open)
            {
                _retryWhenUnwound = false;
                Callable.From(Accuse).CallDeferred();
            }

            return;
        }
        catch (ObjectDisposedException)
        {
            return;
        }
        finally
        {
            if (_judging == judging)
            {
                _judging = null;
            }

            judging.Dispose();
        }

        if (!IsInstanceValid(this) || !_open)
        {
            return;
        }

        switch (result.Status)
        {
            case AccusationStatus.Judged when result.Debrief is { } debrief:
                GD.Print($"[accusation] judged: {(debrief.Solved ? "solved" : "closed wrongly")} (accused {accused}, killer {debrief.KillerId})");
                // The case is over: the panel holds as it is while the debrief comes up.
                _finished = true;
                Judged?.Invoke(debrief);
                break;
            case AccusationStatus.Blank:
                ToChoose();
                _chooseError.Text = Tr("ui.accuse.blank");
                break;
            case AccusationStatus.TooEarly:
                ToChoose();
                _chooseError.Text = Tr("ui.board.accuse_early");
                break;
            case AccusationStatus.TooLong:
                ToChoose();
                _chooseError.Text = PanelKit.Format(
                    this, "ui.puzzle.too_long", NumberFormat.Integer(LearningEvaluator.MaxAnswerLength, SettingsService.Instance.CurrentLocale));
                break;
            default:
                GD.Print($"[accusation] the judge failed; the accusation is not used: {result.Error}");
                ShowFailed();
                break;
        }
    }

    /// <summary>
    /// A suspect as a studio portrait: the print on a cream mount with a narrow ink keyline, their
    /// name under it. Focus rules the mount in ink; the chosen one is mounted in crimson.
    /// </summary>
    private sealed partial class SuspectPortrait : Button
    {
        private readonly string _id;
        private readonly string _name;
        private PanelContainer _mount = null!;
        private Label _label = null!;
        private bool _chosen;

        public SuspectPortrait(string id, string name, PortraitStudio studio)
        {
            _id = id;
            _name = name;
            Studio = studio;
            Name = "Suspect_" + id;
        }

        public SuspectPortrait()
            : this("gamal", "npc.agent_a.name", null!)
        {
        }

        /// <summary>
        /// The print: the studio's picture toned so its lights come up cream, never paper white, and
        /// darkening toward its corners as an old studio print does.
        /// </summary>
        public static Control Print(Texture2D? texture, Vector2I size, out TextureRect picture)
        {
            var print = new Control { CustomMinimumSize = size, MouseFilter = MouseFilterEnum.Ignore, ClipContents = true };
            picture = new TextureRect
            {
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore,
                SelfModulate = UiTheme.Palette("text"),
            };
            picture.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            print.AddChild(picture);
            var black = UiTheme.Palette("scrim");
            var vignette = new TextureRect
            {
                Texture = new GradientTexture2D
                {
                    Width = 128,
                    Height = 128,
                    Fill = GradientTexture2D.FillEnum.Radial,
                    FillFrom = new Vector2(0.5f, 0.42f),
                    FillTo = new Vector2(1.05f, 1.0f),
                    Gradient = new Gradient
                    {
                        Offsets = [0f, 0.55f, 1f],
                        Colors = [black with { A = 0f }, black with { A = 0.18f }, black with { A = 0.62f }],
                    },
                },
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            vignette.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            print.AddChild(vignette);
            return print;
        }

        public PortraitStudio Studio { get; }

        public bool Chosen
        {
            get => _chosen;
            set
            {
                _chosen = value;
                Restyle();
            }
        }

        /// <summary>A photograph's mount: a cream border round the print, ruled in <paramref name="rule"/>, with its shadow.</summary>
        public static StyleBoxFlat Mount(Color rule, int ruleWidth) => new()
        {
            BgColor = UiTheme.Palette("text"),
            BorderColor = rule,
            BorderWidthLeft = ruleWidth,
            BorderWidthTop = ruleWidth,
            BorderWidthRight = ruleWidth,
            BorderWidthBottom = ruleWidth,
            ContentMarginLeft = 20,
            ContentMarginTop = 20,
            ContentMarginRight = 20,
            ContentMarginBottom = 20,
            ShadowColor = UiTheme.Palette("shadow"),
            ShadowSize = 8,
            ShadowOffset = new Vector2(0, 4),
        };

        public override void _Ready()
        {
            FocusMode = FocusModeEnum.All;
            MouseDefaultCursorShape = CursorShape.PointingHand;
            Flat = true;
            foreach (var style in new[] { "normal", "hover", "pressed", "focus", "disabled", "hover_pressed" })
            {
                AddThemeStyleboxOverride(style, new StyleBoxEmpty());
            }

            var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            column.AddThemeConstantOverride("separation", 14);
            AddChild(column);
            _mount = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            column.AddChild(_mount);
            _mount.AddChild(Print(Studio.Texture, PortraitSize, out _));
            _label = new Label
            {
                Text = _name,
                ThemeTypeVariation = "SectionLabel",
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            _label.AddThemeFontSizeOverride("font_size", _label.GetThemeFontSize("font_size", "SectionLabel") + 4);
            column.AddChild(_label);
            Resized += () => column.Size = Size;
            CustomMinimumSize = column.GetCombinedMinimumSize();
            column.MinimumSizeChanged += () => CustomMinimumSize = column.GetCombinedMinimumSize();

            FocusEntered += () =>
            {
                UiSounds.Swish();
                Restyle();
            };
            FocusExited += Restyle;
            MouseEntered += () =>
            {
                if (!HasFocus())
                {
                    GrabFocus();
                }
            };
            Restyle();
        }

        private void Restyle()
        {
            if (_mount is null)
            {
                return;
            }

            var focused = HasFocus();
            var rule = _chosen ? UiTheme.Palette("accent") : UiTheme.Palette("ink") with { A = focused ? 0.9f : 0.35f };
            _mount.AddThemeStyleboxOverride("panel", Mount(rule, _chosen ? 6 : focused ? 3 : 1));
            _label.AddThemeColorOverride("font_color", _chosen ? UiTheme.Palette("accent") : UiTheme.Palette("ink"));
            PivotOffset = Size / 2;
            Scale = focused && !UiTheme.ReducedMotion ? new Vector2(1.02f, 1.02f) : Vector2.One;
        }
    }
}
