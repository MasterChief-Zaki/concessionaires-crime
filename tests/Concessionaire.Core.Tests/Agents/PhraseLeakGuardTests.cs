using Concessionaire.Core.Agents;
using Xunit;

namespace Concessionaire.Core.Tests.Agents;

public class PhraseLeakGuardTests
{
    private static readonly AgentSecret _secret =
        new("s1", "secret s1 text", SecretPolicy.Guard, KeyPhrases: ["clé cachée", "phrase one"]);

    [Theory]
    [InlineData("It was the SECRET s1, text!")]
    [InlineData("la cle  cachee, voila")]
    [InlineData("Phrase-one.")]
    public void FlagsPhrasesIgnoringCaseAccentsAndPunctuation(string text)
    {
        Assert.Same(_secret, new PhraseLeakGuard().FindLeak(text, [_secret]));
    }

    [Theory]
    [InlineData("phrase oneself")]
    [InlineData("nothing to see")]
    [InlineData("")]
    public void AllowsUnrelatedSpeech(string text)
    {
        Assert.Null(new PhraseLeakGuard().FindLeak(text, [_secret]));
    }
}
