using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>An experiment can use the document's space and receive focus, without access to the desk.</summary>
public abstract partial class TryOutView : VBoxContainer
{
    public abstract Control FirstControl { get; }

    public static TryOutView? Create(PuzzleTryOut? experiment) => experiment switch
    {
        LeverModel lever => new LeverTryOut(lever),
        _ => null,
    };
}

/// <summary>
/// The puzzle the investigator has picked up, on two cards laid over the dimmed house:
/// <list type="bullet">
/// <item>At the reading start, the prop's document, typed on card stock: its text, then its
/// items, lettered to put in order (Sequence) or numbered and lettered to pair (Match).</item>
/// <item>Beside it, the question, a box to write the answer in, and Submit. While the answer is
/// weighed three ink blots soak into the card; a wrong answer leaves its feedback and, from the
/// second miss, a hint written in the margin, and the card turns to the remedial puzzle when the
/// judge says so. A right one stamps "Solved", shows the evidence found, and puts the puzzle
/// down by itself.</item>
/// </list>
/// Esc, or Put down, closes it at any time. An answer still being weighed is not lost: the
/// <see cref="PuzzleDesk"/> keeps its verdict, shown when the puzzle is picked up again.
/// Mirrors for Arabic.
/// </summary>
public partial class PuzzlePanel : Control
{
    public const string ScenePath = "res://scenes/investigation/puzzle_panel.tscn";

    /// <summary>How long "Solved" and the evidence stay up before the puzzle is put down.</summary>
    private const double SolvedHold = 4.5;

    private const float CardHeight = 840f;
    private const float DocumentWidth = 700f;
    private const float QuestionWidth = 840f;

    /// <summary>The document's width with a hand on its back; the question gives up the difference.</summary>
    private const float HandWidth = 1000f;
    private const float TurnWidth = 700f;

    /// <summary>The typed document's size, Latin pixels, and the smallest it shrinks to so that all of it shows.</summary>
    private const int MaxTypedSize = 23;
    private const int MinTypedSize = 16;

    /// <summary>The answer box's height, and the least it gives up to the feedback and the hint.</summary>
    private const int MaxAnswerHeight = 200;
    private const int MinAnswerHeight = 96;

    /// <summary>The room kept between the text and a scroll bar, so the bar never runs over the text or the answer box.</summary>
    private const int BarRoom = 18;

    private const string PaperKey = "ui.tryout.paper";

    private InvestigationSession _session = null!;
    private PuzzleDesk _desk = null!;
    private string _slotId = string.Empty;
    private PuzzleType _type;
    private Tween? _fade;
    private Tween? _autoClose;
    private bool _open;
    private ScrollContainer _documentScroll = null!;
    private ScrollContainer _questionScroll = null!;
    private readonly List<Label> _typed = [];
    private int _typedSize = MaxTypedSize;
    private int _answerHeight = MaxAnswerHeight;
    private int _fitFrames;
    private bool _settling;

    private HBoxContainer _cards = null!;
    private PaperCard _document = null!;
    private Control _paper = null!;
    private HBoxContainer _turnRow = null!;
    private CardButton _turn = null!;
    private IReadOnlyList<PuzzleTryOut> _experiments = [];
    private TryOutView? _tryOut;

    /// <summary>What lies on the back of the paper, and the language its view was built in.</summary>
    private (string Slot, PuzzleVersion Version, Locale Locale)? _laid;

    private Label _documentText = null!;
    private VBoxContainer _items = null!;
    private PaperCard _questionCard = null!;
    private string OpenKey => _tryOut is HandView hand ? hand.OpenKey : "ui.tryout.open";
    private Control? _title;
    private string _titleKey = string.Empty;
    private Label _question = null!;
    private Control _answerBlock = null!;
    private TextEdit _answer = null!;
    private VBoxContainer _status = null!;
    private CardButton _putDown = null!;
    private CardButton _submit = null!;
    private InputHints _hints = null!;
    private Tween? _peekFade;
    private Control? _peekFocus;

    /// <summary>The panel was put down.</summary>
    public event Action? Closed;

    /// <summary>TEST TOOL: keeps "Solved" up instead of putting the puzzle down, for captures.</summary>
    public static bool DebugHoldSolved { get; set; }

    /// <summary>True while a puzzle is up.</summary>
    public bool IsOpen => _open;

    /// <summary>True while the cards are put aside (Tab, or the pad's Y) to look at the examined prop.</summary>
    public bool Peeking { get; private set; }

