using Concessionaire.Core.Agents;
using Xunit;

namespace Concessionaire.Core.Tests.Agents;

public class PhraseLeakGuardTests
{
    private static readonly AgentSecret Secret =
        new("s1", "secret s1 text", SecretPolicy.Guard, KeyPhrases: ["clé cachée", "phrase one"]);

    [Theory]
    [InlineData("It was the SECRET s1, text!")]
    [InlineData("la cle  cachee, voila")]
    [InlineData("Phrase-one.")]
    public void FlagsPhrasesIgnoringCaseAccentsAndPunctuation(string text)
    {
        Assert.Same(Secret, new PhraseLeakGuard().FindLeak(text, [Secret]));
    }

    [Theory]
    [InlineData("那天晚上是我拿走了钥匙，没有别人。", true)]
    [InlineData("他说：“我拿走了钥匙”。", true)]
    [InlineData("那天晚上我拿走了帽子。", false)]
    [InlineData("我拿走了“钥匙”。", true)]
    [InlineData("我 拿走了钥匙", true)]
    public void FindsChinesePhrasesInsideASentence(string text, bool leaks)
    {
        var secret = Secret with { KeyPhrases = ["我拿走了钥匙"] };

        Assert.Equal(leaks, new PhraseLeakGuard().FindLeak(text, [secret]) is not null);
    }

    [Theory]
    [InlineData("不是我！在杯子里下了毒的人还在这屋里。", "我在杯子里下了毒", false)]
    [InlineData("你怀疑我？把毒抹在杯子上的另有其人。", "我把毒抹在", false)]
    [InlineData("你说是我？拿了金匠的镀金盐的是萨米尔。", "我拿了金匠的镀金盐", false)]
    [InlineData("不是我\n把毒抹在杯子上的另有其人", "我把毒抹在", false)]
    [InlineData("我拿了金匠的“镀金盐”。", "我拿了金匠的镀金盐", true)]
    [InlineData("我把“毒”抹在杯子上。", "我把毒抹在", true)]
    [InlineData("我 把毒抹在杯子上", "我把毒抹在", true)]
    [InlineData("我，把毒抹在杯子上", "我把毒抹在", true)]
    [InlineData("是的。我下了毒！她本不该喝。", "我下了毒。她本不该喝。", true)]
    [InlineData("我……把毒抹在杯子上了。", "我把毒抹在", true)]
    [InlineData("我把毒……抹在杯子上。", "我把毒抹在", true)]
    [InlineData("我...把毒抹在杯子上。", "我把毒抹在", true)]
    [InlineData("我..把毒抹在杯子上。", "我把毒抹在", true)]
    [InlineData("我。。。把毒抹在杯子上。", "我把毒抹在", true)]
    [InlineData("好吧，我……我拿了金匠的……镀金盐。", "我拿了金匠的镀金盐", true)]
    [InlineData("不是我.把毒抹在杯子上的另有其人.", "我把毒抹在", false)]
    public void ChinesePhrasesDoNotJoinAcrossSentences(string text, string phrase, bool leaks)
    {
        var secret = Secret with { KeyPhrases = [phrase] };

        Assert.Equal(leaks, new PhraseLeakGuard().FindLeak(text, [secret]) is not null);
    }

    [Theory]
    [InlineData("phrase oneself")]
    [InlineData("nothing to see")]
    [InlineData("")]
    public void AllowsUnrelatedSpeech(string text)
    {
        Assert.Null(new PhraseLeakGuard().FindLeak(text, [Secret]));
    }
}
