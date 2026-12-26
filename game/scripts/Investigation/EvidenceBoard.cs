using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>Tab opens a private working surface. Only the accusation button talks to case logic.</summary>
public partial class EvidenceBoard : Control
{
    public const string ScenePath = "res://scenes/investigation/evidence_board.tscn";
    private enum Tool { None, Tie, Move, Contradict, Cut, Add }
    private sealed record Slip(string Id, string Caption, string Text, string? Portrait = null, bool Heard = false);

    private static readonly Color Ink = new("17110e");
    private static readonly Color Cream = new("efe4cb");
    private static readonly Color Buff = new("e6d6b2");
    private static readonly Color Red = new("9b1c1f");
    private const int Across = BoardLayout.Columns;
    private const int Down = 3;
    private const int Pitch = 356;
    private const int Step = 284;
    private const int Width = Across * Pitch;
    private const int Height = Down * Step;
    private static readonly Vector2 Page = new(1920, 1080);

    private readonly Dictionary<string, Slip> _cards = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PortraitStudio> _photos = new(StringComparer.Ordinal);
    private readonly List<string> _tray = [];
    private readonly List<(Rect2 Rect, Action Click)> _buttons = [];
    private InvestigationSession _session = null!;
    private Func<string, string> _nameOf = id => id;
    private IReadOnlyList<OverheardLine> _lines = [];
    private BoardLayout _layout = new();
    private Control _paper = null!;
    private Control _field = null!;
    private Control _threads = null!;
    private CardButton _back = null!;
    private CardButton _accuse = null!;
    private RichTextLabel _detail = null!;
    private Texture2D _stock = null!;
    private Texture2D _sheet = null!;
    private Texture2D _lamp = null!;
    private bool _rtl;
    private bool _pad;
    private int _cursor;
    private int _firstRow;
    private Tool _tool;
    private string? _source;
    private Vector2? _press;
    private Vector2? _pull;
    private bool _drag;
    private int _returnCell;
    private float _edgeTime;
    private int _stick;
    private string? _reading;
    private bool InTray => _tool == Tool.Add;
    private bool Header => _back.HasFocus() || _accuse.HasFocus();
    private int Rows => InTray ? Math.Max(Down, (_tray.Count + Across - 1) / Across) : _layout.Rows;
    private int Sign => _rtl ? -1 : 1;
    private string? Id(int cell) => InTray ? _tray.ElementAtOrDefault(cell)
        : _layout.At(cell) is { } id && _cards.ContainsKey(id) ? id : null;
    private string? Selected => Id(_cursor);
    private string Number(int n) => NumberFormat.Integer(n, UiTheme.Locale);
    private string Digits(string value) => _rtl ? string.Concat(value.Select(c => char.IsAsciiDigit(c) ? (char)('٠' + c - '0') : c)) : value;

    public bool IsOpen { get; private set; }
    public string? Note { get; private set; }
    public event Action? Closed;
    public event Action? AccuseRequested;
    public IReadOnlyList<BoardPin> Pins => _layout.Pins(true);
    public IReadOnlyList<BoardPin> ExtraPins => _layout.Pins(false);
    public IReadOnlyList<BoardLink> Links => _layout.Links;

    public void Attach(InvestigationSession session, Func<string, string> nameOf, IReadOnlyList<OverheardLine> lines)
    {
        _session = session;
        _nameOf = nameOf;
        _lines = lines;
        foreach (var id in session.Suspects)
        {
            _layout.Pin(BoardLayout.Person(id));
        }

        foreach (var entry in session.Evidence)
        {
            _layout.Pin(BoardLayout.Clue(entry.EvidenceId));
        }

        session.EvidenceFound += entry =>
        {
            _layout.Pin(BoardLayout.Clue(entry.EvidenceId));
            if (IsOpen)
            {
                ReadCards();
                Refresh();
            }
        };
    }

    public void RestorePins(SaveGame save)
    {
        var extras = InvestigationCast.Ids.Select(BoardLayout.Person)
            .Concat(Enumerable.Range(0, _lines.Count).Select(BoardLayout.Line));
        _layout = BoardLayout.Restore(_session.Evidence.Select(e => e.EvidenceId), extras, save.Pins, save.ExtraPins, save.Links);
        // Saves from before the strings hold no portraits; a new board starts with the suspects up.
        foreach (var id in _session.Suspects)
        {
            _layout.Pin(BoardLayout.Person(id));
        }
    }

