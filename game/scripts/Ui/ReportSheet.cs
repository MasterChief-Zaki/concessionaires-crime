using System;
using Concessionaire.Core.Flow;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>What the report lies on.</summary>
public enum SheetFace
{
    /// <summary>A page of the chapter: it brings no ground of its own.</summary>
    Book,

    /// <summary>A sheet of card stock.</summary>
    Paper,

    /// <summary>The same sheet on lamp-black, over the whole screen.</summary>
    Screen,
}

/// <summary>
/// What was learnt, on the paper it is given. It fills its parent. Give it the keys with <c>GrabFocus()</c>: while
/// anything in it has the focus it answers every key, and whoever shows it reads none. Its last button is the only way
/// on, and may be pressed again when the way on was not free. An Esc it does not use itself is left unhandled, for the
/// pause card.
/// <para>For now it shows the recap of the ideas (<see cref="TopicRecap"/>).</para>
/// </summary>
public partial class ReportSheet : Control
{
    private const float SheetWidth = 980f;
    private const float Edge = 70f;

    private readonly ClosedCase? _closed;
    private readonly SheetFace _face;
    private readonly string _onwardKey = string.Empty;
    private readonly Action? _onward;

    private ReportSheet(ClosedCase closed, SheetFace face, string onwardKey, Action onward)
    {
        _closed = closed;
        _face = face;
        _onwardKey = onwardKey;
        _onward = onward;
    }

    public ReportSheet()
    {
    }

    /// <summary>The way on, last on the sheet.</summary>
    public CardButton Onward { get; private set; } = null!;

    /// <param name="closed">The case, in the player's language (<see cref="GameFlow.Closing"/>).</param>
    /// <param name="face">What it lies on.</param>
    /// <param name="onwardKey">The translation key of the last button.</param>
    /// <param name="onward">What the last button does.</param>
    public static ReportSheet Create(ClosedCase closed, SheetFace face, string onwardKey, Action onward)
    {
        ArgumentNullException.ThrowIfNull(closed);
        ArgumentException.ThrowIfNullOrWhiteSpace(onwardKey);
        ArgumentNullException.ThrowIfNull(onward);
        return new ReportSheet(closed, face, onwardKey, onward) { Name = "ReportSheet", FocusMode = FocusModeEnum.All };
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        LayoutDirection = SettingsService.Instance.CurrentLocale.IsRightToLeft ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        if (_closed is null)
        {
            return;
        }

        var scroll = PanelKit.InkScroll();
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 0);
        TopicRecap.Fill(column, _closed.Topic, _closed.Debrief);
        var inner = PanelKit.Indent(column, 16);
        inner.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(inner);
        var box = PanelKit.Indent(scroll, 6);
        box.SizeFlagsVertical = SizeFlags.ExpandFill;

        var body = Ground();
        body.AddChild(new PanelTitleBand("ui.debrief.learned") { Name = "Title" });
        body.AddChild(PanelKit.Spacer(18));
        body.AddChild(box);
        box.AddChild(PanelKit.Overlay(scroll, null, 0, 0));
        body.AddChild(PanelKit.Spacer(14));
        Onward = new CardButton(_onwardKey) { Name = "Onward", SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        Onward.Pressed += _onward;
        body.AddChild(PanelKit.Indent(Onward));
        body.AddChild(PanelKit.Spacer(14));

        Onward.FocusNeighborTop = Onward.GetPathTo(scroll);
        Onward.FocusNeighborBottom = Onward.FocusNeighborLeft = Onward.FocusNeighborRight = Onward.GetPathTo(Onward);
        scroll.FocusNeighborBottom = scroll.GetPathTo(Onward);
        scroll.FocusNeighborTop = scroll.FocusNeighborLeft = scroll.FocusNeighborRight = scroll.GetPathTo(scroll);
        FocusEntered += Onward.GrabFocus;
    }

    /// <summary>Lays the ground of the face and returns the column on it.</summary>
    private VBoxContainer Ground()
    {
        if (_face == SheetFace.Book)
        {
            var page = new VBoxContainer { Name = "Page", MouseFilter = MouseFilterEnum.Ignore };
            page.AddThemeConstantOverride("separation", 0);
            page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(page);
            return page;
        }

        if (_face == SheetFace.Screen)
        {
            var dark = new ColorRect { Name = "Dark", Color = UiTheme.Palette("scrim"), MouseFilter = MouseFilterEnum.Stop };
            dark.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(dark);
        }

        var card = new PaperCard { Name = "Sheet", AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorBottom = 1f };
        card.OffsetLeft = -SheetWidth / 2;
        card.OffsetRight = SheetWidth / 2;
        card.OffsetTop = Edge;
        card.OffsetBottom = -Edge;
        AddChild(card);
        return card.Body;
    }
}
