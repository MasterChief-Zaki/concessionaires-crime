using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// Letter colour that follows a brush ground: on focus it turns to the focus ink 40 ms after
/// the brush starts, over 90 ms; on unfocus it goes back over the brush's 120 ms fade.
/// </summary>
public sealed class FocusInk
{
    private readonly Node _owner;
    private readonly Func<Color> _rest;
    private readonly Func<Color> _focus;
    private readonly Action<Color> _apply;
    private Tween? _tween;
    private float _amount;

    public FocusInk(Node owner, Func<Color> rest, Func<Color> focus, Action<Color> apply)
    {
        _owner = owner;
        _rest = rest;
        _focus = focus;
        _apply = apply;
    }

    public void Focus(bool animate = true) => To(1f, animate,
        UiTheme.Constant("focus_delay_ms", "Brush") / 1000.0, UiTheme.Constant("ink_ms", "Brush") / 1000.0);

    public void Unfocus(bool animate = true) => To(0f, animate, 0, UiTheme.Constant("fade_ms", "Brush") / 1000.0);

    /// <summary>Re-applies the current mix, e.g. after the theme changed.</summary>
    public void Refresh() => _apply(_rest().Lerp(_focus(), _amount));

    private void To(float target, bool animate, double delay, double seconds)
    {
        _tween?.Kill();
        if (!animate || !_owner.IsInsideTree() || UiTheme.Constant("flash_frames", "Brush") > 0)
        {
            Set(target);
            return;
        }

        _tween = _owner.CreateTween();
        if (delay > 0)
        {
            _tween.TweenInterval(delay);
        }

        _tween.TweenMethod(Callable.From<float>(Set), _amount, target, seconds);
    }

    private void Set(float amount)
    {
        _amount = amount;
        Refresh();
    }
}
