using System;
using System.Runtime.Versioning;
using Xunit;

namespace Concessionaire.Llm.Tests;

/// <summary>
/// Runs against a real Secret Service, so only where <c>CONCESSIONAIRE_KEYRING_TEST</c> says what to
/// expect: <c>unlocked</c>, <c>locked</c> or <c>absent</c>. The Linux container sets it up with a
/// throwaway gnome-keyring (tools/linux/keyring-tests.sh); a desktop never runs these by accident.
/// Each run uses its own account, so a real key is never touched.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LibSecretServiceTests
{
    private const string Variable = "CONCESSIONAIRE_KEYRING_TEST";

    private static readonly string? Expected = Environment.GetEnvironmentVariable(Variable);

    [KeyringFact("unlocked")]
    public void SavesReadsAndForgetsAKey()
    {
        var keyring = new LibSecretService();
        Assert.Equal(KeyringState.Unlocked, keyring.Probe());
        var store = new SecretServiceKeyStore(keyring, "test-" + Guid.NewGuid().ToString("N"));

        store.Save("test-key-first");
        Assert.Equal("test-key-first", store.Load());
        store.Save("test-key-second");
        Assert.Equal("test-key-second", store.Load());
        store.Forget();
        Assert.Null(store.Load());
        store.Forget();

        var choice = KeyStoreChoice.ForKeyring(() => keyring, KeyStoreChoice.ProbeLimit);
        Assert.NotNull(choice.Store);
    }

    [KeyringFact("locked")]
    public void ALockedKeyringIsNotUsed()
    {
        var keyring = new LibSecretService();

        Assert.Equal(KeyringState.Locked, keyring.Probe());
        Assert.Null(KeyStoreChoice.ForKeyring(() => keyring, KeyStoreChoice.ProbeLimit).Store);
    }

    [KeyringFact("absent")]
    public void NoKeyringMeansSessionOnly()
    {
        var keyring = new LibSecretService();

        Assert.Equal(KeyringState.Absent, keyring.Probe());
        Assert.Null(KeyStoreChoice.ForKeyring(() => keyring, KeyStoreChoice.ProbeLimit).Store);
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    private sealed class KeyringFactAttribute : FactAttribute
    {
        public KeyringFactAttribute(string state)
        {
            if (!OperatingSystem.IsLinux() || !string.Equals(Expected, state, StringComparison.Ordinal))
            {
                Skip = $"Needs a {state} Secret Service on Linux ({Variable}={state}).";
            }
        }
    }
}
