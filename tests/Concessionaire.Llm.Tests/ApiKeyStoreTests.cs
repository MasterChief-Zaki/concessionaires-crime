using Xunit;

namespace Concessionaire.Llm.Tests;

public class ApiKeyStoreTests
{
    [Fact]
    public void MaskShowsOnlyTheLastFour() =>
        Assert.Equal("…1234", ApiKeyStore.Mask("test-key-abcd1234"));

    [Fact]
    public void ResolvedKeyToStringIsMasked()
    {
        var text = new ResolvedKey("test-key-abcd1234", KeySource.Session).ToString();

        Assert.Equal("Session key …1234", text);
        Assert.DoesNotContain("abcd", text);
    }
}
