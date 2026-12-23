using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A button with no box: focus (and hover, which moves focus) lays a brush ground behind the
/// label and turns the letters to the focus ink; a press flares the brush to milk-glass and
/// squashes the button to 0.94 and back. Presses fire on release for the mouse and on press
/// for keys and pads.
/// </summary>
public abstract partial class PaintedButton : Button
{
    private static readonly StringName[] FontColors =
    [
        "font_color", "font_focus_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color",
    ];

    private FocusInk _ink = null!;
    private Tween? _squash;

    protected PaintedButton(BrushRole role, bool ninePatch)
    {
        Brush = new BrushGround(role, ninePatch) { Name = "Brush", ShowBehindParent = true };
    }

    /// <summary>The translation key shown on the button.</summary>
    public string Key { get; protected init; } = string.Empty;

    protected BrushGround Brush { get; }

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddChild(Brush);
        _ink = new FocusInk(this, () => ThemeColor("font_color"), () => ThemeColor("focus_ink"), ApplyInk);
        _ink.Refresh();
        MouseEntered += () =>
        {
            if (FocusMode != FocusModeEnum.None && !HasFocus())
            {
                GrabFocus();
            }
        };
        FocusEntered += () =>
        {
            Brush.Paint();
            _ink.Focus();
            UiSounds.Swish();
        };
        FocusExited += () =>
        {
            Brush.Fade();
            _ink.Unfocus();
        };
        Pressed += PlayPress;
        Resized += LayoutBrush;
        // The button may already be at its final size, and then no Resized follows to place the brush.
        LayoutBrush();
        UiTheme.Changed += OnUiThemeChanged;
    }

    public override void _ExitTree() => UiTheme.Changed -= OnUiThemeChanged;

    public override void _GuiInput(InputEvent @event)
    {
        // Keys and pads press on the way down; the mouse keeps Godot's press-on-release.
        if (@event is not InputEventMouse && @event.IsActionPressed("ui_accept") && !@event.IsEcho())
        {
            AcceptEvent();
            if (!Disabled)
            {
                EmitSignal(BaseButton.SignalName.Pressed);
            }
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationLayoutDirectionChanged && _ink is not null)
        {
            LayoutBrush();
        }
    }

    /// <summary>Places <see cref="Brush"/> for the current size and direction.</summary>
    protected abstract void LayoutBrush();

    /// <summary>After the shared theme was rebuilt (language, act or screen size changed).</summary>
    protected virtual void ThemeUpdated()
    {
        _ink.Refresh();
        LayoutBrush();
    }

    private void OnUiThemeChanged() => Callable.From(ThemeUpdated).CallDeferred();

    // Read from the shared theme, not this control: the ink itself is applied as overrides.
    private Color ThemeColor(string name) => UiTheme.Shared.GetColor(name, ThemeTypeVariation);

    private void ApplyInk(Color color)
    {
        foreach (var name in FontColors)
        {
            AddThemeColorOverride(name, color);
        }
    }

    private void PlayPress()
    {
        Brush.Flare();
        UiSounds.Stamp();
        if (UiTheme.ReducedMotion)
        {
            return;
        }

        _squash?.Kill();
        PivotOffset = Size / 2;
        var half = UiTheme.Constant("squash_ms", "Brush") / 2000.0;
        var low = UiTheme.Constant("squash_percent", "Brush") / 100f;
        _squash = CreateTween();
        _squash.TweenInterval(UiTheme.Constant("flare_ms", "Brush") / 1000.0);
        _squash.TweenProperty(this, "scale:y", low, half).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _squash.TweenProperty(this, "scale:y", 1f, half).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
    }
}
