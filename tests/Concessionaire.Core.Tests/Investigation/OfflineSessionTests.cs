using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Tests.Agents;
using Xunit;
using CaseSamples = Concessionaire.Core.Tests.Case.CaseSamples;

namespace Concessionaire.Core.Tests.Investigation;

public sealed class OfflineSessionTests : IDisposable
{
    private readonly ManualSynchronizationContext _context = new();
    private readonly CaseTemplate _template = CaseSamples.Template();
    private readonly GeneratedCase _case;
    private readonly CompiledCase _compiled;

    public OfflineSessionTests()
    {
        _case = CaseSamples.ValidCase(_template);
        _compiled = CaseCompiler.CompileOffline(_case, _template, Testimony(), Suspects(), new Strings());
    }

    public void Dispose() => _context.Dispose();

    [Fact]
    public void Offline_compile_makes_suspects_scripted_and_builds_no_agents()
    {
        Assert.Empty(_compiled.Agents);
        Assert.Contains(_compiled.StaticNpcs, n => n.Npc.Value == "gamal");
        Assert.Contains(_compiled.StaticNpcs, n => n.Npc.Value == "samir");
    }

    [Fact]
    public void Offline_compile_rejects_a_missing_suspect_menu()
    {
        var suspects = Suspects().Where(p => p.Key != "samir").ToDictionary(p => p.Key, p => p.Value);

        var error = Assert.Throws<CaseGenerationException>(() =>
            CaseCompiler.CompileOffline(_case, _template, Testimony(), suspects, new Strings()));

        Assert.Contains("samir", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Offline_compile_rejects_unknown_references_in_suspect_menus()
    {
        var suspects = Suspects();
        suspects["samir"] = StaticDialogueLoader.Parse("""
            {"npc": "samir", "questions": [{"id": "q.samir", "showIf": {"clue": "c.evidence.nowhere"}, "answers": [{"answer": "a.samir"}]}]}
            """);

        Assert.Throws<CaseGenerationException>(() => CaseCompiler.CompileOffline(_case, _template, Testimony(), suspects, new Strings()));
    }

    [Fact]
    public async Task Offline_session_has_scripted_suspects_whose_menus_open_with_evidence()
    {
        using var session = InvestigationSession.Offline(_case, _template, _compiled, new AlwaysCorrect(), new ManualClock());

        Assert.True(session.IsOffline);
        Assert.Empty(session.Agents);
        Assert.Equal(["q.gamal.night"], session.MenuFor("gamal").Select(q => q.Id));

        await session.SubmitAnswerAsync("slot2", "anything", CancellationToken.None);

        Assert.Equal(["q.gamal.night", "q.gamal.ledger"], session.MenuFor("gamal").Select(q => q.Id));
        Assert.NotEqual(CommandStatus.Rejected, session.Ask("gamal", "q.gamal.ledger").Status);
        Assert.Equal(CommandStatus.Rejected, session.Say("gamal", "Talk freely.").Status);
    }

    [Fact]
    public void Offline_session_refuses_a_case_compiled_with_agents()
    {
        var profiles = _template.Agents.ToDictionary(
            a => a, a => AgentProfile.FromJson(File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "agents", a + ".json"))));
        var online = CaseCompiler.Compile(_case, _template, Testimony(), profiles, new Strings());

        Assert.Throws<ArgumentException>(() => InvestigationSession.Offline(_case, _template, online, new AlwaysCorrect(), new ManualClock()));
    }

    [Fact]
    public void Line_table_resolves_its_lines_in_the_asked_locale_and_falls_back()
    {
        var table = LineTable.Parse("""{"lines": {"tut.x": {"en_GB": "Hello", "fr": "Bonjour"}}}""", new Strings());

        Assert.Equal("Bonjour", table.Resolve("tut.x", "fr_CA"));
        Assert.Equal("Hello", table.Resolve("tut.x", "ar_EG"));
        Assert.Equal("[PLACEHOLDER other]", table.Resolve("other", "fr"));
        Assert.Contains("Line 'tut.x' has no ar_EG text.", table.Validate([]));
        Assert.Contains("Line 'tut.y' is missing.", table.Validate(["tut.y"]));
    }

    [Fact]
    public void Session_resolves_lines_in_the_player_locale_and_names_the_investigator()
    {
        var compiled = CaseCompiler.CompileOffline(_case, _template, Testimony(), Suspects(), new LocaleStrings());
        using var session = InvestigationSession.Offline(_case, _template, compiled, new AlwaysCorrect(), new ManualClock());
        session.Locale = "fr";

        Assert.Equal("q.gamal.night@fr", session.Line("q.gamal.night"));
        Assert.Equal(_case.InvestigatorName, session.InvestigatorName);
    }

