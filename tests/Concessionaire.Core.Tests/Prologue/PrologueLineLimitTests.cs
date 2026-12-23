using Concessionaire.Core.Prologue;
using Xunit;

namespace Concessionaire.Core.Tests.Prologue;

public class PrologueLineLimitTests
{
    [Theory]
    [InlineData("Good evening. Come in!", 2)]
    [InlineData("¡Buenas noches! ¿Quién es usted? Pase.", 3)]
    [InlineData("Добрый вечер… Входите", 2)]
    [InlineData("晚上好。您是谁？请进！", 3)]
    [InlineData("مساء الخير. مين حضرتك؟", 2)]
    public void Sentences_end_at_each_scripts_marks(string text, int expected) =>
        Assert.Equal(expected, PrologueLineLimit.Sentences(text));
}
