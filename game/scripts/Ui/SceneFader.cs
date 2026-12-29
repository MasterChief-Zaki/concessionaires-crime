using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Core;
using Concessionaire.Game.Levels.Villa.Exterior;
using Concessionaire.Game.Player;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>Autoload that fades the whole screen to and from black between scenes.</summary>
public partial class SceneFader : CanvasLayer
{
    private static SceneFader? _instance;
    private readonly List<SceneLoad> _dropped = [];
    private ColorRect _veil = null!;
    private SkipLine _skip = null!;
    private Tween? _tween;
    private bool _releaseDue;
    private SceneLoad? _preload;
    private ulong _preloadStarted;

    public static SceneFader Instance =>
        _instance ?? throw new InvalidOperationException("The Fader autoload is not ready yet.");

    public bool IsBusy { get; private set; }

    /// <summary>The scene being changed to while <see cref="IsBusy"/>, or the last one.</summary>
    public string? Target { get; private set; }

    /// <summary>The screen is black, or shows the loading card: the old scene cannot be seen any more, nor yet the new one.</summary>
    public bool IsDark { get; private set; }

    /// <summary>The new scene is being put on the screen: its first frames can each hold everything still for seconds.</summary>
    public bool IsSwapping { get; private set; }

    /// <summary>The line that names the key to skip the prologue, above the loading card.</summary>
    public SkipLine SkipLine => _skip;

    /// <summary>TEST TOOL (debug builds): scenes that cannot be read, as if their files were damaged.</summary>
    public static IReadOnlyCollection<string> DebugUnreadable { get; set; } = [];

    /// <summary>Raised as the screen starts fading to black, with the fade's length in seconds, so sound can fade with it.</summary>
    public event Action<double>? FadingOut;

    private const double RedirectFadeSeconds = 0.3;

    /// <summary>Whether the scene of this change is in place, still under the black.</summary>
    private bool _arrived;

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
        _skip = new SkipLine();
        AddChild(_skip);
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
    /// back, as before. A scene that cannot be loaded leaves the error card up, unless another can take its place
    /// (<see cref="GameFlow.StandInFor"/>).
    /// <para>
    /// Until the screen fades back, <see cref="Redirect"/> can lead the change elsewhere, and a hold on the skip line
    /// (<see cref="SkipLine"/>) that is under way when the scene is ready is let finish first.
    /// </para>
    /// </summary>
    public async void ChangeScene(string path)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        Target = path;
        await FadeOut(0.7);
        IsDark = true;
        do
        {
            path = Target;
            if (!await Bring(path))
            {
                return;
            }
        }
        while (Target != path);

