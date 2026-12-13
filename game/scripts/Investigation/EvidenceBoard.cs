using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Save;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The evidence board (Tab), laid over the dimmed house: a buff board with a column for each
/// suspect and one for the rest, and every piece of evidence found pinned under the person it
/// points at, on a pale slip naming the puzzle it came from. A piece explained away by another is
/// struck through in crimson. "Accuse…" sits on the board; Esc, Tab, the pad's Back or the Back
/// button takes it down. Each column takes focus (left and right) and scrolls on up and down or
/// the right stick. The prototype only pins: pieces can't be linked yet. Mirrors for Arabic.
/// </summary>
public partial class EvidenceBoard : Control
{
    public const string ScenePath = "res://scenes/investigation/evidence_board.tscn";

    private const float BoardWidth = 1640f;
    private const float BoardHeight = 860f;

    private readonly List<BoardPin> _pins = [];
    private InvestigationSession _session = null!;
    private Func<string, string> _nameOf = id => id;
    private Tween? _fade;
    private bool _open;
    private PaperCard _board = null!;
    private Label _none = null!;
    private Label _note = null!;
    private HBoxContainer _columns = null!;
    private CardButton _back = null!;
    private CardButton _accuse = null!;
    private InputHints _hints = null!;

    /// <summary>The board was taken down.</summary>
    public event Action? Closed;

    /// <summary>The player chose to accuse: the board makes way for the accusation.</summary>
    public event Action? AccuseRequested;

    public bool IsOpen => _open;

    /// <summary>
    /// Every piece of evidence found, pinned where it went up: its column (the suspect's, in the board's order) and
    /// its place down that column. The board pins each piece as it is found; a save keeps the pins.
    /// </summary>
    public IReadOnlyList<BoardPin> Pins
    {
        get
        {
            SyncPins();
            return _pins.ToList().AsReadOnly();
        }
    }

    /// <summary>Puts back the pins of a save. A pin on evidence not found is dropped; evidence with no pin is pinned anew.</summary>
    public void RestorePins(IReadOnlyList<BoardPin> pins)
    {
        ArgumentNullException.ThrowIfNull(pins);
        _pins.Clear();
        var found = _session?.Evidence.Select(e => e.EvidenceId).ToHashSet(StringComparer.Ordinal) ?? [];
        foreach (var pin in pins)
        {
            if (found.Contains(pin.EvidenceId) && _pins.All(p => p.EvidenceId != pin.EvidenceId))
            {
                _pins.Add(pin);
            }
        }

        SyncPins();
    }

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
        _board = new PaperCard { Name = "Board", CustomMinimumSize = new Vector2(BoardWidth, BoardHeight) };
        centre.AddChild(_board);
        var body = _board.Body;
        body.AddChild(new PanelTitleBand("ui.board.title") { Name = "Title" });

