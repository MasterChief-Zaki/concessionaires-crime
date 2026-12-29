using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.World;

namespace Concessionaire.Core.Case;

/// <summary>The runtime content a generated case compiles into.</summary>
public sealed record CompiledCase(
    WorldCatalog Catalog,
    IReadOnlyList<StaticNpcDef> StaticNpcs,
    IReadOnlyList<AgentProfile> Agents,
    IReadOnlyDictionary<string, string> EvidenceBySlot,
    CaseText Text);

/// <summary>Turns a generated case into static NPC menus, agent profiles and the world catalog.</summary>
public static class CaseCompiler
{
    public const string KillerSecretId = "s.killer";

    public static readonly FlagId KillerChainComplete = new("f.case.chain_complete");

    public static FlagId SolvedFlag(string slotId) => new($"f.slot.{slotId}.solved");

    public static ClueId EvidenceClue(string evidenceId) => new($"c.evidence.{evidenceId}");

    public static CodexEntryId IdeaEntry(string ideaId) => new($"codex.idea.{ideaId}");

    public static CompiledCase Compile(
        GeneratedCase c,
        CaseTemplate t,
        IReadOnlyDictionary<string, StaticNpcDef> testimony,
        IReadOnlyDictionary<string, AgentProfile> baseProfiles,
        ILineText strings)
    {
        ArgumentNullException.ThrowIfNull(baseProfiles);
        return Build(c, t, testimony, null, baseProfiles, strings);
    }

    /// <summary>
    /// Compiles a case to play with no model: every suspect becomes a scripted NPC with the authored menu in
    /// <paramref name="suspects"/> (keyed by agent id), and no agent profile is built.
    /// </summary>
    public static CompiledCase CompileOffline(
        GeneratedCase c,
        CaseTemplate t,
        IReadOnlyDictionary<string, StaticNpcDef> testimony,
        IReadOnlyDictionary<string, StaticNpcDef> suspects,
        ILineText strings)
    {
        ArgumentNullException.ThrowIfNull(suspects);
        return Build(c, t, testimony, suspects, null, strings);
    }

    private static CompiledCase Build(
        GeneratedCase c,
        CaseTemplate t,
        IReadOnlyDictionary<string, StaticNpcDef> testimony,
        IReadOnlyDictionary<string, StaticNpcDef>? suspects,
        IReadOnlyDictionary<string, AgentProfile>? baseProfiles,
        ILineText strings)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(testimony);
        ArgumentNullException.ThrowIfNull(strings);

        if (!t.Evidence.TryGetValue(c.KillerId, out var evidence))
        {
            throw Fail($"The template has no evidence for killer '{c.KillerId}'.");
        }

