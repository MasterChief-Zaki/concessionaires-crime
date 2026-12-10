using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>One word of the toggle with its own small brush.</summary>
public partial class ToggleChoice : MarginContainer
{
    private readonly string _key;
    private readonly Action _onClick;
    private BrushGround _brush = null!;
    private Label _label = null!;
    private bool _selected;

    public ToggleChoice(string key, Action onClick)
    {
        _key = key;
        _onClick = onClick;
    }

    public ToggleChoice()
        : this(string.Empty, () => { })
    {
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddThemeConstantOverride("margin_left", 14);
        AddThemeConstantOverride("margin_right", 14);
        AddThemeConstantOverride("margin_top", 6);
        AddThemeConstantOverride("margin_bottom", 6);
        _brush = new BrushGround(BrushRole.OnCard, ninePatch: false) { Name = "Brush" };
        AddChild(_brush);
        _label = new Label
        {
            Text = _key,
            ThemeTypeVariation = "OptionChoice",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_label);
        SortChildren += Layout;
        UiTheme.Changed += Recolour;
    }

    public override void _ExitTree() => UiTheme.Changed -= Recolour;

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
        {
            _onClick();
            AcceptEvent();
        }
    }

    public void Select(bool selected, bool animate)
    {
        _selected = selected;
        if (selected)
        {
            _brush.Paint(animate);
        }
        else
        {
            _brush.Fade(animate);
        }

        Recolour();
    }

    private void Recolour() => _label.AddThemeColorOverride("font_color",
        UiTheme.Shared.GetColor(_selected ? "focus_ink" : "font_color", "OptionChoice"));

    private void Layout()
    {
        // The container fits the brush to its content rect like the label; after that sort,
        // let it overhang to the container's own edge instead.
        // The stroke runs a quarter past the word so its dry tail falls clear of the letters.
        var rtl = IsLayoutRtl();
        var width = Size.X * 1.25f + 8f;
        _brush.SetRtl(rtl);
        _brush.Position = new Vector2(rtl ? Size.X + 4f - width : -4f, 2);
        _brush.Size = new Vector2(width, Size.Y - 4);
    }
}
