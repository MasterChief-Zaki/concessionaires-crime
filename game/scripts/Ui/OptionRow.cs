using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A 52 px options row on card stock: the label at the reading start, the control at the end.
/// The focused row gets the crimson brush under its label only (330 px) and cream letters.
/// Left and right (keys, D-pad, stick) change the value; they mirror in right-to-left layouts,
/// so the key always moves toward the arrow it names.
/// </summary>
public abstract partial class OptionRow : Button
{
    private const float BrushWidth = 330f;
    private const float BrushHeight = 54f;

    private readonly string _labelKey;
    private BrushGround _brush = null!;
    private FocusInk _ink = null!;

    protected OptionRow(string labelKey)
    {
        _labelKey = labelKey;
        Name = labelKey.Replace('.', '_');
    }

    protected HBoxContainer Row { get; private set; } = null!;

    protected Label Label { get; private set; } = null!;

    public override void _Ready()
    {
        ThemeTypeVariation = "OptionRow";
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        CustomMinimumSize = new Vector2(0, 52);
        _brush = new BrushGround(BrushRole.OnCard, ninePatch: false) { Name = "Brush", ShowBehindParent = true };
        AddChild(_brush);

        Row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Row.SetAnchorsPreset(LayoutPreset.FullRect);
        Row.OffsetLeft = 22;
        Row.OffsetRight = -22;
        // Arabic choices stand a little taller than the row: they overhang it evenly, so the line stays on its middle.
        Row.GrowVertical = GrowDirection.Both;
        Row.AddThemeConstantOverride("separation", 16);
        AddChild(Row);
        Label = new Label
        {
            Text = _labelKey,
            ThemeTypeVariation = "OptionLabel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(320 - 22, 0),
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        Row.AddChild(Label);
        BuildControl(Row);

        _ink = new FocusInk(this, () => UiTheme.Shared.GetColor("font_color", "OptionLabel"), () => UiTheme.Shared.GetColor("focus_ink", "OptionLabel"),
            c => Label.AddThemeColorOverride("font_color", c));
        MouseEntered += () =>
        {
            if (!HasFocus())
            {
                GrabFocus();
            }
        };
        FocusEntered += () =>
        {
            _brush.Paint();
            _ink.Focus();
            UiSounds.Swish();
        };
        FocusExited += () =>
        {
            _brush.Fade();
            _ink.Unfocus();
        };
        Pressed += Accept;
        Resized += LayoutBrush;
        UiTheme.Changed += OnUiThemeChanged;
        Refresh();
    }

    public override void _ExitTree() => UiTheme.Changed -= OnUiThemeChanged;

    public override void _GuiInput(InputEvent @event)
    {
        var dir = @event.IsActionPressed("ui_left", allowEcho: true) ? -1
            : @event.IsActionPressed("ui_right", allowEcho: true) ? 1
            : 0;
        if (dir != 0)
        {
            var fine = @event is InputEventWithModifiers { ShiftPressed: true };
            Step(IsLayoutRtl() ? -dir : dir, fine);
            AcceptEvent();
        }
        else if (@event is not InputEventMouse && @event.IsActionPressed("ui_accept") && !@event.IsEcho())
        {
            AcceptEvent();
            EmitSignal(BaseButton.SignalName.Pressed);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationLayoutDirectionChanged && _brush is not null)
        {
            LayoutBrush();
        }
    }

    /// <summary>Re-reads the value from settings.</summary>
    public abstract void Refresh();

    /// <summary>Adds the value control at the end of the row.</summary>
    protected abstract void BuildControl(HBoxContainer row);

    /// <summary>Moves the value in reading order: +1 toward the end, -1 toward the start.</summary>
    protected abstract void Step(int direction, bool fine);

    /// <summary>Enter, A or a click on the row.</summary>
    protected virtual void Accept() => Step(1, false);

    private void OnUiThemeChanged() => Callable.From(() =>
    {
        _ink.Refresh();
        LayoutBrush();
    }).CallDeferred();

    private void LayoutBrush()
    {
        var rtl = IsLayoutRtl();
        var width = Mathf.Min(BrushWidth, Size.X);
        _brush.SetRtl(rtl);
        _brush.Position = new Vector2(rtl ? Size.X - width : 0, (Size.Y - BrushHeight) / 2f);
        _brush.Size = new Vector2(width, BrushHeight);
    }
}
