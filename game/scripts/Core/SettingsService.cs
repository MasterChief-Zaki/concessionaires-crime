using System;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Ui;
using Godot;
using CoreWindowMode = Concessionaire.Core.Settings.WindowMode;

namespace Concessionaire.Game.Core;

/// <summary>
/// Autoload that owns the player's settings: loads <c>user://settings.cfg</c> at start,
/// applies every value to the engine, and saves whenever something changes.
/// </summary>
public partial class SettingsService : Node
{
    public const string FilePath = "user://settings.cfg";

    private static SettingsService? _instance;

    public static SettingsService Instance =>
        _instance ?? throw new InvalidOperationException("The Settings autoload is not ready yet.");

    public GameSettings Current { get; private set; } = GameSettings.Defaults;

    public Locale CurrentLocale => Locales.Resolve(Current.Locale);

    /// <summary>When false (debug captures), changes apply but are not written to disk.</summary>
    public bool PersistChanges { get; set; } = true;

    public event Action<GameSettings>? Changed;

    public override void _EnterTree() => _instance = this;

    public override void _ExitTree()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    public override void _Ready()
    {
        Current = Load();
        Apply(Current, previous: null);
        UiTheme.TrackWindow(GetTree().Root);
    }

    public void Update(Func<GameSettings, GameSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var previous = Current;
        var next = change(previous);
        if (next == previous)
        {
            return;
        }

        Current = next;
        Apply(next, previous);
        if (PersistChanges)
        {
            Save(next);
        }

        Changed?.Invoke(next);
    }

    private static GameSettings Load()
    {
        if (!FileAccess.FileExists(FilePath))
        {
            // First run: follow the system language when we ship it, and spare a graphics card that is not a card.
            var weak = RenderingServer.GetVideoAdapterType() is RenderingDevice.DeviceType.IntegratedGpu or RenderingDevice.DeviceType.Cpu;
            return GameSettings.Defaults.WithLocale(OS.GetLocale()).WithWindowView(weak ? WindowView.Simple : WindowView.Full);
        }

        using var file = FileAccess.Open(FilePath, FileAccess.ModeFlags.Read);
        return SettingsFile.Parse(file?.GetAsText());
    }

    private static void Save(GameSettings settings)
    {
        try
        {
            SettingsFile.Write(ProjectSettings.GlobalizePath(FilePath), settings);
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Could not write {FilePath}: {exception.Message}");
        }
    }

    private static void Apply(GameSettings settings, GameSettings? previous)
    {
        TranslationServer.SetLocale(settings.Locale);
        UiTheme.ReducedMotion = settings.ReducedMotion;
        if (previous is null || previous.Locale != settings.Locale)
        {
            UiTheme.Apply(Locales.Resolve(settings.Locale));
        }

        AudioMix.ApplyMasterVolume(settings.MasterVolume);
        foreach (var bus in Enum.GetValues<VolumeBus>())
        {
            AudioMix.ApplyBusVolume(bus, settings.Volume(bus));
        }

        if (previous is null || previous.WindowMode != settings.WindowMode)
        {
            DisplayServer.WindowSetMode(settings.WindowMode == CoreWindowMode.Fullscreen
                ? DisplayServer.WindowMode.Fullscreen
                : DisplayServer.WindowMode.Windowed);
        }
    }
}
