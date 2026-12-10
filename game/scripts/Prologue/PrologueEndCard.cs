using System;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// A card of the prologue's ending, over black: an optional heading on a crimson tag, one line
/// of copy in the subtitle face, and a cream-brushed button (Continue by default). Laid out like
/// the chapter placeholder, flush to the reading start and mirrored in Arabic. The discovery
/// scene shows two in turn: the three dead, then the sealed house.
/// </summary>
public partial class PrologueEndCard : Control
{
    private readonly string? _tagKey;
    private readonly string _bodyKey;
    private readonly string _buttonKey;
    private MenuItemButton _button = null!;
    private bool _pressed;

    public PrologueEndCard(string? tagKey, string bodyKey, string buttonKey = "ui.prologue.continue")
    {
        _tagKey = tagKey;
        _bodyKey = bodyKey;
        _buttonKey = buttonKey;
    }

    public PrologueEndCard()
        : this("ui.prologue.end_title", "prologue.discovery.three_dead")
    {
    }

    /// <summary>Raised once, when the button is pressed.</summary>
    public event Action? Continued;

    public MenuItemButton Button => _button;

    public override void _Ready()
    {
        Name = "EndCard";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var direction = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;

        // No hint bar: there is no going back from here, only on.
        var ground = new ColorRect { Color = UiTheme.Palette("scrim"), MouseFilter = MouseFilterEnum.Ignore };
        ground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(ground);

        var column = new VBoxContainer { Name = "Column", LayoutDirection = direction };
        column.AddThemeConstantOverride("separation", 0);
        AddChild(column);
        column.AnchorLeft = column.AnchorRight = 0f;
        column.AnchorTop = column.AnchorBottom = 0.5f;
        column.GrowHorizontal = GrowDirection.End;
        column.GrowVertical = GrowDirection.Both;
        column.OffsetLeft = column.OffsetRight = 150f - 34f;
        column.OffsetTop = column.OffsetBottom = -40f;

        if (_tagKey is not null)
        {
            column.AddChild(new BrushTag(_tagKey, "PanelHeader") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
            column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 30), MouseFilter = MouseFilterEnum.Ignore });
        }

        column.AddChild(Indented(new Label
        {
            Name = "Body",
            Text = _bodyKey,
            ThemeTypeVariation = "Subtitle",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(980, 0),
        }));
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 56), MouseFilter = MouseFilterEnum.Ignore });
        _button = new MenuItemButton(_buttonKey);
        column.AddChild(Indented(_button));
        _button.Pressed += Press;

        Modulate = new Color(1, 1, 1, 0);
        CreateTween().TweenProperty(this, "modulate:a", 1f, 1.2).SetTrans(Tween.TransitionType.Sine);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Callable.From(() => _button.GrabFocus()).CallDeferred();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            _button.GrabFocus();
        }
    }

    /// <summary>Fades the card out and frees it.</summary>
    public void Dismiss()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 0f, 0.5).SetTrans(Tween.TransitionType.Sine);
        tween.TweenCallback(Callable.From(QueueFree));
    }

    private void Press()
    {
        if (_pressed)
        {
            return;
        }

        _pressed = true;
        Continued?.Invoke();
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
