using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// Base for the panels that open beside the main menu (Options, Credits): buff card stock
/// with 4 px die-cut corners, a hard 10 px drop and a soft shadow, and the title on a crimson
/// brush band that bleeds 14 px past the card's top and start edges.
/// </summary>
public abstract partial class MenuPanel : PanelContainer
{
    private Tween? _tween;
    private CardShadow _shadow = null!;

    public event Action? CloseRequested;

    protected VBoxContainer Body { get; private set; } = null!;

    /// <summary>Card width in base pixels.</summary>
    protected virtual float CardWidth => 720;

    public abstract void FocusFirst();

    public override void _Ready()
    {
        ThemeTypeVariation = "CardPanel";
        CustomMinimumSize = new Vector2(CardWidth, 0);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        _shadow = new CardShadow { ShowBehindParent = true };
        AddChild(_shadow);
        Body = new VBoxContainer();
        Body.AddThemeConstantOverride("separation", 0);
        AddChild(Body);
        Resized += () => _shadow.Resize(Size);
        // Containers never shrink on their own: wrapped labels report a tall minimum while
        // the card is first laid out narrow, so fit the card again whenever its content changes.
        Body.MinimumSizeChanged += FitLater;
        UiTheme.Changed += QueueRedraw;
        GetViewport().SizeChanged += FitLater;
    }

    public override void _ExitTree()
    {
        UiTheme.Changed -= QueueRedraw;
        GetViewport().SizeChanged -= FitLater;
    }

    public override void _Draw()
    {
        // Act II: soot over the card, toward a charred end edge. Drawn over the card stock,
        // under the panel's contents.
        var overlay = UiTheme.CardOverlay(IsLayoutRtl());
        if (overlay is not null)
        {
            DrawTextureRect(overlay, new Rect2(Vector2.Zero, Size), false);
        }
    }

    /// <summary>Puts the card up, with the focus on it unless <paramref name="focus"/> is false.</summary>
    public void Open(bool focus = true)
    {
        Visible = true;
        Fit();
        _tween?.Kill();
        Modulate = new Color(1, 1, 1, 0);
        _tween = CreateTween().SetParallel();
        _tween.TweenProperty(this, "modulate:a", 1f, 0.18).SetTrans(Tween.TransitionType.Sine);
        if (focus)
        {
            FocusFirst();
        }
    }

    public void Close()
    {
        _tween?.Kill();
        _tween = CreateTween();
        _tween.TweenProperty(this, "modulate:a", 0f, 0.12);
        _tween.TweenCallback(Callable.From(() => Visible = false));
    }

    /// <summary>
    /// Shrinks the card to its minimum size about its anchor point: collapsing the offsets
    /// lets the grow directions place it again (Godot's ResetSize keeps the top-left corner).
    /// </summary>
    public void Fit()
    {
        var x = GrowHorizontal switch
        {
            GrowDirection.Begin => OffsetRight,
            GrowDirection.End => OffsetLeft,
            _ => (OffsetLeft + OffsetRight) / 2f,
        };
        var y = GrowVertical switch
        {
            GrowDirection.Begin => OffsetBottom,
            GrowDirection.End => OffsetTop,
            _ => (OffsetTop + OffsetBottom) / 2f,
        };
        OffsetLeft = OffsetRight = x;

        // Offsets set to what they are change nothing, so one is moved away first. A new window size leaves the card shorter
        // than its text, whose lines are measured afresh, and only this works the size out again.
        OffsetBottom = y + 1;
        OffsetTop = OffsetBottom = y;
    }

    private void FitLater() => Callable.From(Fit).CallDeferred();

    protected void RequestClose() => CloseRequested?.Invoke();

    protected void AddHeader(string key) => Body.AddChild(new PanelTitleBand(key));

    protected CardButton AddPanelButton(Container parent, string key, Action onPressed)
    {
        var button = new CardButton(key);
        button.Pressed += onPressed;
        parent.AddChild(button);
        return button;
    }
}