    private void ReadCards()
    {
        _cards.Clear();
        foreach (var column in _session.Board())
        {
            foreach (var card in column.Cards)
            {
                var room = card.RoomId.Length > 0 ? Tr("ui.room." + card.RoomId) : string.Empty;
                var caption = card.Entry.IsScene
                    ? PanelKit.Format(this, "ui.board.scene", room).TrimEnd(' ', ',', '،', '，', '：')
                    : PanelKit.Format(this, "ui.board.slot", Number(card.SlotNumber), room);
                var id = BoardLayout.Clue(card.Entry.EvidenceId);
                _cards[id] = new Slip(id, caption, Digits(card.Entry.Text));
            }
        }

        foreach (var person in InvestigationCast.Ids)
        {
            var id = BoardLayout.Person(person);
            _cards[id] = new Slip(id, Tr("ui.board.person"), Tr(_nameOf(person)), person);
        }

        for (var i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            var id = BoardLayout.Line(i);
            var beat = CaseGenerationService.Instance.PrologueBeats.FirstOrDefault(b => b.SpeakerId == line.SpeakerId);
            var speaker = beat is not null && beat.SpeakerNameKey != line.SpeakerId ? Tr(beat.SpeakerNameKey) : Tr("ui.board.heard");
            _cards[id] = new Slip(id, speaker, Digits(line.Text), Heard: true);
        }
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(PanelKit.Dim());
        _stock = GD.Load<Texture2D>("res://ui/textures/card_stock_tile.png");
        _sheet = GD.Load<Texture2D>("res://ui/textures/paper_doc_tile.png");
        _lamp = Lamp();
        // Screen coordinates below are mirrored once, including the hit targets.
        _paper = new Control { Size = Page, LayoutDirection = LayoutDirectionEnum.Ltr };
        AddChild(_paper);
        Resized += Centre;
        Centre();
        _paper.Draw += DrawDesk;
        _field = new Control { Size = new Vector2(Width, Height), ClipContents = true, LayoutDirection = LayoutDirectionEnum.Ltr };
        _paper.AddChild(_field);
        _threads = new Control { Size = _field.Size, MouseFilter = MouseFilterEnum.Ignore };
        _threads.Draw += DrawThreads;
        _field.AddChild(_threads);
        _back = new CardButton("ui.common.back");
        _back.Pressed += Close;
        _paper.AddChild(_back);
        _accuse = new CardButton("ui.board.accuse");
        _accuse.Pressed += EmitAccuse;
        _paper.AddChild(_accuse);
        _detail = new RichTextLabel
        {
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            ScrollActive = true,
            MouseFilter = MouseFilterEnum.Stop,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _detail.AddThemeColorOverride("default_color", Ink);
        _paper.AddChild(_detail);
    }

    public override void _Notification(int what)
    {
        // The button may come up outside the window: let go of whatever is being dragged.
        if (what == NotificationApplicationFocusOut && IsOpen && _press is not null)
        {
            Cancel();
        }
    }

    private void Centre() => _paper.Position = ((Size - Page) / 2).Round();

    public void Open(string? noteKey = null)
    {
        _rtl = UiTheme.IsArabic;
        _tool = Tool.None;
        _pad = false;
        _source = null;
        _reading = null;
        _press = _pull = null;
        _cursor = _firstRow = _stick = 0;
        Note = noteKey is null ? null : Tr(noteKey);
        _field.Position = Box(22, 106, Width, Height).Position;
        foreach (var button in new[] { _back, _accuse })
        {
            button.LayoutDirection = Direction;
            button.ResetSize();
            var x = button == _back ? 26 : 1880 - button.Size.X;
            button.Position = Box(x, 50 - button.Size.Y / 2, button.Size.X, button.Size.Y).Position;
        }

        _accuse.Disabled = _session.AccusationMade;
        _detail.LayoutDirection = Direction;
        _detail.TextDirection = TextDirection.Auto;
        _detail.AddThemeFontOverride("normal_font", UiTheme.Shared.GetFont("font", "OptionLabel"));
        _detail.AddThemeFontSizeOverride("normal_font_size", _rtl ? 33 : 28);
        IsOpen = Visible = true;
        ReadCards();
        (_accuse.Disabled ? _back : _accuse).GrabFocus();
        Refresh();
        UiSounds.Swish();
    }

    public void Close(bool quiet)
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = Visible = false;
        _press = _pull = null;
        GetViewport().GuiReleaseFocus();
        if (!quiet)
        {
            Closed?.Invoke();
        }
    }

    public void Close() => Close(false);

    public void EmitAccuse()
    {
        if (!IsOpen || _accuse.Disabled)
        {
            return;
        }

        if (!_session.CanAccuse)
        {
            Note = Tr("ui.board.accuse_early");
            Refresh();
            return;
        }

        AccuseRequested?.Invoke();
    }

