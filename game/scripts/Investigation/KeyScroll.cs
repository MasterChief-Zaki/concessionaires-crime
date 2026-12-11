using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// A card's scrolling column that keys and pads can work, not only the wheel:
/// <list type="bullet">
/// <item>it takes focus (left and right, or the focus neighbours set on it, bring it there);</item>
/// <item>up and down (arrows, d-pad) scroll it by a step, and the right stick scrolls it smoothly;</item>
/// <item>at either end, up or down passes on, so focus can leave it for what lies above or below.</item>
/// </list>
/// While it has focus a crimson rule runs down its start edge and its scroll bar turns crimson,
/// as the card's own ink would mark the place being read.
/// </summary>
public partial class KeyScroll : ScrollContainer
{
    private const int Step = 72;
    private const float StickSpeed = 900f;
    private const float StickDeadZone = 0.3f;

    private ColorRect? _cue;
    private StyleBoxFlat? _grabber;

    /// <summary>Whether there is anything to scroll to.</summary>
    public bool CanScroll => GetVScrollBar().MaxValue > GetVScrollBar().Page + 0.5;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.All;
        AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        _grabber = GetVScrollBar().GetThemeStylebox("grabber") as StyleBoxFlat;
        FocusEntered += () => Mark(true);
        FocusExited += () => Mark(false);
    }

    /// <summary>
    /// The focus cue: a crimson rule at the start edge of <paramref name="holder"/> (a control laid
    /// over the column), shown while the column has focus.
    /// </summary>
    public void PlaceCue(Control holder)
    {
        _cue = new ColorRect { Name = "FocusCue", Color = UiTheme.Palette("accent"), MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        holder.AddChild(_cue);
        // Start-edge anchors: Godot mirrors them for a right-to-left column.
        _cue.AnchorLeft = 0;
        _cue.AnchorRight = 0;
        _cue.AnchorTop = 0;
        _cue.AnchorBottom = 1;
        _cue.OffsetLeft = 0;
        _cue.OffsetRight = 5;
        _cue.OffsetTop = 4;
        _cue.OffsetBottom = -4;
    }

    public override void _GuiInput(InputEvent @event)
    {
        var bar = GetVScrollBar();
        if (@event.IsActionPressed("ui_down", allowEcho: true) && ScrollVertical < bar.MaxValue - bar.Page - 0.5)
        {
            ScrollVertical += Step;
            AcceptEvent();
        }
        else if (@event.IsActionPressed("ui_up", allowEcho: true) && ScrollVertical > 0)
        {
            ScrollVertical -= Step;
            AcceptEvent();
        }
    }

    public override void _Process(double delta)
    {
        if (!HasFocus())
        {
            return;
        }

        // The first connected pad, not device 0: Steam Input and some Linux drivers number the
        // virtual pad after a physical one that sits idle.
        var pads = Input.GetConnectedJoypads();
        if (pads.Count == 0)
        {
            return;
        }

        var stick = Input.GetJoyAxis(pads[0], JoyAxis.RightY);
        if (Mathf.Abs(stick) > StickDeadZone)
        {
            ScrollVertical += Mathf.RoundToInt(stick * StickSpeed * (float)delta);
        }
    }

    private void Mark(bool focused)
    {
        if (_cue is not null)
        {
            _cue.Visible = focused;
        }

        if (_grabber is not null)
        {
            _grabber.BgColor = focused ? UiTheme.Palette("accent") : UiTheme.Palette("ink") with { A = 0.45f };
        }

        if (focused)
        {
            UiSounds.Swish();
        }
    }
}
