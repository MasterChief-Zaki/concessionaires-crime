using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace Concessionaire.Llm.Tests;

public sealed class ApiKeyStoreTests : IDisposable
{
    // Fake keys never start with the real key prefix, so the build's leak guard cannot trip on them.
    private const string Key = "test-key-abcd1234";

    private static readonly LlmOptions OpenRouter = LlmOptions.Load("""{"provider":"openrouter","model":"test/model"}""", _ => null);

    private static readonly LlmOptions Generic = new() { Model = "test-model", ApiKeyEnv = "TEST_KEY_VAR" };

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "concessionaire-tests", Guid.NewGuid().ToString("N"));

    private string KeyPath => Path.Combine(_directory, "openrouter_key.bin");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("  test-key-abc \n", "test-key-abc")]
    [InlineData("test-key-abc\r\n", "test-key-abc")]
    [InlineData("Bearer test-key-abc", "test-key-abc")]
    [InlineData("bearer  test-key-abc", "test-key-abc")]
    [InlineData("\"test-key-abc\"", "test-key-abc")]
    [InlineData("'test-key-abc'", "test-key-abc")]
    [InlineData(" \"Bearer test-key-abc\"\n", "test-key-abc")]
    [InlineData("\uFEFFtest-key-abc\u200B", "test-key-abc")]
    public void NormaliseStripsBearerQuotesAndWhitespace(string pasted, string expected) =>
        Assert.Equal(expected, ApiKeyStore.Normalise(pasted));

    [Theory]
    [InlineData("")]
    [InlineData("   \n")]
    [InlineData("\"\"")]
    [InlineData("Bearer ")]
    [InlineData("test-key v1")]
    [InlineData("test-key\tv1")]
    [InlineData("test-key\u200Bv1")]
    [InlineData("test-key-\u0645v1")]
    [InlineData("test-key-\u2019v1")]
    [InlineData("test-key-\u00E9v1")]
    public void NormaliseRejectsEmptyOrInnerWhitespace(string pasted)
    {
        var error = Assert.Throws<FormatException>(() => ApiKeyStore.Normalise(pasted));

        if (pasted.Trim().Length > 0)
        {
            Assert.DoesNotContain(pasted.Trim(), error.Message, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("test-key", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MaskShowsOnlyTheLastFour() =>
        Assert.Equal("…1234", ApiKeyStore.Mask(Key));

    [Fact]
    public void ResolvedKeyToStringShowsNoPartOfTheKey()
    {
        var text = new ResolvedKey(Key, KeySource.Session).ToString();

        Assert.Equal("Session key", text);
        Assert.DoesNotContain("1234", text);
        Assert.DoesNotContain("abcd", text);
    }

    [Fact]
    public void SaveLoadRoundTripsThroughTheProtector()
    {
        var store = new ApiKeyStore(KeyPath, new XorProtector());

        store.Save(Key);

        Assert.Equal(Key, store.Load());
        var bytes = File.ReadAllBytes(KeyPath);
        Assert.DoesNotContain(Key, Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
        Assert.DoesNotContain("abcd", Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
        Assert.Single(Directory.GetFiles(_directory));
    }

    [Fact]
    public void SaveNormalisesAndReplacesAnEarlierKey()
    {
        var store = new ApiKeyStore(KeyPath, new XorProtector());

        store.Save("test-key-first");
        store.Save(" Bearer test-key-second\n");

        Assert.Equal("test-key-second", store.Load());
    }

    [Fact]
    public void LoadReturnsNullWhenNothingIsSaved() =>
        Assert.Null(new ApiKeyStore(KeyPath, new XorProtector()).Load());

    [Fact]
    public void LoadReturnsNullOnCorruptFile()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllBytes(KeyPath, [0xFF, 0x00, 0x13, 0x37, 0x42]);

        Assert.Null(new ApiKeyStore(KeyPath, new XorProtector()).Load());
        Assert.Null(new ApiKeyStore(KeyPath, new ThrowingProtector()).Load());
    }

    [Fact]
    public void LoadReturnsNullOnAnEmptyFile()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllBytes(KeyPath, []);

        Assert.Null(new ApiKeyStore(KeyPath, new XorProtector()).Load());
    }

    [Fact]
    public void ForgetDeletesTheFile()
    {
        var store = new ApiKeyStore(KeyPath, new XorProtector());
        store.Save(Key);

        store.Forget();
        store.Forget();

        Assert.False(File.Exists(KeyPath));
        Assert.Null(store.Load());
    }

    [Fact]
    public void AFailedSealLeavesNoOlderKeyBehind()
    {
        new ApiKeyStore(KeyPath, new XorProtector()).Save("test-key-first");

        Assert.Throws<System.Security.Cryptography.CryptographicException>(() => new ApiKeyStore(KeyPath, new FailingSealProtector()).Save("test-key-second"));

        Assert.False(File.Exists(KeyPath));
        Assert.Null(new ApiKeyStore(KeyPath, new XorProtector()).Load());
    }

    [Fact]
    public void AFailedWriteLeavesNoOlderKeyBehind()
    {
        var store = new ApiKeyStore(KeyPath, new XorProtector());
        store.Save("test-key-first");

        // A folder where the temporary file goes: the write fails.
        Directory.CreateDirectory(KeyPath + ".tmp");
        Assert.ThrowsAny<Exception>(() => store.Save("test-key-second"));

        Assert.False(File.Exists(KeyPath));
        Assert.Null(store.Load());
    }

    [Fact]
    public void ForgetIsFineWhenTheFolderIsMissing()
    {
        var store = new ApiKeyStore(Path.Combine(_directory, "missing", "openrouter_key.bin"), new XorProtector());

        store.Forget();

        Assert.False(Directory.Exists(Path.Combine(_directory, "missing")));
    }

    [Fact]
    public void SessionKeysAreNormalisedOrRefused()
    {
        var store = new ApiKeyStore(KeyPath, new XorProtector());
        store.Save("test-key-stored");

        Assert.Equal(new ResolvedKey("test-key-session", KeySource.Session), ApiKeyResolver.Resolve(OpenRouter, _ => null, " Bearer \"test-key-session\"\n", store));
        Assert.Null(ApiKeyResolver.Resolve(OpenRouter, _ => null, "test key session", store));
    }

    [Fact]
    public void DpapiRoundTripsOnWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var protector = new DpapiKeyProtector();
        var plain = Encoding.UTF8.GetBytes(Key);
        var sealedBytes = protector.Protect(plain);

        Assert.False(sealedBytes.SequenceEqual(plain));
        Assert.Equal(plain, protector.Unprotect(sealedBytes));

        var store = new ApiKeyStore(KeyPath, protector);
        store.Save(Key);
        Assert.Equal(Key, store.Load());
    }

    [Fact]
    public void EnvironmentBeatsSessionBeatsStored()
    {
        var store = new ApiKeyStore(KeyPath, new XorProtector());
        store.Save("test-key-stored");
        string? Env(string name) => name == OpenRouterPreset.ApiKeyEnv ? "test-key-env" : null;

        Assert.Equal(new ResolvedKey("test-key-env", KeySource.Environment), ApiKeyResolver.Resolve(OpenRouter, Env, "test-key-session", store));
        Assert.Equal(new ResolvedKey("test-key-session", KeySource.Session), ApiKeyResolver.Resolve(OpenRouter, _ => null, "test-key-session", store));
        Assert.Equal(new ResolvedKey("test-key-stored", KeySource.Stored), ApiKeyResolver.Resolve(OpenRouter, _ => null, null, store));
        Assert.Equal(new ResolvedKey("test-key-stored", KeySource.Stored), ApiKeyResolver.Resolve(OpenRouter, _ => " ", " ", store));
        Assert.Null(ApiKeyResolver.Resolve(OpenRouter, _ => null, null, null));
    }

    [Fact]
    public void StoredKeysAreIgnoredForGenericProviders()
    {
        var store = new ApiKeyStore(KeyPath, new XorProtector());
        store.Save("test-key-stored");

        Assert.Null(ApiKeyResolver.Resolve(Generic, _ => null, "test-key-session", store));
        Assert.Equal(
            new ResolvedKey("test-key-env", KeySource.Environment),
            ApiKeyResolver.Resolve(Generic, n => n == "TEST_KEY_VAR" ? "test-key-env" : null, "test-key-session", store));
    }

    /// <summary>A reversible stand-in for DPAPI, so the tests run on every OS.</summary>
    private sealed class XorProtector : IKeyProtector
    {
        public byte[] Protect(byte[] data) => data.Select(b => (byte)(b ^ 0x5A)).ToArray();

        public byte[] Unprotect(byte[] data) => Protect(data);
    }

    private sealed class FailingSealProtector : IKeyProtector
    {
        public byte[] Protect(byte[] data) => throw new System.Security.Cryptography.CryptographicException("test");

        public byte[] Unprotect(byte[] data) => data;
    }

    private sealed class ThrowingProtector : IKeyProtector
    {
        public byte[] Protect(byte[] data) => data;

        public byte[] Unprotect(byte[] data) => throw new System.Security.Cryptography.CryptographicException("test");
    }
}