    // The debug driver mounts a separate board. These sample cards never enter an investigation save.
    internal void FillSample(bool many)
    {
        if (!OS.IsDebugBuild())
        {
            return;
        }

        _layout = new BoardLayout();
        Open();
        string[] evidence = ["earring", "salver_note", "cigarette_case", "blotter", "velvet_thread", "tura_report",
            "fumigation_register", "phone_message", "private_ledger", "moneylender_letter"];
        var samples = evidence.Select(id => "case.evidence." + id)
            .Concat(Enumerable.Range(1, 6).SelectMany(i => new[] { $"case.evidence.gamal-{i}", $"case.evidence.samir-{i}" }))
            .Concat(["prologue.g1.beat1", "prologue.g2.beat2", "prologue.g3.beat1"]).ToArray();
        for (var i = 0; i < (many ? samples.Length : 4); i++)
        {
            var index = i == 2 ? samples.Length - 1 : i == samples.Length - 1 ? 2 : i;
            var key = samples[index];
            var heard = key.StartsWith("prologue.", StringComparison.Ordinal);
            var id = BoardLayout.Clue(key);
            _cards[id] = new Slip(id, Tr(heard ? "ui.board.heard" : "ui.puzzle.evidence"), Digits(Tr(key)), Heard: heard);
            _layout.Pin(id);
        }

        var left = BoardLayout.Person("nawal");
        var right = BoardLayout.Person("samir");
        _layout.Pin(left);
        _layout.Pin(right);
        _layout.Move(left, 1);
        _layout.Move(right, 6);
        if (!many)
        {
            _layout.Move(_layout.At(2)!, 8);
            _layout.Move(_layout.At(4)!, 9);
        }

        void Join(int a, int b, bool cross = false) => _layout.Tie(_layout.At(a)!, _layout.At(b)!, cross);
        Join(0, 1);
        Join(1, 8);
        Join(3, 6);
        Join(6, 9, true);
        if (many)
        {
            Join(4, 8);
            Join(1, 5);
            Join(5, 10);
            Join(6, 11);
            Join(2, 7, true);
            Join(11, 15);
        }

        SelectCell(0);
    }

    internal Vector2 SamplePin(int cell) => _paper.Position + _field.Position + Pin(cell);

    private LayoutDirectionEnum Direction => _rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
    private Rect2 Box(float x, float y, float w, float h) => new(_rtl ? Page.X - x - w : x, y, w, h);

    private Vector2 Pin(int cell)
    {
        var x = ((cell % Across) + 0.5f) * Pitch + ((cell * 13 % 23) - 11);
        return new Vector2(_rtl ? Width - x : x, ((cell / Across - _firstRow) * Step) + 34 + (cell * 17 % 29));
    }

    private int CellAt(Vector2 point)
    {
        var x = Math.Clamp((int)(point.X / Pitch), 0, Across - 1);
        return (_firstRow + Math.Clamp((int)(point.Y / Step), 0, Down - 1)) * Across + (_rtl ? Across - 1 - x : x);
    }

    private void Refresh()
    {
        _firstRow = Math.Clamp(_firstRow, 0, Rows - Down);
        _cursor = Math.Clamp(_cursor, _firstRow * Across, (_firstRow + Down) * Across - 1);
        foreach (var child in _field.GetChildren())
        {
            if (child != _threads)
            {
                _field.RemoveChild(child);
                child.QueueFree();
            }
        }

        _tray.Clear();
        _tray.AddRange(_cards.Keys.Where(id => _layout.Cell(id) < 0));
        for (var cell = _firstRow * Across; cell < (_firstRow + Down) * Across; cell++)
        {
            if (Id(cell) is { } id)
            {
                Mount(_cards[id], cell);
            }
        }

        _field.MoveChild(_threads, -1);
        var detail = Note ?? ((Selected ?? _source) is { } key ? _cards[key].Text : InTray ? Tr("ui.board.choose")
            : Pins.Count == 0 ? Tr("ui.board.none_found") : Tr("ui.board.help"));
        if (detail != _reading)
        {
            _reading = detail;
            _detail.Text = detail;
            _detail.GetVScrollBar().Value = 0;
        }

        _detail.Size = new Vector2(376, 392);
        _detail.Position = Box(1496, 229, 376, 392).Position;
        _paper.QueueRedraw();
        _threads.QueueRedraw();
    }

    private void Print(string text, Rect2 box, int size, Color ink, bool painted = false)
    {
        var font = UiTheme.Shared.GetFont("font", painted ? "PanelHeader" : "OptionLabel");
        if (_rtl)
        {
            size += 4;
        }

        while (size > 19 && font.GetStringSize(text, fontSize: size).X > box.Size.X)
        {
            size--;
        }

        var baseline = box.Position + new Vector2(0, (box.Size.Y + font.GetAscent(size) - font.GetDescent(size)) / 2);
        _paper.DrawString(font, baseline, text, HorizontalAlignment.Center, box.Size.X, size, ink,
            direction: _rtl ? TextServer.Direction.Rtl : TextServer.Direction.Ltr);
    }

    private void Paint(Rect2 rect)
    {
        if (UiTheme.BrushTexture(BrushRole.Tag, _rtl) is { } brush)
        {
            _paper.DrawTextureRect(brush, rect, false);
        }
        else
        {
            _paper.DrawRect(rect, Red);
        }
    }

