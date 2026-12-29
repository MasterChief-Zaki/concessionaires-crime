using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Concessionaire.Llm;
using Godot;

namespace Concessionaire.Game.Core;

/// <summary>
/// Autoload <c>Cases</c>: generates the player's case in the background while the prologue
/// plays. <see cref="StartCase"/> starts a <see cref="GenerationJob"/> on the network model;
/// every frame the job is polled on the main thread, and a finished case is saved to
/// <c>user://cases/</c>. Stage reports arrive from the worker thread and are marshalled here
/// with <c>CallDeferred</c>; those of a replaced or cancelled job are dropped.
/// <para>
/// Debug builds only: <c>--case=PATH</c> loads a saved case JSON as a Ready job, with no
/// network, so automated (and headless) runs can play past the topic screen. That case stays
/// for the whole run: returning to the menu does not cancel it. <c>--tutorial</c> loads the
/// offline tutorial the same way.
/// </para>
/// <para>
/// The tutorial (<see cref="StartTutorial"/>) is a Ready job too, with its <see cref="Tutorial"/>
/// alongside: the investigation plays it offline, with no model.
/// </para>
/// </summary>
public partial class CaseGenerationService : Node
{
    public const string CaseDirectory = "user://cases/";

    /// <summary>Generation writes every puzzle in one reply, far more than an agent's turn.</summary>
    private const int GenerationTokens = 8192;

    private static readonly TimeSpan GenerationTimeout = TimeSpan.FromSeconds(180);

    private static CaseGenerationService? _instance;
    private JobState _reported = JobState.Idle;
    private TaskCompletionSource<GeneratedCase>? _debugHold;
    private GenerationJob? _debugHeldFrom;

    // What the current job was started from, so a failed run can be tried again from its last checkpoint.
    private CaseRequest? _request;
    private CaseTemplate? _template;
    private StrongBox<GenerationCheckpoint?>? _checkpoint;
    private GenerationStage? _heldStage;

    public static CaseGenerationService Instance =>
        _instance ?? throw new InvalidOperationException("The Cases autoload is not ready yet.");

    /// <summary>The current job, or null before the first case.</summary>
    public GenerationJob? Job { get; private set; }

    /// <summary>
    /// True when the current job failed or gave up and can be tried again: a generated case, from its last checkpoint
    /// (what was already written is kept), or a test drive's held job.
    /// </summary>
    public bool CanRetry =>
        Job is { State: JobState.Failed or JobState.Cancelled }
        && (_heldStage is not null || (_request is not null && _template is not null && Model is not null));

    /// <summary>The checkpoint the current job last reached, if any. Safe to read once the job has finished.</summary>
    public GenerationCheckpoint? Checkpoint => _checkpoint is { } box ? Volatile.Read(ref box.Value) : null;

    /// <summary>The finished case, once <see cref="Job"/> is Ready.</summary>
    public GeneratedCase? ActiveCase => Job is { State: JobState.Ready } job ? job.Result : null;

    /// <summary>The last stage the generator reported for the current job.</summary>
    public GenerationStage? LastStage { get; private set; }

    /// <summary>
    /// The model the case is being generated with, on the long generation budget; null for a debug case. The
    /// investigation never plays on it: it makes its own, with the interactive budget.
    /// </summary>
    public IChatModel? Model { get; private set; }

    /// <summary>True when the case is being written on OpenRouter's free models only, so a rate limit is the free daily limit.</summary>
    public bool UsesFreeModels { get; private set; }

    /// <summary>True when the case is being written on OpenRouter, so a failure may name OpenRouter.</summary>
    public bool UsesOpenRouter { get; private set; }

    /// <summary>Where the finished case was saved, if it was.</summary>
    public string? SavedPath { get; private set; }

    /// <summary>
    /// The case's file as a Godot path (<c>user://</c> for a generated case, <c>res://</c> for the tutorial), which a
    /// save points to; null when the case was not saved to a file.
    /// </summary>
    public string? CaseFile { get; private set; }

    /// <summary>The offline tutorial, when <see cref="ActiveCase"/> is its case; otherwise null.</summary>
    public TutorialCase? Tutorial { get; private set; }

