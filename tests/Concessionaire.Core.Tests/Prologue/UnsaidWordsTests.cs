using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Prologue.Session;
using Concessionaire.Core.Tests.Story;
using Xunit;

namespace Concessionaire.Core.Tests.Prologue;

/// <summary>What an agent may not say in a line of its own: the matching, and the shipped list.</summary>
public sealed class UnsaidWordsTests
{
    private static readonly UnsaidWords Shipped = UnsaidWords.FromJson(Read("prologue", "unsaid.json"));

    [Theory]
    [InlineData("tomb", "A tomb, no less.", true)]
    [InlineData("tomb", "TOMB!", true)]
    [InlineData("tomb", "Tombs, no less.", false)]
    [InlineData("tomb*", "Tombs, no less.", true)]
    [InlineData("tomb*", "Catacombs and catatombs.", false)]
    [InlineData("*tomb*", "Catacombs and catatombs.", true)]
    [InlineData("old man", "The old, old man.", true)]
    [InlineData("old man", "The old woman.", false)]
    [InlineData("minuit", "À MINUIT.", true)]
    [InlineData("pere", "Mon père.", true)]
    [InlineData("墓", "那座墓。", true)]
    [InlineData("氰化物", "氰 化物", true)]
    public void AWordIsMatchedWholeUnlessItIsOpenAtAnEnd(string word, string text, bool found) =>
        Assert.Equal(found, new UnsaidWords([word]).Find(text) is not null);

    [Fact]
    public void ALockedSecretOfHisOwnIsStillGuarded()
    {
        var secret = new AgentSecret("s1", "He sold the clock.", SecretPolicy.Guard);

        Assert.Same(secret, new UnsaidWords(["tomb"]).FindLeak("He sold the clock.", [secret]));
        Assert.Null(new UnsaidWords(["tomb"]).FindLeak("He wound the clock.", [secret]));
    }

    /// <summary>The written lines are what the evening is about, so none of them, in any language, is small talk.</summary>
    [Fact]
    public void EveryRequiredLineIsCaughtInEveryLanguage()
    {
        var beats = PrologueContentParser.Parse(Read("prologue", "prologue.json")).Groups.SelectMany(g => g.Beats).ToArray();
        Assert.NotEmpty(beats);

        var passed = beats.SelectMany(b => ShippedText.Lines(ShippedText.Strings)[b.LineId])
            .Where(line => Shipped.Find(line.Value) is null)
            .Select(line => $"{line.Key}: {line.Value}");

        Assert.Equal([], passed);
    }

    [Fact]
    public void EveryPhraseThatGivesTheKillerAwayIsCaughtInEveryLanguage()
    {
        using var template = JsonDocument.Parse(Read("investigation", "case_template.json"));
        var phrases = template.RootElement.GetProperty("killerSecretPhrases").EnumerateObject()
            .SelectMany(killer => killer.Value.EnumerateObject())
            .SelectMany(locale => locale.Value.EnumerateArray().Select(p => p.GetString()!))
            .Concat(Directory.GetFiles(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "agents"), "*.json")
                .SelectMany(f => AgentProfile.FromJson(File.ReadAllText(f, Encoding.UTF8)).Secrets)
                .SelectMany(s => s.KeyPhrases ?? []))
            .ToArray();
        Assert.NotEmpty(phrases);

        Assert.Equal([], phrases.Where(p => Shipped.Find(p) is null));
    }

    [Fact]
    public void EveryNameInTheHouseIsCaughtInEveryLanguage()
    {
        string[] names = ["agent_a", "agent_b", "static_s1", "static_s2", "static_s3", "metwally", "nadia"];

        var passed = names.SelectMany(n => ShippedText.Lines(ShippedText.Strings)[$"npc.{n}.name"]).Where(n => Shipped.Find(n.Value) is null);

        Assert.Equal([], passed.Select(n => $"{n.Key}: {n.Value}"));
    }

    /// <summary>The poison's smell, the cheque upstairs and the telephone call are nobody's small talk.</summary>
    [Theory]
    [InlineData("The air smells of almonds.")]
    [InlineData("He will write me a cheque yet.")]
    [InlineData("I must go and telephone.")]
    [InlineData("ريحة الهوا لوز.")]
    [InlineData("هيكتبلي شيك.")]
    [InlineData("لازم أعمل مكالمة تليفون.")]
    [InlineData("L’air sent l’amande.")]
    [InlineData("Il me fera un chèque.")]
    [InlineData("Il faut que je téléphone.")]
    [InlineData("El aire huele a almendras.")]
    [InlineData("Me firmará un cheque.")]
    [InlineData("Tengo que hablar por teléfono.")]
    [InlineData("Пахнет миндалём.")]
    [InlineData("Он даст мне чек.")]
    [InlineData("Мне пора к телефону.")]
    [InlineData("空气里有杏仁味。")]
    [InlineData("他会给我开支票的。")]
    [InlineData("我得去打个电话。")]
    public void AHintOfWhatIsToComeIsCaught(string text) => Assert.NotNull(Shipped.Find(text));

    /// <summary>What is asked for gets through both checks, or there would be no use asking.</summary>
    [Theory]
    [MemberData(nameof(SmallTalk))]
    public void OrdinarySmallTalkMayBeSaid(string locale, string text)
    {
        Assert.Null(PrologueLineLimit.Check(text, locale));
        Assert.Null(Shipped.Find(text));
    }

    public static TheoryData<string, string> SmallTalk() => new()
    {
        { "en_GB", "Listen to that rain. No, don't: it only encourages it." },
        { "en_GB", "Half of Cairo came in out of the rain, and the other half is on its way." },
        { "en_GB", "I have never seen so much smoke with so little fire." },
        { "en_GB", "They dance as if the floor were hot." },
        { "en_GB", "Is that the band or the rain?" },
        { "ar_EG", "المطر ده مش ناوي يبطّل." },
        { "ar_EG", "الزحمة النهارده تخنق، والدخان أكتر من الهوا." },
        { "ar_EG", "محدّش بيرقص على الإيقاع أبداً." },
        { "fr", "Cette pluie ne se fatigue donc jamais ?" },
        { "fr", "Il y a plus de fumée que d’air, ici." },
        { "fr", "Ils dansent comme si le parquet brûlait." },
        { "fr", "J’ai rarement vu autant de fumée." },
        { "fr", "La pluie a son propre orchestre." },
        { "fr", "Qui veut encore danser par cette chaleur ?" },
        { "es", "Esta lluvia no se cansa nunca." },
        { "es", "Hay más humo que aire aquí dentro." },
        { "es", "Bailan como si el suelo quemara." },
        { "es", "Son muy valientes, con este calor." },
        { "ru", "Этот дождь никак не уймётся." },
        { "ru", "Здесь больше дыма, чем воздуха." },
        { "ru", "Танцуют так, будто пол горячий." },
        { "zh_CN", "这雨下起来就没个完。" },
        { "zh_CN", "这里的烟比空气还多。" },
        { "zh_CN", "人挤人，连转身都难。" },
    };

    private static string Read(params string[] parts) =>
        File.ReadAllText(Path.Combine([RepoPaths.Root, "game", "content", .. parts]), Encoding.UTF8);
}
