using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// A small order card tucked in the top start corner: how many conversations she has fully
/// overheard, as a count and a row of pips, one per conversation, filling slice by slice as
/// she hears each line and crimson when the conversation is heard. It rests half faded and comes
/// up whenever a line counts (<see cref="Pulse"/>), with the stamp of the order book.
/// </summary>
public partial class ProgressCard : PanelContainer
{
    private const float Resting = 0.55f;

    private Label _count = null!;
    private PipRow _pips = null!;
    private CardShadow _shadow = null!;
    private Tween? _tween;
    private int _heard;
    private int _total;

    public override void _Ready()
    {
        Name = "ProgressCard";
        ThemeTypeVariation = "CardPanel";
        MouseFilter = MouseFilterEnum.Ignore;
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
        _pips = new PipRow { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(_pips);

        foreach (var label in new[] { title, _count })
        {
            label.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        }

        Modulate = new Color(1, 1, 1, Resting);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _count is not null)
        {
            WriteCount();
            _pips.QueueRedraw();
        }
    }

    /// <summary>Shows every conversation's progress: the count of whole ones, and a sliced pip for each.</summary>
    public void SetProgress(IReadOnlyList<GroupProgress> groups)
    {
        var heard = groups.Count(g => g.IsComplete);
        SetProgress(heard, groups.Count);
        _pips.Set(groups.Select(g => (g.Heard, g.Required)).ToArray());
    }

    /// <summary>A line counted: the card comes up and swells a moment, and the stamp sounds.</summary>
    public void Pulse()
    {
        UiSounds.Stamp();
        PivotOffset = Size / 2;
        _tween?.Kill();
        _tween = CreateTween();
        _tween.SetParallel();
        _tween.TweenProperty(this, "modulate:a", 1f, 0.15);
        _tween.TweenProperty(this, "scale", new Vector2(1.08f, 1.08f), 0.12).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _tween.Chain().TweenProperty(this, "scale", Vector2.One, 0.25).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.InOut);
        _tween.Chain().TweenInterval(3.5);
        _tween.Chain().TweenProperty(this, "modulate:a", Resting, 1.2);
    }

    public void SetProgress(int heard, int total)
    {
        var changed = heard != _heard;
        (_heard, _total) = (heard, total);
        WriteCount();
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

    private void WriteCount()
    {
        var locale = SettingsService.Instance.CurrentLocale;
        _count.Text = $"{NumberFormat.Integer(_heard, locale)} / {NumberFormat.Integer(_total, locale)}";
    }
}
