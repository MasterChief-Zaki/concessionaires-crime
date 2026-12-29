using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>What stands on the report's two pages, and what opens on the second.</summary>
public partial class ReportSheet
{
    private const int Frame = 3;
    private const int Line = 2;
    private const float NumberWidth = 48f;
    private const float HowWidth = 226f;
    private const int TopMargin = 26;
    private const float MarkWidth = 270f;

    /// <summary>How far a heading in Ruq'ah may reach over its line.</summary>
    private const float RuqaaReach = 11f;

    /// <summary>How many times a page can give up lines (<see cref="Tighten"/>).</summary>
    private const int Tightest = 4;

    private readonly List<MarginContainer> _pages = [];
    private readonly List<Action<int>>[] _tight = [[], []];
    private readonly List<ReportHit> _ideaRows = [];
    private readonly List<ReportHit> _facing = [];
    private int[] _tightness = [0, 0];
    private ReportContent? _content;
    private VBoxContainer _facingPage = null!;
    private Control? _page;
    private CardButton? _close;
    private KeyScroll? _scroll;
    private ReportHit? _origin;

    private static Color Ink => UiTheme.Palette("ink");

    private static Color Soft => UiTheme.Palette("ink") with { A = 0.72f };

    private static Color Red => UiTheme.Palette("accent");

    private static Color Shade => UiTheme.Palette("ink") with { A = 0.08f };

    /// <summary>The page is open, over the second page.</summary>
    public bool IsOpen => _page is not null;

    private static string Number(int n) => NumberFormat.Integer(n, UiTheme.Locale);

    private static float Margin(float width) => Mathf.Clamp(Mathf.Round(width * 0.029f), 34f, 52f);

    private string Said(string key, params object[] parts) => PanelKit.Format(this, key, parts);

    private string NameOf(string id) => _closed.Names.TryGetValue(id, out var key) ? Tr(key) : id;

