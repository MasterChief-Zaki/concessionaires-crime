using System;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Content;
using Concessionaire.Core.Localization;
using Xunit;

namespace Concessionaire.Core.Tests;

public class ModelFailureTextTests
{
    public static TheoryData<ChatErrorKind?, string> Kinds => new()
    {
        { null, "ui.topic.model_unreachable" },
        { ChatErrorKind.Network, "ui.model.network" },
        { ChatErrorKind.Timeout, "ui.model.timeout" },
        { ChatErrorKind.Unauthorized, "ui.model.unauthorized" },
        { ChatErrorKind.RateLimited, "ui.model.rate_limited" },
        { ChatErrorKind.BadRequest, "ui.topic.model_unreachable" },
        { ChatErrorKind.Server, "ui.topic.model_unreachable" },
        { ChatErrorKind.BadResponse, "ui.topic.model_unreachable" },
        { ChatErrorKind.InsufficientCredits, "ui.model.no_credits" },
        { ChatErrorKind.Moderated, "ui.model.moderated" },
        { ChatErrorKind.NoProvider, "ui.model.no_provider" },
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void KeyForMapsEveryKind(ChatErrorKind? kind, string expected)
    {
        Assert.Equal(expected, ModelFailureText.KeyFor(kind, noKey: false, freeModels: false));
    }

    [Fact]
    public void TheTheoryCoversEveryKind()
    {
        var covered = Kinds.Select(row => (ChatErrorKind?)row[0]).ToHashSet();
        Assert.All(Enum.GetValues<ChatErrorKind>(), kind => Assert.Contains(kind, covered));
    }

    public static TheoryData<ChatErrorKind?, string> GenericKinds => new()
    {
        { null, "ui.topic.model_unreachable" },
        { ChatErrorKind.Network, "ui.topic.model_unreachable" },
        { ChatErrorKind.Unauthorized, "ui.topic.model_unreachable" },
        { ChatErrorKind.InsufficientCredits, "ui.topic.model_unreachable" },
        { ChatErrorKind.NoProvider, "ui.topic.model_unreachable" },
        { ChatErrorKind.BadRequest, "ui.topic.model_unreachable" },
        { ChatErrorKind.Server, "ui.topic.model_unreachable" },
        { ChatErrorKind.BadResponse, "ui.topic.model_unreachable" },
        { ChatErrorKind.Timeout, "ui.model.timeout" },
        { ChatErrorKind.RateLimited, "ui.model.rate_limited" },
        { ChatErrorKind.Moderated, "ui.model.moderated" },
    };

    [Theory]
    [MemberData(nameof(GenericKinds))]
    public void AnotherProviderNeverNamesOpenRouter(ChatErrorKind? kind, string expected)
    {
        Assert.Equal(expected, ModelFailureText.KeyFor(kind, noKey: false, freeModels: false, retryAfter: null, openRouter: false));
    }

    [Fact]
    public void AnotherProviderKeepsTheNeutralWaitAndIgnoresFreeModels()
    {
        Assert.Equal("ui.model.rate_limited_in", ModelFailureText.KeyFor(ChatErrorKind.RateLimited, false, false, TimeSpan.FromSeconds(5), openRouter: false));
        Assert.Equal("ui.model.rate_limited", ModelFailureText.KeyFor(ChatErrorKind.RateLimited, false, true, null, openRouter: false));
    }

    [Fact]
    public void OpenRouterFlagKeepsTheOpenRouterMessages()
    {
        Assert.Equal("ui.model.unauthorized", ModelFailureText.KeyFor(ChatErrorKind.Unauthorized, false, false, null, openRouter: true));
        Assert.Equal("ui.model.no_provider", ModelFailureText.KeyFor(ChatErrorKind.NoProvider, false, false, null, openRouter: true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ChatErrorKind.Unauthorized)]
    [InlineData(ChatErrorKind.InsufficientCredits)]
    [InlineData(ChatErrorKind.RateLimited)]
    public void NoKeyWinsOverKind(ChatErrorKind? kind)
    {
        Assert.Equal("ui.model.no_key", ModelFailureText.KeyFor(kind, noKey: true, freeModels: true));
    }

    [Fact]
    public void FreeModelRateLimitUsesFreeLimitKey()
    {
        Assert.Equal("ui.model.free_limit", ModelFailureText.KeyFor(ChatErrorKind.RateLimited, noKey: false, freeModels: true));
        Assert.Equal("ui.model.no_credits", ModelFailureText.KeyFor(ChatErrorKind.InsufficientCredits, noKey: false, freeModels: true));
    }

    [Fact]
    public void RateLimitWithRetryAfterNamesTheWait()
    {
        Assert.Equal("ui.model.rate_limited_in", ModelFailureText.KeyFor(ChatErrorKind.RateLimited, false, false, TimeSpan.FromSeconds(12)));
        Assert.Equal("ui.model.rate_limited", ModelFailureText.KeyFor(ChatErrorKind.RateLimited, false, false, TimeSpan.Zero));
        Assert.Equal("ui.model.rate_limited", ModelFailureText.KeyFor(ChatErrorKind.RateLimited, false, false, null));
        Assert.Equal("ui.model.free_limit", ModelFailureText.KeyFor(ChatErrorKind.RateLimited, false, true, TimeSpan.FromSeconds(12)));
        Assert.Equal("ui.model.no_credits", ModelFailureText.KeyFor(ChatErrorKind.InsufficientCredits, false, false, TimeSpan.FromSeconds(12)));
    }

    [Theory]
    [InlineData(0.2, 1)]
    [InlineData(1.0, 1)]
    [InlineData(12.4, 13)]
    [InlineData(90.0, 90)]
    public void RetrySecondsRoundsUp(double seconds, int expected)
    {
        Assert.Equal(expected, ModelFailureText.RetrySeconds(TimeSpan.FromSeconds(seconds)));
    }

    [Theory]
    [InlineData("en_GB", 13, "The model is busy. Try again in 13 s.")]
    [InlineData("ar_EG", 13, "١٣")]
    [InlineData("fr", 13, "13")]
    public void FormatFillsTheWaitInTheLocalesDigits(string code, int seconds, string expected)
    {
        var template = code switch
        {
            "en_GB" => "The model is busy. Try again in {0} s.",
            _ => "{0}",
        };
        Assert.Equal(expected, ModelFailureText.Format(template, TimeSpan.FromSeconds(seconds), Locales.Resolve(code)));
    }

    [Fact]
    public void FormatLeavesTextWithoutAPlaceholderAlone()
    {
        Assert.Equal("Wait.", ModelFailureText.Format("Wait.", TimeSpan.FromSeconds(3), Locales.EnglishGb));
        Assert.Equal("{0}", ModelFailureText.Format("{0}", null, Locales.EnglishGb));
    }

    [Theory]
    [InlineData(ChatErrorKind.Unauthorized, false, "ui.options.openrouter.denied")]
    [InlineData(ChatErrorKind.Timeout, false, "ui.options.openrouter.timed_out")]
    [InlineData(ChatErrorKind.Network, true, "ui.options.openrouter.no_browser")]
    [InlineData(ChatErrorKind.Network, false, "ui.model.network")]
    [InlineData(ChatErrorKind.BadResponse, false, "ui.options.openrouter.failed")]
    [InlineData(ChatErrorKind.Server, false, "ui.options.openrouter.failed")]
    [InlineData(ChatErrorKind.RateLimited, false, "ui.options.openrouter.failed")]
    public void SignInKeyForMapsTheFailure(ChatErrorKind kind, bool browserFailed, string expected)
    {
        Assert.Equal(expected, ModelFailureText.SignInKeyFor(kind, browserFailed));
    }

    [Fact]
    public void EveryKeyExistsInStringsCsv()
    {
        var keys = CsvTable.Parse(File.ReadAllText(RepoPaths.StringsCsv, Encoding.UTF8)).Skip(1).Select(r => r[0]).ToHashSet();
        Assert.NotEmpty(ModelFailureText.AllKeys);
        Assert.All(ModelFailureText.AllKeys, key => Assert.Contains(key, keys));
    }
}