    /// <summary>
    /// The one language of a case written by a model, while it is being written, played or closed; null with no such case.
    /// An offline case has every language, and follows the player's (<see cref="FollowLanguage"/>).
    /// </summary>
    public Locale? WrittenIn
    {
        get
        {
            var locale = GameFlow.Closing is { } closed ? (closed.Mode == SaveMode.Campaign ? closed.CaseLocale : null)
                : Tutorial is null ? ActiveCase?.Locale ?? _request?.Locale : null;
            return locale is null ? null : Locales.Resolve(locale);
        }
    }

    /// <summary>True when the case came from <c>--case=</c> (or <c>--tutorial</c>) rather than the player's choice.</summary>
    public bool IsDebugCase { get; private set; }

    /// <summary>
    /// True once the prologue has handed this case on (to the investigation, or to its stand-in
    /// card): from then on, arriving at the menu is not abandoning the run.
    /// </summary>
    public bool HandedOff { get; private set; }

    /// <summary>
    /// Whether this run is the Campaign or the Tutorial. Known from its start (<see cref="BeginRun"/>), before there is
    /// a case; a case that is started or resumed says so itself.
    /// </summary>
    public SaveMode Mode { get; private set; }

    /// <summary>The beats Nadia heard in full in the prologue, for this run. Cleared when a new run begins.</summary>
    public PrologueMemory Memory { get; } = new();

    /// <summary>
    /// What Nadia overheard, as British English "Speaker: line" strings: the
    /// <c>prologueMemory</c> the investigation session takes.
    /// </summary>
    public IReadOnlyList<string> PrologueLines => Memory.Lines(new GodotLineText());

    /// <summary>The beats Nadia heard in full, recorded through the prologue, in the order heard.</summary>
    public IReadOnlyList<OverheardBeat> PrologueBeats => Memory.Beats;

    public override void _EnterTree() => _instance = this;

    public override void _ExitTree()
    {
        Job?.Cancel();
        if (_instance == this)
        {
            _instance = null;
        }
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        if (OS.IsDebugBuild() && DebugCasePath() is { } path)
        {
            LoadDebugCase(path);
        }
        else if (OS.IsDebugBuild() && OS.GetCmdlineUserArgs().Any(a => a == "--tutorial" || a.StartsWith("--offline-case=", StringComparison.Ordinal)))
        {
            // Deferred, so a debug capture's --locale is applied first. A scene opened directly asks for the mode before.
            Mode = SaveMode.Tutorial;
            Callable.From(LoadDebugTutorial).CallDeferred();
        }
    }

    public override void _Process(double delta)
    {
        if (Job is not { } job)
        {
            return;
        }

        job.Poll();
        if (job.State == _reported)
        {
            return;
        }

        _reported = job.State;
        switch (job.State)
        {
            case JobState.Ready when !IsDebugCase:
                Save(job.Result!);
                break;
            case JobState.Failed:
                GD.PushWarning($"[cases] generation failed: {job.Error}");
                break;
            case JobState.Cancelled:
                GD.PushWarning($"[cases] generation gave up: {job.Error}");
                break;
            default:
                break;
        }
    }

    /// <summary>
    /// A new run begins, at its prologue: the last one's case is dropped (a <c>--case=</c> debug case is kept) and
    /// nothing has been overheard yet. The case itself comes after the prologue.
    /// </summary>
    public void BeginRun(SaveMode mode)
    {
        Cancel(force: false);
        Memory.Clear();
        Mode = mode;
    }

    /// <summary>
    /// Cancels any earlier job and starts generating a case on <paramref name="topic"/> in the
    /// current language. False, with nothing started, when no network model is configured. Throws, with nothing started
    /// either, when a file the investigation will need is missing or broken.
    /// </summary>
    public bool StartCase(string topic, string investigatorName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);
        ArgumentException.ThrowIfNullOrWhiteSpace(investigatorName);
        var (model, description) = AgentModels.CreateNetwork(LlmRole.Generation, o => o with
        {
            MaxTokens = Math.Max(o.MaxTokens, GenerationTokens),
            Timeout = o.Timeout > GenerationTimeout ? o.Timeout : GenerationTimeout,
        });
        if (model is null)
        {
            GD.PushWarning($"[cases] cannot start a case: {description}");
            return false;
        }

        var template = InvestigationScene.LoadContent().Template;
        var request = new CaseRequest(topic.Trim(), SettingsService.Instance.CurrentLocale.Code, investigatorName.Trim());

