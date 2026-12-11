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

    /// <summary>
    /// Fades to the veil, loads <paramref name="path"/> on a loader thread, swaps it in under the veil and fades back.
    /// A load that takes longer than <see cref="CardDelayMs"/> raises the <see cref="LoadingCard"/> for a chapter change
    /// (story changes hold on black), and then the new scene is given <see cref="SettleSeconds"/> of frames under the
    /// card, so its lighting has gathered and its shaders are compiled before it is seen. A fast load fades straight
    /// back, as before. A scene that cannot be loaded leaves the error card up.
    /// </summary>
    public async void ChangeScene(string path)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        await FadeOut(0.7);
        var started = Time.GetTicksMsec();
        var title = LoadingCard.TitleFor(path);
        var hold = OS.IsDebugBuild() && Array.IndexOf(OS.GetCmdlineUserArgs(), "--hold-loading") >= 0;
        LoadingCard? card = null;

        var error = ResourceLoader.LoadThreadedRequest(path, "PackedScene");
        var progress = new Godot.Collections.Array();
        var status = error == Error.Ok ? ResourceLoader.ThreadLoadStatus.InProgress : ResourceLoader.ThreadLoadStatus.Failed;
        while (status == ResourceLoader.ThreadLoadStatus.InProgress)
        {
            status = ResourceLoader.LoadThreadedGetStatus(path, progress);
            var fraction = progress.Count > 0 ? (float)progress[0].AsDouble() : 0f;
            if (card is null && title is not null && (hold || Time.GetTicksMsec() - started > CardDelayMs))
            {
                card = RaiseCard(title);
            }

            card?.Show(LoadingStep.Loading, fraction);
            if (status == ResourceLoader.ThreadLoadStatus.InProgress)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }

        if (status != ResourceLoader.ThreadLoadStatus.Loaded || ResourceLoader.LoadThreadedGet(path) is not PackedScene scene)
        {
            Fail(path, card ?? RaiseCard(title ?? "ui.loading.menu"));
            return;
        }

        var loaded = Time.GetTicksMsec() - started;
        if (hold && card is not null)
        {
            // TEST TOOL: hold the card part way, so it can be captured. The scene is never swapped in.
            card.Show(LoadingStep.Loading, 0.55f);
            GD.Print($"[fader] --hold-loading: holding the loading card for {path}");
            return;
        }

        card?.Show(LoadingStep.Building, 0f);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetTree().ChangeSceneToPacked(scene);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (card is not null)
        {
            await Settle(card);
        }

        GD.Print($"[fader] {path}: loaded in {loaded} ms, on screen after {Time.GetTicksMsec() - started} ms{(card is null ? string.Empty : " (with the loading card)")}");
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

    /// <summary>The new scene renders under the card for this long, and at least <see cref="SettleFrames"/> frames.</summary>
    private const double SettleSeconds = 0.6;

    private const int SettleFrames = 8;

    /// <summary>A load quicker than this never shows the card, so it can't flash up and away.</summary>
    private const ulong CardDelayMs = 200;

    private LoadingCard RaiseCard(string title)
    {
        var card = new LoadingCard(title);
        AddChild(card);
        return card;
    }

    /// <summary>Lets the new scene draw a few frames under the card while the band is laid to its end, then lifts the card.</summary>
    private async System.Threading.Tasks.Task Settle(LoadingCard card)
    {
        var start = Time.GetTicksMsec();
        for (var frames = 0; frames < SettleFrames || Time.GetTicksMsec() - start < SettleSeconds * 1000; frames++)
        {
            card.Show(LoadingStep.Settling, (float)((Time.GetTicksMsec() - start) / (SettleSeconds * 1000)));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        card.Complete();
        var lift = card.CreateTween();
        lift.TweenInterval(UiTheme.ReducedMotion ? 0 : 0.15);
        lift.TweenProperty(card, "modulate:a", 0f, UiTheme.ReducedMotion ? 0.08 : 0.3).SetTrans(Tween.TransitionType.Sine);
        lift.TweenCallback(Callable.From(card.QueueFree));
        await ToSignal(lift, Tween.SignalName.Finished);
    }

    /// <summary>The scene could not be loaded: the error card stays up over the veil, with the one way on.</summary>
    private void Fail(string path, LoadingCard card)
    {
        GD.PushError($"[fader] {path} could not be loaded");
        var menuFailed = path == Prologue.CaseWaitCard.MenuScene;
        card.ShowFailure(menuFailed, () =>
        {
            card.QueueFree();
            if (menuFailed)
            {
                GetTree().Quit(1);
                return;
            }

            ChangeScene(Prologue.CaseWaitCard.MenuScene);
        });
        IsBusy = false;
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