    private void DrawDesk()
    {
        _buttons.Clear();
        _paper.DrawRect(new Rect2(Vector2.Zero, Page), Ink);
        _paper.DrawTextureRect(_stock, new Rect2(0, 0, 1920, 98), true, Buff);
        Paint(Box(596, 2, 728, 94));
        Print(Tr("ui.board.title"), Box(668, 3, 584, 90), 44, Cream, true);

        var ground = new Rect2(_field.Position, _field.Size);
        DrawCloth(ground);
        var rail = Box(1460, 106, 438, Height);
        _paper.DrawRect(rail, Buff);
        _paper.DrawTextureRect(_sheet, rail, true, Cream);
        var slip = (Selected ?? _source) is { } id ? _cards[id] : null;
        var title = Note is not null ? Tr("ui.board.accuse") : slip?.Caption ?? Tr("ui.board.add");
        Print(title, Box(1478, 130, 402, 72), 29, Red, true);
        _paper.DrawRect(Box(1496, 212, 370, 4), Ink);
        if (_tool == Tool.None)
        {
            DrawTies();
        }
        else
        {
            Paint(Box(1476, 669, 400, 60));
            Print(Tr(ToolKey(_tool)), Box(1510, 669, 332, 60), 28, Cream, true);
        }

        var hint = _tool switch
        {
            Tool.None => "ui.board.help",
            Tool.Move => "ui.board.place",
            Tool.Add => "ui.board.choose",
            _ => "ui.board.target",
        };
        var font = UiTheme.Shared.GetFont("font", "OptionLabel");
        var help = Box(1490, 750, 378, 114);
        _paper.DrawMultilineString(font, help.Position + new Vector2(0, 26), Tr(hint), HorizontalAlignment.Center,
            help.Size.X, _rtl ? 27 : 23, 4, Ink, direction: _rtl ? TextServer.Direction.Rtl : TextServer.Direction.Ltr);
        DrawPager();
        DrawTools();
    }

    /// <summary>The numbers of the cards tied to the chosen one, on the same black tags the cards wear.</summary>
    private void DrawTies()
    {
        if (Selected is not { } id || InTray)
        {
            return;
        }

        var ties = Links.Where(l => l.From == id || l.To == id).ToArray();
        if (ties.Length == 0)
        {
            Print(Tr("ui.board.untied"), Box(1480, 660, 398, 51), 24, Red);
            return;
        }

        Print(Tr("ui.board.connections"), Box(1480, 630, 398, 42), 24, Red);
        const int Fits = 6;
        var shown = Math.Min(ties.Length, Fits);
        var more = ties.Length > Fits;
        var x = 1679 - (((shown + (more ? 1 : 0)) * 62) - 8) / 2f;
        for (var i = 0; i < shown; i++, x += 62)
        {
            var tag = Box(x, 680, 54, 38);
            _paper.DrawRect(tag, ties[i].Contradiction ? Red : Ink);
            var number = Number(_layout.Cell(ties[i].From == id ? ties[i].To : ties[i].From) + 1);
            Print((ties[i].Contradiction ? "×" : string.Empty) + number, tag, 22, Cream);
        }

        if (more)
        {
            Print("…", Box(x, 680, 54, 38), 24, Ink);
        }
    }

    /// <summary>Old baize in a dark wood frame, under the lamp: faded where papers hung, pricked by earlier pins.</summary>
    private void DrawCloth(Rect2 ground)
    {
        var wood = new Color("3b2214");
        _paper.DrawRect(ground.Grow(8), wood);
        _paper.DrawRect(ground, new Color("5d4a35"));
        _paper.DrawTextureRect(_stock, ground, true, new Color(0.60f, 0.47f, 0.35f, 0.85f));
        var random = new Random(1947);
        float Next(float from, float to) => from + ((to - from) * random.NextSingle());
        Vector2 Spot() => ground.Position + new Vector2(Next(24, ground.Size.X - 24), Next(24, ground.Size.Y - 24));
        for (var i = 0; i < 260; i++)
        {
            var at = Spot();
            var thread = i % 2 == 0 ? new Vector2(Next(20, 90), 0) : new Vector2(0, Next(20, 90));
            _paper.DrawLine(at, (at + thread).Min(ground.End), (i % 3 == 0 ? Cream : Ink) with { A = 0.07f }, 2);
        }

        foreach (var (x, y, w, h, turn) in new[] { (0.14f, 0.52f, 270f, 190f, -0.04f), (0.62f, 0.2f, 230f, 300f, 0.03f), (0.86f, 0.74f, 300f, 210f, -0.02f), (0.42f, 0.8f, 200f, 250f, 0.05f) })
        {
            _paper.DrawSetTransform(ground.Position + (ground.Size * new Vector2(x, y)), turn);
            _paper.DrawRect(new Rect2(-w / 2, -h / 2, w, h), Buff with { A = 0.09f });
            _paper.DrawRect(new Rect2(-w / 2, -h / 2, w, h), Ink with { A = 0.12f }, false, 3);
        }

        _paper.DrawSetTransform(Vector2.Zero);
        for (var i = 0; i < 70; i++)
        {
            var at = Spot();
            _paper.DrawCircle(at + Vector2.One, 3, Cream with { A = 0.14f }, antialiased: true);
            _paper.DrawCircle(at, 2.4f, Ink with { A = 0.6f }, antialiased: true);
        }

        _paper.DrawTextureRect(_lamp, ground, false);
        // The frame throws its shadow down onto the cloth; its lower lip catches the light.
        for (var i = 0; i < 9; i++)
        {
            _paper.DrawRect(new Rect2(ground.Position, new Vector2(ground.Size.X, 6 + (i * 4))), Ink with { A = 0.07f });
            _paper.DrawRect(new Rect2(ground.Position, new Vector2(5 + (i * 2), ground.Size.Y)), Ink with { A = 0.05f });
        }

        _paper.DrawRect(ground.Grow(4), wood.Lightened(0.09f), false, 7);
        _paper.DrawRect(ground.Grow(7), wood.Lightened(0.24f), false, 2);
        _paper.DrawRect(ground, Ink, false, 3);
        _paper.DrawLine(new Vector2(ground.Position.X, ground.End.Y + 2), ground.End + new Vector2(0, 2), Buff with { A = 0.35f }, 2);
    }

