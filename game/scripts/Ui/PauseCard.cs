using System;
using System.Linq;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The pause card, for the prologue and the investigation: "Paused" on a crimson tag, then
/// Resume, Options and a way back to the menu painted with the cream brush, flush to the reading
/// start and mirrored in Arabic, laid out like the prologue's other cards. While it is up the scene
/// tree is paused (the card alone keeps running) and the mouse is free. Esc (or the pad's B or
/// Start) and Resume put it down and raise <see cref="Resumed"/>; the scene that opened it gives the
/// walk and the mouse back. Options opens the main menu's own <see cref="OptionsPanel"/> beside the
/// card; Esc puts it away again.
/// <para>
/// With <see cref="SavesOnQuit"/> (the investigation), the way back is Save and return to menu: the
/// case is saved, then left for the menu, where Campaign continues it; if it cannot be saved, the card stays
/// up and says so, and the case goes on as it was (Resume, or try again). Without it (the prologue, which
/// nothing saves), it is Back to menu, which abandons the run, as the menu itself would. For a player who has
/// finished the prologue once, Skip prologue stands before it (<see cref="GameFlow.CanSkip"/>): one press, and the way
/// for those who cannot hold a key.
/// </para>
/// <para>With <see cref="Leaving"/> (the closing steps), Back to menu goes the scene's own way.</para>
/// </summary>
public partial class PauseCard : Control
{
    public const string MenuScene = "res://scenes/main_menu.tscn";

    private bool _closing;
    private VBoxContainer _column = null!;
    private InputHints _hints = null!;
    private OptionsPanel _options = null!;
    private bool _optionsOpen;
    private Label _error = null!;
    private MarginContainer _errorBox = null!;

    /// <summary>The card on screen, if any.</summary>
    public static PauseCard? Current { get; private set; }

    public MenuItemButton ResumeButton { get; private set; } = null!;

    public MenuItemButton OptionsButton { get; private set; } = null!;

    /// <summary>Goes back to the topic, with the case called off; null where there is none to go back to.</summary>
    public Action? ChangeTopic { get; init; }

    /// <summary>What Back to menu does instead of abandoning the run: the scene leaves for the menu itself. Null to abandon it.</summary>
    public Action? Leaving { get; init; }

    /// <summary>Change the topic, on the arrival; otherwise null.</summary>
    public MenuItemButton? TopicButton { get; private set; }

    /// <summary>Skip prologue, in the prologue of a player who may, or Skip the walk on the arrival; otherwise null.</summary>
    public MenuItemButton? SkipButton { get; private set; }

    /// <summary>Save and return to menu, or Back to menu in the prologue.</summary>
    public MenuItemButton MenuButton { get; private set; } = null!;

    /// <summary>Whether the way back saves the case first (the investigation) rather than abandoning it (the prologue).</summary>
    public bool SavesOnQuit { get; init; }

    /// <summary>Whether the options panel is open over the card.</summary>
    public bool OptionsOpen => _optionsOpen;

    public OptionsPanel Options => _options;

    /// <summary>Whether the card says the case could not be saved.</summary>
    public bool ShowsSaveFailure => _errorBox.Visible;

    /// <summary>The card was put down and the game goes on.</summary>
    public event Action? Resumed;

