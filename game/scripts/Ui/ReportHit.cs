using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A line of the report that opens: an unseen button laid over the line's words. In focus the line is boxed in crimson,
/// and while its page is open it is shaded, with a crimson pointer toward that page.
/// </summary>
public partial class ReportHit : Button
{
    private const float Pointer = 11f;

    private bool _opened;

    /// <summary>The line's page is the one that is open.</summary>
    public bool Opened
    {
        get => _opened;
        set
        {
            _opened = value;
            QueueRedraw();
        }
    }

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        var red = UiTheme.Palette("accent");
        foreach (var name in new[] { "normal", "disabled" })
        {
            AddThemeStyleboxOverride(name, new StyleBoxEmpty());
        }

        foreach (var name in new[] { "hover", "pressed", "hover_pressed" })
        {
            AddThemeStyleboxOverride(name, new StyleBoxFlat { BgColor = red with { A = name == "hover" ? 0.05f : 0.14f } });
        }

        var ring = new StyleBoxFlat { BgColor = red with { A = 0.07f }, BorderColor = red };
        ring.SetBorderWidthAll(4);
        AddThemeStyleboxOverride("focus", ring);
        FocusEntered += UiSounds.Swish;
        MouseEntered += () =>
        {
            if (!HasFocus())
            {
                GrabFocus();
            }
        };
    }

    public override void _Draw()
    {
        if (!_opened)
        {
            return;
        }

        DrawRect(new Rect2(Vector2.Zero, Size), UiTheme.Palette("ink") with { A = 0.12f });
        var way = IsLayoutRtl() ? -1 : 1;
        var tip = new Vector2(IsLayoutRtl() ? 12 : Size.X - 12, Size.Y / 2);
        DrawColoredPolygon(
            [tip, tip + new Vector2(-16 * way, -Pointer), tip + new Vector2(-16 * way, Pointer)],
            UiTheme.Palette("accent"));
    }
}
