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
    [InlineData("phrase oneself")]
    [InlineData("nothing to see")]
    [InlineData("")]
    public void AllowsUnrelatedSpeech(string text)
    {
        Assert.Null(new PhraseLeakGuard().FindLeak(text, [Secret]));
    }
}
