using System;
using System.Collections.Generic;
using System.IO;

namespace Concessionaire.Llm;

/// <summary>What the desktop keyring can do right now.</summary>
public enum KeyringState
{
    /// <summary>No Secret Service: no session bus, no keyring daemon, no libsecret, or no default collection.</summary>
    Absent,

    /// <summary>A keyring is there but its default collection is locked; using it would raise an unlock prompt.</summary>
    Locked,

    /// <summary>The default collection is unlocked: a key can be stored and read without a prompt.</summary>
    Unlocked,
}

/// <summary>A failure talking to the keyring. An <see cref="IOException"/>, so callers treat it as a key file that could not be written.</summary>
public sealed class KeyringException : IOException
{
    public KeyringException()
    {
    }

    public KeyringException(string message)
        : base(message)
    {
    }

    public KeyringException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The freedesktop Secret Service (GNOME Keyring, KWallet and others), reduced to what the game needs.
/// Implementations throw <see cref="KeyringException"/> on failure and never put a secret in a message.
/// </summary>
public interface ISecretService
{
    /// <summary>Whether the default collection is there and unlocked. Never prompts; never throws.</summary>
    KeyringState Probe();

    /// <summary>Stores <paramref name="secret"/> in the default collection under <paramref name="attributes"/>, replacing an item with the same attributes.</summary>
    void Store(string label, IReadOnlyDictionary<string, string> attributes, string secret);

    /// <summary>The secret stored under <paramref name="attributes"/>, or null when there is none.</summary>
    string? Lookup(IReadOnlyDictionary<string, string> attributes);

    /// <summary>Deletes every item stored under <paramref name="attributes"/>; none is fine.</summary>
    void Clear(IReadOnlyDictionary<string, string> attributes);
}

/// <summary>
/// Keeps the player's key in the desktop keyring (Linux), as one item labelled "Concessionaire's Crime
/// OpenRouter key". The keyring encrypts it with the user's login; nothing is written to the game folder.
/// </summary>
public sealed class SecretServiceKeyStore : IKeyStore
{
    public const string Label = "Concessionaire's Crime OpenRouter key";

    /// <summary>The attribute every item of the game carries; <c>secret-tool search application concessionaires-crime</c> finds them.</summary>
    public const string Application = "concessionaires-crime";

    private readonly ISecretService _service;

    private readonly Dictionary<string, string> _attributes;

    /// <param name="service">The keyring.</param>
    /// <param name="account">Which key: the game uses "openrouter"; tests use their own so a real key is never touched.</param>
    public SecretServiceKeyStore(ISecretService service, string account = "openrouter")
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _attributes = new(StringComparer.Ordinal)
        {
            ["application"] = Application,
            ["account"] = string.IsNullOrWhiteSpace(account) ? throw new ArgumentException("Name the account.", nameof(account)) : account,
        };
    }

    public IReadOnlyDictionary<string, string> Attributes => _attributes;

    public void Save(string key)
    {
        var normalised = ApiKeyStore.Normalise(key);
        try
        {
            _service.Store(Label, _attributes, normalised);
        }
        catch (Exception exception) when (exception is not KeyringException)
        {
            ForgetQuietly();
            throw new KeyringException("The keyring could not store the key.", exception);
        }
        catch (KeyringException)
        {
            ForgetQuietly();
            throw;
        }
    }

    public string? Load()
    {
        try
        {
            return _service.Lookup(_attributes) is { } stored ? ApiKeyStore.Normalise(stored) : null;
        }
        catch (Exception exception) when (exception is KeyringException or FormatException or DllNotFoundException
            or EntryPointNotFoundException or BadImageFormatException)
        {
            return null;
        }
    }

    public void Forget()
    {
        try
        {
            _service.Clear(_attributes);
        }
        catch (Exception exception) when (exception is not KeyringException)
        {
            throw new KeyringException("The keyring could not delete the key.", exception);
        }
    }

    private void ForgetQuietly()
    {
        try
        {
            _service.Clear(_attributes);
        }
        catch (Exception exception) when (exception is KeyringException or DllNotFoundException or EntryPointNotFoundException)
        {
            // Best effort: the store's failure is the one to report.
        }
    }
}
