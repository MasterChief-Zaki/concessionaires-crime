using System;
using System.Threading.Tasks;

namespace Concessionaire.Llm;

/// <summary>Which store, if any, can remember a key on this computer, and a line for the log saying why.</summary>
public sealed record KeyStoreChoice(IKeyStore? Store, string Description)
{
    /// <summary>How long the keyring may take to answer before the game gives up on it for the session.</summary>
    public static readonly TimeSpan ProbeLimit = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The keyring when its default collection is unlocked; otherwise no store, so keys stay for the
    /// session only. Never throws and never waits longer than <paramref name="limit"/>: a missing
    /// libsecret, a missing session bus, a hung daemon or a locked keyring all end in session-only.
    /// </summary>
    public static KeyStoreChoice ForKeyring(Func<ISecretService> service, TimeSpan limit, string account = "openrouter")
    {
        ArgumentNullException.ThrowIfNull(service);
        ISecretService secrets;
        KeyringState state;
        try
        {
            secrets = service();
            var probe = Task.Run(secrets.Probe);
            if (!probe.Wait(limit))
            {
                return new(null, "the keyring did not answer in time; keys are kept for this session only");
            }

            state = probe.Result;
        }
        catch (Exception exception)
        {
            var cause = exception is AggregateException { InnerException: { } inner } ? inner : exception;
            return new(null, $"the keyring cannot be used ({cause.GetType().Name}); keys are kept for this session only");
        }

        return state switch
        {
            KeyringState.Unlocked => new(new SecretServiceKeyStore(secrets, account), "keys can be remembered in the desktop keyring"),
            KeyringState.Locked => new(null, "the keyring is locked; keys are kept for this session only"),
            _ => new(null, "no keyring is available; keys are kept for this session only"),
        };
    }
}