        Cancel(force: true);
        Mode = SaveMode.Campaign;
        var options = AgentModels.LoadOptions();
        var openRouter = options is { IsOpenRouter: true };
        Generate(model, request, template, null, openRouter, openRouter && OpenRouterAccount.UsesOnlyFreeModels(options!));
        GD.Print($"[cases] generating a {request.Locale} case with {description}");
        return true;
    }

    /// <summary>
    /// Tries a failed or abandoned generation again, on the same model and request, from its last checkpoint: the
    /// killer, ideas and checked puzzles already written are kept. The prologue's memory is kept too. False, with
    /// nothing started, when <see cref="CanRetry"/> is false.
    /// </summary>
    public bool RetryCase()
    {
        if (!CanRetry)
        {
            return false;
        }

        if (_heldStage is { } held)
        {
            DebugHold(held);
            GD.Print("[cases] test drive: the held case is held again");
            return true;
        }

        var checkpoint = Checkpoint;
        Generate(Model!, _request!, _template!, checkpoint, UsesOpenRouter, UsesFreeModels);
        LastStage = checkpoint?.ResumesAt ?? GenerationStage.AnalyzingTopic;
        GD.Print($"[cases] trying the case again from {LastStage}");
        return true;
    }

    private void Generate(IChatModel model, CaseRequest request, CaseTemplate template, GenerationCheckpoint? resumeFrom, bool openRouter, bool freeModels)
    {
        var generator = new MysteryGenerator(model, new Random(), TimeProvider.System)
        {
            ChecksHands = AgentModels.LoadOptions()?.CheckHands == true,
        };
        var reached = new StrongBox<GenerationCheckpoint?>(resumeFrom);
        var job = default(GenerationJob);
        var progress = new MainThreadProgress(stage => OnStage(job!, stage));
        job = new GenerationJob(ct => generator.GenerateAsync(
            request, template, progress, resumeFrom, c => Volatile.Write(ref reached.Value, c), ct));
        Replace(job, model, debug: false);
        _request = request;
        _template = template;
        _checkpoint = reached;
        UsesOpenRouter = openRouter;
        UsesFreeModels = freeModels;
        job.Start();
        _reported = job.State;
    }

    /// <summary>
    /// Cancels any earlier job and makes the offline case <paramref name="caseId"/> (the Game Development case when
    /// null), in the current language, the case to play: it is Ready at once and needs no model or network. The killer
    /// is drawn at random among the case's suspects unless <paramref name="killerId"/> names one (a test drive's
    /// <c>--killer=</c>); the save keeps it. Throws <see cref="CaseGenerationException"/> if the case's content does
    /// not hold together.
    /// </summary>
    public void StartTutorial(string? caseId = null, string? investigatorName = null, string? killerId = null)
    {
        var info = TutorialCaseLoader.Info(caseId ?? OfflineCaseIndex.DefaultId);
        var killer = killerId ?? TutorialCaseLoader.ChooseKiller(info);
        var tutorial = TutorialCaseLoader.Load(info.Id, killer, SettingsService.Instance.CurrentLocale.Code, investigatorName);
        Cancel(force: true);
        Mode = SaveMode.Tutorial;
        Replace(GenerationJob.Completed(tutorial.Case), null, debug: false);
        Tutorial = tutorial;
        CaseFile = TutorialCaseLoader.CaseFile(tutorial);
        GD.Print($"[cases] offline case {info.Id} loaded ({tutorial.Case.Locale})");
    }

    /// <summary>
    /// Puts the active offline case into the player's language, if it is in another: the same case and killer, and all
    /// else about the run as it was. True when <see cref="ActiveCase"/>, <see cref="Tutorial"/> and
    /// <see cref="CaseFile"/> are new; a session already playing the case takes them over with
    /// <see cref="Concessionaire.Core.Investigation.InvestigationSession.Reword"/>. It reads the whole case again, so ask
    /// once the player has chosen, not at each step of the language row.
    /// </summary>
    public bool FollowLanguage()
    {
        var locale = SettingsService.Instance.CurrentLocale.Code;
        if (Tutorial is not { } before || before.Case.Locale == locale)
        {
            return false;
        }

        TutorialCase worded;
        try
        {
            worded = TutorialCaseLoader.Load(before.Info.Id, before.Case.KillerId, locale);
        }
        catch (Exception exception) when (exception is CaseGenerationException or InvalidOperationException or ArgumentException
            or FormatException or System.Text.Json.JsonException)
        {
            GD.PushError($"[cases] the offline case {before.Info.Id} stays in {before.Case.Locale}: {exception.Message}");
            return false;
        }

        Job = GenerationJob.Completed(worded.Case);
        Tutorial = worded;
        CaseFile = TutorialCaseLoader.CaseFile(worded);
        GD.Print($"[cases] the offline case {worded.Info.Id} goes on in {locale}");
        return true;
    }

    /// <summary>
    /// Makes a saved Campaign case the case to play, as the prologue would have handed it on: Ready at once, with the
    /// prologue's beats remembered again. <paramref name="savedPath"/> is the case's file as a Godot path. A debug run
    /// stays a debug run, so it still plays on the debug model.
    /// </summary>
    public void Resume(GeneratedCase c, string savedPath, IReadOnlyList<OverheardBeat> prologue)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentException.ThrowIfNullOrWhiteSpace(savedPath);
        ArgumentNullException.ThrowIfNull(prologue);
        var debug = IsDebugCase && OS.IsDebugBuild();
        Cancel(force: true);
        Memory.Clear();
        foreach (var beat in prologue)
        {
            Memory.Record(beat);
        }

        Mode = SaveMode.Campaign;
        Replace(GenerationJob.Completed(c), null, debug);
        SavedPath = ProjectSettings.GlobalizePath(savedPath);
        CaseFile = savedPath;
        HandedOff = true;
        GD.Print($"[cases] resuming \"{c.Topic}\" ({c.Locale}) from {savedPath}");
    }

    /// <summary>
    /// Makes a saved Tutorial the case to play, offline, as <see cref="StartTutorial"/> would, with the prologue's beats
    /// remembered again.
    /// </summary>
    public void ResumeTutorial(TutorialCase tutorial, IReadOnlyList<OverheardBeat> prologue)
    {
        ArgumentNullException.ThrowIfNull(tutorial);
        ArgumentNullException.ThrowIfNull(prologue);
        var debug = IsDebugCase && OS.IsDebugBuild();
        Cancel(force: true);
        Memory.Clear();
        foreach (var beat in prologue)
        {
            Memory.Record(beat);
        }

        Mode = SaveMode.Tutorial;
        Replace(GenerationJob.Completed(tutorial.Case), null, debug);
        Tutorial = tutorial;
        CaseFile = TutorialCaseLoader.CaseFile(tutorial);
        HandedOff = true;
        GD.Print($"[cases] resuming the offline case {tutorial.Info.Id} ({tutorial.Case.Locale})");
    }

    /// <summary>Abandons the current case (the player left for the menu). A <c>--case=</c> debug case is kept.</summary>
    public void Cancel() => Cancel(force: false);

    /// <summary>The prologue is handing this case on: arriving at the menu from here keeps it.</summary>
    public void MarkHandedOff() => HandedOff = Job is not null;

    /// <summary>
    /// TEST TOOL (debug builds, <c>--test-drive</c>): swaps in a job that stays Running until
    /// <see cref="DebugRelease"/>, so the waiting card can be seen. A Ready case already loaded
    /// (from <c>--case=</c>) is kept to be released into.
    /// </summary>
    public void DebugHold(GenerationStage stage)
    {
        if (!OS.IsDebugBuild())
        {
            return;
        }

        var hold = _debugHold = new TaskCompletionSource<GeneratedCase>(TaskCreationOptions.RunContinuationsAsynchronously);
        _debugHeldFrom = Job is { State: JobState.Ready } ready ? ready : null;

        // A job still being written is replaced for good: stop it, so it does not run on unseen.
        if (Job is { } replaced && replaced != _debugHeldFrom)
        {
            replaced.Cancel();
        }

        var debug = IsDebugCase;
        var job = new GenerationJob(_ => hold.Task);
        Replace(job, null, debug);
        job.Start();
        _reported = job.State;
        LastStage = stage;
        _heldStage = stage;
    }

    /// <summary>TEST TOOL: ends a held job, with the case it held (if any) or a generation failure.</summary>
    public void DebugRelease()
    {
        if (_debugHold is not { } hold)
        {
            return;
        }

        _debugHold = null;
        if (_debugHeldFrom?.Result is { } held)
        {
            hold.SetResult(held);
        }
        else
        {
            hold.SetException(new CaseGenerationException("Test drive: the held case was released without one.", []));
        }
    }

    private void Cancel(bool force)
    {
        if (Job is null || (IsDebugCase && !force))
        {
            return;
        }

        Job.Cancel();
        Replace(null, null, debug: false);
    }

    private void Replace(GenerationJob? job, IChatModel? model, bool debug)
    {
        Job = job;
        Model = model;
        Tutorial = null;
        IsDebugCase = debug;
        LastStage = null;
        SavedPath = null;
        CaseFile = null;
        HandedOff = false;
        UsesFreeModels = false;
        UsesOpenRouter = false;
        _request = null;
        _template = null;
        _checkpoint = null;
        _heldStage = null;
        _reported = job?.State ?? JobState.Idle;
    }

    private void OnStage(GenerationJob job, GenerationStage stage)
    {
        // A report from a job that was cancelled or replaced since is stale.
        if (job == Job)
        {
            LastStage = stage;
        }
    }

    private void Save(GeneratedCase c)
    {
        try
        {
            SavedPath = new CaseStore(ProjectSettings.GlobalizePath(CaseDirectory)).Save(c);
            CaseFile = CaseDirectory + Path.GetFileName(SavedPath);
            GD.Print($"[cases] case ready, saved to {SavedPath}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The case is still playable from memory; only the replay copy is lost.
            GD.PushWarning($"[cases] case ready but not saved: {exception.Message}");
        }
    }

    private void LoadDebugCase(string path)
    {
        var full = path.StartsWith("res://", StringComparison.Ordinal) || path.StartsWith("user://", StringComparison.Ordinal)
            ? ProjectSettings.GlobalizePath(path)
            : path;
        try
        {
            var text = File.ReadAllText(full);
            var c = CaseJson.DeserializeCase(text);
            Replace(GenerationJob.Completed(c), null, debug: true);
            CaseFile = DebugCaseFile(path, text);
            GD.Print($"[cases] debug case loaded from {full}: \"{c.Topic}\" ({c.Locale}), killer {c.KillerId}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        {
            GD.PushError($"[cases] --case={path} could not be loaded: {exception.Message}");
        }
    }

    /// <summary>
    /// TEST TOOL: <c>--tutorial</c> starts the Game Development case, <c>--offline-case=&lt;id&gt;</c> another;
    /// <c>--killer=&lt;id&gt;</c> fixes the killer the run would draw. Kept like a <c>--case=</c> case: arriving at the
    /// menu does not cancel it.
    /// </summary>
    private void LoadDebugTutorial()
    {
        var args = OS.GetCmdlineUserArgs();
        string? Arg(string name) => args.FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal)) is { } a ? a[name.Length..] : null;
        try
        {
            StartTutorial(Arg("--offline-case="), killerId: Arg("--killer="));
            IsDebugCase = true;
        }
        catch (Exception exception) when (exception is CaseGenerationException or InvalidOperationException or ArgumentException
            or FormatException or System.Text.Json.JsonException)
        {
            var problems = exception is CaseGenerationException g ? " " + string.Join("; ", g.Problems) : string.Empty;
            GD.PushError($"[cases] --tutorial could not be loaded: {exception.Message}{problems}");
        }
    }

    /// <summary>
    /// TEST TOOL: a save must point to a Godot path, so a <c>--case=</c> file given as an OS path is copied, word for
    /// word, to <c>user://cases/debug-case.json</c>.
    /// </summary>
    private static string? DebugCaseFile(string path, string text)
    {
        if (SaveGame.IsGodotPath(path))
        {
            return path;
        }

        const string copy = CaseDirectory + "debug-case.json";
        try
        {
            System.IO.Directory.CreateDirectory(ProjectSettings.GlobalizePath(CaseDirectory));
            File.WriteAllText(ProjectSettings.GlobalizePath(copy), text, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return copy;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[cases] the debug case could not be copied for saving: {exception.Message}");
            return null;
        }
    }

    private static string? DebugCasePath()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--case=", StringComparison.Ordinal) && arg.Length > "--case=".Length)
            {
                return arg["--case=".Length..];
            }
        }

        return null;
    }

    /// <summary>Forwards progress reports from the worker thread to the main thread.</summary>
    private sealed class MainThreadProgress(Action<GenerationStage> report) : IProgress<GenerationStage>
    {
        public void Report(GenerationStage value) => Callable.From(() => report(value)).CallDeferred();
    }
}
