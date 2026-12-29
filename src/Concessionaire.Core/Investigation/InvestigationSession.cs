using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Seam.Rules;
using Concessionaire.Core.World;
using DialogueMenu = Concessionaire.Core.Dialogue.QuestionMenu;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// The investigation on the real systems: one <see cref="WorldState"/>, the topic puzzles judged by the
/// <see cref="ILearningJudge"/>, the static NPCs' menus, the two agents on the <see cref="AgentRunner"/>, the
/// evidence found so far and the one accusation.
/// <list type="bullet">
/// <item>The player talks in one conversation at a time. <see cref="Talk"/> joins an NPC to it, so the player can
/// gather a group; the conversation is rebuilt with the new member, and <see cref="LeaveConversation"/> ends it.</item>
/// <item>Conversations check the floor and the static menus, and static NPCs accept only menu asks.</item>
/// <item>A correct answer sets the slot's solved flag and reveals its evidence globally; so does examining a piece of
/// scene evidence in the house (<see cref="DiscoverSceneEvidence"/>), which needs no puzzle. When every puzzle clue implicating
/// the killer is found, the chain-complete flag is set and the killer's secret is unlocked for the leak guard; its
/// policy stays <see cref="SecretPolicy.Lie"/>, so the killer still denies it during play.</item>
/// </list>
/// Single-threaded: create it and call everything on the main thread, which must have a
/// <see cref="SynchronizationContext"/>. Only model calls run off it; their results are applied back on it.
/// </summary>
public sealed class InvestigationSession : IDisposable
{
    public const string PlayerId = "player";

    /// <summary>
    /// How many pieces pointing at the killer an offline case needs found before the accusation opens, beside every
    /// piece that clears the other suspect (see <see cref="CanAccuse"/>).
    /// </summary>
    public const int MinImplicatingToAccuse = 2;

    /// <summary>Where everyone stands: rooms are the game's concern, not the seam's.</summary>
    public static readonly LocationId HouseLocation = new("l.investigation.house");