    [Fact]
    public async Task Offline_debrief_has_no_confession_the_scripted_suspects_never_made()
    {
        using var session = InvestigationSession.Offline(_case, _template, _compiled, new AlwaysCorrect(), new ManualClock());
        foreach (var slot in _case.Slots)
        {
            await session.SubmitAnswerAsync(slot.SlotId, "anything", CancellationToken.None);
        }

        var debrief = (await session.AccuseAsync(_case.KillerId, "The evidence points there.", CancellationToken.None)).Debrief!;

        Assert.True(debrief.Solved);
        Assert.Null(debrief.Confession);
        Assert.Empty(debrief.UnsolvedIdeas);
    }

    [Fact]
    public async Task An_offline_accusation_waits_for_the_false_lead_cleared_and_two_pieces_against_the_killer()
    {
        using var session = InvestigationSession.Offline(_case, _template, _compiled, new AlwaysCorrect(), new ManualClock());
        var clearing = _template.Evidence[_case.KillerId].Single(e => e.Clears is not null).Id;
        var slotOf = _compiled.EvidenceBySlot.ToDictionary(p => p.Value, p => p.Key);
        var against = _template.Evidence[_case.KillerId].Where(e => e.Implicates == _case.KillerId).Select(e => slotOf[e.Id]).ToList();

        await session.SubmitAnswerAsync(against[0], "anything", CancellationToken.None);
        await session.SubmitAnswerAsync(against[1], "anything", CancellationToken.None);
        var early = await session.AccuseAsync(_case.KillerId, "The evidence points there.", CancellationToken.None);
        var before = session.CanAccuse;
        await session.SubmitAnswerAsync(slotOf[clearing], "anything", CancellationToken.None);

        Assert.Equal(AccusationStatus.TooEarly, early.Status);
        Assert.False(before);
        Assert.True(session.CanAccuse);
        Assert.False(session.AccusationMade);
    }

    [Fact]
    public void A_case_played_with_a_model_may_always_accuse()
    {
        using var session = new InvestigationSession(_case, _template, _compiled, new Case.FakeChatModel(), new AlwaysCorrect(), null, new ManualClock());

        Assert.True(session.CanAccuse);
    }

    private Dictionary<string, StaticNpcDef> Testimony() => _template.StaticNpcs.ToDictionary(
        n => n.NpcId,
        n => StaticDialogueLoader.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "npcs", n.NpcId + ".json"))));

    private static Dictionary<string, StaticNpcDef> Suspects() => new()
    {
        ["gamal"] = StaticDialogueLoader.Parse("""
            {"npc": "gamal", "questions": [
              {"id": "q.gamal.night", "answers": [{"answer": "a.gamal.night"}]},
              {"id": "q.gamal.ledger", "showIf": {"clue": "c.evidence.gamal-2"}, "answers": [
                {"when": {"flag": "f.case.chain_complete"}, "answer": "a.gamal.ledger.cracked"},
                {"answer": "a.gamal.ledger"}]}
            ]}
            """),
        ["samir"] = StaticDialogueLoader.Parse("""
            {"npc": "samir", "questions": [{"id": "q.samir.night", "answers": [{"answer": "a.samir.night"}]}]}
            """),
    };

    private sealed class AlwaysCorrect : ILearningJudge
    {
        public Task<Verdict> JudgeAsync(
            TopicIdea idea, PuzzleContent puzzle, string answer, PuzzleVersion version, int currentHintLevel, string locale, CancellationToken ct) =>
            Task.FromResult(new Verdict(VerdictKind.Correct, "Yes.", null));

        public Task<AccusationVerdict> JudgeAccusationAsync(
            GeneratedCase c,
            IReadOnlyCollection<string> suspectIds,
            IReadOnlyList<string> revealedEvidenceText,
            IReadOnlyCollection<string> revealedEvidenceIds,
            string accusedId,
            string explanation,
            IReadOnlyDictionary<string, string>? displayNames,
            string locale,
            CancellationToken ct) =>
            Task.FromResult(new AccusationVerdict(accusedId == c.KillerId, true, "Yes."));
    }

    private sealed class Strings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }

    private sealed class LocaleStrings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"{lineId}@{locale}";
    }
}
