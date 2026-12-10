using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Concessionaire.Core.Voice;

/// <summary>
/// One voice: the provider that renders it, the provider's voice name and its prosody.
/// </summary>
/// <param name="Provider">Speech provider ID, e.g. <c>azure</c> or <c>piper</c>; the adapter is chosen by configuration.</param>
/// <param name="VoiceName">The provider's voice name, e.g. <c>ar-EG-ShakirNeural</c>.</param>
/// <param name="Rate">Speaking rate; 1.0 is the voice's normal speed.</param>
/// <param name="PitchSemitones">Pitch shift in semitones; 0 is the voice's normal pitch.</param>
/// <param name="Style">Optional provider speaking style, e.g. an Azure <c>express-as</c> style.</param>
public sealed record VoiceSpec(string Provider, string VoiceName, double Rate = 1.0, double PitchSemitones = 0, string? Style = null);

/// <summary>Who speaks with which voice: speaker ID to locale to voice. The locale <c>*</c> is the speaker's fallback.</summary>
public sealed record VoiceCast(IReadOnlyDictionary<string, IReadOnlyDictionary<string, VoiceSpec>> BySpeaker)
{
    public const string AnyLocale = "*";

    /// <summary>The speaker's voice in the locale, else their <c>*</c> voice, else null.</summary>
    public VoiceSpec? Find(string speakerId, string locale)
    {
        ArgumentNullException.ThrowIfNull(speakerId);
        ArgumentNullException.ThrowIfNull(locale);
        if (!BySpeaker.TryGetValue(speakerId, out var byLocale) || byLocale is null)
        {
            return null;
        }

        return byLocale.TryGetValue(locale, out var voice) || byLocale.TryGetValue(AnyLocale, out voice) ? voice : null;
    }
}

/// <summary>
/// Reads <c>game/content/voice/cast.json</c>:
/// <c>{"provisional": true, "speakers": {"gamal": {"en_GB": {"provider", "voiceName", "rate"?, "pitchSemitones"?, "style"?}}},
/// "speakerMap": {"agent:A": "gamal", "filler:*": "filler_m"}}</c>.
/// </summary>
public static class VoiceCastJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static VoiceCast Parse(string json)
    {
        var root = Read(json);
        if (root.Speakers is null)
        {
            throw new FormatException("The voice cast has no speakers.");
        }

        var bySpeaker = new Dictionary<string, IReadOnlyDictionary<string, VoiceSpec>>(StringComparer.Ordinal);
        foreach (var (speaker, byLocale) in root.Speakers)
        {
            var voices = new Dictionary<string, VoiceSpec>(StringComparer.Ordinal);
            foreach (var (locale, model) in byLocale ?? [])
            {
                if (model is null)
                {
                    throw new FormatException($"The voice for '{speaker}' in '{locale}' is null.");
                }

                voices[locale] = new VoiceSpec(model.Provider ?? string.Empty, model.VoiceName ?? string.Empty, model.Rate ?? 1.0, model.PitchSemitones ?? 0, model.Style);
            }

            bySpeaker[speaker] = voices;
        }

        return new VoiceCast(bySpeaker);
    }

    /// <summary>
    /// Content speaker IDs (prologue <c>agent:A</c>, <c>static:S3</c>, <c>scripted:*</c>, <c>filler:*</c>) to cast speaker IDs.
    /// A key ending in <c>*</c> matches every ID with that prefix.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ParseSpeakerMap(string json) =>
        Read(json).SpeakerMap ?? new Dictionary<string, string>();

    /// <summary>True while the casting awaits the user's decision.</summary>
    public static bool IsProvisional(string json) => Read(json).Provisional;

    private static Root Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return JsonSerializer.Deserialize<Root>(json, Options) ?? throw new FormatException("The voice cast is empty.");
        }
        catch (JsonException exception)
        {
            throw new FormatException($"The voice cast is not valid: {exception.Message}", exception);
        }
    }

    private sealed record Root(bool Provisional, Dictionary<string, Dictionary<string, VoiceModel?>?>? Speakers, Dictionary<string, string>? SpeakerMap);

    private sealed record VoiceModel(string? Provider, string? VoiceName, double? Rate, double? PitchSemitones, string? Style);
}

public static class VoiceCastValidator
{
    public const double MinRate = 0.5;
    public const double MaxRate = 2.0;
    public const double MaxPitchSemitones = 12;

    /// <summary>Every problem: a speaker or locale with no voice, an empty provider or voice name, or prosody out of range.</summary>
    public static IReadOnlyList<string> Validate(VoiceCast cast, IEnumerable<string> speakerIds, IEnumerable<string> locales)
    {
        ArgumentNullException.ThrowIfNull(cast);
        ArgumentNullException.ThrowIfNull(speakerIds);
        ArgumentNullException.ThrowIfNull(locales);
        var localeList = locales.ToList();
        var problems = new List<string>();
        foreach (var speaker in speakerIds.Distinct(StringComparer.Ordinal))
        {
            if (!cast.BySpeaker.ContainsKey(speaker))
            {
                problems.Add($"Speaker '{speaker}' has no voices.");
                continue;
            }

            foreach (var locale in localeList.Where(locale => cast.Find(speaker, locale) is null))
            {
                problems.Add($"Speaker '{speaker}' has no voice for {locale}.");
            }
        }

        foreach (var (speaker, byLocale) in cast.BySpeaker)
        {
            foreach (var (locale, voice) in byLocale)
            {
                var where = $"Voice of '{speaker}' in '{locale}'";
                if (string.IsNullOrWhiteSpace(voice.Provider))
                {
                    problems.Add($"{where} has no provider.");
                }

                if (string.IsNullOrWhiteSpace(voice.VoiceName))
                {
                    problems.Add($"{where} has no voiceName.");
                }

                if (!(voice.Rate >= MinRate && voice.Rate <= MaxRate))
                {
                    problems.Add($"{where} has rate {voice.Rate}, outside {MinRate}..{MaxRate}.");
                }

                if (!(Math.Abs(voice.PitchSemitones) <= MaxPitchSemitones))
                {
                    problems.Add($"{where} has pitchSemitones {voice.PitchSemitones}, outside ±{MaxPitchSemitones}.");
                }
            }
        }

        return problems;
    }
}