    private static GradientTexture2D Lamp() => new()
    {
        Width = 256,
        Height = 160,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(0.5f, 0.3f),
        FillTo = new Vector2(1.15f, 0.95f),
        Gradient = new Gradient
        {
            Offsets = [0, 0.45f, 1],
            Colors = [new Color(1, 0.86f, 0.6f, 0.2f), new Color(0.5f, 0.38f, 0.24f, 0.04f), Ink with { A = 0.62f }],
        },
    };

    private void DrawPager()
    {
        var range = PanelKit.Format(this, "ui.board.rows", Number(_firstRow + 1), Number(_firstRow + Down), Number(Rows));
        Print(range, Box(1545, 865, 268, 73), 23, Ink);
        foreach (var delta in new[] { -1, 1 })
        {
            var rect = Box(delta < 0 ? 1474 : 1813, 866, 71, 70);
            var enabled = delta < 0 ? _firstRow > 0 : _firstRow + Down < Rows;
            var mid = rect.GetCenter();
            var colour = enabled ? Red : Ink with { A = 0.25f };
            _paper.DrawPolyline([mid + new Vector2(-15, -8 * delta), mid + new Vector2(0, 8 * delta),
                mid + new Vector2(15, -8 * delta)], colour, 5, true);
            _buttons.Add((rect, () => Scroll(delta)));
        }
    }

    private static string ToolKey(Tool tool) => tool switch
    {
        Tool.Move => "ui.board.move",
        Tool.Contradict => "ui.board.contradict",
        Tool.Cut => "ui.board.cut",
        Tool.Add => "ui.board.add",
        _ => "ui.board.tie",
    };

    private void DrawTools()
    {
        var tools = new[] { Tool.Tie, Tool.Move, Tool.Contradict, Tool.Cut, Tool.Add };
        string[] keys = _pad ? ["A", "X", "Y", "RB", "LB"] : [Tr("ui.key.enter"), "M", "C", "Del", "P"];
        for (var i = 0; i < tools.Length; i++)
        {
            var tool = tools[i];
            var rect = Box(20 + i * 376, 976, 368, 86);
            var active = _tool == tool;
            var confirm = i == 0 && _tool != Tool.None;
            var cancel = i == 4 && _tool != Tool.None;
            var enabled = cancel || (tool == Tool.Add ? _tray.Count > 0 : Selected is not null || _tool == Tool.Move);
            var text = confirm ? "ui.board.confirm" : cancel ? "ui.board.cancel" : ToolKey(tool);
            var key = cancel ? (_pad ? "B" : Tr("ui.key.esc")) : keys[i];
            if (active && !cancel)
            {
                Paint(rect);
            }

            var colour = enabled ? Cream : Cream with { A = 0.4f };
            var cap = Box(40 + i * 376, 994, 68, 50);
            _paper.DrawRect(cap, colour);
            Print(key, cap, 23, Ink);
            Print(Tr(text), Box(121 + i * 376, 976, 252, 86), 26, colour, true);
            if (enabled)
            {
                void Click()
                {
                    if (cancel)
                    {
                        Cancel();
                    }
                    else if (confirm)
                    {
                        Confirm();
                    }
                    else
                    {
                        Begin(tool);
                    }
                }

                _buttons.Add((rect, Click));
            }
        }
    }

