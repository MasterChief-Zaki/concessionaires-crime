using System;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The pause card, for the prologue and the investigation: "Paused" on a crimson tag, then
/// Resume and Back to menu painted with the cream brush, flush to the reading start and mirrored
/// in Arabic, laid out like the prologue's other cards. While it is up the scene tree is paused
/// (the card alone keeps running) and the mouse is free. Esc (or the pad's B or Start) and Resume
/// put it down and raise <see cref="Resumed"/>; the scene that opened it gives the walk and the
/// mouse back. Back to menu abandons the run: the case is cancelled, as the menu itself would.
/// Nothing is saved.
/// </summary>
public partial class PauseCard : Control
{
    public const string MenuScene = "res://scenes/main_menu.tscn";

    private bool _closing;

    /// <summary>The card on screen, if any.</summary>
    public static PauseCard? Current { get; private set; }

    public MenuItemButton ResumeButton { get; private set; } = null!;

    public MenuItemButton MenuButton { get; private set; } = null!;

    /// <summary>The card was put down and the game goes on.</summary>
    public event Action? Resumed;

    /// <summary>Whether <paramref name="event"/> asks for the pause card: Esc (ui_cancel) or the pad's Start.</summary>
    public static bool IsRequest(InputEvent @event) =>
        @event.IsActionPressed("ui_cancel")
        || @event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start };

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this)
        {
            Current = null;
        }

        // Never leave the game paused behind a card that is gone.
        if (IsInsideTree())
        {
            GetTree().Paused = false;
        }
    }

    public override void _Ready()
    {
        Name = "PauseCard";
        ProcessMode = ProcessModeEnum.Always;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;

        // The stopped scene shows dimly through, as it does under the investigation's panels.
        var ground = new ColorRect { Color = UiTheme.Palette("scrim") with { A = 0.84f }, MouseFilter = MouseFilterEnum.Ignore };
        ground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(ground);

        var column = new VBoxContainer { Name = "Column", LayoutDirection = LayoutDirection };
        column.AddThemeConstantOverride("separation", 0);
        AddChild(column);
        // Start side, a little above the middle, as the prologue's cards sit; Godot mirrors the anchors for RTL.
        column.AnchorLeft = column.AnchorRight = 0f;
        column.AnchorTop = column.AnchorBottom = 0.5f;
        column.GrowHorizontal = GrowDirection.End;
        column.GrowVertical = GrowDirection.Both;
        column.OffsetLeft = column.OffsetRight = 150f - 34f;
        column.OffsetTop = column.OffsetBottom = -40f;

        column.AddChild(new BrushTag("ui.pause.title", "PanelHeader") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        column.AddChild(Spacer(56));
        ResumeButton = new MenuItemButton("ui.pause.resume") { Name = "ResumeButton" };
        column.AddChild(Indented(ResumeButton));
        ResumeButton.Pressed += Resume;
        MenuButton = new MenuItemButton("ui.case.back_to_menu") { Name = "MenuButton" };
        column.AddChild(Indented(MenuButton));
        MenuButton.Pressed += BackToMenu;

        var hints = new InputHints { Name = "Hints", LayoutDirection = LayoutDirection };
        AddChild(hints);
        hints.AnchorLeft = hints.AnchorRight = 1f;
        hints.AnchorTop = hints.AnchorBottom = 1f;
        hints.GrowHorizontal = GrowDirection.Begin;
        hints.GrowVertical = GrowDirection.Begin;
        hints.OffsetLeft = hints.OffsetRight = -90f;
        hints.OffsetTop = hints.OffsetBottom = -70f;

        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        if (!UiTheme.ReducedMotion)
        {
            Modulate = new Color(1, 1, 1, 0);
            CreateTween().TweenProperty(this, "modulate:a", 1f, 0.25).SetTrans(Tween.TransitionType.Sine);
        }

        Callable.From(() => ResumeButton.GrabFocus()).CallDeferred();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_closing)
        {
            return;
        }

        if (IsRequest(@event) || @event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B })
        {
            GetViewport().SetInputAsHandled();
            Resume();
        }
        else if (GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            ResumeButton.GrabFocus();
        }
    }

    /// <summary>Puts the card down: the game goes on where it stopped.</summary>
    public void Resume()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        GetTree().Paused = false;
        Resumed?.Invoke();
        QueueFree();
    }

    private static Control Spacer(float height) => new() { CustomMinimumSize = new Vector2(0, height), MouseFilter = MouseFilterEnum.Ignore };

    private static MarginContainer Indented(Control child)
    {
        // The buttons line up with the tag's text, 34 px in from the tag's start.
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 34);
        margin.AddThemeConstantOverride("margin_right", 34);
        child.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        margin.AddChild(child);
        return margin;
    }

    private void BackToMenu()
    {
        if (_closing || SceneFader.Instance.IsBusy)
        {
            return;
        }

        _closing = true;
        // The run is abandoned: a case still being written is stopped, and an unfinished one is not kept.
        CaseGenerationService.Instance.Cancel();
        GetTree().Paused = false;
        SceneFader.Instance.ChangeScene(MenuScene);
    }
}