        IsBusy = false;
        IsDark = false;
        _arrived = false;
        FadeIn(1.0);
    }

    /// <summary>
    /// Loads <paramref name="path"/> behind the black and puts it there. Comes back early when the change has been led
    /// elsewhere; false when it ends here, on a card that stays up.
    /// </summary>
    private async System.Threading.Tasks.Task<bool> Bring(string path)
    {
        _arrived = false;
        var started = Time.GetTicksMsec();
        var title = LoadingCard.TitleFor(path);
        var holdAt = HoldFraction();
        var hold = holdAt is not null;
        var ahead = TakePreload(path);
        var load = ahead ?? new SceneLoad(path, Companions(path));

        // A scene read ahead is ready at once, but its first frame is as slow as ever: it gets its card too.
        var card = ahead is not null && title is not null ? RaiseCard(title, FirstLoads.IsFirst(path)) : null;
        for (load.Poll(); !load.Done && Target == path; load.Poll())
        {
            if (card is null && title is not null && (hold || Time.GetTicksMsec() - started > CardDelayMs))
            {
                card = RaiseCard(title, FirstLoads.IsFirst(path));
            }

            card?.Show(load.Fraction);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (ahead is not null && card is not null)
        {
            card.Show(1f);
            await ToSignal(GetTree().CreateTimer(CardRiseSeconds), SceneTreeTimer.SignalName.Timeout);
        }

        while (Target == path && _skip.IsHeld)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (Target != path)
        {
            // Led elsewhere: what was being read is still collected, and its card goes.
            _dropped.Add(load);
            if (card is not null)
            {
                await Lift(card);
            }

            return true;
        }

        if (load.Scene is not { } scene || (OS.IsDebugBuild() && DebugUnreadable.Contains(path)))
        {
            if (GameFlow.StandInFor(path) is { } other)
            {
                GD.PushError($"[fader] {path} could not be loaded; {other} takes its place");
                if (card is not null)
                {
                    await Lift(card);
                }

                Target = Target == path ? other : Target;
                return true;
            }

            Fail(path, card ?? RaiseCard(title ?? "ui.loading.menu"));
            return false;
        }

        foreach (var p in load.FailedCompanions)
        {
            // The scene's own code loads it again, and reports it if it is really missing.
            GD.PushWarning($"[fader] could not read {p} ahead of {path}.");
        }

        var loaded = Time.GetTicksMsec() - started;
        if (hold && card is not null)
        {
            // TEST TOOL: hold the card part way, so it can be captured. The scene is never swapped in.
            card.HoldAt(holdAt!.Value);
            GD.Print($"[fader] --hold-loading: holding the loading card for {path}");
            return false;
        }

        IsSwapping = true;
        if (card is not null)
        {
            // The new scene's first frame can hold the screen for seconds: show the card finished first, and let it
            // reach the screen, so the still frame reads as done rather than stuck.
            card.Complete();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (DisplayServer.GetName() != "headless")
            {
                // A headless run draws nothing, and would wait for this for ever.
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
        }
        GetTree().ChangeSceneToPacked(scene);
        _arrived = true;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ReleaseUnused();
        IsSwapping = false;
        if (card is not null)
        {
            await Settle(card);
        }

        FirstLoads.MarkShown(path);
        load.Release();
        GD.Print($"[fader] {path}: loaded in {loaded} ms, on screen after {Time.GetTicksMsec() - started} ms{(card is null ? string.Empty : " (with the loading card)")}");
        return true;
    }

    /// <summary>
    /// Leads the scene change under way to <paramref name="path"/> instead: the scene it was loading is never seen.
    /// False when no change is under way.
    /// </summary>
    public bool Redirect(string path)
    {
        if (!IsBusy)
        {
            return false;
        }

        GD.Print($"[fader] led from {Target} to {path}");
        Target = path;
        if (_arrived)
        {
            // It already plays under its card: its sound goes softly while the other scene is read.
            FadingOut?.Invoke(RedirectFadeSeconds);
        }

        return true;
    }

    /// <summary>
    /// Starts reading <paramref name="path"/> while the player waits for something else, so the change to it that
    /// follows finds it read. Held until then, or until <see cref="DropPreload"/>.
    /// </summary>
    public void Preload(string path)
    {
        if (_preload?.Path == path || !ResourceLoader.Exists(path))
        {
            return;
        }

        DropPreload();
        _preload = new SceneLoad(path, Companions(path));
        _preloadStarted = Time.GetTicksMsec();
    }

    /// <summary>What was read ahead is not wanted after all.</summary>
    public void DropPreload()
    {
        if (_preload is { } load)
        {
            _preload = null;
            _dropped.Add(load);
        }
    }

    public override void _Process(double delta)
    {
        if (_preload is { Done: false } load)
        {
            load.Poll();
            if (load.Done)
            {
                GD.Print($"[fader] {load.Path}: read ahead in {Time.GetTicksMsec() - _preloadStarted} ms");
            }
        }

        for (var i = _dropped.Count - 1; i >= 0; i--)
        {
            _dropped[i].Poll();
            if (_dropped[i].Done)
            {
                _dropped[i].Release();
                _dropped.RemoveAt(i);
                _releaseDue = true;
            }
        }

        if (_releaseDue && !IsBusy)
        {
            _releaseDue = false;

            // Not while the screen is changing: the scene being left is still letting go of its own. The scene that took its place has often arrived by now, and no other change may come for minutes.
            _ = ReleaseUnused();
        }
    }

    private SceneLoad? TakePreload(string path)
    {
        if (_preload?.Path != path)
        {
            DropPreload();
            return null;
        }

        var load = _preload;
        _preload = null;
        return load;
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
            yield return FilmSet.OfficeScene;
            yield return NadiaController.FirstPersonScene;
        }

        if (path == MainMenu.PrologueScene || path == MainMenu.InvestigationScene || path == DiscoveryScene.ScenePath)
        {
            yield return WindowOutlook.ScenePath;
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

    /// <summary>How often <see cref="ReleaseUnused"/> collects.</summary>
    private const int ReleaseRounds = 3;

    /// <summary>
    /// Frees what only the scene just left was using, or a scene that was read and is not wanted. Its nodes are gone, but
    /// every texture, mesh and material its code touched is held until .NET next collects, which may never happen: the
    /// menu's hall would stay in memory under the party, and the villa under the menu. What one round frees can hold
    /// more, so it takes a few, a frame apart. A scene still being read, or read ahead and waiting, is held by its
    /// <see cref="SceneLoad"/> and stays.
    /// </summary>
    private async System.Threading.Tasks.Task ReleaseUnused()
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

    /// <summary>How long the card of a scene read ahead has to be seen before its first frame holds the screen.</summary>
    private const double CardRiseSeconds = 0.3;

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

    private LoadingCard RaiseCard(string title, bool firstTime = false)
    {
        var card = new LoadingCard(title, firstTime);
        AddChild(card);
        MoveChild(_skip, -1);
        return card;
    }

    /// <summary>Lets the new scene draw a few frames under the finished card, then lifts the card.</summary>
    private async System.Threading.Tasks.Task Settle(LoadingCard card)
    {
        var start = Time.GetTicksMsec();
        for (var frames = 0; frames < SettleFrames || Time.GetTicksMsec() - start < SettleSeconds * 1000 || _skip.IsHeld; frames++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        await Lift(card, UiTheme.ReducedMotion ? 0 : 0.15);
    }

    /// <summary>Takes the card off the black, after <paramref name="rest"/> seconds.</summary>
    private async System.Threading.Tasks.Task Lift(LoadingCard card, double rest = 0)
    {
        var lift = card.CreateTween();
        lift.TweenInterval(rest);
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

            GameFlow.ToMenu();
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