    /// <summary>Whether <paramref name="event"/> asks for the pause card: Esc (ui_cancel) or the pad's Start.</summary>
    public static bool IsRequest(InputEvent @event) =>
        (@event is InputEventKey && @event.IsActionPressed("ui_cancel"))
        || @event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start };

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this)
        {
            Current = null;
        }

        SettingsService.Instance.Changed -= OnSettingsChanged;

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
        LayoutDirection = Direction();

        // The stopped scene shows dimly through, as it does under the investigation's panels.
        var ground = new ColorRect { Color = UiTheme.Palette("scrim") with { A = 0.84f }, MouseFilter = MouseFilterEnum.Ignore };
        ground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(ground);

        var column = _column = new VBoxContainer { Name = "Column", LayoutDirection = LayoutDirection };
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
        OptionsButton = new MenuItemButton("ui.pause.options") { Name = "OptionsButton" };
        column.AddChild(Indented(OptionsButton));
        OptionsButton.Pressed += OpenOptions;
        if (!SavesOnQuit && GameFlow.CanSkip)
        {
            SkipButton = new MenuItemButton(ChangeTopic is null ? "ui.pause.skip_prologue" : "ui.pause.skip_arrival") { Name = "SkipButton" };
            column.AddChild(Indented(SkipButton));
            SkipButton.Pressed += Skip;
        }

        if (ChangeTopic is not null)
        {
            TopicButton = new MenuItemButton("ui.case.change_topic") { Name = "TopicButton" };
            column.AddChild(Indented(TopicButton));
            TopicButton.Pressed += BackToTopic;
        }

        MenuButton = SavesOnQuit
            ? new MenuItemButton("ui.pause.save_quit") { Name = "SaveQuitButton" }
            : new MenuItemButton("ui.case.back_to_menu") { Name = "MenuButton" };
        column.AddChild(Indented(MenuButton));

        // Said when Save and return could not save: the card stays, so the player can resume or try again.
        _error = new Label
        {
            Name = "SaveFailed",
            Text = "ui.save.failed",
            ThemeTypeVariation = "Subtitle",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(900, 0),
        };
        _errorBox = Indented(_error);
        _errorBox.AddThemeConstantOverride("margin_top", 28);
        _errorBox.Visible = false;
        column.AddChild(_errorBox);
        MenuButton.Pressed += SavesOnQuit ? SaveAndQuit : BackToMenu;
        LinkFocus();

        var hints = _hints = new InputHints { Name = "Hints", LayoutDirection = LayoutDirection };
        AddChild(hints);
        hints.AnchorLeft = hints.AnchorRight = 1f;
        hints.AnchorTop = hints.AnchorBottom = 1f;
        hints.GrowHorizontal = GrowDirection.Begin;
        hints.GrowVertical = GrowDirection.Begin;
        hints.OffsetLeft = hints.OffsetRight = -90f;
        hints.OffsetTop = hints.OffsetBottom = -70f;

        // The main menu's own options, at the end side and centred on the height, as the menu sets them.
        _options = new OptionsPanel { LayoutDirection = LayoutDirection };
        AddChild(_options);
        _options.AnchorLeft = _options.AnchorRight = 1f;
        _options.AnchorTop = _options.AnchorBottom = 0.5f;
        _options.GrowHorizontal = GrowDirection.Begin;
        _options.GrowVertical = GrowDirection.Both;
        _options.OffsetLeft = _options.OffsetRight = -170f;
        _options.OffsetTop = _options.OffsetBottom = 0f;
        _options.CloseRequested += CloseOptions;
        SettingsService.Instance.Changed += OnSettingsChanged;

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

        var back = IsRequest(@event) || @event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B };
        if (back && _optionsOpen)
        {
            GetViewport().SetInputAsHandled();
            CloseOptions();
        }
        else if (back)
        {
            GetViewport().SetInputAsHandled();
            Resume();
        }
        else if (GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            if (_optionsOpen)
            {
                _options.FocusFirst();
            }
            else
            {
                ResumeButton.GrabFocus();
            }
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

    /// <summary>Opens the options beside the card; the card's own entries step back until it is put away.</summary>
    public void OpenOptions()
    {
        if (_closing || _optionsOpen)
        {
            return;
        }

        _optionsOpen = true;
        SetEntriesEnabled(false);
        _column.Modulate = new Color(1, 1, 1, 0.5f);
        _options.Open();
    }

    private void CloseOptions()
    {
        if (!_optionsOpen)
        {
            return;
        }

        _optionsOpen = false;
        _options.Close();
        _column.Modulate = Colors.White;
        SetEntriesEnabled(true);
        OptionsButton.GrabFocus();
    }

    private MenuItemButton[] Entries =>
        [.. new[] { ResumeButton, OptionsButton, SkipButton, TopicButton, MenuButton }.OfType<MenuItemButton>()];

    private void SetEntriesEnabled(bool enabled)
    {
        foreach (var button in Entries)
        {
            button.FocusMode = enabled ? FocusModeEnum.All : FocusModeEnum.None;
            button.MouseFilter = enabled ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        }
    }

    /// <summary>Down the card and back up; the list stops at its ends.</summary>
    private void LinkFocus()
    {
        var buttons = Entries;
        for (var i = 0; i < buttons.Length; i++)
        {
            var previous = buttons[Math.Max(i - 1, 0)];
            var next = buttons[Math.Min(i + 1, buttons.Length - 1)];
            buttons[i].FocusNeighborTop = buttons[i].GetPathTo(previous);
            buttons[i].FocusNeighborBottom = buttons[i].GetPathTo(next);
            buttons[i].FocusPrevious = buttons[i].GetPathTo(previous);
            buttons[i].FocusNext = buttons[i].GetPathTo(next);
            buttons[i].FocusNeighborLeft = buttons[i].GetPathTo(buttons[i]);
            buttons[i].FocusNeighborRight = buttons[i].GetPathTo(buttons[i]);
        }
    }

    /// <summary>The language may change in the options: the card follows it to the other side.</summary>
    private void OnSettingsChanged(GameSettings settings)
    {
        var direction = Direction();
        LayoutDirection = direction;
        _column.LayoutDirection = direction;
        _hints.LayoutDirection = direction;
        _options.LayoutDirection = direction;
    }

    private static LayoutDirectionEnum Direction() =>
        SettingsService.Instance.CurrentLocale.IsRightToLeft ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;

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

    /// <summary>The case is saved, then left for the menu, where Campaign (or Tutorial) continues it.</summary>
    private void SaveAndQuit()
    {
        if (_closing || SceneFader.Instance.IsBusy)
        {
            return;
        }

        if (!SaveService.Instance.SaveNow("menu"))
        {
            // Nothing is lost: the case stays in play, and the card says so and stays up.
            GD.PushError("[pause] the case could not be saved; staying in the case.");
            _errorBox.Visible = true;
            UiSounds.Swish();
            MenuButton.GrabFocus();
            return;
        }

        _closing = true;

        // The save holds the case now: the menu continues it from there, not from memory.
        CaseGenerationService.Instance.Cancel();
        GetTree().Paused = false;
        SceneFader.Instance.ChangeScene(MenuScene);
    }

    private void BackToTopic()
    {
        if (_closing || SceneFader.Instance.IsBusy)
        {
            return;
        }

        _closing = true;
        GetTree().Paused = false;
        ChangeTopic?.Invoke();
    }

    private void Skip()
    {
        if (_closing || SceneFader.Instance.IsBusy)
        {
            return;
        }

        if (ChangeTopic is not null)
        {
            // The same scene goes on, under the waiting card.
            Resume();
            GameFlow.Skip();
            return;
        }

        _closing = true;
        GetTree().Paused = false;
        GameFlow.SkipPrologue();
    }

    private void BackToMenu()
    {
        if (_closing || SceneFader.Instance.IsBusy)
        {
            return;
        }

        _closing = true;
        GetTree().Paused = false;
        if (Leaving is not null)
        {
            Leaving();
            return;
        }

        // The run is abandoned, and nothing of it is kept.
        CaseGenerationService.Instance.Cancel();
        SceneFader.Instance.ChangeScene(MenuScene);
    }
}
