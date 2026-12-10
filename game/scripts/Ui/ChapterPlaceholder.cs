using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>Stand-in for chapters that are not built yet. Back (or Esc / B) returns to the menu.</summary>
public partial class ChapterPlaceholder : Control
{
    public const string MenuScene = "res://scenes/main_menu.tscn";

    private BrushHighlight _brush = null!;
    private MenuItemButton _back = null!;
    private VBoxContainer _column = null!;

    /// <summary>Translation key of the chapter that was chosen (shown as the heading).</summary>
    public static string ChapterKey { get; set; } = "ui.menu.campaign";

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        UiTheme.ApplyLocale(SettingsService.Instance.CurrentLocale);

        var bg = new ColorRect { Color = new Color(0.035f, 0.027f, 0.022f), MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(bg);
        var shade = new ColorRect
        {
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://ui/shaders/menu_shade.gdshader") },
            MouseFilter = MouseFilterEnum.Ignore,
        };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(shade);

        _brush = new BrushHighlight();
        AddChild(_brush);

        _column = new VBoxContainer
        {
            LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr,
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        _column.AddThemeConstantOverride("separation", 14);
        _column.SetAnchorsPreset(LayoutPreset.FullRect);
        _column.OffsetLeft = 200;
        _column.OffsetRight = -200;
        AddChild(_column);

        _column.AddChild(new Label { Text = ChapterKey, ThemeTypeVariation = "PanelHeader", HorizontalAlignment = HorizontalAlignment.Center });
        var rule = UiTheme.GoldRule(160);
        rule.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _column.AddChild(rule);
        _column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });
        _column.AddChild(new Label { Text = "ui.placeholder.title", ThemeTypeVariation = "Tagline", HorizontalAlignment = HorizontalAlignment.Center });
        _column.AddChild(new Label { Text = "ui.placeholder.body", HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, 0.7f) });
        _column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 48) });
        _back = new MenuItemButton("ui.common.back");
        _column.AddChild(_back);
        _back.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _back.Pressed += GoBack;
        _back.FocusEntered += () => _brush.SweepTo(_back, rtl);
        Callable.From(() => _back.GrabFocus()).CallDeferred();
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

    private void GoBack() => SceneFader.Instance.ChangeScene(MenuScene);
}
