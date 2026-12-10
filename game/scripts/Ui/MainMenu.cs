using System.Collections.Generic;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The title-screen overlay: title, the five menu entries with the brush-stroke selection,
/// input hints, and the Options and Credits panels. Mirrors to the right for RTL locales.
/// </summary>
public partial class MainMenu : Control
{
    public const string PlaceholderScene = "res://scenes/chapter_placeholder.tscn";

    private const float SideMargin = 150f;
    private const float MenuBottom = 150f;
    private const float TitleTop = 118f;

    private readonly List<MenuItemButton> _items = [];
    private ColorRect _shade = null!;
    private ShaderMaterial _shadeMaterial = null!;
    private VBoxContainer _titleBlock = null!;
    private BrushHighlight _brush = null!;
    private VBoxContainer _menu = null!;
    private InputHints _hints = null!;
    private Control _scrim = null!;
    private OptionsPanel _options = null!;
    private CreditsPanel _credits = null!;
    private MenuPanel? _openPanel;
    private MenuItemButton? _selected;
    private bool _rtl;
    private Tween? _dimTween;

    public static MainMenu? Current { get; private set; }

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this)
        {
            Current = null;
        }

        SettingsService.Instance.Changed -= OnSettingsChanged;
    }

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        LayoutDirection = LayoutDirectionEnum.Ltr;

        _shadeMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://ui/shaders/menu_shade.gdshader") };
        _shade = new ColorRect { Material = _shadeMaterial, MouseFilter = MouseFilterEnum.Ignore };
        _shade.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_shade);

        BuildTitle();

        _brush = new BrushHighlight { Name = "Brush" };
        AddChild(_brush);

        _menu = new VBoxContainer { Name = "Menu" };
        _menu.AddThemeConstantOverride("separation", 2);
        AddChild(_menu);
        AddItem("ui.menu.campaign", () => StartChapter("ui.menu.campaign"));
        AddItem("ui.menu.tutorial", () => StartChapter("ui.menu.tutorial"));
        AddItem("ui.menu.options", () => OpenPanel(_options));
        AddItem("ui.menu.credits", () => OpenPanel(_credits));
        AddItem("ui.menu.quit", () => SceneFader.Instance.QuitGame());
        for (var i = 0; i < _items.Count; i++)
        {
            var prev = _items[(i + _items.Count - 1) % _items.Count];
            var next = _items[(i + 1) % _items.Count];
            _items[i].FocusNeighborTop = _items[i].GetPathTo(prev);
            _items[i].FocusNeighborBottom = _items[i].GetPathTo(next);
            _items[i].FocusPrevious = _items[i].GetPathTo(prev);
            _items[i].FocusNext = _items[i].GetPathTo(next);
        }

        _hints = new InputHints { Name = "Hints" };
        AddChild(_hints);

        _scrim = new Control { Name = "Scrim", MouseFilter = MouseFilterEnum.Ignore };
        _scrim.SetAnchorsPreset(LayoutPreset.FullRect);
        _scrim.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true } && _openPanel is not null)
            {
                ClosePanel();
            }
        };
        AddChild(_scrim);

        _options = new OptionsPanel();
        _credits = new CreditsPanel();
        AddChild(_options);
        AddChild(_credits);
        _options.CloseRequested += ClosePanel;
        _credits.CloseRequested += ClosePanel;

        SettingsService.Instance.Changed += OnSettingsChanged;
        ApplyLocale();
        PlayIntro();
    }

    /// <summary>Opens a panel by name ("options" or "credits"); used by the debug capture path.</summary>
    public void OpenPanelByName(string name)
    {
        switch (name)
        {
            case "options":
                _items[2].GrabFocus();
                OpenPanel(_options);
                break;
            case "credits":
                _items[3].GrabFocus();
                OpenPanel(_credits);
                break;
            default:
                break;
        }
    }

    public void FocusItem(int index)
    {
        if (index >= 0 && index < _items.Count)
        {
            _items[index].GrabFocus();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            if (_openPanel is not null)
            {
                ClosePanel();
            }
            else
            {
                _items[^1].GrabFocus();
            }

            GetViewport().SetInputAsHandled();
            return;
        }

        // Never leave keyboard or pad users without a visible selection.
        if (GetViewport().GuiGetFocusOwner() is null &&
            (@event.IsActionPressed("ui_up") || @event.IsActionPressed("ui_down") ||
             @event.IsActionPressed("ui_left") || @event.IsActionPressed("ui_right") ||
             @event.IsActionPressed("ui_accept")))
        {
            if (_openPanel is not null)
            {
                _openPanel.FocusFirst();
            }
            else
            {
                (_selected ?? _items[0]).GrabFocus();
            }

            GetViewport().SetInputAsHandled();
        }
    }

    private void BuildTitle()
    {
        _titleBlock = new VBoxContainer { Name = "TitleBlock", MouseFilter = MouseFilterEnum.Ignore };
        _titleBlock.AddThemeConstantOverride("separation", 10);
        AddChild(_titleBlock);
        _titleBlock.AddChild(new Label
        {
            Text = "Concessionaire’s Crime",
            ThemeTypeVariation = "Title",
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
        });
        var rule = UiTheme.GoldRule(220, 0.8f);
        rule.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _titleBlock.AddChild(rule);
        _titleBlock.AddChild(new Label
        {
            Text = "ui.title.tagline",
            ThemeTypeVariation = "Tagline",
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
        });
    }

    private void AddItem(string key, System.Action action)
    {
        var item = new MenuItemButton(key);
        _menu.AddChild(item);
        item.Pressed += () =>
        {
            if (_openPanel is null && !SceneFader.Instance.IsBusy)
            {
                action();
            }
        };
        item.FocusEntered += () =>
        {
            _selected = item;
            if (_openPanel is null)
            {
                _brush.SweepTo(item, _rtl);
            }
        };
        _items.Add(item);
    }

    private void StartChapter(string chapterKey)
    {
        ChapterPlaceholder.ChapterKey = chapterKey;
        SceneFader.Instance.ChangeScene(PlaceholderScene);
    }

    private void OpenPanel(MenuPanel panel)
    {
        if (_openPanel == panel)
        {
            return;
        }

        _openPanel?.Close();
        _openPanel = panel;
        foreach (var item in _items)
        {
            item.FocusMode = FocusModeEnum.None;
            item.MouseFilter = MouseFilterEnum.Ignore;
        }

        _scrim.MouseFilter = MouseFilterEnum.Stop;
        Dim(true);
        panel.Open();
    }

    private void ClosePanel()
    {
        if (_openPanel is null)
        {
            return;
        }

        _openPanel.Close();
        _openPanel = null;
        foreach (var item in _items)
        {
            item.FocusMode = FocusModeEnum.All;
            item.MouseFilter = MouseFilterEnum.Stop;
        }

        _scrim.MouseFilter = MouseFilterEnum.Ignore;
        Dim(false);
        (_selected ?? _items[0]).GrabFocus();
    }

    private void Dim(bool on)
    {
        _dimTween?.Kill();
        _dimTween = CreateTween().SetParallel();
        var a = on ? 0.35f : 1f;
        _dimTween.TweenProperty(_menu, "modulate:a", a, 0.2);
        _dimTween.TweenProperty(_brush, "modulate:a", on ? 0.3f : 1f, 0.2);
        _dimTween.TweenProperty(_titleBlock, "modulate:a", on ? 0.12f : 1f, 0.2);
        _dimTween.TweenMethod(Callable.From<float>(v => _shadeMaterial.SetShaderParameter("dim", v)),
            on ? 0f : 1f, on ? 1f : 0f, 0.25);
    }

    private void OnSettingsChanged(GameSettings settings) => ApplyLocale();

    private async void ApplyLocale()
    {
        var locale = SettingsService.Instance.CurrentLocale;
        _rtl = locale.IsRightToLeft;
        UiTheme.ApplyLocale(locale);
        var dir = _rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        foreach (var c in new Control[] { _titleBlock, _menu, _hints, _options, _credits })
        {
            c.LayoutDirection = dir;
        }

        _shadeMaterial.SetShaderParameter("rtl", _rtl);
        // The moonlit window sits on the right of the hall, so the RTL corner needs more shade.
        _shadeMaterial.SetShaderParameter("corner_strength", _rtl ? 0.97f : 0.82f);
        Pin(_titleBlock, top: true, SideMargin, TitleTop);
        Pin(_menu, top: false, SideMargin, MenuBottom);
        Pin(_hints, top: false, -90f, 58f, endSide: true);
        PinPanel(_options, 40f);
        PinPanel(_credits, 0f);

        // Text widths change with the language; re-place the stroke once layout settles.
        if (!IsInsideTree())
        {
            return;
        }

        var tree = GetTree();
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        if (IsInsideTree() && _selected is not null && IsInstanceValid(_selected))
        {
            _brush.SweepTo(_selected, _rtl, animate: _openPanel is null);
        }
    }

    /// <summary>
    /// Anchors a control to the start (or end) side, top or bottom. Anchors are written in
    /// left-to-right terms: Godot mirrors them itself for controls whose layout is RTL.
    /// </summary>
    private static void Pin(Control c, bool top, float side, float vertical, bool endSide = false)
    {
        var atRight = endSide;
        var margin = Mathf.Abs(side);
        c.AnchorLeft = c.AnchorRight = atRight ? 1f : 0f;
        c.AnchorTop = c.AnchorBottom = top ? 0f : 1f;
        c.GrowHorizontal = atRight ? GrowDirection.Begin : GrowDirection.End;
        c.GrowVertical = top ? GrowDirection.End : GrowDirection.Begin;
        c.OffsetLeft = c.OffsetRight = atRight ? -margin : margin;
        c.OffsetTop = c.OffsetBottom = top ? vertical : -vertical;
        c.ResetSize();
    }

    private static void PinPanel(Control panel, float below)
    {
        // Opposite side from the menu (Godot mirrors this for RTL), just below centre.
        const bool atRight = true;
        panel.AnchorLeft = panel.AnchorRight = atRight ? 1f : 0f;
        panel.AnchorTop = panel.AnchorBottom = 0.5f;
        panel.GrowHorizontal = atRight ? GrowDirection.Begin : GrowDirection.End;
        panel.GrowVertical = GrowDirection.Both;
        panel.OffsetLeft = panel.OffsetRight = atRight ? -190f : 190f;
        panel.OffsetTop = panel.OffsetBottom = below;
        panel.ResetSize();
    }

    private void PlayIntro()
    {
        _titleBlock.Modulate = new Color(1, 1, 1, 0);
        _hints.Modulate = new Color(1, 1, 1, 0);
        var tween = CreateTween().SetParallel();
        tween.TweenProperty(_titleBlock, "modulate:a", 1f, 1.6).SetDelay(0.6).SetTrans(Tween.TransitionType.Sine);
        for (var i = 0; i < _items.Count; i++)
        {
            _items[i].Modulate = new Color(1, 1, 1, 0);
            tween.TweenProperty(_items[i], "modulate:a", 1f, 0.6).SetDelay(1.2 + i * 0.09).SetTrans(Tween.TransitionType.Sine);
        }

        tween.TweenProperty(_hints, "modulate:a", 1f, 0.8).SetDelay(1.9);
        tween.Chain().TweenCallback(Callable.From(() =>
        {
            if (GetViewport().GuiGetFocusOwner() is null)
            {
                _items[0].GrabFocus();
            }
        }));
        _brush.Modulate = new Color(1, 1, 1, 0);
        var brushTween = CreateTween();
        brushTween.TweenInterval(1.3);
        brushTween.TweenCallback(Callable.From(() =>
        {
            _brush.Modulate = Colors.White;
            if (GetViewport().GuiGetFocusOwner() is null)
            {
                _items[0].GrabFocus();
            }
        }));
    }
}
