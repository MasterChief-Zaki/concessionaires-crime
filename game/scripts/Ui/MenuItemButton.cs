using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>A main-menu entry: one shared style, hover selects, text is a translation key.</summary>
public partial class MenuItemButton : Button
{
    public MenuItemButton()
    {
    }

    public MenuItemButton(string key)
    {
        Key = key;
        Text = key;
        Name = key.Replace('.', '_');
    }

    public string Key { get; } = string.Empty;

    public override void _Ready()
    {
        ThemeTypeVariation = "MenuItem";
        FocusMode = FocusModeEnum.All;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        Alignment = HorizontalAlignment.Left;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += () =>
        {
            if (FocusMode != FocusModeEnum.None && !HasFocus())
            {
                GrabFocus();
            }
        };
    }
}
