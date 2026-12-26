using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Player;
using Concessionaire.Game.Prologue;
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
        var holdAt = HoldFraction();
        var hold = holdAt is not null;
        LoadingCard? card = null;

        // The scene and the heavy resources its own code loads as it starts (the villa, the characters) are read on
        // loader threads together, and held until it is on screen, so its _Ready finds them already loaded.
        var paths = new List<string> { path };
        paths.AddRange(Companions(path));
        var held = new List<Resource>();
        var failed = new HashSet<string>();
        foreach (var p in paths)
        {
            if (ResourceLoader.LoadThreadedRequest(p) != Error.Ok)
            {
                failed.Add(p);
            }
        }

        var progress = new Godot.Collections.Array();
        var pending = new List<string>(paths.Where(p => !failed.Contains(p)));
        var done = new Dictionary<string, float>();
        while (pending.Count > 0)
        {
            foreach (var p in pending.ToArray())
            {
                var status = ResourceLoader.LoadThreadedGetStatus(p, progress);
                done[p] = progress.Count > 0 ? (float)progress[0].AsDouble() : 0f;
                if (status == ResourceLoader.ThreadLoadStatus.InProgress)
                {
                    continue;
                }

                pending.Remove(p);
                if (status == ResourceLoader.ThreadLoadStatus.Loaded && ResourceLoader.LoadThreadedGet(p) is { } resource)
                {
                    held.Add(resource);
                    done[p] = 1f;
                }
                else
                {
                    failed.Add(p);
                }
            }

            if (card is null && title is not null && (hold || Time.GetTicksMsec() - started > CardDelayMs))
            {
                card = RaiseCard(title);
            }

            card?.Show(done.Values.Sum() / paths.Count);
            if (pending.Count > 0)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }

        foreach (var p in failed.Where(p => p != path))
        {
            // The scene's own code loads it again, and reports it if it is really missing.
            GD.PushWarning($"[fader] could not read {p} ahead of {path}.");
        }

        if (failed.Contains(path) || held.FirstOrDefault(r => r.ResourcePath == path) is not PackedScene scene)
        {
            Fail(path, card ?? RaiseCard(title ?? "ui.loading.menu"));
            return;
        }

        var loaded = Time.GetTicksMsec() - started;
        if (hold && card is not null)
        {
            // TEST TOOL: hold the card part way, so it can be captured. The scene is never swapped in.
            card.HoldAt(holdAt!.Value);
            GD.Print($"[fader] --hold-loading: holding the loading card for {path}");
            return;
        }

        if (card is not null)
        {
            // The new scene's first frame can hold the screen for seconds: show the card finished first, and let it
            // reach the screen, so the still frame reads as done rather than stuck.
            card.Complete();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
        GetTree().ChangeSceneToPacked(scene);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ReleaseOldScene();
        if (card is not null)
        {
            await Settle(card);
        }

        held.Clear();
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

    /// <summary>
    /// The heavy resources a scene's own code loads as it starts, read on loader threads alongside it. A path that
    /// isn't here is still loaded, just on the main thread, behind the card.
    /// </summary>
    private static IEnumerable<string> Companions(string path)
    {
        if (path == MainMenu.PrologueScene)
        {
            yield return PrologueScene.VillaHallScene;
            yield return NadiaController.FirstPersonScene;
        }

        IEnumerable<string> people =
            path == MainMenu.PrologueScene || path == DiscoveryScene.ScenePath ? [.. InvestigationCast.Ids, .. FillerGuest.NamedModels]
            : path == MainMenu.InvestigationScene ? InvestigationCast.Ids
            : [];
        foreach (var character in CharacterActor.ScenePathsOf(people))
        {
            yield return character;
        }

        if (path == MainMenu.PrologueScene)
        {
            // The party's background guests fill the hall.
            foreach (var guest in FillerGuest.ScenePaths)
            {
                yield return guest;
            }
        }
    }

    /// <summary>How often <see cref="ReleaseOldScene"/> collects.</summary>
    private const int ReleaseRounds = 3;

    /// <summary>
    /// Frees what only the scene just left was using. Its nodes are gone, but every texture, mesh and material its code
    /// touched is held until .NET next collects, which may never happen: the menu's hall would stay in memory under the
    /// party, and the villa under the menu. What one round frees can hold more, so it takes a few, a frame apart.
    /// </summary>
    private async System.Threading.Tasks.Task ReleaseOldScene()
    {
        for (var round = 0; round < ReleaseRounds; round++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    /// <summary>The new scene renders under the card for this long, and at least <see cref="SettleFrames"/> frames.</summary>
    private const double SettleSeconds = 0.6;

    private const int SettleFrames = 8;

    /// <summary>A load quicker than this never shows the card, so it can't flash up and away.</summary>
    private const ulong CardDelayMs = 200;

    /// <summary>
    /// TEST TOOL (debug builds): <c>--hold-loading</c>, or <c>--hold-loading=0.3</c>, holds the loading card with that
    /// much of the load done (0.55 by default; 1 shows the finished card), so it can be captured as a player sees it.
    /// </summary>
    private static float? HoldFraction()
    {
        if (!OS.IsDebugBuild())
        {
            return null;
        }

        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--hold-loading")
            {
                return 0.55f;
            }

            if (arg.StartsWith("--hold-loading=", StringComparison.Ordinal)
                && float.TryParse(arg["--hold-loading=".Length..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f))
            {
                return Mathf.Clamp(f, 0f, 1f);
            }
        }

        return null;
    }

    private LoadingCard RaiseCard(string title)
    {
        var card = new LoadingCard(title);
        AddChild(card);
        return card;
    }

    /// <summary>Lets the new scene draw a few frames under the finished card, then lifts the card.</summary>
    private async System.Threading.Tasks.Task Settle(LoadingCard card)
    {
        var start = Time.GetTicksMsec();
        for (var frames = 0; frames < SettleFrames || Time.GetTicksMsec() - start < SettleSeconds * 1000; frames++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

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
