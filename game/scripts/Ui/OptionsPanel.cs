using System;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Godot;
using CoreWindowMode = Concessionaire.Core.Settings.WindowMode;

namespace Concessionaire.Game.Ui;

/// <summary>
/// Language, volume, display mode, mouse sensitivity and reduced motion, which apply and save at
/// once; then the player's OpenRouter key (<see cref="OpenRouterSection"/>).
/// </summary>
public partial class OptionsPanel : MenuPanel
{
    private CycleRow _language = null!;
    private Label _writtenIn = null!;
    private MarginContainer _writtenInBox = null!;
    private SliderRow _volume = null!;
    private SliderRow[] _busVolumes = null!;
    private ToggleRow _window = null!;
    private ToggleRow _windowView = null!;
    private SliderRow _sensitivity = null!;
    private ToggleRow _reducedMotion = null!;
    private OpenRouterSection _openRouter = null!;

    private static SettingsService Settings => SettingsService.Instance;

    /// <summary>
    /// What to say under the language row over a case that a model wrote in another language and that keeps it; null, as in
    /// the main menu, where no case is being played.
    /// </summary>
    public string? WrittenCaseKey { get; init; }

    public override void _Ready()
    {
        base._Ready();
        Name = "OptionsPanel";
        AddHeader("ui.options.title");

        _language = new CycleRow(
            "ui.options.language",
            () => Settings.CurrentLocale.Endonym,
            step => Settings.Update(s => s.WithLocale(Locales.Cycle(Settings.CurrentLocale, step).Code)));
        _volume = new SliderRow(
            "ui.options.master_volume", 0, 100, 1, 5,
            () => Settings.Current.MasterVolume * 100.0,
            v => Settings.Update(s => s.WithMasterVolume((float)(v / 100.0))),
            v => NumberFormat.Percent(Mathf.RoundToInt(v), Settings.CurrentLocale));
        _busVolumes =
        [
            BusRow("ui.options.music_volume", VolumeBus.Music),
            BusRow("ui.options.ambience_volume", VolumeBus.Ambience),
            BusRow("ui.options.voice_volume", VolumeBus.Voice),
            BusRow("ui.options.sfx_volume", VolumeBus.Sfx),
        ];
        _window = new ToggleRow(
            "ui.options.window_mode",
            "ui.options.window_mode.windowed",
            "ui.options.window_mode.fullscreen",
            () => Settings.Current.WindowMode == CoreWindowMode.Fullscreen ? 1 : 0,
            i => Settings.Update(s => s.WithWindowMode(i == 1 ? CoreWindowMode.Fullscreen : CoreWindowMode.Windowed)));
        _windowView = new ToggleRow(
            "ui.options.window_view",
            "ui.options.window_view.simple",
            "ui.options.window_view.full",
            () => (int)Settings.Current.WindowView,
            i => Settings.Update(s => s.WithWindowView((WindowView)i)));
        _sensitivity = new SliderRow(
            "ui.options.mouse_sensitivity", GameSettings.MinMouseSensitivity, GameSettings.MaxMouseSensitivity, 0.05, 0.1,
            () => Settings.Current.MouseSensitivity,
            v => Settings.Update(s => s.WithMouseSensitivity((float)v)),
            v => NumberFormat.Fixed(v, 2, Settings.CurrentLocale));
        _reducedMotion = new ToggleRow(
            "ui.options.reduced_motion",
            "ui.options.reduced_motion.off",
            "ui.options.reduced_motion.on",
            () => Settings.Current.ReducedMotion ? 1 : 0,
            i => Settings.Update(s => s.WithReducedMotion(i == 1)));

        Body.AddChild(_language);
        _writtenIn = new Label
        {
            Name = "WrittenIn",
            ThemeTypeVariation = "OptionLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _writtenIn.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.78f });
        _writtenInBox = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        _writtenInBox.AddThemeConstantOverride("margin_left", 22);
        _writtenInBox.AddThemeConstantOverride("margin_right", 22);
        _writtenInBox.AddThemeConstantOverride("margin_bottom", 8);
        _writtenInBox.AddChild(_writtenIn);
        Body.AddChild(_writtenInBox);
        Body.AddChild(_volume);
        foreach (var row in _busVolumes)
        {
            Body.AddChild(row);
        }

        Body.AddChild(_window);
        Body.AddChild(_windowView);
        Body.AddChild(_sensitivity);
        Body.AddChild(_reducedMotion);
        _openRouter = new OpenRouterSection();
        Body.AddChild(_openRouter);
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 22) });

        // The default button sits at the end edge, the secondary one at the start.
        var buttons = new HBoxContainer();
        Body.AddChild(buttons);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        AddPanelButton(buttons, "ui.options.reset", () => Settings.Update(_ => GameSettings.Defaults
            .WithLocale(Settings.Current.Locale)
            .WithWindowMode(Settings.Current.WindowMode)
            .WithWindowView(Settings.Current.WindowView)));
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        AddPanelButton(buttons, "ui.common.back", RequestClose);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12) });

        Settings.Changed += OnSettingsChanged;
        SayWrittenIn();
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        Settings.Changed -= OnSettingsChanged;
    }

    private static SliderRow BusRow(string key, VolumeBus bus) => new(
        key, 0, 100, 1, 5,
        () => Settings.Current.Volume(bus) * 100.0,
        v => Settings.Update(s => s.WithVolume(bus, (float)(v / 100.0))),
        v => NumberFormat.Percent(Mathf.RoundToInt(v), Settings.CurrentLocale));

    public override void FocusFirst() => _language.GrabFocus();

    /// <summary>
    /// The line that a case stays in the language it was written in, <paramref name="key"/> with that language's own name;
    /// empty when the player's is the same, or no such case is meant.
    /// </summary>
    public static string WrittenInLine(string key, Locale? writtenIn) => writtenIn is null || writtenIn == Settings.CurrentLocale
        ? string.Empty
        : TranslationServer.Translate(key).ToString().Replace("{0}", writtenIn.Endonym, StringComparison.Ordinal);

    private void SayWrittenIn()
    {
        _writtenIn.Text = WrittenCaseKey is { } key ? WrittenInLine(key, CaseGenerationService.Instance.WrittenIn) : string.Empty;
        _writtenInBox.Visible = _writtenIn.Text.Length > 0;
    }

    private void OnSettingsChanged(GameSettings settings)
    {
        _language.Refresh();
        SayWrittenIn();
        _volume.Refresh();
        foreach (var row in _busVolumes)
        {
            row.Refresh();
        }

        _window.Refresh();
        _windowView.Refresh();
        _sensitivity.Refresh();
        _reducedMotion.Refresh();
    }
}
