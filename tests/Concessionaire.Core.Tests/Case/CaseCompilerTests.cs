using System;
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
        Assert.Contains("I took cyanide from the library tin", secret.KeyPhrases!);
        Assert.Contains("j'ai pris le cyanure dans la boîte de la bibliothèque", secret.KeyPhrases!);
        Assert.Contains("خدت السيانيد من علبة المكتبة بمفتاحي", secret.KeyPhrases!);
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
    [InlineData("gamal", "Fine. At twenty to eleven I took cyanide from the library tin, and no one saw.")]
    [InlineData("gamal", "I wiped the inside of his late wife's crystal coupes. There.")]
    [InlineData("gamal", "Nadia was never meant to drink.")]
    [InlineData("gamal", "Oui, j’ai pris le cyanure dans la boîte de la bibliothèque.")]
    [InlineData("gamal", "J’ai enduit l’intérieur des coupes de cristal, voilà.")]
    [InlineData("gamal", "أيوه، خدت السيانيد من علبة المكتبة بمفتاحي.")]
    [InlineData("gamal", "مسحت كاسات الكريستال بتاعة مراته الله يرحمها من جوه")]
    [InlineData("samir", "I wiped his late wife's crystal coupes with the gilding salt.")]
    [InlineData("samir", "Yes, I took the gilding salt from the Sagha.")]
    [InlineData("samir", "J’ai enduit les coupes de cristal de sa défunte épouse avec le sel à dorer.")]
    [InlineData("samir", "مسحت كاسات الكريستال بتاعة مراته بملح طلي الدهب")]
    [InlineData("samir", "Nadia n’a jamais fait partie du plan.")]
    public void Leak_guard_blocks_real_confessions_in_every_locale(string killer, string speech)
    {
        var secret = KillerSecret(killer);

        Assert.Same(secret, new PhraseLeakGuard().FindLeak(speech, [secret]));
    }

    [Theory]
    [InlineData("You think I poisoned them?")]
    [InlineData("Someone poisoned them, not me.")]
    [InlineData("I never went up the servants' stair.")]
    [InlineData("I never took cyanide from anywhere.")]
    [InlineData("Yes, the register is mine, and that cupboard opens only with my own key and Metwally's.")]
    [InlineData("Do you think I killed them? I was on the telephone.")]
    [InlineData("I was in the library all evening, as I told you.")]
    [InlineData("Vous croyez que je les ai empoisonnés ?")]
    [InlineData("Quelqu’un les a empoisonnés, pas moi.")]
    [InlineData("Je ne suis jamais monté par l’escalier de service.")]
    [InlineData("Ce placard ne s’ouvre qu’avec ma propre clé et celle de Metwally.")]
    [InlineData("إنت فاكر إني أنا اللي سمّمتهم؟")]
    [InlineData("مش أنا اللي سمّمتهم، حد تاني سمّمهم.")]
    [InlineData("عمري ما طلعت من سلم الخدّامين.")]
    [InlineData("الدولاب ده مابيتفتحش غير بمفتاحي ومفتاح متولي.")]
    public void Leak_guard_lets_denials_built_on_the_evidence_through(string speech)
    {
        foreach (var killer in new[] { "gamal", "samir" })
        {
            Assert.Null(new PhraseLeakGuard().FindLeak(speech, [KillerSecret(killer)]));
        }
    }

    private static AgentSecret KillerSecret(string killer)
    {
        var generated = CaseSamples.ValidCase(CaseSamples.Template()) with { KillerId = killer };
        return Assert.Single(Compile(generated).Agents.Single(a => a.Id == killer).Secrets, s => s.Id == "s.killer");
    }

    /// <summary>What agents read is British English, whatever language the case was written in.</summary>
    [Theory]
    [InlineData("en_GB")]
    [InlineData("ar_EG")]
    [InlineData("fr")]
    [InlineData("zh_CN")]
    public void Agent_profiles_are_in_British_English_whatever_the_language_of_the_case(string locale)
    {
        var agents = Compile(CaseSamples.ValidCase(CaseSamples.Template()) with { Locale = locale }, new LocaleStrings()).Agents;

        foreach (var agent in agents)
        {
            Assert.Contains(agent.Knows, k => k.EndsWith("@en_GB", StringComparison.Ordinal));
            Assert.DoesNotContain(agent.Knows, k => k.Contains('@') && !k.EndsWith("@en_GB", StringComparison.Ordinal));
        }

        Assert.Equal("case.secret.gamal@en_GB", Assert.Single(agents.Single(a => a.Id == "gamal").Secrets, s => s.Id == CaseCompiler.KillerSecretId).Text);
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