    /// <summary>The slot whose puzzle is open, or null when the panel is closed.</summary>
    public string? OpenSlot => _open ? _slotId : null;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;

        var dim = new ColorRect { Name = "Dim", MouseFilter = MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        UiTheme.Changed += Recolour;

        var centre = new CenterContainer { Name = "Centre", MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        centre.OffsetTop = -20;
        AddChild(centre);
        _cards = new HBoxContainer { Name = "Cards", MouseFilter = MouseFilterEnum.Ignore };
        _cards.AddThemeConstantOverride("separation", 56);
        centre.AddChild(_cards);

        BuildDocument();
        BuildQuestion();

        _hints = new InputHints { Name = "Hints", Submit = true, Look = true };
        AddChild(_hints);
        _hints.AnchorLeft = _hints.AnchorRight = 1f;
        _hints.AnchorTop = _hints.AnchorBottom = 1f;
        _hints.GrowHorizontal = GrowDirection.Begin;
        _hints.GrowVertical = GrowDirection.Begin;
        _hints.OffsetLeft = _hints.OffsetRight = -90f;
        _hints.OffsetTop = _hints.OffsetBottom = -50f;
        Recolour();
    }

    public override void _ExitTree()
    {
        UiTheme.Changed -= Recolour;
        if (_desk is not null)
        {
            _desk.Settled -= OnSettled;
        }
    }

    /// <summary>Connects the panel to the session it plays on. Call once, before <see cref="Open"/>.</summary>
    public void Attach(InvestigationSession session, PuzzleDesk desk, IReadOnlyList<PuzzleTryOut>? experiments = null)
    {
        _experiments = experiments ?? [];
        _session = session;
        _desk = desk;
        _desk.Settled += OnSettled;
    }

    /// <summary>Picks up the slot's puzzle: what is being weighed, or a verdict not yet seen, shows at once.</summary>
    public void Open(string slotId, PuzzleType type)
    {
        _slotId = slotId;
        _type = type;
        _autoClose?.Kill();
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var direction = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        _cards.LayoutDirection = direction;
        _hints.LayoutDirection = direction;
        SetPeeking(false, instant: true);
        Visible = true;
        _open = true;
        _fade?.Kill();
        Modulate = new Color(1, 1, 1, 0);
        _fade = CreateTween();
        _fade.TweenProperty(this, "modulate:a", 1f, 0.3).SetTrans(Tween.TransitionType.Sine);
        if (!UiTheme.ReducedMotion && GetNodeOrNull<Control>("Centre") is { } cards)
        {
            // The cards rise a little into place over the framed prop.
            var rest = cards.Position.Y;
            cards.Position = cards.Position with { Y = rest + 28f };
            _fade.Parallel().TweenProperty(cards, "position:y", rest, 0.3).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        }
        UiSounds.Swish();

        ShowPuzzle();
        if (_desk.IsJudging(slotId))
        {
            ShowThinking();
        }
        else if (_desk.TakeUnseen(slotId) is { } unseen)
        {
            Present(unseen);
        }
        else if (_session.Progress(slotId).Solved)
        {
            ShowSolved(live: false);
        }
        else if (_desk.LastVerdict(slotId) is { } last)
        {
            ShowRetry(last);
        }

        Callable.From(FocusFirst).CallDeferred();
    }

    /// <summary>Puts the puzzle down. An answer being weighed goes on being weighed.</summary>
    public void Close()
    {
        if (!_open)
        {
            return;
        }

        _open = false;
        SetPeeking(false, instant: true);
        _autoClose?.Kill();
        if (_answer.Editable)
        {
            _desk.SaveDraft(_slotId, _answer.Text);
        }

        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(this, "modulate:a", 0f, 0.12);
        _fade.TweenCallback(Callable.From(() => Visible = false));
        GetViewport().GuiReleaseFocus();
        Closed?.Invoke();
    }

    /// <summary>TEST TOOL: writes an answer and submits it, as the player would.</summary>
    public void DebugAnswer(string text)
    {
        _answer.Text = text;
        Submit();
    }

    /// <summary>
    /// Fits the cards to what they hold, a step a frame (each step needs a layout pass to measure):
    /// the document's type shrinks until its text and every item show, and the answer box gives
    /// up height until the feedback and the hint show. Whatever still overflows is scrolled into view.
    /// </summary>
    public override void _Process(double delta)
    {
        if (!_open || _fitFrames <= 0)
        {
            return;
        }

        _fitFrames--;
        if (_settling)
        {
            _settling = false;
            return;
        }

        if (Overflows(_documentScroll) && _typedSize > MinTypedSize)
        {
            _typedSize--;
            ApplyTyped();
            _settling = true;
        }

        if (Overflows(_questionScroll) && _answerBlock.Visible && _answerHeight > MinAnswerHeight)
        {
            _answerHeight = Math.Max(MinAnswerHeight, _answerHeight - 16);
            _answer.CustomMinimumSize = new Vector2(0, _answerHeight);
            _settling = true;
        }

        if (!_settling && _status.GetChildCount() > 0 && _status.GetChild(_status.GetChildCount() - 1) is Control last)
        {
            _questionScroll.EnsureControlVisible(last);
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (!_open)
        {
            return;
        }

        // Tab never types into the answer (it would only move focus), so it is free to put the cards aside.
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Tab, CtrlPressed: false, AltPressed: false, ShiftPressed: false }
            || @event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Y })
        {
            GetViewport().SetInputAsHandled();
            SetPeeking(!Peeking, instant: false);
        }
        else if (!Peeking && _tryOut is not null && (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F2 }
            || @event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.X }))
        {
            GetViewport().SetInputAsHandled();
            TurnPaper();
        }
        else if (@event.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
        else if (@event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start })
        {
            // The pad's Ctrl+Enter: submit the answer.
            GetViewport().SetInputAsHandled();
            Submit();
        }
    }

    /// <summary>
    /// Puts the cards and the scrim aside, leaving the framed prop and the hint bar, or brings them back. Focus is let
    /// go while they are aside, so nothing is typed into a hidden box, and given back with them.
    /// </summary>
    private void SetPeeking(bool peeking, bool instant)
    {
        if (peeking == Peeking && !instant)
        {
            return;
        }

        Peeking = peeking;
        _hints.ShowLooking(peeking);
        if (peeking)
        {
            _peekFocus = GetViewport().GuiGetFocusOwner();
            GetViewport().GuiReleaseFocus();
        }
        else if (!instant && _peekFocus is { } focus && IsInstanceValid(focus) && focus.IsVisibleInTree())
        {
            focus.GrabFocus();
        }

        _peekFocus = peeking ? _peekFocus : null;
        _peekFade?.Kill();
        var alpha = peeking ? 0f : 1f;
        var layers = new[] { GetNode<CanvasItem>("Dim"), GetNode<CanvasItem>("Centre") };
        if (instant || UiTheme.ReducedMotion)
        {
            foreach (var layer in layers)
            {
                layer.Modulate = layer.Modulate with { A = alpha };
            }

            return;
        }

        _peekFade = CreateTween().SetParallel();
        foreach (var layer in layers)
        {
            _peekFade.TweenProperty(layer, "modulate:a", alpha, 0.22).SetTrans(Tween.TransitionType.Sine);
        }
    }

    private static Control Spacer(float height) => new() { CustomMinimumSize = new Vector2(0, height), MouseFilter = MouseFilterEnum.Ignore };

    private static MarginContainer Indent(Control child, int margin = 22)
    {
        var box = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("margin_left", margin);
        box.AddThemeConstantOverride("margin_right", margin);
        box.AddChild(child);
        return box;
    }

    /// <summary>A scroll column whose bar is a thin ink rule, as a ruled card would carry.</summary>
    private static ScrollContainer InkScroll()
    {
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Pass,
        };
        var bar = scroll.GetVScrollBar();
        var ink = UiTheme.Palette("ink");
        bar.AddThemeStyleboxOverride("scroll", new StyleBoxFlat { BgColor = ink with { A = 0.1f }, ContentMarginLeft = 3, ContentMarginRight = 3 });
        var grab = new StyleBoxFlat { BgColor = ink with { A = 0.45f }, ContentMarginLeft = 3, ContentMarginRight = 3 };
        bar.AddThemeStyleboxOverride("grabber", grab);
        bar.AddThemeStyleboxOverride("grabber_highlight", new StyleBoxFlat { BgColor = UiTheme.Palette("accent"), ContentMarginLeft = 3, ContentMarginRight = 3 });
        bar.AddThemeStyleboxOverride("grabber_pressed", new StyleBoxFlat { BgColor = UiTheme.Palette("accent"), ContentMarginLeft = 3, ContentMarginRight = 3 });
        return scroll;
    }

    private static Label Text(string text, bool translate = false) => new()
    {
        Text = text,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        MouseFilter = MouseFilterEnum.Ignore,
        AutoTranslateMode = translate ? AutoTranslateModeEnum.Always : AutoTranslateModeEnum.Disabled,
        // Generated text follows its own script; the UI's own lines follow the layout.
        TextDirection = translate ? TextDirection.Inherited : TextDirection.Auto,
    };

    /// <summary>Whether the card holds more than it shows. A side that is turned away is not laid out, and its bar still speaks of what it held before.</summary>
    private static bool Overflows(ScrollContainer scroll)
    {
        if (!scroll.IsVisibleInTree())
        {
            return false;
        }

        var bar = scroll.GetVScrollBar();
        return bar.MaxValue > bar.Page + 0.5;
    }

    /// <summary>Measures the cards again over the next frames, and fits them.</summary>
    private void Refit() => _fitFrames = 60;

    private void ApplyTyped()
    {
        for (var i = 0; i < _typed.Count; i++)
        {
            if (IsInstanceValid(_typed[i]))
            {
                PanelType.Typed(_typed[i], i == 0 ? _typedSize : _typedSize - 1);
            }
        }
    }

    private void Recolour()
    {
        if (GetNodeOrNull<ColorRect>("Dim") is { } dim)
        {
            dim.Color = UiTheme.Palette("scrim") with { A = 0.78f };
        }
    }

    private void BuildDocument()
    {
        _document = new PaperCard { Name = "Document", CustomMinimumSize = new Vector2(DocumentWidth, CardHeight) };
        _cards.AddChild(_document);
        var scroll = _documentScroll = InkScroll();
        _document.Body.AddChild(Spacer(14));
        var scrollBox = _paper = Indent(scroll, 26);
        scrollBox.SizeFlagsVertical = SizeFlags.ExpandFill;
        _document.Body.AddChild(scrollBox);
        _turnRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        _turnRow.AddThemeConstantOverride("separation", 16);
        _document.Body.AddChild(_turnRow);
        _turn = new CardButton("ui.tryout.open");
        _turn.Pressed += TurnPaper;
        _turnRow.AddChild(_turn);
        var shortcut = new Label
        {
            Name = "TryOutKey",
            Text = "F2 / X",
            TextDirection = TextDirection.Ltr,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            ThemeTypeVariation = "HintKey",
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        shortcut.GuiInput += input =>
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                TurnPaper();
            }
        };
        _turnRow.AddChild(shortcut);
        _document.Body.AddChild(Spacer(14));
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 0);
        var inner = Indent(column, BarRoom - 12);
        inner.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(inner);

        _documentText = Text(string.Empty);
        _documentText.Name = "PropText";
        column.AddChild(Indent(_documentText, 12));
        _items = new VBoxContainer { Name = "Items", MouseFilter = MouseFilterEnum.Ignore };
        _items.AddThemeConstantOverride("separation", 8);
        column.AddChild(Indent(_items, 12));
    }

    /// <summary>Lays the slot's hand, or else its experiment, on the back of the paper. A hand already there stays as it is, but for its words.</summary>
    private void SetBack(HandPlay? play, PuzzleTryOut? experiment)
    {
        var before = _tryOut as HandView;
        (string Slot, PuzzleVersion Version, Locale Locale) laid = (_slotId, _session.Progress(_slotId).Version, SettingsService.Instance.CurrentLocale);
        if (play is not null && before?.Play == play && _laid == laid)
        {
            return;
        }

        if (_tryOut is not null)
        {
            _document.Body.RemoveChild(_tryOut);
            _tryOut.QueueFree();
        }

        var turned = false;
        var hand = HandView.Create(play);
        _tryOut = hand ?? TryOutView.Create(experiment);
        if (hand is not null)
        {
            hand.EasierTaken += TakeEasier;
            // The same hand once more, only in other words. (An offline case lays it out anew for every language.)
            if (before is not null && _laid is { } last && last with { Locale = laid.Locale } == laid)
            {
                hand.TakeOver(before);
                turned = before.Visible;
            }
        }

        _laid = laid;
        _paper.Visible = !turned;
        _document.CustomMinimumSize = new Vector2(hand is null ? DocumentWidth : HandWidth, CardHeight);
        _questionCard.CustomMinimumSize = new Vector2(hand is null ? QuestionWidth : TurnWidth, CardHeight);
        _turnRow.Visible = _tryOut is not null;
        if (_tryOut is not null)
        {
            _tryOut.Visible = turned;
            _tryOut.SizeFlagsVertical = SizeFlags.ExpandFill;
            _document.Body.AddChild(_tryOut);
            _document.Body.MoveChild(_tryOut, _turnRow.GetIndex());
            _turn.Text = turned ? PaperKey : OpenKey;
        }
    }

    /// <summary>The slot turns to its easier puzzle, still on the back; what the player has written stays in the box.</summary>
    private void TakeEasier()
    {
        if (_desk.TakeEasier(_slotId))
        {
            UiSounds.Swish();
            ShowPuzzle();
            TurnPaper();
        }
    }

    private void TurnPaper()
    {
        if (!_open || Peeking || _tryOut is null)
        {
            return;
        }

        _tryOut.Visible = _paper.Visible;
        _paper.Visible = !_tryOut.Visible;
        _turn.Text = _paper.Visible ? OpenKey : PaperKey;
        if (_tryOut.Visible)
        {
            _tryOut.FirstControl.GrabFocus();
        }
        else
        {
            Refit();
            FocusFirst();
        }
    }

    private void BuildQuestion()
    {
        _questionCard = new PaperCard { Name = "Question", CustomMinimumSize = new Vector2(QuestionWidth, CardHeight) };
        _cards.AddChild(_questionCard);
        var body = _questionCard.Body;

        var scroll = _questionScroll = InkScroll();
        var scrollBox = Indent(scroll, 22 - BarRoom);
        scrollBox.SizeFlagsVertical = SizeFlags.ExpandFill;
        body.AddChild(scrollBox);
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 0);
        var inner = Indent(column, BarRoom);
        inner.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(inner);

        _question = Text(string.Empty);
        _question.Name = "QuestionText";
        PanelType.Reading(_question, 2);
        column.AddChild(_question);
        column.AddChild(Spacer(28));

        var answerBlock = new VBoxContainer { Name = "AnswerBlock", MouseFilter = MouseFilterEnum.Ignore };
        answerBlock.AddThemeConstantOverride("separation", 10);
        _answerBlock = answerBlock;
        column.AddChild(answerBlock);
        answerBlock.AddChild(new Label { Text = "ui.puzzle.answer", ThemeTypeVariation = "SectionLabel", MouseFilter = MouseFilterEnum.Ignore });
        _answer = new TextEdit
        {
            Name = "Answer",
            CustomMinimumSize = new Vector2(0, MaxAnswerHeight),
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            ContextMenuEnabled = false,
            EmojiMenuEnabled = false,
            CaretBlink = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        answerBlock.AddChild(_answer);
        _answer.TextChanged += () =>
        {
            if (_answer.Editable)
            {
                _desk.SaveDraft(_slotId, _answer.Text);
            }
        };
        _answer.GuiInput += OnAnswerInput;
        column.AddChild(Spacer(22));

        _status = new VBoxContainer { Name = "Status", MouseFilter = MouseFilterEnum.Ignore };
        _status.AddThemeConstantOverride("separation", 12);
        column.AddChild(_status);
        column.AddChild(Spacer(12));

        body.AddChild(Spacer(14));
        var buttons = new HBoxContainer { Name = "Buttons" };
        body.AddChild(buttons);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        _putDown = new CardButton("ui.puzzle.put_down");
        _putDown.Pressed += Close;
        buttons.AddChild(_putDown);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _submit = new CardButton("ui.puzzle.submit");
        _submit.Pressed += Submit;
        buttons.AddChild(_submit);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        body.AddChild(Spacer(10));
    }

    /// <summary>The answer box takes the card field's look: ink on a faint wash, ruled in ink, crimson when focused.</summary>
    private void StyleAnswer(bool arabic)
    {
        foreach (var style in new[] { "normal", "focus", "read_only" })
        {
            _answer.AddThemeStyleboxOverride(style, UiTheme.Shared.GetStylebox(style, "CardField"));
        }

        var ink = UiTheme.Palette("ink");
        _answer.AddThemeColorOverride("font_color", ink);
        _answer.AddThemeColorOverride("font_readonly_color", ink with { A = 0.55f });
        _answer.AddThemeColorOverride("font_placeholder_color", ink with { A = 0.45f });
        _answer.AddThemeColorOverride("font_selected_color", ink);
        _answer.AddThemeColorOverride("selection_color", UiTheme.Palette("accent") with { A = 0.28f });
        _answer.AddThemeColorOverride("caret_color", UiTheme.Palette("accent"));
        _answer.AddThemeColorOverride("background_color", Colors.Transparent);
        _answer.AddThemeConstantOverride("caret_width", 2);
        _answer.AddThemeConstantOverride("line_spacing", arabic ? 2 : 6);
        _answer.AddThemeFontOverride("font", UiTheme.Shared.GetFont("font", "OptionLabel"));
        _answer.AddThemeFontSizeOverride("font_size", UiTheme.Shared.GetFontSize("font_size", "OptionLabel") + 2);
        // Arabic is written right to left from the first letter; otherwise the box follows what is typed.
        _answer.TextDirection = arabic ? TextDirection.Rtl : TextDirection.Auto;
        _answer.PlaceholderText = Tr("ui.puzzle.placeholder");
    }

    /// <summary>The document, the question and an empty answer box for the slot's current puzzle.</summary>
    private void ShowPuzzle()
    {
        Refit();
        var arabic = UiTheme.IsArabic;
        var puzzle = _session.CurrentPuzzle(_slotId);
        var version = _session.Progress(_slotId).Version;
        var remedial = version == PuzzleVersion.Remedial;
        var hand = _desk.Hand(_slotId);
        SetBack(hand, _experiments.FirstOrDefault(e => e.SlotId == _slotId && e.Version == version));
        SetTitle(remedial ? "ui.puzzle.remedial" : "ui.puzzle.title");

        _typed.Clear();
        _typed.Add(_documentText);
        _typedSize = MaxTypedSize;
        _answerHeight = MaxAnswerHeight;
        PanelType.Typed(_documentText, _typedSize);
        _documentText.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        _documentText.AddThemeConstantOverride("line_spacing", arabic ? 2 : 7);
        _documentText.Text = puzzle.PropText;
        FillItems(puzzle.Items, hand is not null);

        // With a hand in play the question is its turn: a new situation the cards never showed.
        _question.Text = hand?.Hand.Turn ?? puzzle.Question;
        StyleAnswer(arabic);
        _answerBlock.Visible = true;
        _answer.Editable = true;
        _answer.Text = _desk.Draft(_slotId);
        _answer.CustomMinimumSize = new Vector2(0, _answerHeight);
        _submit.Visible = true;
        SetSubmitEnabled(true);
        ClearStatus();
    }

    private void SetTitle(string key)
    {
        if (_title is not null && _titleKey == key)
        {
            return;
        }

        _title?.QueueFree();
        _titleKey = key;
        _title = new PanelTitleBand(key) { Name = "Title" };
        _questionCard.Body.AddChild(_title);
        _questionCard.Body.MoveChild(_title, 0);
    }

    /// <summary>
    /// The prop's items under a rule: lettered, to be put in order (Sequence); or the first half
    /// numbered and the second half lettered, to be paired (Match).
    /// </summary>
    private void FillItems(IReadOnlyList<string> items, bool hand)
    {
        foreach (var child in _items.GetChildren())
        {
            child.QueueFree();
        }

        if (items.Count == 0)
        {
            return;
        }

        _items.AddChild(Spacer(16));
        _items.AddChild(new ColorRect { Color = UiTheme.Palette("ink") with { A = 0.35f }, CustomMinimumSize = new Vector2(0, 2), MouseFilter = MouseFilterEnum.Ignore });
        var letters = Tr("ui.puzzle.letters").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        string Letter(int i) => i < letters.Length ? letters[i] : NumberFormat.Integer(i + 1, SettingsService.Instance.CurrentLocale);
        string Number(int i) => NumberFormat.Integer(i + 1, SettingsService.Instance.CurrentLocale);

        if (_type == PuzzleType.Match && items.Count >= 2)
        {
            _items.AddChild(Caption("ui.puzzle.items_match"));
            var half = items.Count / 2;
            var columns = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            columns.AddThemeConstantOverride("separation", 28);
            _items.AddChild(columns);
            columns.AddChild(ItemColumn(items.Take(half).ToList(), Number));
            columns.AddChild(ItemColumn(items.Skip(half).ToList(), Letter));
            return;
        }

        _items.AddChild(Caption(_type == PuzzleType.Sequence && !hand ? "ui.puzzle.items_sequence" : "ui.puzzle.items"));
        _items.AddChild(ItemColumn(items, Letter));
    }

    private static Label Caption(string key) => new()
    {
        Text = key,
        ThemeTypeVariation = "SectionLabel",
        MouseFilter = MouseFilterEnum.Ignore,
    };

    private VBoxContainer ItemColumn(IReadOnlyList<string> items, Func<int, string> mark)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 10);
        for (var i = 0; i < items.Count; i++)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 12);
            var markLabel = new Label
            {
                Text = mark(i),
                ThemeTypeVariation = "SectionLabel",
                AutoTranslateMode = AutoTranslateModeEnum.Disabled,
                CustomMinimumSize = new Vector2(30, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            row.AddChild(markLabel);
            var text = Text(items[i]);
            PanelType.Typed(text, _typedSize - 1);
            _typed.Add(text);
            text.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
            row.AddChild(text);
            column.AddChild(row);
        }

        return column;
    }

    private void FocusFirst()
    {
        if (!_open)
        {
            return;
        }

        if (_answerBlock.Visible && _answer.Editable)
        {
            _answer.GrabFocus();
            _answer.SetCaretLine(_answer.GetLineCount() - 1);
            _answer.SetCaretColumn(_answer.GetLine(_answer.GetLineCount() - 1).Length);
        }
        else
        {
            _putDown.GrabFocus();
        }
    }

    private void OnAnswerInput(InputEvent @event)
    {
        // Enter writes a new line; Ctrl+Enter submits.
        if (@event is InputEventKey { Pressed: true, Keycode: Key.Enter or Key.KpEnter, CtrlPressed: true })
        {
            _answer.AcceptEvent();
            Submit();
        }
    }

    private async void Submit()
    {
        if (!_open || !_submit.Visible || _submit.Disabled)
        {
            return;
        }

        var slotId = _slotId;
        var text = _answer.Text;
        _desk.SaveDraft(slotId, text);
        var pending = _desk.SubmitAsync(slotId, text);
        if (!pending.IsCompleted)
        {
            ShowThinking();
        }

        var result = await pending;
        if (!IsInstanceValid(this) || !_open || _slotId != slotId || result is null)
        {
            return;
        }

        // Judged answers and failures arrive through the desk's Settled; the rest are answered here.
        switch (result.Status)
        {
            case AnswerStatus.Blank:
                ShowError("ui.puzzle.blank");
                break;
            case AnswerStatus.TooLong:
                ShowError("ui.puzzle.too_long", NumberFormat.Integer(LearningEvaluator.MaxAnswerLength, SettingsService.Instance.CurrentLocale));
                break;
            case AnswerStatus.Busy:
                ShowThinking();
                break;
            case AnswerStatus.AlreadySolved:
                ShowSolved(live: false);
                break;
            case AnswerStatus.Closed:
                Close();
                break;
            default:
                break;
        }
    }

    private void OnSettled(string slotId, AnswerResult result)
    {
        if (_open && slotId == _slotId && _desk.TakeUnseen(slotId) is { } unseen)
        {
            Present(unseen);
        }
    }

    /// <summary>Shows a verdict (or a judge failure) that has come back for the open puzzle.</summary>
    private void Present(AnswerResult result)
    {
        switch (result)
        {
            case { Status: AnswerStatus.Judged, Verdict: { Kind: VerdictKind.Correct } }:
                ShowSolved(live: true);
                break;
            case { Status: AnswerStatus.Judged, Verdict: { } verdict }:
                // A misconception may have turned the card to the remedial puzzle.
                var onCards = _tryOut is OwnView { Visible: true };
                ShowPuzzle();
                ShowRetry(verdict);
                if (onCards && _tryOut is OwnView { Visible: false })
                {
                    // The panel is the only one to say what was missing, so its easier hand stays on top.
                    TurnPaper();
                }

                (_tryOut as HandView)?.AnswerFellShort();
                Callable.From(FocusFirst).CallDeferred();
                break;
            default:
                ShowPuzzle();
                ShowError("ui.puzzle.judge_failed");
                break;
        }
    }

    private void ClearStatus()
    {
        foreach (var child in _status.GetChildren())
        {
            _status.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void SetSubmitEnabled(bool enabled)
    {
        _submit.Disabled = !enabled;
        _submit.FocusMode = enabled ? FocusModeEnum.All : FocusModeEnum.None;
    }

    private void ShowThinking()
    {
        Refit();
        ClearStatus();
        _answer.Editable = false;
        SetSubmitEnabled(false);
        var row = new HBoxContainer { Name = "Thinking", MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 16);
        row.AddChild(new InkBlotSpinner { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        var label = new Label { Text = "ui.puzzle.thinking", MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        PanelType.Reading(label);
        label.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.78f });
        row.AddChild(label);
        _status.AddChild(row);
        if (_putDown.IsInsideTree())
        {
            _putDown.GrabFocus();
        }
    }

    private void ShowError(string key, string? argument = null)
    {
        Refit();
        ClearStatus();
        _answer.Editable = true;
        SetSubmitEnabled(true);
        var label = Text(argument is null ? Tr(key) : string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr(key), argument));
        label.Name = "Error";
        label.TextDirection = TextDirection.Inherited;
        PanelType.Reading(label);
        label.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
        _status.AddChild(label);
        Callable.From(FocusFirst).CallDeferred();
    }

    /// <summary>The judge's feedback, and its hint, if any, as a note written in the margin.</summary>
    private void ShowRetry(Verdict verdict)
    {
        Refit();
        ClearStatus();
        _status.AddChild(new Label { Text = "ui.puzzle.not_yet", ThemeTypeVariation = "SectionLabel", MouseFilter = MouseFilterEnum.Ignore });
        var feedback = Text(verdict.Feedback);
        feedback.Name = "Feedback";
        PanelType.Reading(feedback);
        _status.AddChild(feedback);
        if (!string.IsNullOrWhiteSpace(verdict.Hint))
        {
            _status.AddChild(Spacer(4));
            _status.AddChild(new HintNote(verdict.Hint) { Name = "Hint" });
        }
    }

    /// <summary>"Solved", painted, and the evidence the puzzle gave up. Live: just solved, so it puts itself down.</summary>
    private void ShowSolved(bool live)
    {
        // An answer just accepted: the object plays its right ending beside it, unless the answer showed its key to be wrong.
        if (live && _tryOut is HandView hand && _session.CurrentHand(_slotId) is not null)
        {
            _paper.Visible = false;
            hand.Visible = true;
            _turnRow.Visible = false;
            hand.PlayEnding();
        }
        else
        {
            SetBack(null, null);
        }

        Refit();
        ClearStatus();
        _answerBlock.Visible = false;
        _answer.Editable = false;
        _submit.Visible = false;
        var stamp = new BrushTag("ui.puzzle.solved", "PanelHeader", 1.3f) { Name = "Solved", SizeFlagsHorizontal = SizeFlags.ShrinkBegin, HugsText = true };
        _status.AddChild(stamp);
        _status.AddChild(Spacer(10));
        _status.AddChild(new Label { Text = "ui.puzzle.evidence", ThemeTypeVariation = "SectionLabel", MouseFilter = MouseFilterEnum.Ignore });
        var evidence = _session.Evidence.FirstOrDefault(e => e.SlotId == _slotId)?.Text ?? string.Empty;
        var text = Text(evidence);
        text.Name = "Evidence";
        PanelType.Typed(text, 23);
        text.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        _status.AddChild(text);
        Callable.From(() => _putDown.GrabFocus()).CallDeferred();

        if (!live)
        {
            return;
        }

        UiSounds.Stamp();
        if (!UiTheme.ReducedMotion)
        {
            stamp.Scale = new Vector2(1.15f, 1.15f);
            stamp.Modulate = new Color(1, 1, 1, 0);
            var land = stamp.CreateTween().SetParallel();
            land.TweenProperty(stamp, "scale", Vector2.One, 0.22).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            land.TweenProperty(stamp, "modulate:a", 1f, 0.12);
        }

        if (!DebugHoldSolved)
        {
            _autoClose = CreateTween();
            _autoClose.TweenInterval(SolvedHold);
            _autoClose.TweenCallback(Callable.From(Close));
        }
    }

    /// <summary>A hint written in the margin, on a pale slip tucked in at a slant and ruled in crimson at its start.</summary>
    private sealed partial class HintNote : PanelContainer
    {
        private readonly string _hint;

        public HintNote(string hint)
        {
            _hint = hint;
        }

        public HintNote()
            : this(string.Empty)
        {
        }

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var rtl = IsLayoutRtl();
            var slip = new StyleBoxFlat
            {
                // Card buff lightened toward cream: a fresh slip on the old card, in the palette's own colours.
                BgColor = UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), 0.55f),
                BorderColor = UiTheme.Palette("accent"),
                ContentMarginLeft = 26,
                ContentMarginRight = 26,
                ContentMarginTop = 14,
                ContentMarginBottom = 16,
                ShadowColor = UiTheme.Palette("shadow"),
                ShadowSize = 6,
                ShadowOffset = new Vector2(0, 3),
            };
            if (rtl)
            {
                slip.BorderWidthRight = 4;
            }
            else
            {
                slip.BorderWidthLeft = 4;
            }

            AddThemeStyleboxOverride("panel", slip);
            var text = new Label
            {
                Text = _hint,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                AutoTranslateMode = AutoTranslateModeEnum.Disabled,
                TextDirection = TextDirection.Auto,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            PanelType.Note(text);
            text.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.92f });
            AddChild(text);
            Resized += () =>
            {
                PivotOffset = Size / 2;
                Rotation = Mathf.DegToRad(rtl ? 0.8f : -0.8f);
            };
        }
    }
}
