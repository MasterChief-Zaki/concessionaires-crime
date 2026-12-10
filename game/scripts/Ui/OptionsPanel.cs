using System.Globalization;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Godot;
using CoreWindowMode = Concessionaire.Core.Settings.WindowMode;

namespace Concessionaire.Game.Ui;

/// <summary>Language, volume, display mode and mouse sensitivity. Changes apply and save at once.</summary>
public partial class OptionsPanel : MenuPanel
{
    private CycleRow _language = null!;
    private SliderRow _volume = null!;
    private CycleRow _window = null!;
    private SliderRow _sensitivity = null!;

    private static SettingsService Settings => SettingsService.Instance;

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
            Percent);
        _window = new CycleRow(
            "ui.options.window_mode",
            () => Tr(Settings.Current.WindowMode == CoreWindowMode.Fullscreen
                ? "ui.options.window_mode.fullscreen"
                : "ui.options.window_mode.windowed"),
            _ => Settings.Update(s => s.WithWindowMode(
                s.WindowMode == CoreWindowMode.Fullscreen ? CoreWindowMode.Windowed : CoreWindowMode.Fullscreen)));
        _sensitivity = new SliderRow(
            "ui.options.mouse_sensitivity", GameSettings.MinMouseSensitivity, GameSettings.MaxMouseSensitivity, 0.05, 0.1,
            () => Settings.Current.MouseSensitivity,
            v => Settings.Update(s => s.WithMouseSensitivity((float)v)),
            v => v.ToString("0.00", CultureInfo.InvariantCulture) + "×");

        Body.AddChild(_language);
        Body.AddChild(_volume);
        Body.AddChild(_window);
        Body.AddChild(_sensitivity);
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 26) });

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 18);
        Body.AddChild(buttons);
        AddPanelButton(buttons, "ui.options.reset", () => Settings.Update(_ => GameSettings.Defaults
            .WithLocale(Settings.Current.Locale)
            .WithWindowMode(Settings.Current.WindowMode)));
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        AddPanelButton(buttons, "ui.common.back", RequestClose);

        Settings.Changed += OnSettingsChanged;
    }

    public override void _ExitTree() => Settings.Changed -= OnSettingsChanged;

    public override void FocusFirst() => _language.GrabFocus();

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _window is not null)
        {
            _window.Refresh();
        }
    }

    private void OnSettingsChanged(GameSettings settings)
    {
        _language.Refresh();
        _volume.Refresh();
        _window.Refresh();
        _sensitivity.Refresh();
    }

    private static string Percent(double value)
    {
        var n = Mathf.RoundToInt(value).ToString(CultureInfo.InvariantCulture);
        return TranslationServer.GetLocale().StartsWith("fr", System.StringComparison.Ordinal) ? n + " %" : n + "%";
    }
}
