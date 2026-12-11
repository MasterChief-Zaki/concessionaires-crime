namespace Concessionaire.Llm;

/// <summary>Where a player's API key came from.</summary>
public enum KeySource
{
    Environment,
    Stored,
    Session,
}

/// <summary>An API key and its source. <see cref="ToString"/> is masked, so a log never prints the key.</summary>
public sealed record ResolvedKey(string Value, KeySource Source)
{
    public override string ToString() => $"{Source} key {ApiKeyStore.Mask(Value)}";
}

/// <summary>Helpers for showing and keeping a player's API key.</summary>
public sealed class ApiKeyStore
{
    /// <summary>The key as shown in the UI and logs: an ellipsis and its last four characters.</summary>
    public static string Mask(string key) =>
        key is { Length: > 4 } ? "…" + key[^4..] : "…";
}
