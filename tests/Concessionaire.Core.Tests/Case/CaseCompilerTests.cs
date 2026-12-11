using System.IO;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.World;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class CaseCompilerTests
{
    private sealed class Strings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }

    private static string Content(params string[] parts) =>
        Path.Combine([RepoPaths.Root, "game", "content", "investigation", .. parts]);

    /// <summary>Resolves every key to "key@locale", so a test can tell which locale was asked for.</summary>
    private sealed class LocaleStrings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"{lineId}@{locale}";
    }

    private static CompiledCase Compile(GeneratedCase? generated = null, ILineText? strings = null)
    {
        var template = CaseSamples.Template();
        var testimony = template.StaticNpcs.ToDictionary(
            n => n.NpcId, n => StaticDialogueLoader.Parse(File.ReadAllText(Content("npcs", n.NpcId + ".json"))));
        var profiles = template.Agents.ToDictionary(
            a => a, a => AgentProfile.FromJson(File.ReadAllText(Content("agents", a + ".json"))));
        return CaseCompiler.Compile(generated ?? CaseSamples.ValidCase(template), template, testimony, profiles, strings ?? new Strings());
    }

    [Fact]
    public void Static_npc_gets_testimony_plus_one_generated_question()
    {
        var compiled = Compile();

        foreach (var npc in compiled.StaticNpcs)
        {
            Assert.Equal(3, npc.Questions.Count);
            var generated = Assert.Single(npc.Questions, q => q.Id.StartsWith("gen.q."));
            Assert.Equal($"gen.q.{npc.Npc}", generated.Id);
            var answer = Assert.Single(generated.Answers);
            Assert.Equal($"gen.a.{npc.Npc}", answer.AnswerId);
            Assert.IsType<UnlockCodexEntry>(Assert.Single(answer.Effects));
        }
    }

    [Fact]
    public void Generated_ids_resolve_through_CaseText()
    {
        var compiled = Compile();

        Assert.Equal("Question?", compiled.Text.Resolve("gen.q.nawal", "fr"));
        Assert.Equal("An angle.", compiled.Text.Resolve("gen.a.nawal", "ar_EG"));
        Assert.Equal("[PLACEHOLDER q.nawal.t1]", compiled.Text.Resolve("q.nawal.t1", "en_GB"));
    }

    [Fact]
    public void Only_killer_profile_gets_killer_secret()
    {
        var compiled = Compile();

        var killer = compiled.Agents.Single(a => a.Id == "gamal");
        var other = compiled.Agents.Single(a => a.Id == "samir");
        var secret = Assert.Single(killer.Secrets, s => s.Id == "s.killer");
        Assert.Equal(SecretPolicy.Lie, secret.Policy);
        Assert.Contains("[PLACEHOLDER case.secret.gamal]", secret.KeyPhrases!);
        Assert.Contains("I poisoned", secret.KeyPhrases!);
        Assert.Contains("je les ai empoisonnés", secret.KeyPhrases!);
        Assert.Contains("أنا اللي سمّمتهم", secret.KeyPhrases!);
        Assert.DoesNotContain(other.Secrets, s => s.Id == "s.killer");
    }

    [Fact]
    public void Killer_secret_guards_the_confession_in_every_locale()
    {
        var strings = new LocaleStrings();
        var template = CaseSamples.Template();
        var compiled = Compile(strings: strings);

        var secret = Assert.Single(compiled.Agents.Single(a => a.Id == "gamal").Secrets, s => s.Id == "s.killer");

        Assert.Equal("case.secret.gamal@en_GB", secret.Text);
        Assert.Contains("case.secret.gamal@ar_EG", secret.KeyPhrases!);
        Assert.Contains("case.secret.gamal@fr", secret.KeyPhrases!);
        Assert.All(template.KillerSecretPhrases["gamal"].Values.SelectMany(p => p), p => Assert.Contains(p, secret.KeyPhrases!));
    }

    [Theory]
    [InlineData("Fine. I poisoned them, and I would again.")]
    [InlineData("I took the cyanide, yes.")]
    [InlineData("Oui, je les ai empoisonnés.")]
    [InlineData("J’ai enduit les coupes, et alors ?")]
    [InlineData("أيوه، أنا اللي سممتهم.")]
    [InlineData("مسحت كاسات الكريستال بإيدي")]
    public void Leak_guard_blocks_short_and_cross_locale_confessions(string speech)
    {
        var secret = Assert.Single(Compile().Agents.Single(a => a.Id == "gamal").Secrets, s => s.Id == "s.killer");

        Assert.Same(secret, new PhraseLeakGuard().FindLeak(speech, [secret]));
    }

    [Theory]
    [InlineData("I was in the library all evening, as I told you.")]
    [InlineData("Je n’ai rien à voir avec ces coupes.")]
    [InlineData("أنا ماليش دعوة بالكلام ده.")]
    public void Leak_guard_lets_a_denial_through(string speech)
    {
        var secret = Assert.Single(Compile().Agents.Single(a => a.Id == "gamal").Secrets, s => s.Id == "s.killer");

        Assert.Null(new PhraseLeakGuard().FindLeak(speech, [secret]));
    }

    [Fact]
    public void Innocent_agent_profile_holds_no_killer_chain_text()
    {
        var template = CaseSamples.Template();
        var compiled = Compile();

        // The killer is gamal: samir is innocent.
        var innocent = string.Join("\n", compiled.Agents.Single(a => a.Id == "samir").Knows);
        foreach (var piece in template.Evidence["gamal"].Where(p => p.Implicates == "gamal"))
        {
            Assert.DoesNotContain($"[PLACEHOLDER {piece.TextKey}]", innocent);
        }

        Assert.DoesNotContain("[PLACEHOLDER case.secret.gamal]", innocent);
        Assert.DoesNotContain("points at gamal", innocent);
        Assert.DoesNotContain("explains away", innocent);

        // What samir may know from where he stands: the letter against him, and the piece that clears him.
        Assert.Contains("[PLACEHOLDER case.evidence.gamal-1]", innocent);
        Assert.Contains("[PLACEHOLDER case.evidence.gamal-4]", innocent);
    }

    [Fact]
    public void Killer_profile_knows_only_the_evidence_against_him()
    {
        var compiled = Compile();

        var killer = string.Join("\n", compiled.Agents.Single(a => a.Id == "gamal").Knows);

        Assert.Contains("[PLACEHOLDER case.evidence.gamal-2]", killer);
        Assert.DoesNotContain("[PLACEHOLDER case.evidence.gamal-1]", killer);
        Assert.DoesNotContain("[PLACEHOLDER case.evidence.gamal-4]", killer);
        Assert.DoesNotContain("points at samir", killer);
    }

    [Fact]
    public void Agent_profiles_never_contain_reference_answers()
    {
        var template = CaseSamples.Template();
        var generated = CaseSamples.ValidCase(template);
        var compiled = Compile(generated);

        var forbidden = generated.Slots
            .SelectMany(s => new[] { s.Original.ReferenceAnswer, s.Remedial.ReferenceAnswer })
            .Concat(generated.NpcLines.Select(l => l.Answer))
            .Concat(generated.Ideas.Select(i => i.Rubric))
            .ToList();
        foreach (var agent in compiled.Agents)
        {
            var all = string.Join("\n", agent.Knows.Concat(agent.Goals).Append(agent.Persona).Append(agent.Background)
                .Concat(agent.Secrets.Select(s => s.Text)));
            Assert.All(forbidden, f => Assert.DoesNotContain(f, all));
        }
    }

    [Fact]
    public void Evidence_by_slot_follows_killer_reward()
    {
        var template = CaseSamples.Template();
        var compiled = Compile();

        foreach (var slot in template.Slots)
        {
            Assert.Equal(slot.RewardByKiller["gamal"], compiled.EvidenceBySlot[slot.Id]);
        }

        Assert.Contains(CaseCompiler.EvidenceClue("gamal-1"), compiled.Catalog.Clues!);
        Assert.Contains(CaseCompiler.SolvedFlag("slot1"), compiled.Catalog.Flags!);
        Assert.Contains(CaseCompiler.KillerChainComplete, compiled.Catalog.Flags!);
    }

    [Fact]
    public void Unknown_idea_in_topic_line_fails_compilation()
    {
        var template = CaseSamples.Template();
        var generated = CaseSamples.ValidCase(template);
        var lines = generated.NpcLines.ToList();
        lines[0] = lines[0] with { IdeaId = "missing" };

        Assert.Throws<CaseGenerationException>(() => Compile(generated with { NpcLines = lines }));
    }
}
