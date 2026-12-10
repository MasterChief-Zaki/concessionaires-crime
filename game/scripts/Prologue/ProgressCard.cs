using Concessionaire.Core.Localization;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// A small order card tucked in the top start corner: how many conversations she has fully
/// overheard, as a count and a row of pips (filled crimson when heard). It rests half faded
/// and comes up, with a slight lift, whenever the count changes.
/// </summary>
public partial class ProgressCard : PanelContainer
{
    private const float Resting = 0.55f;

    private Label _count = null!;
    private Pips _pips = null!;
    private CardShadow _shadow = null!;
    private Tween? _tween;
    private int _heard;

    public override void _Ready()
    {
        Name = "ProgressCard";
        ThemeTypeVariation = "CardPanel";
        MouseFilter = MouseFilterEnum.Ignore;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        _shadow = new CardShadow { ShowBehindParent = true };
        AddChild(_shadow);
        Resized += () => _shadow.Resize(Size);

        var body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", 4);
        AddChild(body);
        var title = new Label { Text = "ui.prologue.progress", ThemeTypeVariation = "HintLabel", MouseFilter = MouseFilterEnum.Ignore };
        body.AddChild(title);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 16);
        body.AddChild(row);
        _count = new Label { ThemeTypeVariation = "Subtitle", AutoTranslateMode = AutoTranslateModeEnum.Disabled, MouseFilter = MouseFilterEnum.Ignore };
        row.AddChild(_count);
        _pips = new Pips { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(_pips);

        foreach (var label in new[] { title, _count })
        {
            label.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        }

        Modulate = new Color(1, 1, 1, Resting);
    }

    public void SetProgress(int heard, int total)
    {
        var changed = heard != _heard;
        _heard = heard;
        var locale = SettingsService.Instance.CurrentLocale;
        _count.Text = $"{NumberFormat.Integer(heard, locale)} / {NumberFormat.Integer(total, locale)}";
        _pips.Set(heard, total);
        if (changed)
        {
            _tween?.Kill();
            _tween = CreateTween();
            _tween.TweenProperty(this, "modulate:a", 1f, 0.25);
            _tween.TweenInterval(3.5);
            _tween.TweenProperty(this, "modulate:a", Resting, 1.2);
        }
    }

    private sealed partial class Pips : Control
    {
        private int _filled;
        private int _total;

        public void Set(int filled, int total)
        {
            _filled = filled;
            _total = total;
            CustomMinimumSize = new Vector2((total * 26) - 8, 18);
            QueueRedraw();
        }

        public override void _Draw()
        {
            var rtl = IsLayoutRtl();
            for (var i = 0; i < _total; i++)
            {
                var x = 9 + (i * 26);
                var center = new Vector2(rtl ? Size.X - x : x, Size.Y / 2);
                if (i < _filled)
                {
                    DrawCircle(center, 8, UiTheme.Palette("accent"));
                }
                else
                {
                    DrawArc(center, 7, 0, Mathf.Tau, 24, UiTheme.Palette("ink") with { A = 0.6f }, 2, true);
                }
            }
        }
    }
}
