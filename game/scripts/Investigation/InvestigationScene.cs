using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Core;
using Concessionaire.Game.Debug;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Concessionaire.Llm;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The investigation: the whole house (both floors, through <c>villa.tscn</c>, with its
/// atmosphere, exterior and rain), sealed for the night. The investigator walks it in first
/// person; each puzzle waits on its slot marker as a prop from the kit, and the five people of
/// the case stand (or sit) on their spots with their names over their heads. Every marker is a
/// <see cref="Marker3D"/> in <c>investigation.tscn</c>: the room scenes are not touched.
/// <para>
/// It plays <see cref="CaseGenerationService.ActiveCase"/>: the offline tutorial with no model,
/// or a campaign case on the configured network model, with the ordinary interactive budget
/// (never the long timeout and large token budget the case was written with), and its
/// judgements capped at <see cref="LearningEvaluator.DefaultCallTimeout"/>. A <c>--case=</c> debug
/// case is played on the <see cref="DebugChatModel"/>, with no network. The
/// <see cref="InvestigationSession"/> is built here and updated every frame.
/// </para>
/// <para>
/// The case is saved as it is played (<see cref="SaveService"/>): once when it opens, then on evidence found, a
/// judged verdict, a conversation or the board put down. A save the menu's Continue set up is resumed instead of a
/// fresh session: the investigator stands where they were (placed during the load fade; the start marker if that
/// spot is no longer somewhere to stand), the board's pins go back, and every panel starts closed.
/// </para>
/// <para>
/// Debug builds only: <c>--view=NAME</c> stands the investigator at the <c>DebugView_NAME</c>
/// marker, for captures.
/// </para>
/// </summary>
public partial class InvestigationScene : Node3D
{
    public const string ScenePath = "res://scenes/investigation/investigation.tscn";
    public const string InspectablesPath = "res://content/investigation/inspectables.json";

    /// <summary>A verdict, its feedback and a hint fit easily; an agent's turn budget may not.</summary>
    private const int JudgeTokens = 1024;

    /// <summary>How long an examined prop is shown alone, once the camera is there, before the cards come up.</summary>
    private const double PropAloneSeconds = 1.5;

    private readonly ManualClock _clock = new();
    private readonly Dictionary<string, PuzzleProp> _props = new(StringComparer.Ordinal);
    private RoomMix? _mix;

    /// <summary>Set on a puzzle's marker: the energy of the close-up's fill light there (<see cref="PuzzleProp.CloseUpFill"/>).</summary>
    private const string CloseUpFillMeta = "close_up_fill";
    private readonly Dictionary<string, InspectableProp> _inspectables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CaseNpc> _npcs = new(StringComparer.Ordinal);
    private CanvasLayer _hud = null!;
    private ModelNoticeBanner _notice = null!;

    // The case's models' notices: cleared when the player changes the key, so a new failure shows again.
    private static NotifyingChatModel[] _notifiers = [];
    private Control _tags = null!;
    private PuzzlePanel _puzzle = null!;

    private string? _presenting;
    private int _presentToken;
    private ConversationPanel _talk = null!;
    private readonly TalkLight _talkLight = new();
    private EvidenceBoard _board = null!;
    private AccusationPanel _accuse = null!;
    private InspectionView _inspect = null!;
    private Control _boardHint = null!;
    private CaseTemplate? _template;
    private PauseCard? _pause;
    private SaveMode _saveMode;
    private string? _offlineCaseId;
    private string? _caseFile;
    private string? _caseHash;
    private double _playSeconds;
    private string? _saveSoon;
    private Control? _savedTag;
    private Tween? _savedTween;
    private bool _notSavedDue;

    public static InvestigationScene? Current { get; private set; }

    /// <summary>The session being played, or null if the case could not be opened.</summary>
    public InvestigationSession? Session { get; private set; }

    public InvestigatorController Player { get; private set; } = null!;

    /// <summary>The examine close-up: the camera that frames a prop while its puzzle is open.</summary>
    public ExamineCloseUp CloseUp { get; private set; } = null!;

    /// <summary>The slot whose prop is shown alone, before its cards come up; null otherwise.</summary>
    public string? Presenting => _presenting;

    public InteractPrompt Prompt { get; private set; } = null!;

    /// <summary>The player's puzzles: answers being judged and verdicts still to show. Null with no session.</summary>
    public PuzzleDesk? Desk { get; private set; }

    public PuzzlePanel PuzzlePanel => _puzzle;

    /// <summary>The one-time coach cards of an offline case; null in the Campaign.</summary>
    public OfflineCoach? Coach { get; private set; }

    public ConversationPanel ConversationPanel => _talk;

    public EvidenceBoard Board => _board;

    public AccusationPanel AccusationPanel => _accuse;

    /// <summary>Examining a piece of scene evidence in the close-up.</summary>
    public InspectionView Inspection => _inspect;

    /// <summary>The objects lying in the house to examine for scene evidence in this run, by inspectable id.</summary>
    public IReadOnlyDictionary<string, InspectableProp> Inspectables => _inspectables;

    /// <summary>Whether a panel is up (or the close-up is still handing the view back), with the walker paused under it.</summary>
    public bool PanelOpen =>
        _puzzle.OpenSlot is not null || _talk.OpenNpc is not null || _board.IsOpen || _accuse.IsOpen || _inspect.IsOpen
        || CloseUp is { Active: true };

    /// <summary>The pause card, while it is up.</summary>
    public PauseCard? Pause => _pause;

    /// <summary>The model notice on the HUD (no credit, a rate limit...), shown once per message.</summary>
    public ModelNoticeBanner Notice => _notice;

    /// <summary>The error card, when the case could not be opened.</summary>
    public CaseWaitCard? FailureCard { get; private set; }

    /// <summary>The puzzle props, by slot id.</summary>
    public IReadOnlyDictionary<string, PuzzleProp> Props => _props;

    /// <summary>The people in the house, by persona id.</summary>
    public IReadOnlyDictionary<string, CaseNpc> Npcs => _npcs;

    /// <summary>The acting: the people's mouths, gestures and eyes, line by line.</summary>
    public SpeechActing Acting { get; private set; } = null!;

    /// <summary>Which room of the house a point is in.</summary>
    public RoomLocator Rooms { get; private set; } = null!;

    /// <summary>The save this investigation resumed, or null for a fresh one.</summary>
    public SaveGame? ResumedFrom { get; private set; }

    /// <summary>The "Saved" tag, or the "Not saved" one (<c>NotSavedTag</c>) in its place, while it shows.</summary>
    public Control? SavedTag => _savedTag;

    /// <summary>
    /// Whether the timed autosave may run: the case is open and not over, no panel or card is up, no fade is busy, and
    /// no model call is in flight (no agent thinking, no answer being judged).
    /// </summary>
    public bool CanAutosave =>
        Session is { AccusationMade: false, IsAccusing: false } session
        && !PanelOpen && _pause is null && FailureCard is null && !SceneFader.Instance.IsBusy
        && session.Runner.ActiveThoughts == 0 && !(Desk is { } desk && _props.Keys.Any(desk.IsJudging));

    /// <summary>Whether the open case has no file for a save to point to (it could not be written), so that no save can ever be made.</summary>
    public bool CannotBeSaved => Session is not null && (_caseFile is null || _caseHash is null);

    /// <summary>The investigator examined a puzzle's prop (its slot id). The puzzle panel opens on it.</summary>
    public event Action<string>? PropExamined;

    /// <summary>The investigator spoke to someone (their persona id). The conversation panel opens on it.</summary>
    public event Action<string>? NpcApproached;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        SaveService.Instance.Saved -= ShowSavedTag;
        SaveService.Instance.NotSaved -= OnNotSaved;
        SettingsService.Instance.Changed -= OnSettingsChanged;
        PlayerKeys.Changed -= OnKeyChanged;
        _notifiers = [];
        Session?.Dispose();
        Session = null;
        if (Current == this)
        {
            Current = null;
        }
    }

    public override void _Ready()
    {
        // The prologue's stair gate is not part of the investigation: the house is open.
        FindChild("PrologueStairGate", recursive: true, owned: false)?.QueueFree();
        AddChild(new RainAmbience(RainAmbience.FindWindows(this)));
        Rooms = new RoomLocator(this);
        BuildHud();
        PlayerKeys.Changed += OnKeyChanged;

        // The language may have changed on the way to the villa.
        var cases = CaseGenerationService.Instance;
        cases.FollowLanguage();
        if (cases.ActiveCase is not { } c || !Open(cases, c, out var template))
        {
            ShowOpenFailure();
            return;
        }

        _template = template;
        SpawnPlayer();
        PlaceProps(template);
        PlaceInspectables(template);
        PlaceNpcs(template);
        AttachPanels();
        AttachActing();
        WireSaves();
        AttachCoach();
        AddChild(new GlassesGuide(this));
        if (ResumedFrom is { } save)
        {
            _board.RestorePins(save);
            _playSeconds = save.PlaySeconds;
            PlaceSaved(save.Player);
        }
        else
        {
            // A fresh case is saved at once: from here, Continue goes back to it (and a new case replaces an old save).
            Callable.From(() => SaveService.Instance.SaveNow("start")).CallDeferred();
        }

        if (OS.IsDebugBuild())
        {
            // TEST TOOL: --notice=KEY shows the model notice with that message, for captures.
            if (DebugArg("notice") is { Length: > 0 } notice)
            {
                Callable.From(() => _notice.Show(notice)).CallDeferred();
            }

            ApplyDebugView();
            if (DebugArg("open") is { Length: > 0 })
            {
                AddChild(new PanelDriver(this));
            }
        }
    }

    public override void _Process(double delta)
    {
        if (Session is not { } session)
        {
            return;
        }

        session.Update(delta);
        _playSeconds += delta;
        if (_notSavedDue && !SceneFader.Instance.IsBusy)
        {
            // Said once, so not under the loading card, where nobody would see it.
            _notSavedDue = false;
            ShowTag("ui.save.not_saved", "NotSavedTag", 3);
        }
    }

    /// <summary>
    /// The save of the case as it stands, or false with the reason it cannot be saved now: there is no case open, the
    /// accusation is up, being judged or made, or the case has no file for a save to point to.
    /// </summary>
    public bool TryBuildSave(out SaveGame? game, out string why)
    {
        game = null;
        var cases = CaseGenerationService.Instance;
        if (Session is not { } session || FailureCard is not null || cases.ActiveCase is not { } c)
        {
            why = "no case is open";
            return false;
        }

        if (session.AccusationMade || session.IsAccusing || _accuse.IsOpen || _accuse.IsJudging)
        {
            why = "the accusation is up or made";
            return false;
        }

        if (_caseFile is null || _caseHash is null)
        {
            why = "the case has no file for a save to point to";
            return false;
        }

        InvestigationProgress progress;
        try
        {
            progress = session.Capture();
        }
        catch (InvalidOperationException exception)
        {
            why = exception.Message;
            return false;
        }

        var locale = SettingsService.Instance.CurrentLocale.Code;
        var feet = Player.GlobalPosition;
        var place = new PlayerPlace(
            Rooms.Locate(feet), feet.X, feet.Y, feet.Z, Mathf.RadToDeg(Player.Yaw), Mathf.RadToDeg(Player.Pitch));
        var overheard = ResumedFrom?.PrologueOverheard ?? SaveService.Lines(cases.PrologueBeats, locale);
        game = new SaveGame(
            SaveJson.CurrentVersion, _saveMode, _caseFile, _caseHash, c.Topic, session.InvestigatorName, locale, DateTimeOffset.Now,
            _playSeconds, progress, _board.Pins, overheard, place)
        {
            ExtraPins = _board.ExtraPins,
            Links = _board.Links,
            OfflineCaseId = _offlineCaseId,
            KillerId = _offlineCaseId is null ? null : c.KillerId,
            Places = RoomMix.PlacesOf(_template!),
        };
        why = string.Empty;
        return true;
    }

    /// <summary>
    /// Tab (or the pad's Back) puts the evidence board up, and Esc (or the pad's Start) the pause card, unless a
    /// panel is open: a panel takes its own Esc, to put itself down, before this sees it.
    /// </summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (PresentingInput(@event) || Session is null || PanelOpen || _pause is not null || SceneFader.Instance.IsBusy)
        {
            return;
        }

        var tab = @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Tab }
            || @event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Back };
        if (tab)
        {
            GetViewport().SetInputAsHandled();
            OpenBoard();
        }
        else if (PauseCard.IsRequest(@event))
        {
            GetViewport().SetInputAsHandled();
            OpenPause();
        }
    }

    /// <summary>Puts the pause card up, as Esc does when no panel is open: the house stops, and the mouse is free.</summary>
    public void OpenPause()
    {
        if (Session is null || PanelOpen || _pause is not null)
        {
            return;
        }

        SetPanelOpen(true);
        _pause = new PauseCard { SavesOnQuit = true };
        _pause.Resumed += () =>
        {
            _pause = null;
            SetPanelOpen(false);
            FollowLanguage();
        };
        _hud.AddChild(_pause);
    }

    private static string ReadText(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read)
            ?? throw new IOException($"Could not open {path}: {FileAccess.GetOpenError()}");
        return file.GetAsText();
    }

    private static string? DebugArg(string name)
    {
        var prefix = "--" + name + "=";
        return OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
    }

    /// <summary>Builds the session for the case: offline for the tutorial, on a model otherwise.</summary>
    private bool Open(CaseGenerationService cases, GeneratedCase c, out CaseTemplate template)
    {
        void Log(string message) => GD.Print($"[investigation] {message}");
        var locale = SettingsService.Instance.CurrentLocale.Code;
        var save = SaveService.Instance.TakePending(c);
        try
        {
            if (cases.Tutorial is { } tutorial && ReferenceEquals(tutorial.Case, c))
            {
                template = Lay(tutorial.Template, c, save);
                _saveMode = SaveMode.Tutorial;
                _offlineCaseId = tutorial.Info.Id;
                if (save is null)
                {
                    Session = tutorial.StartSession(_clock, Log, template);
                    GD.Print($"[investigation] the tutorial, offline ({c.Locale})");
                }
                else if (Fits(save, c, template))
                {
                    Session = tutorial.ResumeSession(_clock, save.Progress, Log, locale, template);
                    GD.Print($"[investigation] the tutorial resumed, offline ({c.Locale}), {save.Progress.SolvedOrder.Count} solved");
                }
                else
                {
                    return false;
                }
            }
            else
            {
                var content = LoadContent();
                template = Lay(content.Template, c, save);
                var setting = content.Setting;
                var compiled = content.Compile(c, new GodotLineText());
                if (Models(cases, OnModelFailure) is not ({ } model, { } judge))
                {
                    GD.PushError("[investigation] there is no model to play the case on.");
                    return false;
                }

                _saveMode = SaveMode.Campaign;
                _offlineCaseId = null;
                if (save is null)
                {
                    Session = new InvestigationSession(c, template, compiled, model, judge, setting, _clock, cases.PrologueLines, log: Log);
                    GD.Print($"[investigation] \"{c.Topic}\" ({c.Locale}), {cases.PrologueLines.Count} prologue lines remembered");
                }
                else if (Fits(save, c, template))
                {
                    Session = InvestigationSession.Resume(c, template, compiled, model, setting, _clock, null, save.Progress, log: Log, locale: locale, judge: judge);
                    GD.Print($"[investigation] \"{c.Topic}\" ({c.Locale}) resumed, {save.Progress.SolvedOrder.Count} solved");
                }
                else
                {
                    return false;
                }
            }

            ResumedFrom = save;
            PointSavesAt(cases.CaseFile);
            if (_caseHash is null)
            {
                GD.PushWarning("[investigation] the case has no file to point a save to; it will not be saved.");
            }
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or InvalidOperationException
            or FormatException or System.Text.Json.JsonException or CaseGenerationException)
        {
            GD.PushError($"[investigation] the case could not be opened: {exception.Message}");
            template = null!;
            return false;
        }

        Session.Locale = locale;
        return true;
    }

    /// <summary>
    /// The template with its puzzles laid in the rooms the topic calls for, or where the save left them. A broken mix is
    /// logged, and the template's own places stand. TEST TOOL: <c>--field=NAME</c> lays a new case as one of that field.
    /// </summary>
    private CaseTemplate Lay(CaseTemplate template, GeneratedCase c, SaveGame? save)
    {
        RoomMix? mix = null;
        try
        {
            _mix = mix = RoomMix.Parse(ReadText(RoomMix.Path));
        }
        catch (Exception exception) when (exception is IOException or FormatException or ArgumentException)
        {
            GD.PushError($"[investigation] the room mix could not be read: {exception.Message}");
        }

        bool InHouse(string marker) => Marker<Marker3D>(marker) is not null;
        var field = DebugArg("field") is { } forced ? TopicField.Parse(forced) : mix?.FieldOf(c);
        var laid = save is not null ? RoomMix.Restore(template, save.Places, InHouse)
            : mix?.Place(template, field, RoomMix.SeedOf(c), InHouse) ?? template;
        GD.Print($"[investigation] puzzles ({(save is null ? field ?? "general" : "saved")}): {string.Join(", ", laid.Slots.Select(s => $"{s.Id} {s.RoomId}/{s.Marker}"))}");
        return laid;
    }

    /// <summary>Whether a save fits the case it is resumed into; the problems go to the log.</summary>
    private static bool Fits(SaveGame save, GeneratedCase c, CaseTemplate template)
    {
        var problems = SaveValidator.Validate(save, c, template);
        foreach (var problem in problems)
        {
            GD.PushError($"[investigation] the save does not fit the case: {problem}");
        }

        return problems.Count == 0;
    }

    /// <summary>The files a Campaign case is played on. Throws, naming the file, when one is missing or broken.</summary>
    public static CampaignContent LoadContent() => CampaignContent.Load(ReadText);

    /// <summary>
    /// The agents' model and the judge: for a debug case, the offline debug model; else fresh network models with
    /// the interactive options from <c>llm.json</c>, the judge's with room for a verdict and a hint. Null when no
    /// network model is configured.
    /// </summary>
    private static (IChatModel Agents, ILearningJudge Judge)? Models(CaseGenerationService cases, Action<ChatErrorKind> notify)
    {
        if (cases.IsDebugCase && OS.IsDebugBuild())
        {
            GD.Print("[investigation] debug case: playing on the debug model, with no network");
            var delay = DebugArg("model-delay") is { } d && double.TryParse(d, System.Globalization.CultureInfo.InvariantCulture, out var seconds)
                ? TimeSpan.FromSeconds(seconds)
                : TimeSpan.Zero;
            var fail = OS.GetCmdlineUserArgs().Contains("--model-fail");
            var failAccusations = OS.GetCmdlineUserArgs().Contains("--accuse-fail");
            var debug = new NotifyingChatModel(new DebugChatModel { Delay = delay, FailVerdicts = fail, FailAccusations = failAccusations }, notify);
            _notifiers = [debug];
            return (debug, new LearningEvaluator(debug));
        }

        var (network, description) = AgentModels.CreateNetwork(LlmRole.Agents);
        var (judgeModel, _) = AgentModels.CreateNetwork(LlmRole.Judge, o => o with { MaxTokens = Math.Max(o.MaxTokens, JudgeTokens) });
        if (network is null || judgeModel is null)
        {
            GD.PushWarning($"[investigation] no network model: {description}");
            return null;
        }

        // Failures the player must act on raise one notice; each failed call still fails as before
        // (a thought passes, a judgement says it could not be made).
        GD.Print($"[investigation] model: {description}");
        var agents = new NotifyingChatModel(network, notify);
        var judge = new NotifyingChatModel(judgeModel, notify);
        _notifiers = [agents, judge];
        return (agents, new LearningEvaluator(judge, LearningEvaluator.DefaultCallTimeout));
    }

    /// <summary>The player changed the key (from the pause card's Options): a failure with the new one gets its own notice.</summary>
    private void OnKeyChanged()
    {
        foreach (var notifier in _notifiers)
        {
            notifier.Reset();
        }

        _notice.Reset();
    }

    /// <summary>From a worker thread: shows the failure's notice on the main thread, if the scene is still up.</summary>
    private void OnModelFailure(ChatErrorKind kind)
    {
        var notice = _notice;
        Callable.From(() =>
        {
            if (!IsInstanceValid(notice) || !notice.IsInsideTree())
            {
                return;
            }

            // The agents' options as they stand now: with no llm.json and the key forgotten mid-case, the
            // built-in OpenRouter models are gone too, and the fix is still a key.
            var agents = AgentModels.Inspect(LlmRole.Agents);
            var openRouter = agents.Options is { IsOpenRouter: true };
            var free = openRouter && AgentModels.LoadOptions() is { } all && OpenRouterAccount.UsesOnlyFreeModels(all);

            // Refused because the key was forgotten mid-case: say there is none, not that it was refused.
            var noKey = kind == ChatErrorKind.Unauthorized && agents.NoKey;
            GD.Print($"[investigation] model notice: {kind}{(noKey ? " (no key)" : string.Empty)}");
            notice.Show(ModelFailureText.KeyFor(kind, noKey, free, retryAfter: null, openRouter));
        }).CallDeferred();
    }

    private T? Marker<T>(string name)
        where T : Node => FindChild(name, recursive: true, owned: false) as T;

    private void SpawnPlayer()
    {
        Player = new InvestigatorController { Name = "Investigator" };
        AddChild(Player);
        CloseUp = new ExamineCloseUp();
        AddChild(CloseUp);
        if (Marker<Marker3D>("PlayerStart_investigation") is { } start)
        {
            Player.PlaceAt(start.GlobalPosition, Heading(start));
        }
        else
        {
            GD.PushError("[investigation] the scene has no PlayerStart_investigation marker.");
        }

        Player.OfferChanged += () => Prompt.Show(Player.InReach?.VerbKey, dimmed: Player.Focus is null);
    }

    /// <summary>The yaw a marker faces (its -Z), ignoring any tilt.</summary>
    private static float Heading(Node3D marker)
    {
        var forward = -marker.GlobalBasis.Z;
        return Mathf.Atan2(-forward.X, -forward.Z);
    }

    private void PlaceProps(CaseTemplate template)
    {
        var parent = new Node3D { Name = "Puzzles" };
        AddChild(parent);
        foreach (var slot in template.Slots)
        {
            if (Marker<Marker3D>(slot.Marker) is not { } marker)
            {
                GD.PushError($"[investigation] no marker '{slot.Marker}' for {slot.Id} ({slot.RoomId}).");
                continue;
            }

            var prop = new PuzzleProp(slot.Id, slot.Type, _mix?.PropAt(slot.Marker))
            {
                CloseUpFill = marker.HasMeta(CloseUpFillMeta) ? marker.GetMeta(CloseUpFillMeta).AsSingle() : null,
            };
            parent.AddChild(prop);
            prop.GlobalPosition = marker.GlobalPosition;
            // The kit's props face +Z; the marker's -Z says which way the prop should face.
            prop.Rotation = new Vector3(0, Heading(marker) + Mathf.Pi, 0);
            prop.Activated += _ => Examine(slot.Id);
            _props.Add(slot.Id, prop);
        }
    }

    /// <summary>
    /// The objects of <see cref="InspectablesPath"/> whose scene evidence lies in the house this run, each on its marker.
    /// Content that does not hold together is logged, and nothing of it is placed.
    /// </summary>
    private void PlaceInspectables(CaseTemplate template)
    {
        IReadOnlyList<Inspectable> objects;
        try
        {
            objects = InspectableContent.Parse(ReadText(InspectablesPath));
        }
        catch (Exception exception) when (exception is IOException or FormatException or ArgumentException)
        {
            GD.PushError($"[investigation] the inspectables could not be read: {exception.Message}");
            return;
        }

        var problems = InspectableContent.Validate(objects, template);
        foreach (var problem in problems)
        {
            GD.PushError($"[investigation] inspectables: {problem}");
        }

        if (problems.Count > 0)
        {
            return;
        }

        var parent = new Node3D { Name = "SceneEvidence" };
        AddChild(parent);
        var lying = Session!.SceneEvidence.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var definition in objects.Where(o => lying.Contains(o.Evidence)))
        {
            if (Marker<Marker3D>(definition.Marker) is not { } marker)
            {
                GD.PushError($"[investigation] no marker '{definition.Marker}' for {definition.Id}.");
                continue;
            }

            var prop = new InspectableProp(definition, marker.GetMeta("fixed_pose", false).AsBool());
            parent.AddChild(prop);
            prop.GlobalPosition = marker.GlobalPosition;
            prop.Rotation = new Vector3(0, Heading(marker), 0);
            prop.Activated += _ => OpenInspection(definition.Id);
            _inspectables.Add(definition.Id, prop);
        }
    }

    /// <summary>
    /// Picks up a piece of scene evidence to examine, as E on it does: the close-up frames it, near and with room to
    /// turn, and it can be worked once the camera is there.
    /// </summary>
    public void OpenInspection(string inspectableId)
    {
        if (Session is not { } session || PanelOpen || !_inspectables.TryGetValue(inspectableId, out var prop))
        {
            return;
        }

        GD.Print($"[investigation] examined {inspectableId}");
        SetPanelOpen(true);
        var exclude = prop.OwnBodies();
        exclude.Add(Player.GetRid());
        CloseUp.Frame(Player.Camera, prop, exclude, turnable: true, minDistance: InspectionView.NearestFraming);
        _inspect.Open(prop, session, CloseUp);
    }

    private void PlaceNpcs(CaseTemplate template)
    {
        var parent = new Node3D { Name = "People" };
        AddChild(parent);
        parent.AddChild(_talkLight);
        foreach (var id in template.Agents.Concat(template.StaticNpcs.Select(n => n.NpcId)))
        {
            if (Marker<Marker3D>("NpcSpot_" + id) is not { } spot)
            {
                GD.PushError($"[investigation] no marker 'NpcSpot_{id}'.");
                continue;
            }

            var seated = spot.HasMeta("seated") && spot.GetMeta("seated").AsBool();
            var npc = new CaseNpc(id, InvestigationCast.NameKey(id), seated, template.Agents.Contains(id));
            npc.TalkFill = spot.GetMeta("talk_fill", 0f).AsSingle();
            parent.AddChild(npc);
            npc.GlobalPosition = spot.GlobalPosition;
            npc.Rotation = new Vector3(0, Heading(spot), 0);
            _tags.AddChild(npc.Tag);
            npc.Activated += _ => Approach(id);
            _npcs.Add(id, npc);
        }
    }

    private void BuildHud()
    {
        var hud = _hud = new CanvasLayer { Name = "Hud", Layer = 10 };
        AddChild(hud);
        _tags = new Control { Name = "NameTags", MouseFilter = Control.MouseFilterEnum.Ignore };
        _tags.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hud.AddChild(_tags);
        Prompt = new InteractPrompt();
        hud.AddChild(Prompt);
        _puzzle = GD.Load<PackedScene>(PuzzlePanel.ScenePath).Instantiate<PuzzlePanel>();
        hud.AddChild(_puzzle);
        _talk = GD.Load<PackedScene>(ConversationPanel.ScenePath).Instantiate<ConversationPanel>();
        hud.AddChild(_talk);
        _board = GD.Load<PackedScene>(EvidenceBoard.ScenePath).Instantiate<EvidenceBoard>();
        hud.AddChild(_board);
        _accuse = GD.Load<PackedScene>(AccusationPanel.ScenePath).Instantiate<AccusationPanel>();
        hud.AddChild(_accuse);
        _inspect = new InspectionView();
        hud.AddChild(_inspect);
        // The walk comes back only once the close-up has eased back to the investigator's eyes.
        _puzzle.Closed += () => CloseUp.Release(() => SetPanelOpen(false));
        _inspect.Closed += () => CloseUp.Release(() => SetPanelOpen(false));
        _talk.Closed += () => SetPanelOpen(false);
        _talk.Closed += _talkLight.Leave;
        _board.Closed += () => SetPanelOpen(false);
        _board.AccuseRequested += OpenAccusation;
        _accuse.Closed += withdrawn =>
        {
            // Not yet: back to the board, as it was, saying so if an accusation was withdrawn unused.
            _board.Open(withdrawn ? "ui.accuse.withdrawn" : null);
        };
        _accuse.Judged += EndCase;
        _boardHint = BoardHint();
        hud.AddChild(_boardHint);
        _notice = new ModelNoticeBanner();
        hud.AddChild(_notice);
    }

    /// <summary>"Tab  Evidence board", small in the bottom corner while walking, in the menu's hint style.</summary>
    private static Control BoardHint()
    {
        var pair = new HBoxContainer { Name = "BoardHint", MouseFilter = Control.MouseFilterEnum.Ignore };
        pair.AddThemeConstantOverride("separation", 10);
        pair.AnchorLeft = pair.AnchorRight = 1f;
        pair.AnchorTop = pair.AnchorBottom = 1f;
        pair.GrowHorizontal = Control.GrowDirection.Begin;
        pair.GrowVertical = Control.GrowDirection.Begin;
        pair.OffsetLeft = pair.OffsetRight = -90f;
        pair.OffsetTop = pair.OffsetBottom = -50f;
        pair.AddChild(new Label
        {
            // Key names stay Latin, in capitals, as the menu's hint bar sets them.
            Text = TranslationServer.Translate("ui.key.tab").ToString().ToUpperInvariant(),
            AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
            ThemeTypeVariation = "HintKey",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TextDirection = Control.TextDirection.Ltr,
        });
        pair.AddChild(new Label
        {
            Text = "ui.hint.board",
            ThemeTypeVariation = "HintLabel",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        });
        return pair;
    }

    private void AttachPanels()
    {
        Desk = new PuzzleDesk(Session!);
        _puzzle.Attach(Session!, Desk, TutorialCaseLoader.TryOuts(_offlineCaseId));
        _talk.Attach(Session!, InvestigationCast.NameKey);
        _board.Attach(Session!, InvestigationCast.NameKey, ResumedFrom?.PrologueOverheard
            ?? SaveService.Lines(CaseGenerationService.Instance.PrologueBeats, SettingsService.Instance.CurrentLocale.Code));
        _accuse.Attach(Session!, InvestigationCast.NameKey);
        ApplyHintDirection();
    }

    /// <summary>Each person with a face acts what they say; the one spoken to faces the investigator.</summary>
    private void AttachActing()
    {
        Acting = new SpeechActing { Name = "SpeechActing" };
        AddChild(Acting);
        foreach (var (id, npc) in _npcs)
        {
            if (npc.Actor is { } actor)
            {
                Acting.AddActor(id, actor, null, []);
            }
            else
            {
                Acting.AddBody(id, npc, null);
            }
        }

        Acting.AttachInvestigation(Session!, () => _talk.OpenNpc);
    }

    /// <summary>The board hint sits at the end corner: mirrored for Arabic, and back again for a Latin language.</summary>
    private void ApplyHintDirection() =>
        _boardHint.LayoutDirection = SettingsService.Instance.CurrentLocale.IsRightToLeft
            ? Control.LayoutDirectionEnum.Rtl
            : Control.LayoutDirectionEnum.Ltr;

    /// <summary>
    /// A panel is up: the walker stops where they are and lets go of the mouse, and the name tags and the
    /// prompt step aside. Closing it gives the walk and the mouse back.
    /// </summary>
    private void SetPanelOpen(bool open)
    {
        Player.InputEnabled = !open;
        if (open)
        {
            // Coasting on would carry the view off the person or the prop it was opened on.
            Player.Velocity = Player.Velocity with { X = 0, Z = 0 };
        }

        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        _tags.Visible = !open;
        Prompt.Visible = !open;
        _boardHint.Visible = !open;
    }

    /// <summary>Puts the evidence board up, as Tab does.</summary>
    public void OpenBoard()
    {
        if (Session is null || PanelOpen)
        {
            return;
        }

        SetPanelOpen(true);
        _board.Open();
    }

    /// <summary>The board makes way for the accusation.</summary>
    private void OpenAccusation()
    {
        if (Session is not { AccusationMade: false })
        {
            return;
        }

        _board.Close(quiet: true);
        _accuse.Open();
    }

    /// <summary>
    /// The accusation is judged: the case is closed, and the closing steps take the stage. Its save stays until they are
    /// seen through (<see cref="GameFlow.CaseClosed"/>); the session goes with this scene, so all they need is copied.
    /// </summary>
    private void EndCase(DebriefData debrief)
    {
        if (Session is not { } session || CaseGenerationService.Instance.ActiveCase is not { } c || _template is null)
        {
            // Nothing to close: don't leave the panel locked over the house.
            GD.PushError("[investigation] the case ended with no active case to close; back to the menu.");
            GameFlow.ToMenu();
            return;
        }

        GameFlow.CaseClosed(new ClosedCase
        {
            Mode = _saveMode,
            OfflineCaseId = _offlineCaseId,
            CaseHash = _caseHash ?? string.Empty,
            Debrief = debrief,
            Names = session.Suspects.ToDictionary(id => id, InvestigationCast.NameKey, StringComparer.Ordinal),
            FoundFacts = session.Evidence.Select(e => e.FactId).ToHashSet(StringComparer.Ordinal),
            Slots = _template.Slots,
            Topic = c.Topic,
            InvestigatorName = session.InvestigatorName,
            CaseLocale = c.Locale,
            Report = debrief.Report,
        });
    }

    /// <summary>
    /// Picks up a puzzle, as examining its prop does: the close-up frames the prop, shown alone for a moment (unless
    /// <paramref name="propAlone"/> is false, for test tools), then the cards come up over it.
    /// </summary>
    public void OpenPuzzle(string slotId, bool propAlone = true)
    {
        if (Session is null || PanelOpen || !_props.TryGetValue(slotId, out var prop))
        {
            return;
        }

        SetPanelOpen(true);
        var exclude = prop.OwnBodies();
        exclude.Add(Player.GetRid());
        _presenting = slotId;
        var token = ++_presentToken;
        CloseUp.Frame(Player.Camera, prop, exclude);
        if (!propAlone)
        {
            Reveal();
            return;
        }

        // The prop alone first; the cards come after a moment, or at once on a confirm or interact press.
        var hold = (UiTheme.ReducedMotion ? 0 : ExamineCloseUp.EaseSeconds) + PropAloneSeconds;
        GetTree().CreateTimer(hold).Timeout += () =>
        {
            if (token == _presentToken)
            {
                Reveal();
            }
        };
    }

    /// <summary>The cards come up over the framed prop.</summary>
    private void Reveal()
    {
        if (_presenting is not { } slotId || !_props.TryGetValue(slotId, out var prop))
        {
            return;
        }

        _presenting = null;
        _presentToken++;
        _puzzle.Open(slotId, prop.Type);
        Coach?.PuzzleOpened();
    }

    /// <summary>An offline case coaches the controls once, as each becomes useful; a Campaign case does not.</summary>
    private void AttachCoach()
    {
        if (!Session!.IsOffline)
        {
            return;
        }

        Coach = new OfflineCoach { Name = "OfflineCoach" };
        AddChild(Coach);
        Coach.Attach(Session, () => _npcs.Keys.Sum(id => Session.MenuFor(id).Count), () => PanelOpen || _pause is not null, () => _puzzle.IsOpen, () => Player.InReach is CaseNpc);
    }

    /// <summary>
    /// While the prop is shown alone: Enter, E (or the pad's A or X) or a click brings the cards up now, and Esc (or
    /// the pad's B) puts the prop down without them. True if it took the event.
    /// </summary>
    private bool PresentingInput(InputEvent @event)
    {
        if (_presenting is null)
        {
            return false;
        }

        if (@event.IsActionPressed("ui_cancel"))
        {
            _presenting = null;
            _presentToken++;
            CloseUp.Release(() => SetPanelOpen(false));
        }
        else if (@event.IsActionPressed("ui_accept") || @event.IsActionPressed("interact") || @event is InputEventMouseButton { Pressed: true })
        {
            Reveal();
        }
        else
        {
            return false;
        }

        GetViewport().SetInputAsHandled();
        return true;
    }

    /// <summary>Starts talking to someone, as approaching them does.</summary>
    public void OpenConversation(string npcId)
    {
        if (Session is null || PanelOpen || !_npcs.ContainsKey(npcId))
        {
            return;
        }

        SetPanelOpen(true);
        _talk.Open(npcId);
        if (_talk.OpenNpc is null)
        {
            SetPanelOpen(false);
            return;
        }

        _talkLight.Shine(_npcs[npcId], Player.Camera);
    }

    private void Examine(string slotId)
    {
        if (Session is not { } session)
        {
            return;
        }

        var puzzle = session.CurrentPuzzle(slotId);
        GD.Print($"[investigation] examined {slotId}: {puzzle.PropText[..Math.Min(80, puzzle.PropText.Length)]}");
        PropExamined?.Invoke(slotId);
        OpenPuzzle(slotId);
    }

    private void Approach(string npcId)
    {
        GD.Print($"[investigation] spoke to {npcId}");
        NpcApproached?.Invoke(npcId);
        OpenConversation(npcId);
    }

    /// <summary>
    /// The case could not be opened: the error card says so, over the empty house, and its Back to menu (or Esc)
    /// cancels the case and goes back to the menu.
    /// </summary>
    private void ShowOpenFailure()
    {
        GD.PushWarning("[investigation] no case to investigate; showing the error card.");
        _tags.Visible = false;
        Prompt.Visible = false;
        _boardHint.Visible = false;
        FailureCard = new CaseWaitCard { OpenFailed = true };
        _hud.AddChild(FailureCard);
    }

    /// <summary>
    /// The case is saved on evidence found, a judged verdict, a conversation or the board put down; the "Saved" tag
    /// shows for each save. Saves asked for in the same frame are written once, after it.
    /// </summary>
    private void WireSaves()
    {
        Session!.EvidenceFound += _ => SaveSoon("evidence");
        Desk!.Settled += (_, result) =>
        {
            if (result.Status == AnswerStatus.Judged)
            {
                SaveSoon("verdict");
            }
        };
        _talk.Closed += () => SaveSoon("conversation");
        _board.Closed += () => SaveSoon("board");
        _inspect.DetailFound += _ => SaveSoon("detail");
        SaveService.Instance.Saved += ShowSavedTag;
        SaveService.Instance.NotSaved += OnNotSaved;
        SettingsService.Instance.Changed += OnSettingsChanged;
    }

    private void SaveSoon(string reason)
    {
        if (_saveSoon is not null)
        {
            return;
        }

        _saveSoon = reason;
        Callable.From(() =>
        {
            var why = _saveSoon;
            _saveSoon = null;
            if (why is not null && IsInsideTree())
            {
                SaveService.Instance.SaveNow(why);
            }
        }).CallDeferred();
    }

    /// <summary>A save points to the case's file, and knows the case again by its hash.</summary>
    private void PointSavesAt(string? caseFile)
    {
        _caseFile = caseFile;
        _caseHash = caseFile is not null && SaveService.ReadText(caseFile) is { } text ? SavedCase.HashOf(_saveMode, text) : null;
    }

    /// <summary>
    /// The pause card is put down, perhaps in another language: an offline case goes on in it. Every panel is closed, and
    /// reads the case again when it opens.
    /// </summary>
    private void FollowLanguage()
    {
        var cases = CaseGenerationService.Instance;
        if (Session is not { } session || !cases.FollowLanguage() || cases.Tutorial is not { } tutorial)
        {
            return;
        }

        session.Reword(tutorial.Case, tutorial.Compiled);
        PointSavesAt(cases.CaseFile);
        SaveSoon("language");
    }

    /// <summary>
    /// The player changed language in the pause card's options: the agents, the judge and the board hint follow at once, an
    /// offline case once the card is put down (<see cref="FollowLanguage"/>).
    /// </summary>
    private void OnSettingsChanged(GameSettings settings)
    {
        ApplyHintDirection();
        if (Session is { } session)
        {
            session.Locale = SettingsService.Instance.CurrentLocale.Code;
        }
    }

    /// <summary>"Saved", for a second and a half.</summary>
    private void ShowSavedTag()
    {
        _notSavedDue = false;
        if (SaveService.Instance.LastReason is "menu" or "quit" || !IsInsideTree())
        {
            return;
        }

        ShowTag("ui.save.saved", "SavedTag", 1.5);
    }

    /// <summary>The first failed save of a run: "Not saved" is due. The pause card says so itself for Save and return.</summary>
    private void OnNotSaved(string reason) => _notSavedDue = reason is not ("menu" or "quit");

    /// <summary>A word about the save, on a small crimson tag in the top end corner, for <paramref name="seconds"/>.</summary>
    private void ShowTag(string key, string name, double seconds)
    {
        _savedTween?.Kill();
        _savedTag?.QueueFree();
        var tag = new BrushTag(key, "PanelHeader", 0.6f)
        {
            Name = name,
            HugsText = true,
        };
        // The end side (Godot mirrors the anchors for RTL), clear of the edge.
        tag.AnchorLeft = tag.AnchorRight = 1f;
        tag.AnchorTop = tag.AnchorBottom = 0f;
        tag.GrowHorizontal = Control.GrowDirection.Begin;
        tag.GrowVertical = Control.GrowDirection.End;
        tag.OffsetLeft = tag.OffsetRight = -56f;
        tag.OffsetTop = tag.OffsetBottom = 44f;
        _hud.AddChild(tag);
        _savedTag = tag;
        tag.Modulate = new Color(1, 1, 1, UiTheme.ReducedMotion ? 1 : 0);
        _savedTween = tag.CreateTween();
        if (!UiTheme.ReducedMotion)
        {
            _savedTween.TweenProperty(tag, "modulate:a", 1f, 0.15).SetTrans(Tween.TransitionType.Sine);
        }

        // Fading in and out takes 0.4 s of it.
        _savedTween.TweenInterval(UiTheme.ReducedMotion ? seconds : seconds - 0.4);
        if (!UiTheme.ReducedMotion)
        {
            _savedTween.TweenProperty(tag, "modulate:a", 0f, 0.25).SetTrans(Tween.TransitionType.Sine);
        }

        _savedTween.TweenCallback(Callable.From(() =>
        {
            if (_savedTag == tag)
            {
                _savedTag = null;
            }

            tag.QueueFree();
        }));
    }

    /// <summary>
    /// Stands the investigator where the save left them, during the load fade. A frame or two later, once the house's
    /// physics and navigation are up, the spot is checked: off the navigation mesh or inside a collider, they stand at
    /// the start marker instead.
    /// </summary>
    private async void PlaceSaved(PlayerPlace place)
    {
        var feet = new Vector3(place.X, place.Y, place.Z);
        Player.PlaceAt(feet, Mathf.DegToRad(place.Yaw), Mathf.DegToRad(place.Pitch));
        for (var frame = 0; frame < 3; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }

        if (!IsInsideTree())
        {
            return;
        }

        if (Rooms.CanStand(Player, feet, out var problem))
        {
            GD.Print($"[investigation] resumed in {Rooms.Locate(feet)}, where the save left off");
            return;
        }

        GD.PushWarning($"[investigation] the saved spot in {place.RoomId} is {problem}; starting at the start marker.");
        if (Marker<Marker3D>("PlayerStart_investigation") is { } start)
        {
            Player.PlaceAt(start.GlobalPosition, Heading(start));
        }
    }

    /// <summary>TEST TOOL: <c>--view=NAME</c> stands the investigator at the <c>DebugView_NAME</c> marker.</summary>
    private void ApplyDebugView()
    {
        if (DebugArg("view") is not { Length: > 0 } view)
        {
            return;
        }

        if (Marker<Marker3D>("DebugView_" + view) is not { } marker)
        {
            GD.PushError($"[investigation] --view={view}: there is no DebugView_{view} marker.");
            return;
        }

        var forward = -marker.GlobalBasis.Z;
        var pitch = Mathf.Asin(Mathf.Clamp(forward.Y, -1f, 1f));
        Player.PlaceAt(marker.GlobalPosition, Heading(marker), pitch);
    }
}
