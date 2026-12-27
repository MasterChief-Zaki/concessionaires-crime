using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The Notched Cards: a case on each card, a rod for each test. The player marks the cards that will drop and lifts the
/// rods; a card that meets every test falls into the tray, the others hang on the rods of the tests they fail.
/// </summary>
public partial class RodsView : MachineView
{
    private const float TestHeight = 68;
    private const float Bar = 78;
    private const float CardGap = 6;
    private const float SideWidth = 120;
    private const float Inset = 12;
    private const float Gap = 14;

    private readonly PuzzleHand _hand;
    private readonly List<MachinePart> _cards = [];
    private readonly List<Label> _tests = [];
    private readonly PanelContainer _slip = new() { Name = "ClueSlip", MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _facts = new()
    {
        Name = "Clue",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        TextDirection = TextDirection.Auto,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    public RodsView(MachinePlay play)
        : base(play, "ui.rods.lift", "ui.rods.lower")
    {
        Name = "RodsView";
        _hand = play.Hand;
    }

    public override Control FirstControl => Play.Settled ? Handle : _cards[0];

    /// <summary>All cards, some hanging under the bar and some in the tray, with a gap between them.</summary>
    private float CardStep => Mathf.Min((BoardHeight - Bar - 46) / _cards.Count, 100);

    private float CardHeight => CardStep - CardGap;

    private float CardWidth => Board.Size.X - SideWidth - Gap - 2 * Inset;

    protected override void Build()
    {
        foreach (var part in _hand.Parts)
        {
            var card = new MachinePart { Name = "Card_" + part.Id };
            card.SetText(part.Text);
            card.Pressed += () => Mark(part.Id);
            card.FocusEntered += () => ShowFacts(part);
            card.MouseEntered += () => ShowFacts(part);
            card.Drawing = on => DrawCard(on, part.Id);
            _cards.Add(card);
            Board.AddChild(card);
        }

        foreach (var test in _hand.Tests!)
        {
            var label = new Label
            {
                Name = "Test_" + _tests.Count,
                Text = test,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                ClipText = true,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                AutoTranslateMode = AutoTranslateModeEnum.Disabled,
                TextDirection = TextDirection.Auto,
                MouseFilter = MouseFilterEnum.Ignore,
                ThemeTypeVariation = "OptionLabel",
            };
            label.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
            _tests.Add(label);
            Board.AddChild(label);
        }

        Handle.Drawing = DrawHandle;
    }

    protected override void BuildBelow()
    {
        _slip.AddThemeStyleboxOverride("panel", PanelKit.Slip(SlipPad.X, SlipPad.Y));
        PanelType.Reading(_facts, -1);
        _facts.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        _slip.AddChild(_facts);
        AddChild(_slip);
        ShowFacts(_hand.Parts[0]);
    }

    protected override string Status(bool early) => Tr(
        Progress >= 1 ? "ui.rods.shown" : Progress > 0 ? "ui.rods.lifting" : Play.CanWork ? "ui.rods.ready" : "ui.rods.start");

    protected override void Arrange()
    {
        var count = _cards.Count;
        var column = CardWidth / _tests.Count;
        var rooms = new List<(Label, Rect2)>();
        for (var i = 0; i < _tests.Count; i++)
        {
            rooms.Add((_tests[i], new Rect2(Mirror(Inset + i * column + 6, column - 12), 0, column - 12, TestHeight)));
        }

        MachinePart.FitTogether(rooms, QuestionType);

        _slip.CustomMinimumSize = new Vector2(0, SlipHeight(_facts, _hand.Parts.Select(p => $"{p.Text}\n{p.Clue}"), Board.Size.X));

        // Hanging cards rise to the bar in their order, the others fall into the tray at the foot.
        var hung = _hand.Parts.Where(p => Failed(p.Id).Count > 0).Select(p => p.Id).ToList();
        var fallen = _hand.Parts.Where(p => Failed(p.Id).Count == 0).Select(p => p.Id).ToList();
        for (var i = 0; i < count; i++)
        {
            var id = _hand.Parts[i].Id;
            var rest = Bar + 34 + i * CardStep;
            var end = hung.IndexOf(id) is var up and >= 0 ? Bar + 16 + up * CardStep : BoardHeight - 8 - (fallen.Count - fallen.IndexOf(id)) * CardStep;
            Lay(_cards[i], Inset, Mathf.Lerp(rest, end, Progress), CardWidth, CardHeight);
            _cards[i].SetRoom(new Rect2(54, 10, CardWidth - 74, CardHeight - 14), QuestionType);
        }

        MachinePart.FitTogether(_cards, QuestionType + 2);

        Lay(Handle, Board.Size.X - SideWidth, (BoardHeight - 150) / 2, SideWidth, 150);
        Handle.SetRoom(new Rect2(4, 96, SideWidth - 8, 48), QuestionType);

        var order = _cards.OrderBy(c => c.Position.Y).ToList();
        for (var i = 0; i < count; i++)
        {
            Link(order[i], order[Math.Max(0, i - 1)], i + 1 < count ? order[i + 1] : null, order[i], Handle);
        }

        Link(Handle, Handle, null, order[count / 2], Handle);
    }

    protected override void Paint()
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var column = CardWidth / _tests.Count;
        for (var i = 0; i < _tests.Count; i++)
        {
            // The rod runs down to the lowest card it holds.
            var x = Mirror(Inset + (i + 0.5f) * column);
            var held = _cards.Where((_, c) => Failed(_hand.Parts[c].Id).Contains(i)).Select(c => c.Position.Y).DefaultIfEmpty(Bar).Max();
            Board.DrawLine(new Vector2(x, Bar), new Vector2(x, Progress > 0 ? held + 8 : Bar + 22), red, 6);
        }

        Board.DrawLine(new Vector2(Mirror(0), Bar), new Vector2(Mirror(CardWidth + 2 * Inset), Bar), ink, 9);
        if (Progress > 0)
        {
            var top = BoardHeight - 14 - _hand.Parts.Count(p => Failed(p.Id).Count == 0) * CardStep;
            var (left, right) = (Mirror(3), Mirror(CardWidth + 2 * Inset - 3));
            Board.DrawPolyline(
                [new Vector2(left, top), new Vector2(left, BoardHeight - 3), new Vector2(right, BoardHeight - 3), new Vector2(right, top)],
                ink with { A = Progress }, 6);
        }
    }

    private IReadOnlyList<int> Failed(string part) => RodsMechanic.Failed(_hand, part);

    private void Mark(string part)
    {
        if (!Play.Settled)
        {
            Play.Put(part, Play.PlaceOf(part) == RodsMechanic.Drops ? RodsMechanic.Hangs : RodsMechanic.Drops);
            Changed();
        }
    }

    private void ShowFacts(HandPart part) => _facts.Text = $"{part.Text}\n{part.Clue}";

    private void DrawCard(MachinePart on, string part)
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var box = new Rect2(Vector2.Zero, on.Size).Grow(-2);
        on.DrawRect(box, UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), on.IsHovered() ? 0.95f : 0.7f));
        on.DrawRect(box, ink, false, 2);

        // The forecast: an arrow down in a red disc, or an empty ring.
        var mark = new Vector2(Rtl ? on.Size.X - 32 : 32, on.Size.Y / 2);
        if (Play.PlaceOf(part) == RodsMechanic.Drops)
        {
            on.DrawCircle(mark, 15, red, true, -1, true);
            on.DrawColoredPolygon([mark + new Vector2(-8, -5), mark + new Vector2(8, -5), mark + new Vector2(0, 9)], UiTheme.Palette("text"));
        }
        else
        {
            on.DrawArc(mark, 13, 0, Mathf.Tau, 28, ink with { A = 0.6f }, 2, true);
        }

        if (Progress <= 0)
        {
            return;
        }

        // The notches show only now: open where the test is met, a closed eye with the rod in it where it is not.
        var failed = Failed(part);
        for (var i = 0; i < _tests.Count; i++)
        {
            var x = Mirror(Inset + (i + 0.5f) * CardWidth / _tests.Count) - on.Position.X;
            if (failed.Contains(i))
            {
                on.DrawCircle(new Vector2(x, 9), 8, red, true, -1, true);
                on.DrawCircle(new Vector2(x, 9), 8, ink, false, 3, true);
            }
            else
            {
                Vector2[] notch = [new(x - 9, 1), new(x, 13), new(x + 9, 1)];
                on.DrawColoredPolygon(notch, UiTheme.Palette("card").Darkened(0.2f));
                on.DrawPolyline(notch, ink, 2, true);
            }
        }
    }

    /// <summary>A bar on two cords, and the arrow of the way it goes.</summary>
    private void DrawHandle(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette(Play.CanWork || Play.Settled ? "accent" : "ink");
        var middle = on.Size.X / 2;
        var y = Mathf.Lerp(78, 34, Progress);
        on.DrawLine(new Vector2(middle - 22, 14), new Vector2(middle - 22, y), ink, 3);
        on.DrawLine(new Vector2(middle + 22, 14), new Vector2(middle + 22, y), ink, 3);
        on.DrawLine(new Vector2(middle - 34, y), new Vector2(middle + 34, y), red, 12);
        DrawLatch(on, new Vector2(middle, 54));
    }
}
