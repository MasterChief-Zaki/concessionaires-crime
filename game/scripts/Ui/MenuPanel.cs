using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>Base for the panels that open beside the main menu (Options, Credits).</summary>
public abstract partial class MenuPanel : PanelContainer
{
    private Tween? _tween;

    public event Action? CloseRequested;

    protected VBoxContainer Body { get; private set; } = null!;

    public abstract void FocusFirst();

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(880, 0);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Body = new VBoxContainer();
        Body.AddThemeConstantOverride("separation", 6);
        AddChild(Body);
    }

    public void Open()
    {
        Visible = true;
        _tween?.Kill();
        Modulate = new Color(1, 1, 1, 0);
        _tween = CreateTween().SetParallel();
        _tween.TweenProperty(this, "modulate:a", 1f, 0.22).SetTrans(Tween.TransitionType.Sine);
        FocusFirst();
    }

    public void Close()
    {
        _tween?.Kill();
        _tween = CreateTween();
        _tween.TweenProperty(this, "modulate:a", 0f, 0.15).SetTrans(Tween.TransitionType.Sine);
        _tween.TweenCallback(Callable.From(() => Visible = false));
    }

    protected void RequestClose() => CloseRequested?.Invoke();

    protected void AddHeader(string key)
    {
        Body.AddChild(new Label { Text = key, ThemeTypeVariation = "PanelHeader" });
        var rule = UiTheme.GoldRule(140);
        rule.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        Body.AddChild(rule);
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 22) });
    }

    protected Button AddPanelButton(Container parent, string key, Action onPressed)
    {
        var button = new Button
        {
            Text = key,
            ThemeTypeVariation = "PanelButton",
            FocusMode = FocusModeEnum.All,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        button.Pressed += onPressed;
        button.MouseEntered += () => button.GrabFocus();
        parent.AddChild(button);
        return button;
    }
}
