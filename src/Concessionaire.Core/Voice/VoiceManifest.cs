using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Concessionaire.Core.Voice;

/// <summary>A fixed line to voice: its translation key, cast speaker, locale and text in that locale.</summary>
public sealed record VoiceLine(string LineId, string SpeakerId, string Locale, string Text);

/// <summary>
/// A rendered clip. <paramref name="File"/> is relative to <c>game/audio/voice/</c>. The voice fields record what rendered it,
/// so a recast (including a rate, pitch or style change) makes the clip stale. A clip with <paramref name="EveryLocale"/> is
/// heard in every language that has no clip of its own, under that language's captions.
/// </summary>
public sealed record VoiceClip(
    string LineId,
    string Locale,
    string File,
    string TextHash,
    double Seconds,
    string Provider,
    string VoiceName,
    double Rate = 1.0,
    double PitchSemitones = 0,
    string? Style = null,
    bool EveryLocale = false)
{
    public bool IsRenderedWith(VoiceSpec voice) =>
        string.Equals(Provider, voice.Provider, StringComparison.OrdinalIgnoreCase)
        && string.Equals(VoiceName, voice.VoiceName, StringComparison.Ordinal)
        && Rate.Equals(voice.Rate)
        && PitchSemitones.Equals(voice.PitchSemitones)
        && string.Equals(Style, voice.Style, StringComparison.Ordinal);
}

/// <summary>Every rendered clip, stored as <c>game/audio/voice/manifest.json</c>: <c>{"version": 1, "clips": [...]}</c>.</summary>
public sealed class VoiceManifest
{
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    private readonly Dictionary<(string LineId, string Locale), VoiceClip> _clips = [];

    /// <summary>Every clip, ordered by locale then line ID, so the serialised file diffs cleanly.</summary>
    public IReadOnlyList<VoiceClip> Clips =>
        [.. _clips.Values.OrderBy(c => c.Locale, StringComparer.Ordinal).ThenBy(c => c.LineId, StringComparer.Ordinal)];

    public static VoiceManifest Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        Root? root;
        try
        {
            root = JsonSerializer.Deserialize<Root>(json, Options);
        }
        catch (JsonException exception)
        {
            throw new FormatException($"The voice manifest is not valid: {exception.Message}", exception);
        }

        if (root is not null && root.Version > CurrentVersion)
        {
            throw new FormatException($"The voice manifest is version {root.Version}; this build reads up to version {CurrentVersion}.");
        }

        var manifest = new VoiceManifest();
        foreach (var clip in root?.Clips ?? [])
        {
            if (clip is null || string.IsNullOrWhiteSpace(clip.LineId) || string.IsNullOrWhiteSpace(clip.Locale))
            {
                throw new FormatException("A voice manifest clip has no lineId or locale.");
            }

            manifest.Put(clip);
        }

        return manifest;
    }

    public string Serialize() => JsonSerializer.Serialize(new Root(CurrentVersion, [.. Clips]), Options);

    public VoiceClip? Find(string lineId, string locale) =>
        _clips.TryGetValue((lineId, locale), out var clip) ? clip : null;

    /// <summary>The clip to play for a line in a locale: that locale's own, else one that is heard in every language.</summary>
    public VoiceClip? Heard(string lineId, string locale) =>
        Find(lineId, locale) ?? Clips.FirstOrDefault(c => c.EveryLocale && string.Equals(c.LineId, lineId, StringComparison.Ordinal));

    /// <summary>Adds the clip, replacing any clip for the same line and locale.</summary>
    public void Put(VoiceClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        _clips[(clip.LineId, clip.Locale)] = clip;
    }

    /// <summary>
    /// The lines to (re-)render: those with no clip, a clip of different text, or a clip rendered with a voice other than
    /// the cast's current one. A line whose speaker has no voice in the cast counts as stale only when its clip is missing.
    /// </summary>
    public IReadOnlyList<VoiceLine> Stale(IEnumerable<VoiceLine> lines, VoiceCast cast)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(cast);
        var stale = new List<VoiceLine>();
        foreach (var line in lines)
        {
            var clip = Find(line.LineId, line.Locale);
            var voice = cast.Find(line.SpeakerId, line.Locale);
            if (clip is null
                || !string.Equals(clip.TextHash, TextHash.Of(line.Text), StringComparison.Ordinal)
                || (voice is not null && !clip.IsRenderedWith(voice)))
            {
                stale.Add(line);
            }
        }

        return stale;
    }

    private sealed record Root(int Version, List<VoiceClip?>? Clips);
}
