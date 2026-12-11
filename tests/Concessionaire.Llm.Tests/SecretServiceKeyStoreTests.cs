using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Xunit;

namespace Concessionaire.Llm.Tests;

public sealed class SecretServiceKeyStoreTests
{
    // Fake keys never start with the real key prefix, so the build's leak guard cannot trip on them.
    private const string Key = "test-key-abcd1234";

    private static readonly LlmOptions OpenRouter = LlmOptions.Load("""{"provider":"openrouter","model":"test/model"}""", _ => null);

    [Fact]
    public void SaveLoadForgetRoundTrips()
    {
        var keyring = new FakeKeyring();
        var store = new SecretServiceKeyStore(keyring);

        store.Save(" Bearer " + Key + "\n");

        Assert.Equal(Key, store.Load());
        var item = Assert.Single(keyring.Items);
        Assert.Equal(SecretServiceKeyStore.Label, item.Value.Label);
        Assert.Equal("concessionaires-crime", store.Attributes["application"]);
        Assert.Equal("openrouter", store.Attributes["account"]);

        store.Forget();
        store.Forget();

        Assert.Empty(keyring.Items);
        Assert.Null(store.Load());
    }

    [Fact]
    public void SavingAgainReplacesTheKey()
    {
        var store = new SecretServiceKeyStore(new FakeKeyring());

        store.Save("test-key-first");
        store.Save("test-key-second");

        Assert.Equal("test-key-second", store.Load());
    }

    [Fact]
    public void AccountsAreKeptApart()
    {
        var keyring = new FakeKeyring();
        new SecretServiceKeyStore(keyring, "test-a").Save("test-key-a");

        Assert.Null(new SecretServiceKeyStore(keyring, "test-b").Load());
        Assert.Equal("test-key-a", new SecretServiceKeyStore(keyring, "test-a").Load());
    }

    [Fact]
    public void AFailedStoreLeavesNoOlderKeyAndThrowsAnIOException()
    {
        var keyring = new FakeKeyring();
        var store = new SecretServiceKeyStore(keyring);
        store.Save("test-key-first");
        keyring.FailStore = true;

        var error = Assert.Throws<KeyringException>(() => store.Save("test-key-second"));

        Assert.IsAssignableFrom<IOException>(error);
        Assert.DoesNotContain("test-key", error.Message, StringComparison.Ordinal);
        Assert.Empty(keyring.Items);
        Assert.Null(store.Load());
    }

    [Fact]
    public void AnUnexpectedStoreFailureIsWrapped()
    {
        var keyring = new FakeKeyring { StoreThrows = new InvalidOperationException("test") };

        var error = Assert.Throws<KeyringException>(() => new SecretServiceKeyStore(keyring).Save(Key));

        Assert.IsType<InvalidOperationException>(error.InnerException);
    }

    [Fact]
    public void AnInvalidKeyIsRefusedBeforeTheKeyring()
    {
        var keyring = new FakeKeyring();

        Assert.Throws<FormatException>(() => new SecretServiceKeyStore(keyring).Save("test key"));
        Assert.Empty(keyring.Items);
    }

    [Fact]
    public void LoadNeverThrows()
    {
        var keyring = new FakeKeyring();
        var store = new SecretServiceKeyStore(keyring);
        keyring.Items[ItemId(store)] = ("label", "not a key");

        Assert.Null(store.Load());

        keyring.FailLookup = true;
        Assert.Null(store.Load());

        Assert.Null(new SecretServiceKeyStore(new FakeKeyring { LookupThrows = new DllNotFoundException("test") }).Load());
    }

    [Fact]
    public void AFailedForgetThrowsAnIOException()
    {
        var keyring = new FakeKeyring { FailClear = true };

        Assert.Throws<KeyringException>(() => new SecretServiceKeyStore(keyring).Forget());
        Assert.Throws<KeyringException>(() => new SecretServiceKeyStore(new FakeKeyring { ClearThrows = new InvalidOperationException("test") }).Forget());
    }

    [Fact]
    public void TheResolverReadsAKeyringKeyAsStored()
    {
        var store = new SecretServiceKeyStore(new FakeKeyring());
        store.Save(Key);

        Assert.Equal(new ResolvedKey(Key, KeySource.Stored), ApiKeyResolver.Resolve(OpenRouter, _ => null, null, store));
        Assert.Equal(new ResolvedKey("test-key-session", KeySource.Session), ApiKeyResolver.Resolve(OpenRouter, _ => null, "test-key-session", store));
    }

