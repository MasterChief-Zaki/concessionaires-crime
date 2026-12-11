using System;
using System.IO;
using Concessionaire.Llm;
using Godot;

namespace Concessionaire.Game.Core;

/// <summary>
/// The player's OpenRouter key, from Options: pasted or issued by "Connect with OpenRouter". It is
/// kept for the session, or, when the player ticks "Remember on this computer", sealed with Windows
/// DPAPI in <see cref="StorePath"/>. The <c>OPENROUTER_API_KEY</c> environment variable (or the one
/// <c>llm.json</c> names) always wins. Elsewhere than Windows nothing is written: keys live for the
/// session only. Main thread only. The key itself is never logged; <see cref="ResolvedKey"/> prints masked.
/// </summary>
public static class PlayerKeys
{
    public const string StorePath = "user://openrouter_key.bin";

    private static ApiKeyStore? _store;
    private static bool _storeRead;
    private static string? _stored;

    /// <summary>Raised on the main thread when the session or saved key changes.</summary>
    public static event Action? Changed;

    /// <summary>The key kept until the game quits, already normalised; null when there is none.</summary>
    public static string? SessionKey { get; private set; }

    /// <summary>True where a key can be remembered on disk (Windows, with DPAPI).</summary>
    public static bool CanRemember => OperatingSystem.IsWindows();

    /// <summary>True when a key is saved on this computer.</summary>
    public static bool HasStoredKey => StoredKey() is not null;

    /// <summary>
    /// The key a model built from <paramref name="o"/> sends: the environment variable, then the
    /// session key, then the saved key (the last two for OpenRouter only). Null when there is none.
    /// </summary>
    public static ResolvedKey? Resolve(LlmOptions o)
    {
        ArgumentNullException.ThrowIfNull(o);
        var key = ApiKeyResolver.Resolve(o, System.Environment.GetEnvironmentVariable, SessionKey, null);
        if (key is null && o.IsOpenRouter && StoredKey() is { } stored)
        {
            key = new ResolvedKey(stored, KeySource.Stored);
        }

        return key;
    }

    /// <summary>
    /// Uses a pasted or issued key from now on. With <paramref name="remember"/> (and on Windows) it is
    /// sealed to disk too; without, any saved key is deleted, so the file never holds an older key.
    /// Throws <see cref="FormatException"/> (whose message never repeats the key) for a key that is not
    /// one, and <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when the file
    /// cannot be written or deleted; the key is still kept for the session then.
    /// </summary>
    public static void Use(string pasted, bool remember)
    {
        var key = ApiKeyStore.Normalise(pasted);

        // Kept for the session first, so a file that cannot be written still leaves the key working.
        SessionKey = key;
        try
        {
            if (remember && Store() is { } store)
            {
                store.Save(key);
                _stored = key;
                _storeRead = true;

                // The saved key is the one in use: it reports as saved, and unticking Remember keeps it for the session.
                SessionKey = null;
            }
            else
            {
                ForgetStored();
            }
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Ticking or unticking "Remember on this computer" for the key in use: ticking seals the session
    /// key to disk, unticking deletes the file but keeps the key until the game quits.
    /// </summary>
    public static void SetRemember(bool remember)
    {
        try
        {
            if (remember)
            {
                if (SessionKey is { } key && Store() is { } store)
                {
                    store.Save(key);
                    _stored = key;
                    _storeRead = true;
                    SessionKey = null;
                }
            }
            else if (StoredKey() is { } stored)
            {
                SessionKey ??= stored;
                ForgetStored();
            }
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Drops the session key and deletes the saved one. The environment variable is left alone.</summary>
    public static void Forget()
    {
        SessionKey = null;
        try
        {
            ForgetStored();
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    private static void ForgetStored()
    {
        _stored = null;
        _storeRead = true;
        Store()?.Forget();
    }

    private static string? StoredKey()
    {
        if (!_storeRead)
        {
            _storeRead = true;
            _stored = Store()?.Load();
        }

        return _stored;
    }

    private static ApiKeyStore? Store()
    {
        if (_store is null && OperatingSystem.IsWindows())
        {
            _store = new ApiKeyStore(ProjectSettings.GlobalizePath(StorePath), new DpapiKeyProtector());
        }

        return _store;
    }
}