        var text = new CaseText(strings);
        var evidenceBySlot = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var slot in t.Slots)
        {
            if (!slot.RewardByKiller.TryGetValue(c.KillerId, out var reward))
            {
                throw Fail($"Slot '{slot.Id}' has no reward for killer '{c.KillerId}'.");
            }

            evidenceBySlot[slot.Id] = reward;
        }

        var staticNpcs = t.StaticNpcs.Select(n => BuildStaticNpc(c, n, testimony, text)).ToList();
        if (suspects is not null)
        {
            foreach (var id in t.Agents)
            {
                if (!suspects.TryGetValue(id, out var suspect) || suspect.Npc.Value != id)
                {
                    throw Fail($"No scripted menu was loaded for suspect '{id}'.");
                }

                staticNpcs.Add(suspect);
            }
        }

        var catalog = BuildCatalog(c, t, evidence, staticNpcs);
        var problems = new List<string>();
        foreach (var npc in staticNpcs)
        {
            problems.AddRange(StaticDialogueLoader.Validate(npc, catalog).Select(p => $"{npc.Npc}: {p}"));
        }

        foreach (var reward in evidenceBySlot.Values.Where(r => evidence.All(e => e.Id != r)))
        {
            problems.Add($"Reward '{reward}' is not evidence in the {c.KillerId} run.");
        }

        if (problems.Count > 0)
        {
            throw new CaseGenerationException("The case does not compile into valid content.", problems);
        }

        var agents = baseProfiles is null
            ? []
            : t.Agents.Select(id => BuildAgent(c, t, id, evidence, baseProfiles, strings)).ToList();
        return new CompiledCase(catalog, staticNpcs.AsReadOnly(), agents.AsReadOnly(), evidenceBySlot, text);
    }

    private static StaticNpcDef BuildStaticNpc(
        GeneratedCase c, StaticNpcTemplate template, IReadOnlyDictionary<string, StaticNpcDef> testimony, CaseText text)
    {
        if (!testimony.TryGetValue(template.NpcId, out var authored))
        {
            throw Fail($"No testimony was loaded for '{template.NpcId}'.");
        }

        var line = c.NpcLines.FirstOrDefault(l => l.NpcId == template.NpcId)
            ?? throw Fail($"The case has no topic line for '{template.NpcId}'.");
        var questionId = $"gen.q.{template.NpcId}";
        var answerId = $"gen.a.{template.NpcId}";
        text.Add(questionId, line.Question);
        text.Add(answerId, line.Answer);
        var generated = new QuestionDef(
            questionId,
            null,
            [new AnswerRule(null, answerId, [new UnlockCodexEntry(IdeaEntry(line.IdeaId))])]);
        return new StaticNpcDef(authored.Npc, [.. authored.Questions, generated]);
    }

    private static WorldCatalog BuildCatalog(
        GeneratedCase c, CaseTemplate t, IReadOnlyList<EvidencePiece> evidence, IReadOnlyList<StaticNpcDef> npcs)
    {
        var actors = new HashSet<ActorId> { new("player") };
        actors.UnionWith(t.Agents.Select(a => new ActorId(a)));
        actors.UnionWith(npcs.Select(n => n.Npc));
        var flags = t.Slots.Select(s => SolvedFlag(s.Id)).Append(KillerChainComplete).ToHashSet();
        // Every chain's clues, not only this run's: a menu may hold a line for each killer, shown only once that
        // run's evidence is found, so it must validate whichever killer is drawn.
        // The scene's pieces too, every run's: a menu line may wait for something found by examining the house.
        var clues = t.Evidence.Values.SelectMany(pieces => pieces).Concat(evidence).Concat(t.SceneEvidence ?? [])
            .Select(e => EvidenceClue(e.Id)).ToHashSet();
        var codex = c.Ideas.Select(i => IdeaEntry(i.Id)).ToHashSet();
        var questions = npcs.SelectMany(n => n.Questions).Select(q => q.Id).ToHashSet(StringComparer.Ordinal);
        return new WorldCatalog(actors, null, null, clues, flags, codex, questions);
    }

    private static AgentProfile BuildAgent(
        GeneratedCase c,
        CaseTemplate t,
        string id,
        IReadOnlyList<EvidencePiece> evidence,
        IReadOnlyDictionary<string, AgentProfile> baseProfiles,
        ILineText strings)
    {
        if (!baseProfiles.TryGetValue(id, out var baseProfile))
        {
            throw Fail($"No base profile was loaded for agent '{id}'.");
        }

        // Only what this agent would know from where they stand: the evidence against them, and the piece that
        // explains that away, if there is one. Nothing of the other suspect's evidence: the agents see what the
        // investigator has found through the scene, as it is found.
        // Agents read British English, whatever language the case is in.
        var reading = Locales.Default.Code;
        var knows = baseProfile.Knows.ToList();
        var own = evidence.Where(p => p.Implicates == id).ToList();
        foreach (var piece in own)
        {
            knows.Add($"The investigator may find evidence that points at you: {strings.Resolve(piece.TextKey, reading)}");
        }

        foreach (var piece in evidence.Where(p => p.Clears is { } cleared && own.Any(o => o.Id == cleared)))
        {
            knows.Add($"The investigator may find evidence that clears you: {strings.Resolve(piece.TextKey, reading)}");
        }

        var secrets = baseProfile.Secrets.ToList();
        if (id == c.KillerId)
        {
            if (!t.KillerSecretKeys.TryGetValue(id, out var key))
            {
                throw Fail($"The template has no killer secret for '{id}'.");
            }

            if (!t.KillerSecretPhrases.TryGetValue(id, out var byLocale) || byLocale.Values.All(p => p.Count == 0))
            {
                throw Fail($"The template has no confession phrases for '{id}'.");
            }

            // The whole confession in every locale, and its short phrases in every locale: a leak is caught whatever
            // the wording or the language the agent speaks in.
            var phrases = byLocale.Keys
                .Select(locale => strings.Resolve(key, locale))
                .Concat(byLocale.Values.SelectMany(p => p))
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var secretText = strings.Resolve(key, reading);
            secrets.RemoveAll(s => s.Id == KillerSecretId);
            secrets.Add(new AgentSecret(KillerSecretId, secretText, SecretPolicy.Lie, KeyPhrases: phrases.AsReadOnly()));
        }

        return baseProfile with { Secrets = secrets.AsReadOnly(), Knows = knows.AsReadOnly() };
    }

    private static CaseGenerationException Fail(string problem) => new(problem, [problem]);
}
