using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// PLACEHOLDER end card for the prologue: the scrim, the title on a crimson tag, one line of
/// copy and Continue, which returns to the main menu. Laid out like the chapter placeholder,
/// flush to the reading start and mirrored in Arabic.
/// </summary>
public partial class PrologueEndCard : Control
{
    public const string MenuScene = "res://scenes/main_menu.tscn";

    private MenuItemButton _continue = null!;

    public override void _Ready()
    {
        Name = "EndCard";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;

        var ground = new ColorRect { Color = UiTheme.Palette("scrim"), MouseFilter = MouseFilterEnum.Ignore };
        ground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(ground);

        var column = new VBoxContainer { Name = "Column", LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr };
        column.AddThemeConstantOverride("separation", 0);
        AddChild(column);
        column.AnchorLeft = column.AnchorRight = 0f;
        column.AnchorTop = column.AnchorBottom = 0.5f;
        column.GrowHorizontal = GrowDirection.End;
        column.GrowVertical = GrowDirection.Both;
        column.OffsetLeft = column.OffsetRight = 150f - 34f;
        column.OffsetTop = column.OffsetBottom = -40f;

        column.AddChild(new BrushTag("ui.prologue.end_title", "PanelHeader") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 30) });
        column.AddChild(Indented(new Label { Text = "ui.prologue.end_body", ThemeTypeVariation = "Subtitle" }));
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 56) });
        _continue = new MenuItemButton("ui.prologue.continue");
        column.AddChild(Indented(_continue));
        _continue.Pressed += () => SceneFader.Instance.ChangeScene(MenuScene);

        Modulate = new Color(1, 1, 1, 0);
        CreateTween().TweenProperty(this, "modulate:a", 1f, 1.2).SetTrans(Tween.TransitionType.Sine);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Callable.From(() => _continue.GrabFocus()).CallDeferred();
    }

    private static MarginContainer Indented(Control child)
    {
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 34);
        margin.AddThemeConstantOverride("margin_right", 34);
        child.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        margin.AddChild(child);
        return margin;
    }
}
