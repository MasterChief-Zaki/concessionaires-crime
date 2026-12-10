using System;
using System.Security.Cryptography;
using System.Text;

namespace Concessionaire.Core.Voice;

/// <summary>A short, stable fingerprint of a line's text, so a re-worded line is re-rendered.</summary>
public static class TextHash
{
    /// <summary>NFC-normalised UTF-8, SHA-256, the first 16 lowercase hex characters.</summary>
    public static string Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text.Normalize(NormalizationForm.FormC)));
        return Convert.ToHexString(bytes, 0, 8).ToLowerInvariant();
    }
}
