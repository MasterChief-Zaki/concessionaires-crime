using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>Autoload that fades the whole screen to and from black between scenes.</summary>
public partial class SceneFader : CanvasLayer
{
    private static SceneFader? _instance;
    private ColorRect _veil = null!;
    private Tween? _tween;

    public static SceneFader Instance =>
        _instance ?? throw new InvalidOperationException("The Fader autoload is not ready yet.");

    public bool IsBusy { get; private set; }

    /// <summary>Raised as the screen starts fading to black, with the fade's length in seconds, so sound can fade with it.</summary>
    public event Action<double>? FadingOut;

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
        Layer = 100;
        ProcessMode = ProcessModeEnum.Always;
        _veil = new ColorRect
        {
            Color = new Color(0.02f, 0.016f, 0.012f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        _veil.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_veil);
        FadeIn(1.8);
    }

    public void FadeIn(double seconds)
    {
        _tween?.Kill();
        _veil.Modulate = Colors.White;
        _veil.MouseFilter = Control.MouseFilterEnum.Stop;
        _tween = CreateTween();
        _tween.TweenProperty(_veil, "modulate:a", 0f, seconds).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _tween.TweenCallback(Callable.From(() => _veil.MouseFilter = Control.MouseFilterEnum.Ignore));
    }

    public async void ChangeScene(string path)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        await FadeOut(0.7);
        GetTree().ChangeSceneToFile(path);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        IsBusy = false;
        FadeIn(1.0);
    }

    public async void QuitGame()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        await FadeOut(0.55);
        GetTree().Quit();
    }

    private SignalAwaiter FadeOut(double seconds)
    {
        FadingOut?.Invoke(seconds);
        _tween?.Kill();
        _veil.MouseFilter = Control.MouseFilterEnum.Stop;
        _tween = CreateTween();
        _tween.TweenProperty(_veil, "modulate:a", 1f, seconds).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        return ToSignal(_tween, Tween.SignalName.Finished);
    }
}