    private void BuildPages(ReportContent? content)
    {
        _content = content;
        _pages.Clear();
        _ideaRows.Clear();
        _facing.Clear();
        _tight[0].Clear();
        _tight[1].Clear();
        var first = Page("Ideas");
        var second = Page("Facing");
        FillHead(first);
        _facingPage = second;
        if (content is null)
        {
            // Nothing is known of the answers: what the ideas are, and no word on how it went.
            var recap = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            recap.AddThemeConstantOverride("separation", 0);
            TopicRecap.Fill(recap, string.Empty, _closed.Debrief);
            second.AddChild(Scrolling(recap));
            return;
        }

        FillTable(first, content);
        FillCorrections(second, content);
        Divide(second);
        FillDetective(second, content);
        Divide(second);
        FillAgain(second, content);
        second.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 2f, MouseFilter = MouseFilterEnum.Ignore });
    }

    private VBoxContainer Page(string name)
    {
        var margin = new MarginContainer { Name = name, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        _spread.AddChild(margin);
        _pages.Add(margin);
        var column = Column();
        margin.AddChild(column);
        return column;
    }

    private void SetMargins(float width)
    {
        var side = (int)Margin(width);
        foreach (var page in _pages)
        {
            page.AddThemeConstantOverride("margin_left", side);
            page.AddThemeConstantOverride("margin_right", side);
            page.AddThemeConstantOverride("margin_top", TopMargin);
            page.AddThemeConstantOverride("margin_bottom", _face == SheetFace.Book ? 4 : 22);
        }
    }

    private void Tighten()
    {
        for (var i = 0; i < _tight.Length; i++)
        {
            foreach (var fit in _tight[i])
            {
                fit(_tightness[i]);
            }
        }
    }

    /// <summary>The title on its brush, whose certificate it is and of what, and the mark in its box.</summary>
    private void FillHead(VBoxContainer page)
    {
        var tag = new BrushTag("ui.report.title", "PanelHeader", UiTheme.IsArabic ? 1.05f : 1.03f) { Name = "Title", SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        page.AddChild(Overhung(tag, 24));
        _writing.Add(10, ratio => tag.Brush!.ShowTo(ratio));
        _writing.Words(tag.GetNode<Label>("Text"));
        page.AddChild(PanelKit.Spacer(6));

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 24);
        page.AddChild(head);
        var lines = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkEnd, MouseFilter = MouseFilterEnum.Ignore };
        lines.AddThemeConstantOverride("h_separation", 14);
        lines.AddThemeConstantOverride("v_separation", 6);
        head.AddChild(lines);
        FillIn(lines, "ui.report.name", _closed.InvestigatorName);
        FillIn(lines, "ui.report.topic", _closed.Topic);
        page.AddChild(Yielding(16, 8));
        _tight[0].Add(step => _pages[0].AddThemeConstantOverride("margin_top", step < 2 ? TopMargin : TopMargin / 2));
        if (_content is not { } content)
        {
            return;
        }

        var box = Box(Frame, null, 14, 8);
        box.CustomMinimumSize = new Vector2(MarkWidth, 0);
        box.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        head.AddChild(_writing.Rule(box));
        var column = Column();
        column.AddThemeConstantOverride("separation", 2);
        box.AddChild(column);
        var caption = ReportType.Short(Tr("ui.report.mark"), ReportRole.Reading, Soft);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_writing.Words(caption));
        var mark = ReportType.Short(Tr("ui.report.mark." + content.Mark switch
        {
            LearningMark.Excellent => "excellent",
            LearningMark.VeryGood => "very_good",
            LearningMark.Good => "good",
            LearningMark.GoodStart => "good_start",
            _ => "open",
        }), ReportRole.Mark, Red);
        mark.Name = "Mark";
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(mark);
        _mark = mark;
    }

    /// <summary>A gap on the first page that narrows when the page is full.</summary>
    private Control Yielding(int height, int least)
    {
        var gap = PanelKit.Spacer(height);
        _tight[0].Add(step => gap.CustomMinimumSize = new Vector2(0, step < 2 ? height : least));
        return gap;
    }

    private void FillIn(GridContainer lines, string key, string value)
    {
        var word = ReportType.Short(Tr(key), ReportRole.Reading, Soft);
        word.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        lines.AddChild(_writing.Words(word));
        var column = Column();
        column.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var dots = _writing.Rule(new ReportDots());
        column.AddChild(_writing.Words(ReportType.Line(value, ReportRole.Field, Ink, own: true, lines: 2)));
        column.AddChild(dots);
        lines.AddChild(column);
    }

    /// <summary>Every idea with the player's own sentence for it and how it went, the counts under them, and what the mark counts.</summary>
    private void FillTable(VBoxContainer page, ReportContent content)
    {
        var table = Table();
        table.SizeFlagsVertical = SizeFlags.ExpandFill;
        page.AddChild(_writing.Rule(table));
        var rows = table.GetChild<VBoxContainer>(0);

        var heads = Row(first: true, Shade);
        rows.AddChild(_writing.Rule(heads));
        var headCells = heads.GetChild<HBoxContainer>(0);
        headCells.AddChild(Cell(first: true, NumberWidth, 4));
        AddTo(Cell(first: false, 0, 5), headCells).AddChild(_writing.Words(ReportType.Line(Tr("ui.report.idea"), ReportRole.Column, Ink)));
        AddTo(Cell(first: false, HowWidth, 5), headCells).AddChild(_writing.Words(ReportType.Line(Tr("ui.report.how"), ReportRole.Column, Ink)));

        foreach (var idea in content.Ideas)
        {
            var row = Row(first: false);
            row.Name = $"Idea{idea.Number}";
            row.SizeFlagsVertical = SizeFlags.ExpandFill;
            rows.AddChild(_writing.Rule(row));
            var cells = row.GetChild<HBoxContainer>(0);
            var number = ReportType.Short(Number(idea.Number), ReportRole.Number, Ink);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            AddTo(Cell(first: true, NumberWidth, 4), cells).AddChild(_writing.Words(number));

            var words = AddTo(Cell(first: false, 0, 4), cells);
            words.AddChild(_writing.Words(ReportType.Line(idea.Title, ReportRole.Title, Ink, own: true, lines: 2)));
            if (idea.Answer is { } answer)
            {
                var own = ReportType.Line(answer, ReportRole.Typed, Ink, own: true);
                words.AddChild(_writing.Words(own));
                _tight[0].Add(step => ReportType.Limit(own, step < 3 ? 2 : 1));
            }

            var how = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            how.AddThemeConstantOverride("separation", 7);
            AddTo(Cell(first: false, HowWidth, 4), cells).AddChild(how);
            how.AddChild(_writing.Rule(Sign(idea.IsSolved)));
            var said = Column();
            said.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            how.AddChild(said);
            said.AddChild(_writing.Words(ReportType.Line(
                idea.State switch
                {
                    IdeaState.AtFirstAnswer => Tr("ui.report.at_first"),
                    IdeaState.AtLaterAnswer => Said("ui.report.at_answer", Number(idea.Attempts)),
                    IdeaState.NotSolved => Tr("ui.report.not_solved"),
                    _ => Tr("ui.report.not_answered"),
                },
                ReportRole.Strong,
                Ink)));
            if (idea.AnotherWay)
            {
                said.AddChild(_writing.Words(ReportType.Line(Tr("ui.puzzle.remedial"), ReportRole.Reading, Soft)));
            }

            _ideaRows.Add(Opens(row, idea.Title, hit => OpenIdea(idea, hit)));
        }

        var sum = Row(first: false, Shade, Frame);
        rows.AddChild(_writing.Rule(sum));
        var counts = sum.GetChild<HBoxContainer>(0);
        counts.AddChild(new Control { CustomMinimumSize = new Vector2(14, 54), MouseFilter = MouseFilterEnum.Ignore });
        Count(counts, "ui.report.understood", Said("ui.report.of", Number(content.Understood), Number(content.Ideas.Count)));
        counts.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        Count(counts, "ui.report.at_first", Number(content.AtFirstAnswer));
        counts.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        Count(counts, "ui.report.put_right", Number(content.PutRightLater));
        counts.AddChild(new Control { CustomMinimumSize = new Vector2(14, 0), MouseFilter = MouseFilterEnum.Ignore });

        page.AddChild(Yielding(10, 4));
        page.AddChild(_writing.Words(ReportType.Line(Tr("ui.report.note"), ReportRole.Reading, Soft)));
    }

    private void Count(HBoxContainer row, string key, string figure)
    {
        var word = ReportType.Short(Tr(key), ReportRole.Reading, Ink);
        word.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_writing.Words(word));
        row.AddChild(new Control { CustomMinimumSize = new Vector2(10, 0), MouseFilter = MouseFilterEnum.Ignore });
        var number = ReportType.Short(figure, ReportRole.Figure, Ink);
        number.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_writing.Words(number));
    }

    /// <summary>What was written first beside what is right, for the two that matter most. One more is named, several are counted.</summary>
    private void FillCorrections(VBoxContainer page, ReportContent content)
    {
        _tight[1].Add(step => _pages[1].AddThemeConstantOverride("margin_top", step < 2 ? TopMargin : TopMargin / 2));
        page.AddChild(_writing.Words(ReportType.Line(Tr("ui.report.corrections"), ReportRole.Heading, Ink)));
        page.AddChild(PanelKit.Spacer(8));
        if (content.Corrections.Count == 0)
        {
            var answered = content.Ideas.Any(i => i.Attempts > 0);
            page.AddChild(_writing.Words(ReportType.Line(Tr(answered ? "ui.report.no_mistakes" : "ui.report.no_answers"), ReportRole.Reading, Ink)));
            return;
        }

        var table = Table();
        page.AddChild(_writing.Rule(table));
        var rows = table.GetChild<VBoxContainer>(0);
        var heads = Row(first: true, Shade);
        rows.AddChild(_writing.Rule(heads));
        var headCells = heads.GetChild<HBoxContainer>(0);
        AddTo(Cell(first: true, 0, 5, 5f, page: 1), headCells).AddChild(_writing.Words(ReportType.Line(Tr("ui.report.wrote_first"), ReportRole.Column, Ink)));
        AddTo(Cell(first: false, 0, 5, 6f, page: 1), headCells).AddChild(_writing.Words(ReportType.Line(Tr("ui.report.right"), ReportRole.Column, Ink)));
        foreach (var idea in content.Corrections.Take(ReportContent.CorrectionsShown))
        {
            var row = Row(first: false);
            row.Name = $"Correction{idea.Number}";
            rows.AddChild(_writing.Rule(row));
            var cells = row.GetChild<HBoxContainer>(0);
            var wrote = AddTo(Cell(first: true, 0, 8, 5f, atTop: true, page: 1), cells);
            wrote.AddChild(_writing.Words(ReportType.Line(idea.Title, ReportRole.SmallTitle, Ink, own: true, lines: 2)));
            var first = idea.First is { } miss
                ? ReportType.Line(miss.Answer, ReportRole.Typed, Ink, own: true)
                : ReportType.Line(Tr("ui.report.not_kept"), ReportRole.Reading, Soft);
            wrote.AddChild(_writing.Words(first));
            var partly = idea.First?.Kind == VerdictKind.Partial;
            if (partly)
            {
                wrote.AddChild(_writing.Words(ReportType.Line(Tr("ui.report.partly"), ReportRole.Reading, Soft)));
            }

            var right = ReportType.Line(idea.Excerpt, ReportRole.Reading, Ink, own: true);
            AddTo(Cell(first: false, 0, 8, 6f, atTop: true, page: 1), cells).AddChild(_writing.Words(right));
            _tight[1].Add(step =>
            {
                ReportType.Limit(first, step switch { 0 or 1 => 4, 2 => 3, 4 when partly => 1, _ => 2 });
                ReportType.Limit(right, step switch { 0 => 5, 1 => 4, 2 => 3, _ => 2 });
            });
            _facing.Add(Opens(row, idea.Title, hit => OpenIdea(idea, hit)));
        }

        if (content.MoreCorrections > 0)
        {
            page.AddChild(PanelKit.Spacer(6));
            var more = content.MoreCorrections == 1 ? content.Corrections[ReportContent.CorrectionsShown].Title : Number(content.MoreCorrections);
            page.AddChild(_writing.Words(ReportType.Line(Said("ui.report.more", more), ReportRole.Reading, Soft)));
        }
    }

    /// <summary>Who was accused, what the judge made of it, what clears the wrong one, and the proof piece by piece.</summary>
    private void FillDetective(VBoxContainer page, ReportContent content)
    {
        page.AddChild(_writing.Words(ReportType.Line(Tr("ui.report.detective"), ReportRole.Heading, Ink)));
        page.AddChild(PanelKit.Spacer(4));
        var space = UiTheme.Script == UiScript.Han ? string.Empty : " ";
        page.AddChild(_writing.Words(ReportType.Line(
            content.NameIsRight
                ? Said("ui.report.accused_right", NameOf(content.AccusedId))
                : Said("ui.debrief.accused", NameOf(content.AccusedId)) + space + Said("ui.debrief.killer", NameOf(content.KillerId)),
            ReportRole.Lead,
            Ink)));
        if (!string.IsNullOrWhiteSpace(content.Feedback))
        {
            page.AddChild(PanelKit.Spacer(3));
            var feedback = ReportType.Line(content.Feedback, ReportRole.Reading, Ink, own: true);
            page.AddChild(_writing.Words(feedback));
            _tight[1].Add(step => ReportType.Limit(feedback, Math.Max(2, 4 - step)));
        }

        if (content.Clearing is { } clearing)
        {
            page.AddChild(PanelKit.Spacer(3));
            page.AddChild(_writing.Words(ReportType.Parts(
                ReportRole.Reading,
                (Said(clearing.Found ? "ui.report.clears_found" : "ui.report.clears_missed", NameOf(content.AccusedId)) + " ", false, Ink),
                (Tr(clearing.NameKey), true, Ink),
                (Aside(RoomOf(clearing.RoomId)), false, Soft))));
        }

        page.AddChild(PanelKit.Spacer(8));
        var proof = new PanelContainer { Name = "Proof", MouseFilter = MouseFilterEnum.Ignore };
        proof.AddThemeStyleboxOverride("panel", Padding(6, 3));
        page.AddChild(Overhung(proof, 6));
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 10);
        proof.AddChild(head);
        head.AddChild(_writing.Words(ReportType.Short(Tr("ui.report.proof"), ReportRole.Strong, Ink)));
        head.AddChild(_writing.Words(ReportType.Short(Said("ui.report.of", Number(content.ProofFound), Number(content.Proof.Count)), ReportRole.Figure, Ink)));
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        head.AddChild(Underlined(_writing.Words(ReportType.Short(Tr("ui.report.read"), ReportRole.Strong, Ink))));
        _facing.Add(Opens(proof, Tr("ui.report.read"), OpenProof));

        page.AddChild(PanelKit.Spacer(4));
        var pieces = new GridContainer { Columns = 2, MouseFilter = MouseFilterEnum.Ignore };
        pieces.AddThemeConstantOverride("h_separation", 20);
        pieces.AddThemeConstantOverride("v_separation", 4);
        page.AddChild(pieces);
        foreach (var piece in content.Proof)
        {
            pieces.AddChild(PieceLine(piece, ReportRole.Reading, _writing));
        }
    }

    private void FillAgain(VBoxContainer page, ReportContent content)
    {
        page.AddChild(_writing.Words(ReportType.Line(Tr("ui.report.again"), ReportRole.Heading, Ink)));
        page.AddChild(PanelKit.Spacer(2));
        if (content.Again.Count == 0)
        {
            page.AddChild(PanelKit.Spacer(4));
            page.AddChild(_writing.Words(ReportType.Line(Tr("ui.report.none_open"), ReportRole.Reading, Ink)));
            return;
        }

        foreach (var idea in content.Again)
        {
            var row = new PanelContainer { Name = $"Again{idea.Number}", MouseFilter = MouseFilterEnum.Ignore };
            var padding = Padding(6, 5);
            _tight[1].Add(step => padding.ContentMarginTop = padding.ContentMarginBottom = step < 2 ? 5 : 2);
            row.AddThemeStyleboxOverride("panel", padding);
            page.AddChild(Overhung(row, 6));
            var parts = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            parts.AddThemeConstantOverride("separation", 20);
            row.AddChild(parts);
            parts.AddChild(_writing.Words(ReportType.Line(idea.Title, ReportRole.SmallTitle, Ink, own: true, lines: 2)));
            var why = ReportType.Short(
                idea.State switch
                {
                    IdeaState.NotAnswered => Tr("ui.report.you_did_not_answer"),
                    IdeaState.NotSolved => Said("ui.report.still_open", Number(idea.Attempts)),
                    _ => Said("ui.report.solved_at", Number(idea.Attempts)),
                },
                ReportRole.Reading,
                Ink);
            why.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            parts.AddChild(_writing.Words(why));
            page.AddChild(_writing.Rule(new ReportDots()));
            _facing.Add(Opens(row, idea.Title, hit => OpenIdea(idea, hit)));
        }
    }

    private void OpenIdea(ReportIdea idea, ReportHit from)
    {
        var body = Column();
        body.AddThemeConstantOverride("separation", 0);
        if (idea.Question is { } question)
        {
            Asked(body, "ui.puzzle.title", question);
        }

        if (idea.First is { } first)
        {
            Section(body, "ui.report.wrote_first");
            Quote(body, first.Answer);
            if (!string.IsNullOrWhiteSpace(first.Told))
            {
                Gap(body, 12);
                var told = Column();
                told.AddChild(ReportType.Line(Tr("ui.report.told"), ReportRole.Strong, Ink));
                told.AddChild(ReportType.Line(first.Told, ReportRole.Question, Ink, own: true));
                body.AddChild(PanelKit.Indent(told, 18));
            }
        }
        else if (idea.FirstNotKept)
        {
            Gap(body, 6);
            body.AddChild(ReportType.Line(Tr("ui.report.not_kept"), ReportRole.Question, Soft));
        }

        if (idea.LastQuestion is { } last)
        {
            Gap(body, 16);
            Asked(body, "ui.puzzle.remedial", last);
        }

        if (idea.Answer is { } answer)
        {
            Section(body, idea.Attempts > 1 ? "ui.report.wrote_last" : "ui.puzzle.answer");
            Quote(body, answer);
        }

        if (idea.HandTries > 0)
        {
            Gap(body, 10);
            body.AddChild(ReportType.Line(Said("ui.report.by_hand", Number(idea.HandTries)), ReportRole.Question, Ink));
        }

        if (!idea.IsSolved)
        {
            Gap(body, 14);
            body.AddChild(ReportType.Line(Tr(idea.State == IdeaState.NotSolved ? "ui.report.teaches_open" : "ui.report.teaches_unanswered"), ReportRole.Lead, Ink));
        }

        Section(body, idea.HasCorrection ? "ui.report.right" : "ui.report.the_idea");
        body.AddChild(ReportType.Line(idea.Explanation, ReportRole.Telling, Ink, own: true));
        Open(idea.Title, Said("ui.board.slot", Number(idea.Number), RoomOf(idea.RoomId)), body, from, _ideaRows[idea.Number - 1]);
    }

    private void OpenProof(ReportHit from)
    {
        var body = Column();
        if (_content!.Explanation is { Length: > 0 } explanation)
        {
            Section(body, "ui.report.your_case");
            Quote(body, explanation);
            Gap(body, 18);
        }

        foreach (var piece in _content.Proof)
        {
            body.AddChild(PieceLine(piece, ReportRole.Question, null, always: true));
            Gap(body, 3);
            body.AddChild(PanelKit.Indent(ReportType.Line(piece.Text, ReportRole.Typed, piece.Found ? Ink : Soft, own: true), 27));
            Gap(body, 14);
        }

        Open(Tr("ui.report.proof"), Said("ui.report.of", Number(_content.ProofFound), Number(_content.Proof.Count)), body, from);
    }

    /// <summary>Lays a page over the second one: its title, a column that scrolls, and Close, which has the keys. <paramref name="row"/> is marked as the one that is open.</summary>
    private void Open(string title, string aside, VBoxContainer body, ReportHit from, ReportHit? row = null)
    {
        AudioMix.Instance?.Handling.Play(HandlingSound.Paper);
        TakeOff();
        _origin = from;
        var page = Column();
        page.Name = "Opened";
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("separation", 20);
        page.AddChild(top);
        var name = ReportType.Line(title, ReportRole.PageTitle, Ink, own: true);
        name.Name = "PageTitle";
        top.AddChild(name);
        var place = ReportType.Short(aside, ReportRole.Reading, Soft);
        place.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        top.AddChild(place);
        Gap(page, 9);
        page.AddChild(new ColorRect { Color = Ink, CustomMinimumSize = new Vector2(0, Frame), MouseFilter = MouseFilterEnum.Ignore });
        page.AddChild(Scrolling(body));
        Gap(page, 12);
        _close = new CardButton("ui.report.close") { Name = "Close", SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        _close.Pressed += Shut;
        _close.GuiInput += ScrollWithKeys;
        page.AddChild(PanelKit.Indent(_close, 14));
        Gap(page, 6);
        Remember(_close);
        _facingPage.Visible = false;
        _pages[1].AddChild(page);
        _page = page;
        if (row is not null)
        {
            row.Opened = true;
        }

        LinkFocus();
        _close.GrabFocus();
    }

    /// <summary>Closes the open page and goes back to the line that opened it.</summary>
    private void Shut()
    {
        if (_page is null)
        {
            return;
        }

        var origin = _origin;
        TakeOff();
        _facingPage.Visible = true;
        AudioMix.Instance?.Handling.Play(HandlingSound.Paper);
        LinkFocus();
        (origin ?? (Control)Onward).GrabFocus();
    }

    private void TakeOff()
    {
        foreach (var row in _ideaRows)
        {
            row.Opened = false;
        }

        if (_page is not null)
        {
            _pages[1].RemoveChild(_page);
            _page.QueueFree();
        }

        (_page, _scroll, _close) = (null, null, null);
    }

    /// <summary>
    /// A column with a thin bar, thinning into the paper where there is more. The keys stay with the button under it, which
    /// scrolls it.
    /// </summary>
    private MarginContainer Scrolling(VBoxContainer body)
    {
        var scroll = PanelKit.InkScroll();
        scroll.Name = "Reading";
        body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var inner = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        inner.AddThemeConstantOverride("margin_top", 14);
        inner.AddThemeConstantOverride("margin_bottom", 14);
        inner.AddThemeConstantOverride("margin_left", 4);
        inner.AddThemeConstantOverride("margin_right", 14);
        inner.AddChild(body);
        scroll.AddChild(inner);
        scroll.Ready += () => scroll.FocusMode = FocusModeEnum.None;
        var box = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        box.AddChild(scroll);
        var paper = _face == SheetFace.Book ? UiTheme.Palette("text") : UiTheme.Palette("card");
        var fades = PanelKit.Overlay(scroll, paper, 18, 64);
        box.AddChild(fades);
        var bar = scroll.GetVScrollBar();
        void Follow()
        {
            fades.GetNode<Control>("FadeTop").Visible = bar.Value > 0.5;
            fades.GetNode<Control>("FadeFoot").Visible = bar.Value < bar.MaxValue - bar.Page - 0.5;
            if (_scroll == scroll)
            {
                ShowHints(GetViewport().GuiGetFocusOwner());
            }
        }

        bar.ValueChanged += _ => Follow();
        bar.Changed += Follow;
        _scroll = scroll;
        return box;
    }

    private void ScrollWithKeys(InputEvent @event)
    {
        if (_scroll is not { } scroll)
        {
            return;
        }

        var bar = scroll.GetVScrollBar();
        var step = @event.IsActionPressed("ui_down", allowEcho: true) ? ScrollStep
            : @event.IsActionPressed("ui_up", allowEcho: true) ? -ScrollStep
            : @event.IsActionPressed("ui_page_down", allowEcho: true) ? (int)bar.Page - ScrollStep
            : @event.IsActionPressed("ui_page_up", allowEcho: true) ? ScrollStep - (int)bar.Page
            : 0;
        if (step == 0 || (step > 0 ? bar.Value >= bar.MaxValue - bar.Page - 0.5 : bar.Value <= 0))
        {
            return;
        }

        scroll.ScrollVertical += step;
        AcceptEvent();
        GetViewport().SetInputAsHandled();
    }

    private void ScrollWithStick(double delta)
    {
        if (_scroll is not { } scroll || !HoldsKeys || Input.GetConnectedJoypads() is not { Count: > 0 } pads)
        {
            return;
        }

        var stick = Input.GetJoyAxis(pads[0], JoyAxis.RightY);
        if (Mathf.Abs(stick) > StickDeadZone)
        {
            scroll.ScrollVertical += Mathf.RoundToInt(stick * StickSpeed * (float)delta);
        }
    }

    /// <summary>
    /// Up and down go through a page's lines to the way on; left and right cross to the line that stands nearest on the other
    /// page. With a page open, Close is all there is on the second.
    /// </summary>
    private void LinkFocus()
    {
        Control[] ones = [.. _ideaRows];
        Control[] twos = _close is null ? [.. _facing] : [_close];
        foreach (var (own, other, toward) in new[] { (ones, twos, true), (twos, ones, false) })
        {
            for (var i = 0; i < own.Length; i++)
            {
                var line = own[i];
                line.FocusNeighborTop = line.GetPathTo(i > 0 ? own[i - 1] : line);
                line.FocusNeighborBottom = line.GetPathTo(i < own.Length - 1 ? own[i + 1] : Onward);
                Control across = other.Length == 0 ? line : line == _close && _ideaRows.FirstOrDefault(r => r.Opened) is { } opened ? opened : Nearest(line, other);
                Cross(line, toward ? across : line, toward ? line : across);
            }
        }

        Onward.FocusNeighborTop = Onward.GetPathTo(twos.LastOrDefault() ?? ones.LastOrDefault() ?? Onward);
        Onward.FocusNeighborBottom = Onward.GetPathTo(Onward);
        Cross(Onward, twos.LastOrDefault() ?? Onward, ones.LastOrDefault() ?? Onward);
        static Control Nearest(Control line, Control[] others)
        {
            var middle = line.GetGlobalRect().GetCenter().Y;
            return others.MinBy(o => Mathf.Abs(o.GetGlobalRect().GetCenter().Y - middle))!;
        }
    }

    /// <summary>What lies toward the second page's side and toward the first's: right and left, or left and right in Arabic.</summary>
    private void Cross(Control line, Control second, Control first)
    {
        var rtl = IsLayoutRtl();
        line.FocusNeighborRight = line.GetPathTo(rtl ? first : second);
        line.FocusNeighborLeft = line.GetPathTo(rtl ? second : first);
    }

    /// <summary>Words after a dot, which goes to the next line with them and never ends one. The mark before it lets the line break there.</summary>
    private static string Aside(string words) => words.Length > 0 ? " \u200B·\u00A0" + words : string.Empty;

    private string RoomOf(string roomId) => roomId.Length > 0 ? Tr("ui.room." + roomId) : string.Empty;

    /// <summary>A piece by what it is, the room quietly beside it, and whether it was found.</summary>
    private HBoxContainer PieceLine(ReportPiece piece, ReportRole role, ReportWriting? writing, bool always = false)
    {
        var line = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 7);
        var sign = Sign(piece.Found);
        line.AddChild(sign);
        var found = piece.Found ? always ? Aside(Tr("ui.report.found")) : string.Empty : Aside(Tr("ui.report.not_found"));
        var words = ReportType.Parts(role, (Tr(piece.NameKey), true, Ink), (Aside(RoomOf(piece.RoomId)) + found, false, Soft));
        line.AddChild(words);
        writing?.Rule(sign);
        writing?.Words(words);
        return line;
    }

    private static ReportMark Sign(bool done) => new(done, UiTheme.IsArabic ? 31 : 25);

    private void Asked(VBoxContainer body, string key, string question)
    {
        body.AddChild(ReportType.Line(Tr(key), ReportRole.Strong, Soft));
        body.AddChild(ReportType.Line(question, ReportRole.Question, Ink, own: true));
    }

    private void Section(VBoxContainer body, string key)
    {
        Gap(body, body.GetChildCount() == 0 ? 0 : UiTheme.IsArabic ? 21 : 16);
        body.AddChild(ReportType.Line(Tr(key), ReportRole.Section, Ink));
        Gap(body, 6);
    }

    /// <summary>What the player typed, on a pale slip.</summary>
    private static void Quote(VBoxContainer body, string words)
    {
        var slip = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        var paper = PanelKit.Slip(18, 11);
        paper.BgColor = UiTheme.Palette("text").Lerp(Colors.White, 0.42f);
        slip.AddThemeStyleboxOverride("panel", paper);
        slip.AddChild(ReportType.Line(words, ReportRole.Slip, Ink, own: true));
        body.AddChild(slip);
    }

    /// <summary>The rule between two parts of the second page, with the room the page has to spare shared round it.</summary>
    private void Divide(VBoxContainer page)
    {
        page.AddChild(Room(0));
        page.AddChild(_writing.Rule(new ColorRect { Color = Ink, CustomMinimumSize = new Vector2(0, Frame), MouseFilter = MouseFilterEnum.Ignore }));
        page.AddChild(Room(UiTheme.IsArabic ? RuqaaReach : 0));

        Control Room(float more)
        {
            var room = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            _tight[1].Add(step => room.CustomMinimumSize = new Vector2(0, more + step switch { 0 => 12, 1 => 9, _ => 6 }));
            return room;
        }
    }

    private static VBoxContainer Column()
    {
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 0);
        return column;
    }

    private static void Gap(VBoxContainer column, float height) => column.AddChild(PanelKit.Spacer(height));

    /// <summary>A ruled frame with a column of rows in it.</summary>
    private static PanelContainer Table()
    {
        var table = Box(Frame, null, 0, 0);
        table.AddChild(Column());
        return table;
    }

    private static PanelContainer Box(int border, Color? fill, int x, int y)
    {
        var box = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var style = new StyleBoxFlat { DrawCenter = fill is not null, BgColor = fill ?? Colors.Transparent, BorderColor = Ink, AntiAliasing = false };
        style.SetBorderWidthAll(border);
        style.ContentMarginLeft = style.ContentMarginRight = border + x;
        style.ContentMarginTop = style.ContentMarginBottom = border + y;
        box.AddThemeStyleboxOverride("panel", style);
        return box;
    }

    /// <summary>A row of cells, ruled off from the one above it.</summary>
    private static PanelContainer Row(bool first, Color? fill = null, int rule = Line)
    {
        var row = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            DrawCenter = fill is not null,
            BgColor = fill ?? Colors.Transparent,
            BorderColor = Ink,
            BorderWidthTop = first ? 0 : rule,
            ContentMarginLeft = 0,
            ContentMarginRight = 0,
            ContentMarginTop = first ? 0 : rule,
            ContentMarginBottom = 0,
            AntiAliasing = false,
        });
        var cells = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        cells.AddThemeConstantOverride("separation", 0);
        row.AddChild(cells);
        return row;
    }

    /// <summary>A cell, ruled off from the one before it. A width of 0 shares what the others leave.</summary>
    private PanelContainer Cell(bool first, float width, int y, float share = 1f, bool atTop = false, int page = 0)
    {
        var rtl = IsLayoutRtl();
        var cell = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(width, 0) };
        if (width == 0)
        {
            cell.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            cell.SizeFlagsStretchRatio = share;
        }

        var side = width == NumberWidth ? 0 : 13;
        var style = new StyleBoxFlat
        {
            DrawCenter = false,
            BorderColor = Ink,
            BorderWidthLeft = first || rtl ? 0 : Line,
            BorderWidthRight = first || !rtl ? 0 : Line,
            ContentMarginLeft = side,
            ContentMarginRight = side,
            AntiAliasing = false,
        };
        _tight[page].Add(step => style.ContentMarginTop = style.ContentMarginBottom = step == 0 ? y : Math.Max(1, y - 3));
        cell.AddThemeStyleboxOverride("panel", style);
        var column = Column();
        column.Alignment = atTop ? BoxContainer.AlignmentMode.Begin : BoxContainer.AlignmentMode.Center;
        cell.AddChild(column);
        return cell;
    }

    /// <summary>Puts <paramref name="cell"/> in its row and gives the column in it.</summary>
    private static VBoxContainer AddTo(PanelContainer cell, HBoxContainer cells)
    {
        cells.AddChild(cell);
        return cell.GetChild<VBoxContainer>(0);
    }

    private static StyleBoxEmpty Padding(int x, int y) => new()
    {
        ContentMarginLeft = x,
        ContentMarginRight = x,
        ContentMarginTop = y,
        ContentMarginBottom = y,
    };

    /// <summary>Lets <paramref name="child"/> stand out past the column by <paramref name="by"/>, so its words line up with it.</summary>
    private static MarginContainer Overhung(Control child, int by)
    {
        var box = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("margin_left", -by);
        box.AddThemeConstantOverride("margin_right", -by);
        box.AddChild(child);
        return box;
    }

    private Control Underlined(Label label)
    {
        var column = Column();
        column.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        column.AddChild(label);
        column.AddChild(_writing.Rule(new ColorRect { Color = Red, CustomMinimumSize = new Vector2(0, Line), MouseFilter = MouseFilterEnum.Ignore }));
        return column;
    }

    private ReportHit Opens(PanelContainer line, string name, Action<ReportHit> open)
    {
        var hit = new ReportHit { Name = "Hit", AccessibilityName = name };
        hit.Pressed += () => open(hit);
        Remember(hit);
        line.AddChild(hit);
        return hit;
    }
}