        _none = PanelKit.Text("ui.board.none_found", translate: true);
        _none.Name = "NoneFound";
        PanelType.Reading(_none);
        _none.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.7f });
        body.AddChild(PanelKit.Indent(_none, 30));
        _note = PanelKit.Text(string.Empty);
        _note.Name = "Note";
        _note.TextDirection = TextDirection.Inherited;
        PanelType.Reading(_note);
        _note.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
        body.AddChild(PanelKit.Indent(_note, 30));

        _columns = new HBoxContainer { Name = "Columns", SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        _columns.AddThemeConstantOverride("separation", 0);
        body.AddChild(PanelKit.Indent(_columns, 18));
        ((Control)_columns.GetParent()).SizeFlagsVertical = SizeFlags.ExpandFill;

        body.AddChild(PanelKit.Spacer(12));
        var buttons = new HBoxContainer { Name = "Buttons" };
        body.AddChild(buttons);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        _back = new CardButton("ui.common.back");
        _back.Pressed += Close;
        buttons.AddChild(_back);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _accuse = new CardButton("ui.board.accuse");
        _accuse.Pressed += PressAccuse;
        buttons.AddChild(_accuse);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        body.AddChild(PanelKit.Spacer(10));

        _hints = PanelKit.Hints(this);
    }

    /// <summary>Connects the board to the session. <paramref name="nameOf"/> gives a person's name (a key or text).</summary>
    public void Attach(InvestigationSession session, Func<string, string> nameOf)
    {
        _session = session;
        _nameOf = nameOf;
        _session.EvidenceFound += _ =>
        {
            SyncPins();
            Refresh();
        };
    }

    /// <summary>Puts the board up, with everything found so far pinned, and <paramref name="noteKey"/>'s line under its title if given.</summary>
    public void Open(string? noteKey = null)
    {
        _note.Text = noteKey is null ? string.Empty : Tr(noteKey);
        _note.Visible = noteKey is not null;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var direction = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        _board.LayoutDirection = direction;
        _hints.LayoutDirection = direction;
        _open = true;
        Visible = true;
        _fade?.Kill();
        Modulate = new Color(1, 1, 1, 0);
        _fade = CreateTween();
        _fade.TweenProperty(this, "modulate:a", 1f, 0.18).SetTrans(Tween.TransitionType.Sine);
        UiSounds.Swish();
        Refresh();
        _accuse.Disabled = _session.AccusationMade;
        Callable.From(() =>
        {
            if (_open)
            {
                (_accuse.Disabled ? _back : _accuse).GrabFocus();
            }
        }).CallDeferred();
    }

    /// <summary>Takes the board down. <paramref name="quiet"/>: another panel takes its place, so no <see cref="Closed"/>.</summary>
    public void Close(bool quiet)
    {
        if (!_open)
        {
            return;
        }

        _open = false;
        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(this, "modulate:a", 0f, 0.12);
        _fade.TweenCallback(Callable.From(() => Visible = false));
        GetViewport().GuiReleaseFocus();
        if (!quiet)
        {
            Closed?.Invoke();
        }
    }

    public void Close() => Close(quiet: false);

    /// <summary>The crimson line under the board's title, when it shows.</summary>
    public string? Note => _note.Visible ? _note.Text : null;

    /// <summary>TEST TOOL: presses Accuse, as the player would.</summary>
    public void EmitAccuse()
    {
        if (_open && !_accuse.Disabled)
        {
            PressAccuse();
        }
    }

    /// <summary>
    /// Accuse opens the accusation, unless an offline case does not have enough evidence yet
    /// (<see cref="InvestigationSession.CanAccuse"/>): then the board says what is missing, and nothing is used up.
    /// </summary>
    private void PressAccuse()
    {
        if (!_session.CanAccuse)
        {
            _note.Text = Tr("ui.board.accuse_early");
            _note.Visible = true;
            GD.Print("[board] Accuse pressed too early: the evidence does not allow it yet");
            return;
        }

        AccuseRequested?.Invoke();
    }

    public override void _Input(InputEvent @event)
    {
        if (!_open)
        {
            return;
        }

        if (@event.IsActionPressed("ui_cancel")
            || @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Tab }
            || @event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Back })
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
    }

    private void Refresh()
    {
        if (_session is null || !_open)
        {
            return;
        }

        foreach (var child in _columns.GetChildren())
        {
            _columns.RemoveChild(child);
            child.QueueFree();
        }

        var board = _session.Board();
        _none.Visible = board.All(c => c.Cards.Count == 0);
        for (var i = 0; i < board.Count; i++)
        {
            if (i > 0)
            {
                _columns.AddChild(new ColorRect
                {
                    Color = UiTheme.Palette("ink") with { A = 0.22f },
                    CustomMinimumSize = new Vector2(2, 0),
                    MouseFilter = MouseFilterEnum.Ignore,
                });
            }

            _columns.AddChild(Column(board[i]));
        }

        Callable.From(LinkFocus).CallDeferred();
    }

    /// <summary>Drops pins on evidence no longer found and pins each new piece where the board puts it.</summary>
    private void SyncPins()
    {
        if (_session is null)
        {
            return;
        }

        var board = _session.Board();
        var found = board.SelectMany(c => c.Cards).Select(c => c.Entry.EvidenceId).ToHashSet(StringComparer.Ordinal);
        _pins.RemoveAll(p => !found.Contains(p.EvidenceId));
        for (var column = 0; column < board.Count; column++)
        {
            for (var row = 0; row < board[column].Cards.Count; row++)
            {
                var id = board[column].Cards[row].Entry.EvidenceId;
                if (_pins.All(p => p.EvidenceId != id))
                {
                    _pins.Add(new BoardPin(id, column, row));
                }
            }
        }
    }

    /// <summary>
    /// Left and right step through the columns in reading order (mirrored for Arabic) and stop at
    /// the last; down leaves a column for the buttons, and up from a button returns to the column
    /// above it.
    /// </summary>
    private void LinkFocus()
    {
        if (!IsInstanceValid(_columns))
        {
            return;
        }

        var scrolls = _columns.FindChildren("Scroll_*", nameof(ScrollContainer), recursive: true, owned: false).OfType<KeyScroll>().ToList();
        if (scrolls.Count == 0)
        {
            return;
        }

        var rtl = IsLayoutRtl();
        for (var i = 0; i < scrolls.Count; i++)
        {
            var next = scrolls[Math.Min(i + 1, scrolls.Count - 1)].GetPath();
            var previous = scrolls[Math.Max(i - 1, 0)].GetPath();
            scrolls[i].FocusNeighborRight = rtl ? previous : next;
            scrolls[i].FocusNeighborLeft = rtl ? next : previous;
            scrolls[i].FocusNeighborBottom = (i < scrolls.Count / 2 || _accuse.Disabled ? _back : _accuse).GetPath();
        }

        _back.FocusNeighborTop = scrolls[0].GetPath();
        _accuse.FocusNeighborTop = scrolls[^1].GetPath();
    }

    private Control Column(BoardColumn column)
    {
        var box = new VBoxContainer
        {
            Name = "Column_" + (column.SuspectId ?? "other"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1f,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        box.AddThemeConstantOverride("separation", 10);
        var heading = PanelKit.Section(column.SuspectId is { } id ? _nameOf(id) : "ui.board.other");
        heading.AddThemeFontSizeOverride("font_size", heading.GetThemeFontSize("font_size", "SectionLabel") + 4);
        heading.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(heading);

        var scroll = PanelKit.InkScroll();
        scroll.Name = "Scroll_" + (column.SuspectId ?? "other");
        var scrollBox = PanelKit.Indent(scroll, 16);
        scrollBox.SizeFlagsVertical = SizeFlags.ExpandFill;
        box.AddChild(scrollBox);
        scrollBox.AddChild(PanelKit.Overlay(scroll, null, 0, 0));
        var cards = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        cards.AddThemeConstantOverride("separation", 22);
        scroll.AddChild(PanelKit.Indent(cards, 10));
        ((Control)cards.GetParent()).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cards.AddChild(PanelKit.Spacer(6));

        if (column.Cards.Count == 0)
        {
            var empty = PanelKit.Text("ui.board.empty", translate: true);
            PanelType.Reading(empty, -2);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.5f });
            cards.AddChild(empty);
        }

        for (var i = 0; i < column.Cards.Count; i++)
        {
            cards.AddChild(new PinnedCard(column.Cards[i], SlotName(column.Cards[i]), i));
        }

        cards.AddChild(PanelKit.Spacer(8));
        return box;
    }

    /// <summary>"Puzzle 2, library": the puzzle's number in the player's digits, and its room; for scene evidence, where it lay.</summary>
    private string SlotName(BoardCard card)
    {
        if (card.Entry.IsScene)
        {
            // "Found at the scene, office": no puzzle, only where it lay.
            var where = card.RoomId.Length > 0 ? Tr("ui.room." + card.RoomId) : string.Empty;
            return PanelKit.Format(this, "ui.board.scene", where).TrimEnd(' ', ',', '،');
        }

        var number = NumberFormat.Integer(card.SlotNumber, SettingsService.Instance.CurrentLocale);
        var room = card.RoomId.Length > 0 ? Tr("ui.room." + card.RoomId) : string.Empty;
        return PanelKit.Format(this, "ui.board.slot", number, room);
    }

    /// <summary>
    /// A piece of evidence on a pale slip pinned to the board, a little askew: the puzzle it came
    /// from over its typed text. Struck through in crimson when explained away.
    /// </summary>
    private sealed partial class PinnedCard : PanelContainer
    {
        private readonly BoardCard _card;
        private readonly string _slot;
        private readonly int _index;

        public PinnedCard(BoardCard card, string slot, int index)
        {
            _card = card;
            _slot = slot;
            _index = index;
            Name = "Card_" + card.Entry.EvidenceId;
        }

        public PinnedCard()
            : this(new BoardCard(new EvidenceEntry(string.Empty, string.Empty, null, null, string.Empty), 0, string.Empty, false, null), string.Empty, 0)
        {
        }

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var slip = PanelKit.Slip(20, 14);
            slip.ContentMarginTop = 24;
            AddThemeStyleboxOverride("panel", slip);
            var arabic = UiTheme.IsArabic;
            var ink = UiTheme.Palette("ink");

            var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            column.AddThemeConstantOverride("separation", 6);
            AddChild(column);
            var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            header.AddThemeConstantOverride("separation", 12);
            column.AddChild(header);
            var slot = new Label { Text = _slot, AutoTranslateMode = AutoTranslateModeEnum.Disabled, MouseFilter = MouseFilterEnum.Ignore };
            PanelType.Reading(slot, -6);
            slot.AddThemeColorOverride("font_color", ink with { A = 0.62f });
            header.AddChild(slot);
            header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
            if (_card.Cleared)
            {
                var cleared = PanelKit.Section("ui.board.cleared");
                cleared.Name = "Cleared";
                cleared.AddThemeFontSizeOverride("font_size", cleared.GetThemeFontSize("font_size", "SectionLabel") - 4);
                cleared.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
                header.AddChild(cleared);
            }

            var text = new StruckLabel(_card.Cleared)
            {
                Name = "Text",
                Text = _card.Entry.Text,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                AutoTranslateMode = AutoTranslateModeEnum.Disabled,
                TextDirection = TextDirection.Auto,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            PanelType.Typed(text, arabic, 18);
            text.AddThemeConstantOverride("line_spacing", arabic ? 0 : 3);
            text.AddThemeColorOverride("font_color", _card.Cleared ? ink with { A = 0.6f } : ink);
            column.AddChild(text);

            var rtl = IsLayoutRtl();
            var tilt = (_index % 2 == 0 ? -0.5f : 0.6f) * (rtl ? -1 : 1);
            Resized += () =>
            {
                PivotOffset = new Vector2(Size.X / 2, 0);
                Rotation = Mathf.DegToRad(tilt);
            };
        }

        public override void _Draw()
        {
            // A crimson drawing pin, top centre, with its glint and its shadow.
            var at = new Vector2(Size.X / 2, 12);
            var accent = UiTheme.Palette("accent");
            DrawCircle(at + new Vector2(2, 3), 8.5f, UiTheme.Palette("shadow"));
            DrawCircle(at, 8.5f, accent);
            DrawCircle(at, 4.5f, accent.Darkened(0.35f));
            DrawCircle(at + new Vector2(-2.6f, -2.6f), 2.2f, UiTheme.Palette("text") with { A = 0.55f });
        }
    }

    /// <summary>
    /// A label struck through, line by line, with a crimson pen: each wrapped line is measured
    /// as the label sets it, and the stroke runs its length from the start of the line.
    /// </summary>
    private sealed partial class StruckLabel : Label
    {
        private readonly bool _struck;

        public StruckLabel(bool struck)
        {
            _struck = struck;
        }

        public StruckLabel()
            : this(false)
        {
        }

        public override void _Ready()
        {
            if (_struck)
            {
                Resized += QueueRedraw;
            }
        }

        public override void _Draw()
        {
            if (!_struck || Size.X <= 0)
            {
                return;
            }

            var font = GetThemeFont("font");
            var size = GetThemeFontSize("font_size");
            var paragraph = new TextParagraph
            {
                Width = Size.X,
                BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive,
            };
            paragraph.AddString(Text, font, size);
            var rtl = Text.Any(c => c is >= '؀' and <= 'ۿ');
            var lineHeight = font.GetHeight(size) + GetThemeConstant("line_spacing");
            var accent = UiTheme.Palette("accent");
            var lines = paragraph.GetLineCount();
            for (var i = 0; i < lines; i++)
            {
                var width = paragraph.GetLineWidth(i);
                var y = (i * lineHeight) + (font.GetAscent(size) * 0.62f);
                var from = rtl ? Size.X : 0f;
                var to = rtl ? Size.X - width : width;
                // Two passes of a hurried pen, not quite level.
                DrawLine(new Vector2(from, y + 1.2f), new Vector2(to, y - 1f), accent, 2.6f, antialiased: true);
                DrawLine(new Vector2(from, y + 2.4f), new Vector2(to, y + 0.6f), accent with { A = 0.55f }, 1.4f, antialiased: true);
            }

            paragraph.Dispose();
        }
    }
}
