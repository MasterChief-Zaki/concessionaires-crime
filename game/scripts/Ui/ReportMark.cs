using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>The sign before a line of the report: a tick in ink, or an open ring in crimson. Words always stand beside it.</summary>
public partial class ReportMark : Control
{
    private const float Side = 20f;

    private readonly bool _done;

    public ReportMark(bool done, float lineHeight)
    {
        _done = done;
        CustomMinimumSize = new Vector2(Side, lineHeight);
        SizeFlagsVertical = SizeFlags.ShrinkBegin;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public ReportMark()
        : this(false, Side)
    {
    }

    public override void _Draw()
    {
        // A tick is written the same way in every language.
        var at = new Vector2(0, (Size.Y - Side) / 2);
        if (_done)
        {
            DrawPolyline([at + new Vector2(2, 11), at + new Vector2(7, 16.5f), at + new Vector2(18, 3.5f)], UiTheme.Palette("ink"), 3.6f, antialiased: true);
        }
        else
        {
            DrawArc(at + new Vector2(Side / 2, Side / 2), 7f, 0, Mathf.Tau, 40, UiTheme.Palette("accent"), 3f, antialiased: true);
        }
    }
}
