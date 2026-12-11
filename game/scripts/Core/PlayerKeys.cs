using System;
using System.IO;
using Concessionaire.Llm;
using Godot;

namespace Concessionaire.Game.Core;

/// <summary>
/// The player's OpenRouter key, from Options: pasted or issued by "Connect with OpenRouter". It is
/// kept for the session, or, when the player ticks "Remember on this computer", sealed with Windows
/// DPAPI in <see cref="StorePath"/> on Windows, or kept in the desktop keyring (Secret Service) on
/// Linux when its default collection is unlocked. The <c>OPENROUTER_API_KEY</c> environment variable
/// (or the one <c>llm.json</c> names) always wins. Without a usable store (a Linux desktop with no
/// unlocked keyring, or another system) nothing is written: keys live for the session only. Changes happen on the main thread; models read the key from their own threads, so
/// the state is kept under a lock, and the saved file is first read on the main thread (when a model is
/// built). The key itself is never logged; <see cref="ResolvedKey"/> prints masked.
/// </summary>
public static class PlayerKeys
{
    public const string StorePath = "user://openrouter_key.bin";

    // Models ask for the key on their worker threads; Options changes it on the main thread.
    private static readonly object Gate = new();
    private static IKeyStore? _store;
    private static bool _storeChosen;
    private static bool _storeRead;
    private static string? _stored;
    private static string? _sessionKey;

    /// <summary>Raised on the main thread when the session or saved key changes.</summary>
    public static event Action? Changed;

    /// <summary>The key kept until the game quits, already normalised; null when there is none.</summary>
    public static string? SessionKey
    {
        get
        {
            lock (Gate)
            {
                return _sessionKey;
            }
        }

        private set
        {
            lock (Gate)
            {
                _sessionKey = value;
            }
        }
    }

    /// <summary>True where a key can be remembered: Windows (DPAPI), or Linux with an unlocked keyring.</summary>
    public static bool CanRemember
    {
        get
        {
            lock (Gate)
            {
                return Store() is not null;
            }
        }
    }

    /// <summary>True when a key is saved on this computer.</summary>
    public static bool HasStoredKey
    {
        get
        {
            lock (Gate)
            {
                return StoredKey() is not null;
            }
        }
    }

    /// <summary>
    /// The key a model built from <paramref name="o"/> sends: the environment variable, then the
    /// session key, then the saved key (the last two for OpenRouter only). Null when there is none.
    /// </summary>
    public static ResolvedKey? Resolve(LlmOptions o)
    {
        ArgumentNullException.ThrowIfNull(o);
        lock (Gate)
        {
            var key = ApiKeyResolver.Resolve(o, System.Environment.GetEnvironmentVariable, _sessionKey, null);
            if (key is null && o.IsOpenRouter && StoredKey() is { } stored)
            {
                key = new ResolvedKey(stored, KeySource.Stored);
            }

            return key;
        }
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

        try
        {
            lock (Gate)
            {
                // Kept for the session first, so a file that cannot be written still leaves the key working.
                _sessionKey = key;
                if (remember && Store() is { } store)
                {
                    SaveOrForget(store, key);
                    _stored = key;
                    _storeRead = true;

                    // The saved key is the one in use: it reports as saved, and unticking Remember keeps it for the session.
                    _sessionKey = null;
                }
                else
                {
                    ForgetStored();
                }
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
            lock (Gate)
            {
                if (remember)
                {
                    if (_sessionKey is { } key && Store() is { } store)
                    {
                        SaveOrForget(store, key);
                        _stored = key;
                        _storeRead = true;
                        _sessionKey = null;
                    }
                }
                else if (StoredKey() is { } stored)
                {
                    _sessionKey ??= stored;
                    ForgetStored();
                }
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
        try
        {
            lock (Gate)
            {
                _sessionKey = null;
                ForgetStored();
            }
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Saves <paramref name="key"/>; when that fails, an older saved key is forgotten too (best effort)
    /// before the failure is rethrown, so it cannot come back on the next launch.
    /// </summary>
    private static void SaveOrForget(IKeyStore store, string key)
    {
        try
        {
            store.Save(key);
        }
        catch
        {
            try
            {
                ForgetStored();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The save's failure is the one the player is told about.
            }

            throw;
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

    /// <summary>
    /// The store, chosen once per run. On Linux the keyring is probed (at most
    /// <see cref="KeyStoreChoice.ProbeLimit"/>); a locked or missing keyring means session-only keys,
    /// never a failure. The log names the choice, never a key.
    /// </summary>
    private static IKeyStore? Store()
    {
        if (_storeChosen)
        {
            return _store;
        }

        _storeChosen = true;
        if (OperatingSystem.IsWindows())
        {
            _store = new ApiKeyStore(ProjectSettings.GlobalizePath(StorePath), new DpapiKeyProtector());
        }
        else if (OperatingSystem.IsLinux())
        {
            ISecretService keyring = new LibSecretService();
            var choice = KeyStoreChoice.ForKeyring(() => keyring, KeyStoreChoice.ProbeLimit);
            _store = choice.Store;
            GD.Print($"[openrouter] {choice.Description}");
        }

        return _store;
    }
}