    [Fact]
    public void AnUnlockedKeyringIsChosen()
    {
        var choice = KeyStoreChoice.ForKeyring(() => new FakeKeyring(), KeyStoreChoice.ProbeLimit);

        Assert.IsType<SecretServiceKeyStore>(choice.Store);
        Assert.Contains("keyring", choice.Description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(KeyringState.Locked, "locked")]
    [InlineData(KeyringState.Absent, "no keyring")]
    public void ALockedOrMissingKeyringMeansSessionOnly(KeyringState state, string said)
    {
        var choice = KeyStoreChoice.ForKeyring(() => new FakeKeyring { State = state }, KeyStoreChoice.ProbeLimit);

        Assert.Null(choice.Store);
        Assert.Contains(said, choice.Description, StringComparison.Ordinal);
        Assert.Contains("session only", choice.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingLibraryOrABrokenProbeMeansSessionOnly()
    {
        var missing = KeyStoreChoice.ForKeyring(() => throw new DllNotFoundException("test"), KeyStoreChoice.ProbeLimit);
        var broken = KeyStoreChoice.ForKeyring(() => new FakeKeyring { ProbeThrows = new InvalidOperationException("test") }, KeyStoreChoice.ProbeLimit);

        Assert.Null(missing.Store);
        Assert.Contains("DllNotFoundException", missing.Description, StringComparison.Ordinal);
        Assert.Null(broken.Store);
        Assert.Contains("InvalidOperationException", broken.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void AKeyringThatDoesNotAnswerMeansSessionOnly()
    {
        using var release = new ManualResetEventSlim();
        try
        {
            var choice = KeyStoreChoice.ForKeyring(() => new FakeKeyring { ProbeGate = release }, TimeSpan.FromMilliseconds(50));

            Assert.Null(choice.Store);
            Assert.Contains("did not answer", choice.Description, StringComparison.Ordinal);
        }
        finally
        {
            release.Set();
        }
    }

    private static string ItemId(SecretServiceKeyStore store) => FakeKeyring.Id(store.Attributes);

    /// <summary>An in-memory Secret Service.</summary>
    private sealed class FakeKeyring : ISecretService
    {
        public Dictionary<string, (string Label, string Secret)> Items { get; } = new(StringComparer.Ordinal);

        public KeyringState State { get; init; } = KeyringState.Unlocked;

        public bool FailStore { get; set; }

        public bool FailLookup { get; set; }

        public bool FailClear { get; init; }

        public Exception? StoreThrows { get; init; }

        public Exception? LookupThrows { get; init; }

        public Exception? ClearThrows { get; init; }

        public Exception? ProbeThrows { get; init; }

        public ManualResetEventSlim? ProbeGate { get; init; }

        public static string Id(IReadOnlyDictionary<string, string> attributes)
        {
            var parts = new List<string>();
            foreach (var (name, value) in attributes)
            {
                parts.Add(name + "=" + value);
            }

            parts.Sort(StringComparer.Ordinal);
            return string.Join(';', parts);
        }

        public KeyringState Probe()
        {
            ProbeGate?.Wait();
            return ProbeThrows is null ? State : throw ProbeThrows;
        }

        public void Store(string label, IReadOnlyDictionary<string, string> attributes, string secret)
        {
            if (StoreThrows is not null)
            {
                throw StoreThrows;
            }

            if (FailStore)
            {
                throw new KeyringException("test: the keyring refused");
            }

            Items[Id(attributes)] = (label, secret);
        }

        public string? Lookup(IReadOnlyDictionary<string, string> attributes)
        {
            if (LookupThrows is not null)
            {
                throw LookupThrows;
            }

            if (FailLookup)
            {
                throw new KeyringException("test: the keyring refused");
            }

            return Items.TryGetValue(Id(attributes), out var item) ? item.Secret : null;
        }

        public void Clear(IReadOnlyDictionary<string, string> attributes)
        {
            if (ClearThrows is not null)
            {
                throw ClearThrows;
            }

            if (FailClear)
            {
                throw new KeyringException("test: the keyring refused");
            }

            Items.Remove(Id(attributes));
        }
    }
}