    private void Mount(Slip slip, int cell)
    {
        var photo = slip.Portrait is not null;
        var w = photo ? 254 : 310;
        var h = photo ? 224 : 205;
        var paper = new Control
        {
            Name = "Card_" + (slip.Id.StartsWith("clue:", StringComparison.Ordinal) ? slip.Id[5..] : slip.Id.Replace(':', '_')),
            MouseFilter = MouseFilterEnum.Ignore,
            LayoutDirection = LayoutDirectionEnum.Ltr,
            Size = new Vector2(w, h),
            PivotOffset = new Vector2(w / 2, 17),
            RotationDegrees = (((cell * 37 + 3) % 19) - 9) * 0.55f * Sign,
        };
        _field.AddChild(paper);
        // Set offsets only after parenting. Before that Godot uses the locale's global direction.
        paper.Position = Pin(cell) - paper.PivotOffset;
        paper.Draw += () =>
        {
            var rect = new Rect2(Vector2.Zero, paper.Size);
            paper.DrawRect(new Rect2(6, 10, w, h), Ink with { A = 0.45f });
            paper.DrawRect(rect.Grow(2), Ink with { A = 0.38f });
            paper.DrawRect(rect, Cream);
            paper.DrawTextureRect(photo ? _stock : _sheet, rect, true, photo || slip.Heard ? Buff : Cream);
            if (cell == _cursor || slip.Id == _source)
            {
                paper.DrawRect(rect.Grow(4), Red, false, 7);
                paper.DrawRect(rect.Grow(9), Cream, false, 3);
            }

            if (photo)
            {
                return;
            }

            var fold = new Vector2(_rtl ? 0 : w, h);
            paper.DrawColoredPolygon([fold, fold + new Vector2(-24 * Sign, 0), fold - new Vector2(0, 24)], Buff.Darkened(0.24f));
            paper.DrawLine(new Vector2(14, 69), new Vector2(w - 14, 69), Red with { A = 0.6f }, 2);
            if (slip.Heard)
            {
                for (var y = 106; y < h; y += 32)
                {
                    paper.DrawLine(new Vector2(12, y), new Vector2(w - 12, y), Ink with { A = 0.14f }, 1);
                }
            }
        };

        if (slip.Portrait is { } person)
        {
            if (!_photos.TryGetValue(person, out var studio))
            {
                studio = new PortraitStudio(person, new Vector2I(200, 254));
                AddChild(studio);
                _photos.Add(person, studio);
                studio.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
                // Let the studio find the head bone before freezing the final print.
                GetTree().CreateTimer(0.35).Timeout += () =>
                {
                    if (IsInstanceValid(studio))
                    {
                        studio.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
                    }
                };
            }

            var print = new TextureRect
            {
                Texture = studio.Texture,
                LayoutDirection = LayoutDirectionEnum.Ltr,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                Size = new Vector2(190, 158),
                Modulate = Cream,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            paper.AddChild(print);
            print.Position = new Vector2((w - print.Size.X) / 2, 10);
            Letter(paper, slip.Text, new Rect2(5, 170, w - 10, 50), 24, Ink, true);
        }
        else
        {
            Letter(paper, slip.Caption, new Rect2(10, 28, w - 20, 41), 21, Red, true);
            Letter(paper, slip.Text, new Rect2(16, 75, w - 32, 117), 23, Ink, false);
        }
    }

    private void Letter(Control parent, string text, Rect2 rect, int size, Color colour, bool heading)
    {
        var label = new Label
        {
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            Text = text,
            TextDirection = TextDirection.Auto,
            LayoutDirection = Direction,
            MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = heading ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            VerticalAlignment = heading ? VerticalAlignment.Center : VerticalAlignment.Top,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            AutowrapMode = heading ? TextServer.AutowrapMode.Off : TextServer.AutowrapMode.WordSmart,
            MaxLinesVisible = heading ? 1 : _rtl ? 3 : 4,
        };
        if (heading)
        {
            PanelType.Reading(label);
            var font = UiTheme.Shared.GetFont("font", "OptionLabel");
            size = _rtl ? size + 4 : size;
            while (size > 18 && font.GetStringSize(text, fontSize: size).X > rect.Size.X - 26)
            {
                size--;
            }

            label.AddThemeFontSizeOverride("font_size", size);
        }
        else
        {
            PanelType.Typed(label, size);
        }

        label.AddThemeColorOverride("font_color", colour);
        parent.AddChild(label);
        // Size first: a right-to-left label grows to the left, away from the place it was given.
        label.Size = rect.Size;
        label.Position = rect.Position;
    }

    private void DrawThreads()
    {
        if (!InTray)
        {
            foreach (var link in Links)
            {
                var a = _layout.Cell(link.From);
                var b = _layout.Cell(link.To);
                var selected = a == _cursor || b == _cursor;
                Cord(Pin(a), Pin(b), link.Contradiction, selected);
            }
        }

        if (_source is not null)
        {
            var end = _pull ?? Pin(_cursor);
            if (_tool == Tool.Move)
            {
                _threads.DrawRect(new Rect2(Pin(_cursor) - new Vector2(157, 19), new Vector2(314, 210)), Cream, false, 5);
            }
            else if (end != Pin(_layout.Cell(_source)))
            {
                Cord(Pin(_layout.Cell(_source)), end, _tool == Tool.Contradict, true);
                _threads.DrawCircle(end, 12, Cream, false, 3, true);
            }
        }

        for (var cell = _firstRow * Across; cell < (_firstRow + Down) * Across; cell++)
        {
            var at = Pin(cell);
            if (Id(cell) is null)
            {
                if (cell == _cursor)
                {
                    _threads.DrawRect(new Rect2(at - new Vector2(146, 14), new Vector2(292, 195)), Buff, false, 3);
                }

                continue;
            }

            _threads.DrawCircle(at + new Vector2(3, 6), 15, Ink with { A = 0.6f }, antialiased: true);
            _threads.DrawCircle(at, 16, Red.Darkened(0.45f), antialiased: true);
            _threads.DrawCircle(at - new Vector2(1, 2), 14, Red, antialiased: true);
            _threads.DrawCircle(at - new Vector2(5, 7), 4, Cream with { A = 0.8f }, antialiased: true);
            var mark = at + new Vector2(-70 * Sign, -4);
            _threads.DrawRect(new Rect2(mark - new Vector2(23, 17), new Vector2(46, 34)), Ink);
            var font = UiTheme.Shared.GetFont("font", "OptionLabel");
            _threads.DrawString(font, mark + new Vector2(-23, 8), Number(cell + 1), HorizontalAlignment.Center, 46, 22, Cream);
        }
    }

    private void Cord(Vector2 a, Vector2 b, bool crossed, bool selected)
    {
        var normal = (b - a).Normalized().Orthogonal();
        var sag = Mathf.Clamp(a.DistanceTo(b) * 0.055f, 15, 54);
        Vector2 Point(float t) => a.Lerp(b, t) + Vector2.Down * (4 * t * (1 - t) * sag);
        var points = new Vector2[25];
        for (var strand = crossed ? -1 : 0; strand <= 1; strand += 2)
        {
            for (var i = 0; i < points.Length; i++)
            {
                var t = i / 24f;
                points[i] = Point(t) + (normal * (strand * 6 * Mathf.Sin(t * Mathf.Pi)));
            }

            _threads.DrawPolyline(points, Ink with { A = 0.48f }, selected ? 9 : 6, true);
            _threads.DrawPolyline(points, Red, selected ? 6 : 4, true);
        }

        if (crossed)
        {
            var knot = Point(0.5f);
            _threads.DrawCircle(knot, 20, Ink, antialiased: true);
            foreach (var v in new[] { new Vector2(10, 10), new Vector2(-10, 10) })
            {
                _threads.DrawLine(knot - v, knot + v, Cream, 5, true);
            }
        }
    }

    private void SelectCell(int cell)
    {
        GetViewport().GuiReleaseFocus();
        Note = null;
        _cursor = Math.Clamp(cell, 0, Rows * Across - 1);
        _firstRow = Math.Clamp(_firstRow, _cursor / Across - Down + 1, _cursor / Across);
        Refresh();
    }

    private void Begin(Tool tool)
    {
        if (tool == Tool.Add)
        {
            if (_tray.Count == 0)
            {
                return;
            }

            _source = null;
            _returnCell = _cursor;
            _tool = tool;
            SelectCell(0);
        }
        else if (!InTray && Selected is { } id)
        {
            _source = id;
            _tool = tool;
            SelectCell(_cursor);
        }
    }

    private void Cancel()
    {
        var cell = InTray ? _returnCell : _source is null ? _cursor : _layout.Cell(_source);
        _tool = Tool.None;
        _press = _pull = null;
        _source = null;
        SelectCell(cell);
    }

    private void Confirm()
    {
        if (_tool == Tool.None)
        {
            Begin(Tool.Tie);
            return;
        }

        if (InTray && Selected is { } option)
        {
            _cursor = _layout.Pin(option);
        }
        else if (_source is { } source && _tool == Tool.Move)
        {
            _layout.Move(source, _cursor);
        }
        else if (_source is { } from && Selected is { } to)
        {
            switch (_tool)
            {
                case Tool.Tie:
                    _layout.Tie(from, to);
                    break;
                case Tool.Cut:
                    _layout.Cut(from, to);
                    break;
                case Tool.Contradict:
                    _layout.ToggleContradiction(from, to);
                    break;
            }
        }
        else
        {
            return;
        }

        _tool = Tool.None;
        _source = null;
        _press = _pull = null;
        SelectCell(_cursor);
    }

    private void Scroll(int delta)
    {
        var next = Math.Clamp(_firstRow + delta, 0, Rows - Down);
        if (next != _firstRow)
        {
            _firstRow = next;
            SelectCell(_cursor + delta * Across);
        }
    }

    private void Navigate(int dx, int dy)
    {
        dx *= Sign;
        if (Header && _tool == Tool.None)
        {
            if (dx != 0)
            {
                (dx < 0 || _accuse.Disabled ? _back : _accuse).GrabFocus();
                return;
            }

            SelectCell(_cursor);
            return;
        }

        if (dy < 0 && _cursor < Across && _tool == Tool.None)
        {
            (_cursor % Across < 2 || _accuse.Disabled ? _back : _accuse).GrabFocus();
            return;
        }

        var col = Math.Clamp(_cursor % Across + dx, 0, Across - 1);
        var row = Math.Clamp(_cursor / Across + dy, 0, Rows - 1);
        SelectCell(row * Across + col);
    }

    public override void _Input(InputEvent @event)
    {
        if (!IsOpen)
        {
            return;
        }

        if (@event is InputEventMouse mouse)
        {
            Pointer(mouse);
            return;
        }

        if (@event is InputEventJoypadMotion motion)
        {
            if (motion.Axis is JoyAxis.LeftX or JoyAxis.LeftY)
            {
                var axis = motion.Axis == JoyAxis.LeftX ? 1 : 2;
                if (Math.Abs(motion.AxisValue) < 0.3f && _stick == axis)
                {
                    _stick = 0;
                }
                else if (_stick == 0 && Math.Abs(motion.AxisValue) > 0.65f)
                {
                    _pad = true;
                    _stick = axis;
                    var step = Math.Sign(motion.AxisValue);
                    Navigate(axis == 1 ? step : 0, axis == 2 ? step : 0);
                    _paper.QueueRedraw();
                }

                GetViewport().SetInputAsHandled();
            }

            return;
        }

        if (!@event.IsPressed() || @event.IsEcho())
        {
            return;
        }

        _pad = @event is InputEventJoypadButton;
        _paper.QueueRedraw();
        var key = (@event as InputEventKey)?.Keycode;
        var pad = (@event as InputEventJoypadButton)?.ButtonIndex;
        if (key == Key.Tab || pad == JoyButton.Back)
        {
            Close();
        }
        else if (_press is not null && !@event.IsActionPressed("ui_cancel") && pad != JoyButton.B)
        {
            // The mouse holds a card or a string: only letting go or cancelling ends that.
        }
        else if (@event.IsActionPressed("ui_cancel") || pad == JoyButton.B)
        {
            if (_tool == Tool.None)
            {
                Close();
            }
            else
            {
                Cancel();
            }
        }
        else if (@event.IsActionPressed("ui_accept") || pad == JoyButton.A)
        {
            if (Header && _tool == Tool.None)
            {
                return;
            }

            Confirm();
        }
        else if (@event.IsActionPressed("ui_left") || pad == JoyButton.DpadLeft)
        {
            Navigate(-1, 0);
        }
        else if (@event.IsActionPressed("ui_right") || pad == JoyButton.DpadRight)
        {
            Navigate(1, 0);
        }
        else if (@event.IsActionPressed("ui_up") || pad == JoyButton.DpadUp)
        {
            Navigate(0, -1);
        }
        else if (@event.IsActionPressed("ui_down") || pad == JoyButton.DpadDown)
        {
            Navigate(0, 1);
        }
        else if (key == Key.M || pad == JoyButton.X)
        {
            Begin(Tool.Move);
        }
        else if (key == Key.C || pad == JoyButton.Y)
        {
            Begin(Tool.Contradict);
        }
        else if (key == Key.Delete || pad == JoyButton.RightShoulder)
        {
            Begin(Tool.Cut);
        }
        else if (key == Key.P || pad == JoyButton.LeftShoulder)
        {
            if (_tool == Tool.None)
            {
                Begin(Tool.Add);
            }
            else
            {
                Cancel();
            }
        }
        else if (key is Key.Pageup or Key.Pagedown)
        {
            _detail.GetVScrollBar().Value += key == Key.Pageup ? -260 : 260;
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        if (!IsOpen)
        {
            return;
        }

        if (_pad)
        {
            foreach (var device in Input.GetConnectedJoypads())
            {
                var amount = Input.GetJoyAxis(device, JoyAxis.RightY);
                if (Math.Abs(amount) > 0.3f)
                {
                    _detail.GetVScrollBar().Value += delta * 540 * amount;
                }
            }
        }

        if (_pull is not { } point || (point.Y > 24 && point.Y < Height - 24))
        {
            _edgeTime = 0;
        }
        else if ((_edgeTime += (float)delta) > 0.45f)
        {
            Scroll(point.Y < 24 ? -1 : 1);
            _edgeTime = 0;
        }
    }

    private void Pointer(InputEventMouse mouse)
    {
        var local = mouse.Position - _paper.Position;
        var point = local - _field.Position;
        var inside = new Rect2(Vector2.Zero, _field.Size).HasPoint(point);
        var cell = CellAt(point);
        if (mouse is InputEventMouseMotion && _press is { } start)
        {
            if (!_drag && start.DistanceTo(point) > 8)
            {
                _drag = true;
                Begin(Tool.Move);
            }

            if (_drag)
            {
                _pull = point;
                if (_cursor != cell)
                {
                    SelectCell(cell);
                }

                _threads.QueueRedraw();
            }
        }
        else if (mouse is InputEventMouseButton button)
        {
            _pad = false;
            _paper.QueueRedraw();
            if (button.ButtonIndex == MouseButton.Right && button.Pressed)
            {
                Cancel();
            }
            else if (button.ButtonIndex == MouseButton.Left && !button.Pressed && _press is not null)
            {
                _press = _pull = null;
                if (_drag && inside && (_tool == Tool.Move || Id(cell) is not null))
                {
                    SelectCell(cell);
                    Confirm();
                }
                else if (_drag)
                {
                    Cancel();
                }
            }
            else if (button.Pressed && button.ButtonIndex == MouseButton.Left)
            {
                if (!inside)
                {
                    var click = _buttons.FirstOrDefault(b => b.Rect.HasPoint(local)).Click;
                    if (click is null)
                    {
                        return;
                    }

                    click();
                }
                else
                {
                    SelectCell(cell);
                    if (_tool != Tool.None)
                    {
                        Confirm();
                    }
                    else if (Selected is not null)
                    {
                        _press = point;
                        _drag = point.DistanceTo(Pin(cell)) <= 31;
                        if (_drag)
                        {
                            Begin(Tool.Tie);
                            _pull = point;
                        }
                    }
                }
            }
            else if (inside && button.Pressed && button.ButtonIndex is MouseButton.WheelDown or MouseButton.WheelUp)
            {
                Scroll(button.ButtonIndex == MouseButton.WheelDown ? 1 : -1);
            }
            else
            {
                return;
            }
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }
}
