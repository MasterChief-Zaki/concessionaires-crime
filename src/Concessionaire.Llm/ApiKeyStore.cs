using System;
using System.Globalization;
using System.IO;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace Concessionaire.Llm;

/// <summary>Where a player's API key came from.</summary>
public enum KeySource
{
    Environment,
    Stored,
    Session,
}

/// <summary>An API key and its source. <see cref="ToString"/> names only the source, so a log never prints any part of the key.</summary>
public sealed record ResolvedKey(string Value, KeySource Source)
{
    public override string ToString() => $"{Source} key";
}

/// <summary>
/// Where a remembered key lives between runs: a DPAPI-sealed file on Windows (<see cref="ApiKeyStore"/>),
/// the desktop keyring on Linux (<see cref="SecretServiceKeyStore"/>).
/// </summary>
public interface IKeyStore
{
    /// <summary>Saves the normalised key, replacing any earlier one. Throws when it cannot be kept; an older key is then gone too.</summary>
    void Save(string key);

    /// <summary>The saved key, or null when there is none or it cannot be read. Never throws.</summary>
    string? Load();

    /// <summary>Deletes the saved key; nothing saved is fine. Throws when a saved key cannot be deleted.</summary>
    void Forget();
}

/// <summary>Seals and opens the stored key's bytes.</summary>
public interface IKeyProtector
{
    byte[] Protect(byte[] data);

    byte[] Unprotect(byte[] data);
}

/// <summary>Windows DPAPI for the current Windows user: only that user on this computer can open the blob.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiKeyProtector : IKeyProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Concessionaire.OpenRouter.v1");

    public byte[] Protect(byte[] data) => ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser);
}

/// <summary>
/// Keeps a player's key on disk only as a sealed blob (DPAPI in the game), written when the player
/// opts in to "Remember on this computer". Also normalises pasted keys and masks keys for display.
/// </summary>
public sealed class ApiKeyStore(string path, IKeyProtector protector) : IKeyStore
{
    // Sealed with the key, so a corrupt or foreign file is recognised whatever the protector.
    private const string Header = "concessionaire-key-v1\n";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly char[] Quotes = ['"', '\'', '“', '”', '‘', '’', '`'];

    private readonly string _path = string.IsNullOrWhiteSpace(path) ? throw new ArgumentException("Name the key file.", nameof(path)) : path;

    private readonly IKeyProtector _protector = protector ?? throw new ArgumentNullException(nameof(protector));

    /// <summary>The key as shown in the UI (never in logs): an ellipsis and its last four characters.</summary>
    public static string Mask(string key) =>
        key is { Length: > 4 } ? "…" + key[^4..] : "…";

    /// <summary>
    /// Cleans a pasted key: surrounding whitespace, line breaks, quotes and a <c>Bearer </c> prefix go.
    /// Throws <see cref="FormatException"/> for an empty key or one with whitespace or any character
    /// outside printable ASCII inside; the message never repeats the key.
    /// </summary>
    public static string Normalise(string pasted)
    {
        var key = pasted ?? string.Empty;
        string before;
        do
        {
            before = key;
            key = TrimInvisible(key).Trim(Quotes);
            if (key.StartsWith("Bearer", StringComparison.OrdinalIgnoreCase) && key.Length > 6 && IsBlank(key[6]))
            {
                key = key[6..];
            }
        }
        while (key != before);

        if (key.Length == 0 || key.Equals("Bearer", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("The API key is empty.");
        }

        foreach (var c in key)
        {
            // Keys are printable ASCII; anything else (a space, an Arabic letter, a smart quote) is a bad paste.
            if (c is < '!' or > '~')
            {
                throw new FormatException("The API key has a space, line break or unexpected character inside it; paste it again.");
            }
        }

        return key;
    }

    /// <summary>
    /// Seals the normalised key and writes it atomically, replacing any earlier key. When sealing or
    /// writing fails, any earlier key is deleted (best effort) before the failure is rethrown, so an
    /// older key never comes back on the next launch.
    /// </summary>
    public void Save(string key)
    {
        var plain = StrictUtf8.GetBytes(Header + Normalise(key));
        var temp = _path + ".tmp";
        try
        {
            var sealedBytes = _protector.Protect(plain);
            if (Path.GetDirectoryName(Path.GetFullPath(_path)) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllBytes(temp, sealedBytes);
            File.Move(temp, _path, overwrite: true);
        }
        catch
        {
            DeleteQuietly(temp);
            DeleteQuietly(_path);
            throw;
        }
        finally
        {
            Array.Clear(plain);
        }
    }

    /// <summary>The saved key, or null when there is none or the file is corrupt or cannot be opened. Never throws.</summary>
    public string? Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return null;
            }

            var text = StrictUtf8.GetString(_protector.Unprotect(File.ReadAllBytes(_path)));
            return text.StartsWith(Header, StringComparison.Ordinal) ? Normalise(text[Header.Length..]) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException
            or ArgumentException or FormatException or NotSupportedException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static void DeleteQuietly(string file)
    {
        try
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Best effort: the original failure is the one to report.
        }
    }

    /// <summary>Deletes the saved key; a missing file or folder is fine. Throws if the file exists but cannot be deleted.</summary>
    public void Forget()
    {
        foreach (var file in new[] { _path + ".tmp", _path })
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }

    private static bool IsBlank(char c) =>
        char.IsWhiteSpace(c) || char.IsControl(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format;

    private static string TrimInvisible(string s)
    {
        var start = 0;
        var end = s.Length;
        while (start < end && IsBlank(s[start]))
        {
            start++;
        }

        while (end > start && IsBlank(s[end - 1]))
        {
            end--;
        }

        return s[start..end];
    }
}

/// <summary>Picks the key a model client sends.</summary>
public static class ApiKeyResolver
{
    /// <summary>
    /// The environment variable named in <see cref="LlmOptions.ApiKeyEnv"/> wins, then the session key,
    /// then the stored key. Session and stored keys apply only to OpenRouter; null when there is no key.
    /// The session key is normalised here; a session key that is not a valid key gives null.
    /// </summary>
    public static ResolvedKey? Resolve(LlmOptions o, Func<string, string?> env, string? sessionKey, IKeyStore? store)
    {
        ArgumentNullException.ThrowIfNull(o);
        ArgumentNullException.ThrowIfNull(env);
        if (o.ResolveApiKey(env) is { } fromEnvironment && !string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return new ResolvedKey(fromEnvironment, KeySource.Environment);
        }

        if (!o.IsOpenRouter)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(sessionKey))
        {
            try
            {
                return new ResolvedKey(ApiKeyStore.Normalise(sessionKey), KeySource.Session);
            }
            catch (FormatException)
            {
                return null;
            }
        }

        return store?.Load() is { } stored ? new ResolvedKey(stored, KeySource.Stored) : null;
    }
}