    private GeneratedCase _case;
    private readonly CaseTemplate _template;
    private CompiledCase _compiled;
    private readonly ManualClock _clock;
    private readonly ILearningJudge _evaluator;
    private readonly SeamRegistry _registry = new();
    private readonly PlayerInbox _inbox = new(PlayerId);
    private readonly Dictionary<string, AgentNpc> _agents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StaticNpc> _statics = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SlotProgress> _progress = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SlotContent> _slots = new(StringComparer.Ordinal);
    private readonly HashSet<string> _judging = new(StringComparer.Ordinal);
    private readonly HashSet<string> _withdrawn = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Slot, PuzzleVersion Version), HandPlay> _hands = [];

    /// <summary>Hands as they were loaded, until each is laid out again.</summary>
    private readonly Dictionary<(string Slot, PuzzleVersion Version), HandSave> _savedHands = [];
    private readonly List<string> _solvedOrder = [];
    private readonly List<string> _members = [];
    private readonly List<string> _details = [];
    private readonly IReadOnlyList<EvidencePiece> _scene;
    private readonly EvidenceLog _evidence;
    private readonly CancellationTokenSource _stopping = new();
    private const int MaxClosingPumps = 8;

    private readonly IReadOnlyList<string> _prologueMemory;
    private readonly double _tickSeconds;
    private readonly Action<string> _log;
    private string _locale;
    private bool _accusing;
    private bool _ended;
    private double _sinceTick;

    /// <summary>A session whose puzzles and accusation are judged by a <see cref="LearningEvaluator"/> on <paramref name="model"/>.</summary>
    /// <param name="c">The generated case.</param>
    /// <param name="template">The case template the case was generated from: the suspects and the evidence chains.</param>
    /// <param name="compiled">The compiled case.</param>
    /// <param name="model">The model for the agents and the evaluator.</param>
    /// <param name="setting">Where and when the agents are told they are. Null only when the case has no agents.</param>
    /// <param name="clock">The clock, advanced by <see cref="Update"/>.</param>
    /// <param name="prologueMemory">The lines the agents said in the prologue, given to both as things they know.</param>
    /// <param name="options">Agent runner limits.</param>
    /// <param name="tickSeconds">Seconds between idle ticks of the runner.</param>
    /// <param name="log">Receives delivery failures on the seam.</param>
    public InvestigationSession(
        GeneratedCase c,
        CaseTemplate template,
        CompiledCase compiled,
        IChatModel model,
        AgentSetting? setting,
        ManualClock clock,
        IReadOnlyList<string>? prologueMemory = null,
        AgentRunnerOptions? options = null,
        double tickSeconds = 45,
        Action<string>? log = null)
        : this(c, template, compiled, model, new LearningEvaluator(model), setting, clock, prologueMemory, options, tickSeconds, log)
    {
    }

    /// <summary>A session with its own <paramref name="judge"/>; <paramref name="model"/> drives the agents only.</summary>
    /// <param name="c">The generated case.</param>
    /// <param name="template">The case template the case was generated from: the suspects and the evidence chains.</param>
    /// <param name="compiled">The compiled case.</param>
    /// <param name="model">The model for the agents.</param>
    /// <param name="judge">Judges the puzzle answers and the accusation.</param>
    /// <param name="setting">Where and when the agents are told they are. Null only when the case has no agents.</param>
    /// <param name="clock">The clock, advanced by <see cref="Update"/>.</param>
    /// <param name="prologueMemory">The lines the agents said in the prologue, given to both as things they know.</param>
    /// <param name="options">Agent runner limits.</param>
    /// <param name="tickSeconds">Seconds between idle ticks of the runner.</param>
    /// <param name="log">Receives delivery failures on the seam.</param>
    public InvestigationSession(
        GeneratedCase c,
        CaseTemplate template,
        CompiledCase compiled,
        IChatModel model,
        ILearningJudge judge,
        AgentSetting? setting,
        ManualClock clock,
        IReadOnlyList<string>? prologueMemory = null,
        AgentRunnerOptions? options = null,
        double tickSeconds = 45,
        Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(compiled);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(judge);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tickSeconds);
        if (!template.Evidence.TryGetValue(c.KillerId, out var pieces))
        {
            throw new ArgumentException($"The template has no evidence for killer '{c.KillerId}'.", nameof(template));
        }

        if (setting is null && compiled.Agents.Count > 0)
        {
            throw new ArgumentNullException(nameof(setting), "The suspects play on a model, so they need a setting: where and when they are.");
        }

        _case = c;
        _template = template;
        _compiled = compiled;
        _clock = clock;
        _tickSeconds = tickSeconds;
        _log = log ?? (_ => { });
        _locale = c.Locale;
        _evaluator = judge;
        foreach (var slot in c.Slots)
        {
            if (!compiled.EvidenceBySlot.ContainsKey(slot.SlotId) || c.Ideas.All(i => i.Id != slot.IdeaId))
            {
                throw new ArgumentException($"Slot '{slot.SlotId}' has no evidence or no idea in this case.", nameof(c));
            }

            _slots.Add(slot.SlotId, slot);
            _progress.Add(slot.SlotId, new SlotProgress());
        }

        foreach (var (slotId, evidenceId) in compiled.EvidenceBySlot)
        {
            if (pieces.All(p => p.Id != evidenceId))
            {
                throw new ArgumentException($"Slot '{slotId}' reveals '{evidenceId}', which is not evidence in this run.", nameof(compiled));
            }
        }

        _scene = template.SceneEvidenceFor(c.KillerId);
        _evidence = new EvidenceLog(pieces, compiled.EvidenceBySlot, compiled.Text, c.Locale, _scene);
        if (_evidence.ProofAgainst(c.KillerId).Count == 0)
        {
            throw new ArgumentException($"No evidence implicates the killer '{c.KillerId}'.", nameof(template));
        }

        World = new WorldState();
        World.Changed += OnWorldChanged;
        World.Apply(new MoveActor(new ActorId(PlayerId), HouseLocation));
        foreach (var definition in compiled.StaticNpcs)
        {
            _statics.Add(definition.Npc.Value, new StaticNpc(definition, World));
            World.Apply(new MoveActor(definition.Npc, HouseLocation));
        }

        _inbox.Heard += message => PlayerHeard?.Invoke(message);
        AgentWorld = new InvestigationAgentWorld(this, compiled.Text, setting);
        Runner = new AgentRunner(model, AgentWorld, _registry, new Gateway(), setting is null ? null : new PromptBuilder(setting), options);
        _prologueMemory = compiled.Agents.Count == 0
            ? []
            : (prologueMemory ?? []).Where(line => !string.IsNullOrWhiteSpace(line)).ToList().AsReadOnly();
        foreach (var profile in compiled.Agents)
        {
            var knows = profile.Knows.Concat(_prologueMemory).ToList();
            _agents.Add(profile.Id, Runner.Register(profile with { Knows = knows.AsReadOnly() }));
            World.Apply(new MoveActor(new ActorId(profile.Id), HouseLocation));
        }
    }

    /// <summary>
    /// A session that needs no model: the suspects are scripted NPCs in <paramref name="compiled"/> (see
    /// <see cref="CaseCompiler.CompileOffline"/>), and <paramref name="judge"/> judges without a model, such as a
    /// <see cref="StaticLearningJudge"/>. No <see cref="IChatModel"/> is held, so nothing can call one.
    /// </summary>
    /// <param name="c">The case.</param>
    /// <param name="template">The case template: the suspects and the evidence chains.</param>
    /// <param name="compiled">The case compiled offline: no agent profiles, every suspect a static NPC.</param>
    /// <param name="judge">Judges the puzzle answers and the accusation.</param>
    /// <param name="clock">The clock, advanced by <see cref="Update"/>.</param>
    /// <param name="log">Receives delivery failures on the seam.</param>
    public static InvestigationSession Offline(
        GeneratedCase c, CaseTemplate template, CompiledCase compiled, ILearningJudge judge, ManualClock clock, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(compiled);
        ArgumentNullException.ThrowIfNull(template);
        if (compiled.Agents.Count > 0)
        {
            throw new ArgumentException("An offline session has no agents; compile the case with CaseCompiler.CompileOffline.", nameof(compiled));
        }

        var missing = template.Agents.Where(a => compiled.StaticNpcs.All(n => n.Npc.Value != a)).ToList();
        if (missing.Count > 0)
        {
            throw new ArgumentException($"An offline session needs every suspect as a scripted NPC; missing: {string.Join(", ", missing)}.", nameof(compiled));
        }

        return new InvestigationSession(c, template, compiled, NoModel.Instance, judge, null, clock, log: log)
        {
            IsOffline = true,
        };
    }

    /// <summary>
    /// A session that continues a saved campaign case. The progress is checked against the case by
    /// <see cref="ProgressValidator"/> first. The session is then built as the constructor builds it, and the saved state
    /// is loaded without replaying effects: no <see cref="EvidenceFound"/> or world events are raised. The agents are
    /// registered first and their memories loaded after.
    /// </summary>
    /// <param name="c">The generated case.</param>
    /// <param name="t">The case template.</param>
    /// <param name="compiled">The compiled case.</param>
    /// <param name="model">The model for the agents and the evaluator.</param>
    /// <param name="setting">Where and when the agents are told they are. The save does not hold it.</param>
    /// <param name="clock">The clock, advanced by <see cref="Update"/>.</param>
    /// <param name="prologueMemory">
    /// Null (recommended) to give the agents exactly the prologue lines saved in
    /// <see cref="InvestigationProgress.PrologueMemory"/>; otherwise these lines replace them.
    /// </param>
    /// <param name="progress">The saved state, from <see cref="Capture"/>.</param>
    /// <param name="options">Agent runner limits.</param>
    /// <param name="tickSeconds">Seconds between idle ticks of the runner.</param>
    /// <param name="log">Receives delivery failures on the seam.</param>
    /// <param name="locale">The player's language to resume in (the save's locale); null keeps the case locale.</param>
    /// <param name="judge">Judges the puzzle answers and the accusation; null judges with a <see cref="LearningEvaluator"/> on <paramref name="model"/>.</param>
    /// <exception cref="ArgumentException">The progress does not belong to this case.</exception>
    public static InvestigationSession Resume(
        GeneratedCase c,
        CaseTemplate t,
        CompiledCase compiled,
        IChatModel model,
        AgentSetting setting,
        ManualClock clock,
        IReadOnlyList<string>? prologueMemory,
        InvestigationProgress progress,
        AgentRunnerOptions? options = null,
        double tickSeconds = 45,
        Action<string>? log = null,
        string? locale = null,
        ILearningJudge? judge = null)
    {
        Check(progress, c, t, offline: false);
        var session = new InvestigationSession(
            c, t, compiled, model, judge ?? new LearningEvaluator(model), setting, clock, prologueMemory ?? progress.PrologueMemory, options, tickSeconds, log);
        return Loaded(session, progress, locale);
    }

    /// <summary>
    /// An <see cref="Offline"/> session that continues a saved case, such as the tutorial. Like
    /// <see cref="Resume"/>, it raises no events while loading; the progress must hold no agent memory.
    /// </summary>
    /// <param name="c">The case.</param>
    /// <param name="t">The case template.</param>
    /// <param name="compiled">The case compiled offline.</param>
    /// <param name="judge">Judges the puzzle answers and the accusation.</param>
    /// <param name="clock">The clock, advanced by <see cref="Update"/>.</param>
    /// <param name="progress">The saved state, from <see cref="Capture"/>.</param>
    /// <param name="log">Receives delivery failures on the seam.</param>
    /// <param name="locale">The player's language to resume in (the save's locale); null keeps the case locale.</param>
    /// <exception cref="ArgumentException">The progress does not belong to this case.</exception>
    public static InvestigationSession ResumeOffline(
        GeneratedCase c, CaseTemplate t, CompiledCase compiled, ILearningJudge judge, ManualClock clock, InvestigationProgress progress,
        Action<string>? log = null, string? locale = null)
    {
        Check(progress, c, t, offline: true);
        return Loaded(Offline(c, t, compiled, judge, clock, log), progress, locale);
    }

    /// <summary>Everything committed in the player's conversations, said to or near the player, the player's own lines included.</summary>
    public event Action<ConversationMessage>? PlayerHeard;

    /// <summary>A piece of evidence the player has just found, with its text in the player's language.</summary>
    public event Action<EvidenceEntry>? EvidenceFound;

    public WorldState World { get; }

    public AgentRunner Runner { get; }

    public InvestigationAgentWorld AgentWorld { get; }

    /// <summary>The agent participants, by id.</summary>
    public IReadOnlyDictionary<string, AgentNpc> Agents => _agents;

    /// <summary>The evidence found so far, in the order found: the puzzles' and the scene's.</summary>
    public IReadOnlyList<EvidenceEntry> Evidence => _evidence.Found;

    /// <summary>The scene evidence lying in the house in this run, found by examining it, in template order.</summary>
    public IReadOnlyList<EvidencePiece> SceneEvidence => _scene;

    /// <summary>The inspection details found so far (<c>object.detail</c> ids), in the order found.</summary>
    public IReadOnlyList<string> DetailsFound => _details;

    /// <summary>The player's conversation, or null when the player is talking to nobody.</summary>
    public ConversationSeam? CurrentConversation { get; private set; }

    /// <summary>The NPCs in the player's conversation, in the order they joined.</summary>
    public IReadOnlyList<string> CurrentMembers => _members;

    public bool AccusationMade { get; private set; }

    /// <summary>Whether the accusation is being judged now. Nothing should be saved until it is settled.</summary>
    public bool IsAccusing => _accusing;

    /// <summary>The suspects, the ones who may be accused: the template's agents, in its order.</summary>
    public IReadOnlyList<string> Suspects => _template.Agents;

    /// <summary>Whether the session runs without a model: scripted suspects and an offline judge.</summary>
    public bool IsOffline { get; private init; }

    /// <summary>
    /// Whether the player has found enough to accuse. A case played with a model may always accuse. An offline case
    /// (where the judge only matches phrasings) needs a case that could be argued: every piece of this run that
    /// explains a suspect away (so the false lead is closed), and at least <see cref="MinImplicatingToAccuse"/> pieces
    /// pointing at the killer. The rule is the same whoever the killer is, so it gives nothing away.
    /// </summary>
    public bool CanAccuse =>
        !IsOffline
        || (_evidence.All.Where(e => e.Clears is not null).All(e => _evidence.IsFound(e.EvidenceId))
            && _evidence.Found.Where(e => e.Implicates == _case.KillerId)
                .Select(e => e.FactId).Distinct(StringComparer.Ordinal).Count() >= MinImplicatingToAccuse);

    /// <summary>
    /// The player's current language: the agents speak it, the evaluator writes its feedback in it, and the evidence and
    /// every other authored line are in it. The case's own texts stay in the case locale; an offline case has them in
    /// every language, so change its language with <see cref="Reword"/>, which sets this too.
    /// </summary>
    public string Locale
    {
        get => _locale;
        set
        {
            _locale = Locales.Resolve(value).Code;
            _evidence.Reword(_compiled.Text, _locale);
        }
    }

    /// <summary>
    /// Puts an offline case into another language while it is played: <paramref name="c"/> and <paramref name="compiled"/>
    /// are the same case and killer, loaded in that language. Only words change: progress, hands, evidence, the world and
    /// a conversation stay, and so does whatever the player wrote. Hands are laid out anew (<see cref="HandInPlay"/>).
    /// </summary>
    /// <exception cref="ArgumentException">It is not the same case: an id, the order, the killer or a hand's key differs.</exception>
    /// <exception cref="InvalidOperationException">A model wrote the case, so it exists in one language.</exception>
    public void Reword(GeneratedCase c, CompiledCase compiled)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(compiled);
        if (!IsOffline)
        {
            throw new InvalidOperationException("A case written by a model exists in one language.");
        }

        if (!CaseWording.SameCase(_case, c))
        {
            throw new ArgumentException("This is another case, not the same one in another language.", nameof(c));
        }

        _case = c;
        _compiled = compiled;
        foreach (var slot in c.Slots)
        {
            _slots[slot.SlotId] = slot;
        }

        foreach (var (key, lying) in _hands.ToList())
        {
            if (HandOf(key.Slot, key.Version) is { } hand)
            {
                _hands[key] = Relaid(hand, key.Slot, lying);
            }
        }

        Locale = c.Locale;
    }

    /// <summary>The investigator's name, as the player gave it.</summary>
    public string InvestigatorName => _case.InvestigatorName;

    /// <summary>
    /// The text of a static line (a menu question or an answer) in the player's <see cref="Locale"/>; a line of the case
    /// itself is in the case locale.
    /// </summary>
    public string Line(string lineId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lineId);
        return _compiled.Text.Resolve(lineId, _locale);
    }

    /// <summary>The evidence found so far, laid out on the board: a column per suspect, then the rest.</summary>
    public IReadOnlyList<BoardColumn> Board() => BoardLayout.Arrange(_evidence.Found, _template.Agents, _template.Slots);

    public SlotProgress Progress(string slotId) => _progress.TryGetValue(slotId, out var progress)
        ? progress
        : throw new ArgumentException($"There is no slot '{slotId}'.", nameof(slotId));

    /// <summary>The puzzle the player faces at the slot: the original, or the remedial after a misconception.</summary>
    public PuzzleContent CurrentPuzzle(string slotId)
    {
        return Slot(slotId).On(Progress(slotId).Version);
    }

    /// <summary>
    /// The hand of the slot's current puzzle, whose turn is then the question asked, or null when the slot is played on
    /// paper: it has none, this game cannot play it, or a sound answer showed its key to be wrong.
    /// </summary>
    public PuzzleHand? CurrentHand(string slotId) =>
        _withdrawn.Contains(slotId) ? null : Playable(slotId, Progress(slotId).Version);

    private PuzzleHand? Playable(string slotId, PuzzleVersion version) =>
        HandChecks.Playable(Slot(slotId).On(version), version == PuzzleVersion.Remedial);

    /// <summary>The hand of either version as it is laid out now, the player's own cards dealt.</summary>
    private PuzzleHand? HandOf(string slotId, PuzzleVersion version) =>
        Playable(slotId, version) is not { } hand ? null
        : hand.Mechanic == HandMechanics.Own.Id ? OwnMechanic.Deal(hand, EarlierIdeas(slotId), version == PuzzleVersion.Remedial)
        : hand;

    private HandPlay Relaid(PuzzleHand hand, string slotId, HandPlay lying)
    {
        var play = HandPlay.For(hand, HasEasierHand(slotId));
        play.TakeOver(lying);
        return play;
    }

    /// <summary>
    /// The current hand as the player left it, kept while the puzzle is put down and saved with the case; null when the
    /// slot is played on paper. The closing puzzle's cards follow the sentences accepted so far.
    /// </summary>
    public HandPlay? HandInPlay(string slotId)
    {
        var key = (slotId, Progress(slotId).Version);
        if (_withdrawn.Contains(slotId) || HandOf(slotId, key.Version) is not { } hand)
        {
            return null;
        }

        if (_hands.TryGetValue(key, out var lying))
        {
            return lying.Hand.Parts.SequenceEqual(hand.Parts) ? lying : _hands[key] = Relaid(hand, slotId, lying);
        }

        var play = HandPlay.For(hand, HasEasierHand(slotId));
        if (_savedHands.GetValueOrDefault(key) is { } save)
        {
            play.Restore(save);
        }

        return _hands[key] = play;
    }

    /// <summary>Every clue the player has read on the slot's hands, on either version.</summary>
    internal IEnumerable<string> CluesRead(string slotId)
    {
        var slot = Slot(slotId);
        foreach (var (hand, version) in new[] { (slot.Original.Hand, PuzzleVersion.Original), (slot.Remedial.Hand, PuzzleVersion.Remedial) })
        {
            var read = _hands.TryGetValue((slotId, version), out var play) ? play.Clues
                : hand is not null && _savedHands.TryGetValue((slotId, version), out var save) && HandMechanics.Find(hand.Mechanic) is { } mechanic
                    ? mechanic.Cards(hand).Where(c => save.Read.Contains(c.Id)).Select(c => c.Clue)
                    : [];
            foreach (var clue in read)
            {
                yield return clue;
            }
        }
    }

    /// <summary>
    /// The language whose rules an answer is judged by. Authored terms are matched in the language the question stands in,
    /// and the verdict is then said in the player's; a model reads every language, and only words its feedback.
    /// </summary>
    private string JudgingLocale => IsOffline ? _case.Locale : Locale;

    private List<EarlierIdea> EarlierIdeas(string slotId) => _case.Slots.TakeWhile(s => s.SlotId != slotId)
        .Select(s => new EarlierIdea(s.SlotId, _case.Ideas.First(i => i.Id == s.IdeaId).Title, Progress(s.SlotId).Answer))
        .ToList();

    /// <summary>Whether the slot, still on its original puzzle, has an easier hand to offer.</summary>
    public bool HasEasierHand(string slotId) =>
        Progress(slotId) is { Solved: false, Version: PuzzleVersion.Original } && HandChecks.Playable(Slot(slotId).Remedial, easier: true) is not null;

    /// <summary>Turns the slot to its easier puzzle, as a misconception would. False once that cannot be done, or while an answer is weighed.</summary>
    public bool TakeEasier(string slotId)
    {
        if (IsClosed || _judging.Contains(slotId) || !HasEasierHand(slotId))
        {
            return false;
        }

        _progress[slotId].TakeEasier();
        return true;
    }

    /// <summary>As <see cref="SubmitAnswerAsync(string, string, HandReport, CancellationToken)"/>, with the hand, if any, untouched.</summary>
    public Task<AnswerResult> SubmitAnswerAsync(string slotId, string answer, CancellationToken ct) =>
        SubmitAnswerAsync(slotId, answer, HandReport.Untouched, ct);

    /// <summary>
    /// Judges an answer to the slot's current puzzle. Await it on the main thread. A judged answer counts as an
    /// attempt; a correct one reveals the slot's evidence. Blank or overlong answers and examiner failures are
    /// returned without counting. If <paramref name="ct"/> is cancelled, or the session is disposed, the result is
    /// thrown away and the task is cancelled.
    /// </summary>
    public async Task<AnswerResult> SubmitAnswerAsync(string slotId, string answer, HandReport hand, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(hand);
        var slot = Slot(slotId);
        var progress = _progress[slotId];
        if (IsClosed)
        {
            return Closed;
        }

        if (progress.Solved)
        {
            return new AnswerResult(AnswerStatus.AlreadySolved, Error: "This lock is already open.");
        }

        switch (LearningEvaluator.Precheck(answer))
        {
            case AnswerRejection.Blank:
                return new AnswerResult(AnswerStatus.Blank, Error: "Write an answer first.");
            case AnswerRejection.TooLong:
                return new AnswerResult(
                    AnswerStatus.TooLong, Error: $"Keep the answer to {LearningEvaluator.MaxAnswerLength} characters or fewer.");
        }

        if (!_judging.Add(slotId))
        {
            return new AnswerResult(AnswerStatus.Busy, Error: "The last answer here is still being weighed.");
        }

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _stopping.Token);
            var idea = _case.Ideas.First(i => i.Id == slot.IdeaId);
            var version = progress.Version;
            var puzzle = slot.On(version);
            Verdict verdict;
            try
            {
                verdict = CurrentHand(slotId) is not null
                    ? await _evaluator.JudgeHandAsync(idea, puzzle, hand, answer, version, progress.HintLevel, JudgingLocale, linked.Token)
                    : await _evaluator.JudgeAsync(idea, puzzle, answer, version, progress.HintLevel, JudgingLocale, linked.Token);
                verdict = verdict.In(Locale);
            }
            catch (Exception exception) when (exception is CaseGenerationException or ChatModelException)
            {
                linked.Token.ThrowIfCancellationRequested();
                return new AnswerResult(AnswerStatus.JudgeFailed, Error: $"The examiner could not decide; try again. ({exception.Message})");
            }

            // Back on the main thread: a cancelled or stale result changes nothing.
            linked.Token.ThrowIfCancellationRequested();
            if (IsClosed)
            {
                return Closed;
            }

            if (progress.Solved || progress.Version != version)
            {
                throw new OperationCanceledException("The slot changed while the answer was judged.");
            }

            progress.Record(verdict.Kind, answer, verdict.Feedback, hand.SettledAt);
            if (verdict.Kind == VerdictKind.Correct)
            {
                if (verdict.KeyWrong)
                {
                    _withdrawn.Add(slotId);
                }

                Solve(slotId);
            }

            return new AnswerResult(AnswerStatus.Judged, verdict);
        }
        finally
        {
            _judging.Remove(slotId);
        }
    }

    /// <summary>
    /// The state to save: slot progress, the solve and evidence order (scene evidence included), the inspection details
    /// found, the world, the agents' memories and the unlocked secrets. Everything is copied. An answer still being judged is not counted, since nothing changes until its
    /// verdict is applied. The prologue lines the agents were given are saved too, so a resume gives them the same ones.
    /// </summary>
    /// <exception cref="InvalidOperationException">The accusation has been made: the case is over and is not saved.</exception>
    public InvestigationProgress Capture()
    {
        if (AccusationMade)
        {
            throw new InvalidOperationException("The case is over; there is nothing left to save.");
        }

        return new(
            _case.Slots
                .Select(s => Save(s.SlotId, _progress[s.SlotId]))
                .ToList()
                .AsReadOnly(),
            _solvedOrder.ToList().AsReadOnly(),
            _evidence.Found.Select(e => e.EvidenceId).ToList().AsReadOnly(),
            World.Capture(),
            _agents.ToDictionary(p => p.Key, p => p.Value.Memory.Capture(), StringComparer.Ordinal),
            AgentWorld.UnlockedSecrets.Order(StringComparer.Ordinal).ToList().AsReadOnly(),
            _prologueMemory)
        {
            DetailsFound = _details.ToList().AsReadOnly(),
            Hands = _savedHands.Where(h => !_hands.ContainsKey(h.Key)).Select(h => h.Value)
                .Concat(_hands.Select(h => h.Value.Capture(h.Key.Slot, h.Key.Version)).OfType<HandSave>())
                .Where(h => !Progress(h.SlotId).Solved)
                .OrderBy(h => h.SlotId, StringComparer.Ordinal).ThenBy(h => h.Version)
                .ToList().AsReadOnly(),
        };
    }

    /// <summary>
    /// The player has examined a piece of scene evidence in the house and found what it shows: it is revealed globally,
    /// as a solved puzzle's evidence is, so it reaches the board, the menus that wait for it and the agents. Returns
    /// whether it was newly found: false if it was already, or once the case is over.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="evidenceId"/> is not scene evidence of this run.</exception>
    public bool DiscoverSceneEvidence(string evidenceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(evidenceId);
        if (!_evidence.IsScene(evidenceId))
        {
            throw new ArgumentException($"'{evidenceId}' is not scene evidence in this run.", nameof(evidenceId));
        }

        if (IsClosed || _evidence.IsFound(evidenceId))
        {
            return false;
        }

        World.Apply(new RevealClue(CaseCompiler.EvidenceClue(evidenceId), Global: true));
        return _evidence.IsFound(evidenceId);
    }

    /// <summary>
    /// Remembers an inspection detail the player found (an <c>object.detail</c> id), so it stays found across a save.
    /// Returns whether it was new; false once the case is over.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="detailId"/> is not an <c>object.detail</c> id.</exception>
    public bool RecordDetail(string detailId)
    {
        if (!ProgressValidator.IsDetailId(detailId))
        {
            throw new ArgumentException($"'{detailId}' is not an object.detail id.", nameof(detailId));
        }

        if (IsClosed || _details.Contains(detailId, StringComparer.Ordinal))
        {
            return false;
        }

        _details.Add(detailId);
        return true;
    }

    /// <summary>Whether the inspection detail <paramref name="detailId"/> has been found.</summary>
    public bool IsDetailFound(string detailId) => _details.Contains(detailId, StringComparer.Ordinal);

    /// <summary>
    /// Brings an NPC into the player's conversation, opening one if there is none. The conversation is rebuilt with
    /// its members plus the NPC, after delivering everything already said in it (static answers included); nothing
    /// happens if the NPC is already there. Rebuilding discards any agent reply still being thought or not yet
    /// committed, because the agents' conversation changes under it. Returns false, and does nothing, once the case
    /// is over.
    /// </summary>
    public bool Talk(string npcId)
    {
        RequireNpc(npcId);
        if (IsClosed)
        {
            return false;
        }

        if (CurrentConversation is not null && _members.Contains(npcId, StringComparer.Ordinal))
        {
            return true;
        }

        var members = _members.Append(npcId).ToList();
        Close();
        Open(members);
        return true;
    }

    /// <summary>Ends the player's conversation, delivering what was already said.</summary>
    public void LeaveConversation() => Close();

    /// <summary>The questions the player may ask a static NPC now, in order; empty for an agent.</summary>
    public IReadOnlyList<QuestionDef> MenuFor(string npcId)
    {
        RequireNpc(npcId);
        return _statics.TryGetValue(npcId, out var npc)
            ? DialogueMenu.For(npc.Definition, new ActorId(PlayerId), World)
            : [];
    }

    /// <summary>Asks a static NPC a menu question, joining it to the conversation first. The seam checks the menu.</summary>
    public CommandResult Ask(string npcId, string questionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questionId);
        return Send(npcId, new MessagePayload.Ask(questionId));
    }

    /// <summary>
    /// Says free text to an NPC in the player's locale, joining it to the conversation first. The seam admits speech
    /// only to agents; static NPCs take menu asks.
    /// </summary>
    public CommandResult Say(string npcId, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Send(npcId, new MessagePayload.Say(text.Trim(), Locale));
    }

    /// <summary>
    /// The one accusation. The suspects are the template's agents; the judge sees only the evidence the player found.
    /// A judged accusation ends the case; a blank or overlong explanation, a judge failure, or an accusation made
    /// before <see cref="CanAccuse"/> (<see cref="AccusationStatus.TooEarly"/>) does not use it up.
    /// A second accusation, or one while the first is being judged, throws.
    /// </summary>
    public async Task<AccusationResult> AccuseAsync(string accusedId, string explanation, CancellationToken ct)
    {
        if (AccusationMade || _accusing)
        {
            throw new InvalidOperationException("The accusation has already been made.");
        }

        ObjectDisposedException.ThrowIf(_stopping.IsCancellationRequested, this);

        ArgumentException.ThrowIfNullOrWhiteSpace(accusedId);
        if (!_template.Agents.Contains(accusedId, StringComparer.Ordinal))
        {
            throw new ArgumentException($"'{accusedId}' is not a suspect.", nameof(accusedId));
        }

        if (!CanAccuse)
        {
            return new AccusationResult(AccusationStatus.TooEarly, Error: "Find more evidence before you accuse anyone.");
        }

        switch (LearningEvaluator.Precheck(explanation))
        {
            case AnswerRejection.Blank:
                return new AccusationResult(AccusationStatus.Blank, Error: "Explain how the evidence connects.");
            case AnswerRejection.TooLong:
                return new AccusationResult(
                    AccusationStatus.TooLong, Error: $"Keep the explanation to {LearningEvaluator.MaxAnswerLength} characters or fewer.");
        }

        _accusing = true;
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _stopping.Token);
            var names = _template.Agents.ToDictionary(id => id, DisplayName, StringComparer.Ordinal);
            AccusationVerdict verdict;
            try
            {
                verdict = await _evaluator.JudgeAccusationAsync(
                    _case,
                    _template.Agents,
                    _evidence.Found.Select(e => _evidence.Read(e, _compiled.Text, InvestigationAgentWorld.ReadingLocale)).ToList(),
                    _evidence.Found.Select(e => e.EvidenceId).ToList(),
                    accusedId,
                    explanation,
                    names,
                    JudgingLocale,
                    linked.Token);
                verdict = verdict.In(Locale);
            }
            catch (Exception exception) when (exception is CaseGenerationException or ChatModelException)
            {
                linked.Token.ThrowIfCancellationRequested();
                return new AccusationResult(
                    AccusationStatus.JudgeFailed, Error: $"The judge could not decide; try again. ({exception.Message})");
            }

            linked.Token.ThrowIfCancellationRequested();
            AccusationMade = true;
            End();
            return new AccusationResult(AccusationStatus.Judged, Debrief(accusedId, explanation, verdict));
        }
        finally
        {
            _accusing = false;
        }
    }

    /// <summary>
    /// Advances the clock, pumps the player's conversation and starts ready agent thoughts.
    /// Call once per frame on the main thread.
    /// </summary>
    public void Update(double delta)
    {
        _clock.Advance(delta);
        if (IsClosed)
        {
            return;
        }

        if (CurrentConversation is { } seam)
        {
            Report(seam.Pump());
        }

        Runner.Update();
        _sinceTick += delta;
        if (_sinceTick >= _tickSeconds)
        {
            _sinceTick = 0;
            Runner.Tick();
        }
    }

    public void Dispose()
    {
        if (_stopping.IsCancellationRequested)
        {
            return;
        }

        End();
        _stopping.Cancel();
        _stopping.Dispose();
        World.Changed -= OnWorldChanged;
    }

    /// <summary>Whether the case is over: accused or disposed. Nothing more is judged, said or asked.</summary>
    private bool IsClosed => _ended || _stopping.IsCancellationRequested;

    private static AnswerResult Closed { get; } = new(AnswerStatus.Closed, Error: "The case is over.");

    /// <summary>The name shown for an actor: the investigator's name, an agent's profile name, else the id.</summary>
    private string DisplayName(string actorId) =>
        actorId == PlayerId ? _case.InvestigatorName
        : _agents.TryGetValue(actorId, out var agent) ? agent.Profile.Name
        : actorId;

    /// <summary>
    /// The evidence found so far as the agents read it, in the order found: each piece in British English, with whom
    /// it points at or whose evidence it explains away. Only what is on the board: never a piece still to be found.
    /// </summary>
    internal IReadOnlyList<string> FoundEvidenceLines()
    {
        // The scene's pieces are read the same way as the puzzles': a found scene clue reaches the agents as the rest do.
        var pieces = _template.Evidence[_case.KillerId].Concat(_scene).ToList();
        return _evidence.Found.Select(entry =>
        {
            var piece = pieces.First(p => p.Id == entry.EvidenceId);
            var body = _compiled.Text.Resolve(piece.TextKey, InvestigationAgentWorld.ReadingLocale);
            var cleared = piece.Clears is { } id ? pieces.FirstOrDefault(p => p.Id == id)?.Implicates : null;
            return piece.Implicates is { } who ? $"{body} (points at {ReadingName(who)})"
                : cleared is not null ? $"{body} (explains away the evidence against {ReadingName(cleared)})"
                : body;
        }).ToList().AsReadOnly();
    }

    /// <summary>
    /// A name as the agents read it: an agent's profile name, else a witness's cast name in British English (as long as
    /// the text has one), else the id.
    /// </summary>
    internal string ReadingName(string actorId)
    {
        if (_agents.ContainsKey(actorId) || actorId == PlayerId || !InvestigationCast.Ids.Contains(actorId, StringComparer.Ordinal))
        {
            return DisplayName(actorId);
        }

        var key = InvestigationCast.NameKey(actorId);
        var name = _compiled.Text.Resolve(key, InvestigationAgentWorld.ReadingLocale);
        return string.IsNullOrWhiteSpace(name) || name == key || name.StartsWith("[PLACEHOLDER", StringComparison.Ordinal) ? actorId : name;
    }

    internal StaticNpcDef? StaticDefinition(string npcId) =>
        _statics.TryGetValue(npcId, out var npc) ? npc.Definition : null;

    private static SlotSave Save(string slotId, SlotProgress p) => new(slotId, p.Version, p.HintLevel, p.Solved, p.Attempts)
    {
        Answer = p.Answer,
        First = p.First,
        HandTries = p.HandTries,
    };

    private static void Check(InvestigationProgress progress, GeneratedCase c, CaseTemplate t, bool offline)
    {
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(t);
        var problems = ProgressValidator.Validate(progress, c, t, offline);
        if (problems.Count > 0)
        {
            throw new ArgumentException(problems[0], nameof(progress));
        }
    }

    private static InvestigationSession Loaded(InvestigationSession session, InvestigationProgress progress, string? locale)
    {
        try
        {
            session.Load(progress);
            if (locale is not null)
            {
                session.Locale = locale;
            }

            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Loads progress that <see cref="ProgressValidator"/> has accepted into a fresh session, without raising events.
    /// The world is loaded before the evidence log, so a world event during loading would fill the log and make
    /// <see cref="EvidenceLog.Restore"/> fail rather than pass unnoticed.
    /// </summary>
    private void Load(InvestigationProgress progress)
    {
        World.Load(progress.World);
        _evidence.Restore(progress.EvidenceFound);
        foreach (var save in progress.Slots)
        {
            _progress[save.SlotId] = SlotProgress.Restore(save.Version, save.HintLevel, save.Solved, save.Attempts, save.Answer, save.First, save.HandTries);
        }

        _solvedOrder.AddRange(progress.SolvedOrder);
        _details.AddRange(progress.DetailsFound);
        foreach (var hand in progress.Hands)
        {
            _savedHands[(hand.SlotId, hand.Version)] = hand;
        }

        foreach (var secret in progress.UnlockedSecrets)
        {
            AgentWorld.Unlock(secret);
        }

        foreach (var (agentId, memory) in progress.AgentMemory)
        {
            if (!_agents.TryGetValue(agentId, out var agent))
            {
                throw new ArgumentException($"'{agentId}' is not an agent in this session.", nameof(progress));
            }

            agent.Memory.Load(memory);
        }
    }

    private SlotContent Slot(string slotId) => _slots.TryGetValue(slotId, out var slot)
        ? slot
        : throw new ArgumentException($"There is no slot '{slotId}'.", nameof(slotId));

    private void RequireNpc(string npcId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(npcId);
        if (!_agents.ContainsKey(npcId) && !_statics.ContainsKey(npcId))
        {
            throw new ArgumentException($"There is no NPC '{npcId}' in this case.", nameof(npcId));
        }
    }

    private CommandResult Send(string npcId, MessagePayload payload)
    {
        if (!Talk(npcId))
        {
            return new CommandResult(
                CommandStatus.Rejected,
                Rejection: new MessageRejection(RejectionCode.ConversationClosed, "The case is over; nobody is listening."));
        }

        return CurrentConversation!.Send(new SendCommand(Guid.NewGuid(), CurrentConversation.ConversationId, PlayerId, npcId, payload));
    }

    private void Open(IReadOnlyList<string> members)
    {
        var participants = new List<IParticipant> { _inbox };
        foreach (var id in members)
        {
            participants.Add(_agents.TryGetValue(id, out var agent) ? agent : _statics[id]);
        }

        var seam = new ConversationSeam(
            Guid.NewGuid(),
            participants,
            [new FloorRule(new FloorState(PlayerId)), new QuestionOnMenuRule(World, _compiled.StaticNpcs), new PlayerOnlyTopicRule()]);
        foreach (var id in members)
        {
            if (_statics.TryGetValue(id, out var npc))
            {
                npc.Attach(seam);
            }
        }

        _members.AddRange(members);
        CurrentConversation = seam;
        _registry.Add(seam);
    }

    /// <summary>Ends play: closes the conversation and stops the agents, so no more model calls start.</summary>
    private void End()
    {
        if (_ended)
        {
            return;
        }

        Close();
        _ended = true;
        Runner.Dispose();
    }

    private void Close()
    {
        if (CurrentConversation is not { } seam)
        {
            return;
        }

        // A static answer is sent while its Ask is delivered, and commits on the next pump: pump until quiet.
        for (var i = 0; i < MaxClosingPumps; i++)
        {
            var before = seam.Ledger.Count;
            Report(seam.Pump());
            if (seam.Ledger.Count == before)
            {
                break;
            }
        }

        foreach (var id in _members)
        {
            if (_statics.TryGetValue(id, out var npc))
            {
                npc.Detach(seam.ConversationId);
            }
        }

        _registry.Remove(seam.ConversationId);
        CurrentConversation = null;
        _members.Clear();
    }

    private void Report(IReadOnlyList<DeliveryFailure> failures)
    {
        foreach (var failure in failures)
        {
            _log($"Delivery to {failure.ParticipantId} failed: {failure.Exception.Message}");
        }
    }

    private void Solve(string slotId)
    {
        _solvedOrder.Add(slotId);
        World.Apply(new SetFlag(CaseCompiler.SolvedFlag(slotId)));
        World.Apply(new RevealClue(CaseCompiler.EvidenceClue(_compiled.EvidenceBySlot[slotId]), Global: true));
    }

    private void OnWorldChanged(WorldEvent change)
    {
        if (change is not WorldEvent.ClueRevealed { Actor: null } revealed || _evidence.Record(revealed.Clue) is not { } entry)
        {
            return;
        }

        if (!entry.IsScene && _evidence.ProofAgainst(_case.KillerId).All(e => _evidence.IsFound(e.EvidenceId)))
        {
            World.Apply(new SetFlag(CaseCompiler.KillerChainComplete));
            AgentWorld.Unlock(CaseCompiler.KillerSecretId);
        }

        EvidenceFound?.Invoke(entry);
    }

    private DebriefData Debrief(string accusedId, string explanation, AccusationVerdict verdict)
    {
        var found = _solvedOrder
            .Select(slotId => _case.Ideas.First(i => i.Id == _slots[slotId].IdeaId))
            .ToList();
        var unsolved = _case.Ideas.Where(i => found.All(f => f.Id != i.Id)).ToList();

        // Scripted suspects (offline) never held a confession: only an agent keeps the killer's secret.
        var confession = !IsOffline && _template.KillerSecretKeys.TryGetValue(_case.KillerId, out var key)
            ? _compiled.Text.Resolve(key, Locale)
            : null;
        return new DebriefData(
            verdict.Solved,
            _case.KillerId,
            accusedId,
            verdict.Feedback,
            _evidence.ProofAgainst(_case.KillerId),
            found.AsReadOnly(),
            unsolved.Select(i => i.Id).ToList().AsReadOnly())
        {
            Confession = confession,
            UnsolvedIdeas = unsolved.AsReadOnly(),
            Report = Learning(explanation),
        };
    }

    /// <summary>An offline case is read again for its questions, in any language; only a case written by a model hands them over.</summary>
    private LearningReport Learning(string explanation)
    {
        var slots = _case.Slots.Select(slot =>
        {
            var progress = _progress[slot.SlotId];
            return new LearningSlot(slot.SlotId, slot.IdeaId, progress.Version, progress.Solved, progress.Attempts)
            {
                Answer = progress.Answer,
                First = progress.First,
                HandTries = progress.HandTries,
                Questions = IsOffline ? null : SlotQuestions.Of(slot),
            };
        });
        return new LearningReport(explanation.Trim(), [.. slots], [.. _evidence.Found.Select(e => e.EvidenceId)])
            .Worded(_case, _evaluator, Locale);
    }

    /// <summary>
    /// Generated topic questions are for the player alone: agents get no topic content and must never unlock the
    /// player's codex.
    /// </summary>
    private sealed class PlayerOnlyTopicRule : IMessageRule
    {
        private static readonly MessageRejection PlayerOnly =
            new(RejectionCode.QuestionNotAvailable, "Ask a question about the case from the menu.");

        public MessageRejection? Validate(SendCommand command) =>
            command.Payload is MessagePayload.Ask ask && command.SenderId != PlayerId && InvestigationAgentWorld.IsTopicId(ask.QuestionId)
                ? PlayerOnly
                : null;
    }

    /// <summary>The offline session's model: it has no agents, so the runner never calls it; if anything did, it fails loudly.</summary>
    private sealed class NoModel : IChatModel
    {
        public static readonly NoModel Instance = new();

        public Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("An offline session makes no model calls.");
    }

    /// <summary>The investigation keeps the agents in the house and has no clues for them to hand over.</summary>
    private sealed class Gateway : IActionGateway
    {
        public ActionResult MoveTo(string agentId, string locationId) =>
            ActionResult.Fail("you stay where you are while the house is sealed.");

        public ActionResult Reveal(string agentId, string factId) =>
            ActionResult.Fail("there is nothing to hand over; tell them in your own words.");

        public void BeatDelivered(string agentId, string beatId, Guid commandId)
        {
        }
    }
}
