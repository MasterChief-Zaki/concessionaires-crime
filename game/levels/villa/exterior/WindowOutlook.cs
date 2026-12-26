using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Levels.Villa.Exterior;

/// <summary>
/// What the villa's windows look out on, as the player's settings ask: the whole outside (the house's fronts, garden,
/// terrace and yard) or the simple one for weak graphics cards. Only the chosen one is ever loaded.
/// </summary>
public partial class WindowOutlook : Node3D
{
    private const string FullScene = "res://levels/villa/exterior/villa_outside.tscn";
    private const string SimpleScene = "res://levels/villa/exterior/villa_exterior.tscn";

    private WindowView _shown;
    private Node? _outside;

    /// <summary>The scene the current settings call for, so a loading screen can read it ahead.</summary>
    public static string ScenePath => PathOf(SettingsService.Instance.Current.WindowView);

    public override void _Ready()
    {
        Show(SettingsService.Instance.Current.WindowView);
        SettingsService.Instance.Changed += OnSettingsChanged;
    }

    public override void _ExitTree() => SettingsService.Instance.Changed -= OnSettingsChanged;

    private static string PathOf(WindowView view) => view == WindowView.Full ? FullScene : SimpleScene;

    private void OnSettingsChanged(GameSettings settings)
    {
        if (settings.WindowView != _shown)
        {
            Show(settings.WindowView);
        }
    }

    private void Show(WindowView view)
    {
        _shown = view;
        if (_outside is not null)
        {
            RemoveChild(_outside);
            _outside.QueueFree();
        }

        _outside = GD.Load<PackedScene>(PathOf(view)).Instantiate();
        AddChild(_outside);
    }
}
