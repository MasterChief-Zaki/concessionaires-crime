using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// Stand-in for chapters that are not built yet: the chapter's name on a crimson tag, a line
/// of copy, and Back painted with the cream brush, flush to the reading start. Back (or Esc,
/// B, right-click) returns to the menu.
/// </summary>
public partial class ChapterPlaceholder : Control
{
    public const string MenuScene = "res://scenes/main_menu.tscn";

    private MenuItemButton _back = null!;
    private ColorRect _ground = null!;

    /// <summary>Translation key of the chapter that was chosen (shown as the heading).</summary>
    public static string ChapterKey { get; set; } = "ui.menu.campaign";

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;

        _ground = new ColorRect { MouseFilter = MouseFilterEnum.Ignore };
        _ground.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_ground);

        var column = new VBoxContainer
        {
            Name = "Column",
            LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr,
        };
        column.AddThemeConstantOverride("separation", 0);
        AddChild(column);
        // Start side, a little above the middle; Godot mirrors the anchors for RTL.
        column.AnchorLeft = column.AnchorRight = 0f;
        column.AnchorTop = column.AnchorBottom = 0.5f;
        column.GrowHorizontal = GrowDirection.End;
        column.GrowVertical = GrowDirection.Both;
        column.OffsetLeft = column.OffsetRight = 150f - 34f;
        column.OffsetTop = column.OffsetBottom = -40f;

        column.AddChild(new BrushTag(ChapterKey, "PanelHeader") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        column.AddChild(Spacer(30));
        column.AddChild(Indented(new Label { Text = "ui.placeholder.title", ThemeTypeVariation = "Subtitle" }));
        column.AddChild(Spacer(6));
        column.AddChild(Indented(new Label { Text = "ui.placeholder.body", ThemeTypeVariation = "BodyText" }));
        column.AddChild(Spacer(56));
        _back = new MenuItemButton("ui.common.back");
        column.AddChild(Indented(_back));
        _back.Pressed += GoBack;

        var hints = new InputHints { Name = "Hints", LayoutDirection = column.LayoutDirection };
        AddChild(hints);
        hints.AnchorLeft = hints.AnchorRight = 1f;
        hints.AnchorTop = hints.AnchorBottom = 1f;
        hints.GrowHorizontal = GrowDirection.Begin;
        hints.GrowVertical = GrowDirection.Begin;
        hints.OffsetLeft = hints.OffsetRight = -90f;
        hints.OffsetTop = hints.OffsetBottom = -70f;

        UiTheme.Changed += Recolour;
        Recolour();
        Callable.From(() => _back.GrabFocus()).CallDeferred();
    }

    public override void _ExitTree() => UiTheme.Changed -= Recolour;

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
        {
            GoBack();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            GoBack();
            GetViewport().SetInputAsHandled();
        }
        else if (GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            _back.GrabFocus();
        }
    }

    private static Control Spacer(float height) => new() { CustomMinimumSize = new Vector2(0, height), MouseFilter = MouseFilterEnum.Ignore };

    private static MarginContainer Indented(Control child)
    {
        // Text lines up with the tag's text, 34 px in from the tag's start.
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 34);
        margin.AddThemeConstantOverride("margin_right", 34);
        child.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        margin.AddChild(child);
        return margin;
    }

    private void Recolour() => _ground.Color = UiTheme.Palette("scrim");

    private void GoBack() => SceneFader.Instance.ChangeScene(MenuScene);
}
