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

    private static CompiledCase Compile(GeneratedCase? generated = null)
    {
        var template = CaseSamples.Template();
        var testimony = template.StaticNpcs.ToDictionary(
            n => n.NpcId, n => StaticDialogueLoader.Parse(File.ReadAllText(Content("npcs", n.NpcId + ".json"))));
        var profiles = template.Agents.ToDictionary(
            a => a, a => AgentProfile.FromJson(File.ReadAllText(Content("agents", a + ".json"))));
        return CaseCompiler.Compile(generated ?? CaseSamples.ValidCase(template), template, testimony, profiles, new Strings());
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
        Assert.Equal("[PLACEHOLDER case.secret.gamal]", Assert.Single(secret.KeyPhrases!));
        Assert.DoesNotContain(other.Secrets, s => s.Id == "s.killer");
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
