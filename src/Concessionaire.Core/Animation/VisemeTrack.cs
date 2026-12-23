using System;
using System.Collections.Generic;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Animation;

/// <summary>
/// The mouth over a line estimated from its text, for when there is no recorded voice: the line is cut into syllables,
/// spread over its display time, and each syllable opens the jaw on its vowel and closes it on the consonant before
/// (fully on b, m and p). The vowel shapes the lips: wide for e and i (kasra, yeh), round for o and u (damma, waw).
/// Punctuation is a pause with the mouth shut, and the line ends shut.
/// <para>
/// Latin script counts vowel groups (a silent final e in English and French is not one). Arabic counts the short-vowel
/// marks where the word is vocalised (marks on at least half its letters); other words are estimated from their long
/// vowels and consonant clusters, one implied syllable for each pair of consonants that no long vowel carries. A run of
/// digits, Western or Eastern Arabic, is said as a number: about 1.5 syllables a digit, 2 in Arabic, Spanish and Russian.
/// </para>
/// <para>
/// In Cyrillic every vowel letter is a syllable, and in Spanish two strong vowels are two ("le-er", "dí-a"). A Chinese
/// character is one syllable, with a neutral mouth because its sound is not in its shape.
/// </para>
/// Precomputed at 60 frames a second, so <see cref="At"/> never allocates.
/// </summary>
public sealed class VisemeTrack : IMouthTrack
{
    public const int FrameRate = 60;

    /// <summary>Per-frame smoothing: the share of the gap closed each frame (opening, closing, lip shape).</summary>
    public const float Attack = 0.3f;
    public const float Release = 0.3f;
    public const float ShapeRate = 0.25f;

    private const float LooseConsonant = 0.15f;
    private const float Coda = 0.3f;
    private const float Space = 0.15f;
    private const double OnsetShare = 0.3;
    private const double CodaShare = 0.2;

    /// <summary>The quiet after the last word, in syllables, so the mouth closes inside the line.</summary>
    private const double Tail = 0.5;

    private static readonly MouthShape Neutral = new(0.6f, 0.2f, 0.1f);

    private readonly MouthShape[] _frames;

    private VisemeTrack(MouthShape[] frames, double seconds)
    {
        _frames = frames;
        Seconds = seconds;
    }

    public double Seconds { get; }

    public static VisemeTrack FromText(string text, string locale, double seconds)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(locale);
        if (!(seconds > 0) || double.IsInfinity(seconds))
        {
            return new VisemeTrack([], 0);
        }

        var segments = Segments(text, locale);
        if (!segments.Exists(s => s.Kind == SegmentKind.Syllable))
        {
            return new VisemeTrack([], seconds);
        }

        var total = TotalWeight(segments);
        var count = (int)Math.Ceiling(seconds * FrameRate);
        var frames = new MouthShape[count];
        var index = 0;
        var before = 0.0;
        float open = 0, wide = 0, round = 0;
        for (var f = 0; f < count; f++)
        {
            var units = (f + 0.5) / count * total;
            while (index < segments.Count - 1 && units >= before + segments[index].Weight)
            {
                before += segments[index].Weight;
                index++;
            }

            var segment = segments[index];
            var target = Target(segment, Math.Clamp((units - before) / segment.Weight, 0, 1));
            open += (target.Open - open) * (target.Open > open ? Attack : Release);
            wide += (target.Wide - wide) * ShapeRate;
            round += (target.Round - round) * ShapeRate;
            frames[f] = new MouthShape(Clean(open), Clean(wide), Clean(round));
        }

        frames[^1] = default;
        return new VisemeTrack(frames, seconds);
    }

    /// <summary>Syllables a digit when a number is read out.</summary>
    public const double DigitSyllables = 1.5;
    public const double LongDigitSyllables = 2.0;

    /// <summary>How long the mouth takes to close when a track is cut short.</summary>
    public const double CutFade = 0.2;

    /// <summary>
    /// This track cut at <paramref name="seconds"/> (when shorter than it), keeping its pace: the mouth closes over the
    /// last <see cref="CutFade"/> seconds instead of the line being squeezed into the time.
    /// </summary>
    public VisemeTrack Cut(double seconds)
    {
        if (!(seconds > 0) || seconds >= Seconds || _frames.Length == 0)
        {
            return seconds > 0 ? this : new VisemeTrack([], 0);
        }

        var count = Math.Min(_frames.Length, (int)Math.Ceiling(seconds * FrameRate));
        var frames = new MouthShape[count];
        Array.Copy(_frames, frames, count);
        var fade = Math.Min(count, (int)(CutFade * FrameRate));
        for (var f = count - fade; f < count; f++)
        {
            var k = (float)(count - 1 - f) / fade;
            frames[f] = new MouthShape(frames[f].Open * k, frames[f].Wide * k, frames[f].Round * k);
        }

        frames[^1] = default;
        return new VisemeTrack(frames, seconds);
    }

    /// <summary>How many syllables the text is said in.</summary>
    public static int Syllables(string text, string locale)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(locale);
        var count = 0;
        foreach (var segment in Segments(text, locale))
        {
            count += segment.Kind == SegmentKind.Syllable ? 1 : 0;
        }

        return count;
    }

    /// <summary>When character <paramref name="index"/> is said, in a track of <paramref name="seconds"/>.</summary>
    public static (double Start, double End) CharSpan(string text, string locale, int index, double seconds)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, text.Length);
        var segments = Segments(text, locale);
        var total = TotalWeight(segments);
        var before = 0.0;
        foreach (var segment in segments)
        {
            if (index >= segment.Start && index < segment.End)
            {
                return (seconds * before / total, seconds * (before + segment.Weight) / total);
            }

            before += segment.Weight;
        }

        return (seconds, seconds);
    }

    /// <summary>The line's pauses, in seconds at a syllable a second: a comma 1.2, a full stop 2, a word gap 0.2.</summary>
    internal static double PauseWeight(string text, string locale)
    {
        var pauses = 0.0;
        foreach (var segment in Segments(text, locale))
        {
            pauses += segment.Kind == SegmentKind.Syllable ? 0 : segment.Weight;
        }

        return pauses - Tail;
    }

    public MouthShape At(double t)
    {
        if (_frames.Length == 0 || !(t >= 0) || t >= Seconds)
        {
            return default;
        }

        var position = (t * FrameRate) - 0.5;
        if (position <= 0)
        {
            return _frames[0];
        }

        var i = (int)position;
        if (i >= _frames.Length - 1)
        {
            return _frames[^1];
        }

        var frac = (float)(position - i);
        var a = _frames[i];
        var b = _frames[i + 1];
        return new MouthShape(a.Open + ((b.Open - a.Open) * frac), a.Wide + ((b.Wide - a.Wide) * frac), a.Round + ((b.Round - a.Round) * frac));
    }

    private static float Clean(float value) => value < 1e-3f ? 0f : Math.Min(value, 1f);

    private static double TotalWeight(List<Segment> segments)
    {
        var total = 0.0;
        foreach (var segment in segments)
        {
            total += segment.Weight;
        }

        return total;
    }

    private static MouthShape Target(Segment segment, double phase)
    {
        switch (segment.Kind)
        {
            case SegmentKind.Syllable:
                var vowel = segment.Vowel;
                if (segment.Onset && phase < OnsetShare)
                {
                    return vowel with { Open = segment.Labial ? 0f : LooseConsonant };
                }

                return segment.Coda && phase >= 1 - CodaShare ? vowel with { Open = Coda } : vowel;
            case SegmentKind.Space:
                return new MouthShape(Space, 0f, 0f);
            default:
                return default;
        }
    }

    // ---------------------------------------------------------------- segmentation

    private enum SegmentKind
    {
        Syllable,
        Space,
        Pause,
    }

    private readonly record struct Segment(SegmentKind Kind, int Start, int End, double Weight, MouthShape Vowel = default, bool Onset = false, bool Labial = false, bool Coda = false);

    private enum Sound
    {
        Skip,
        Consonant,
        Vowel,
    }

    private static List<Segment> Segments(string text, string locale)
    {
        var segments = new List<Segment>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsDigit(c))
            {
                var start = i;
                while (i < text.Length && char.IsDigit(text[i]))
                {
                    i++;
                }

                Digits(start, i, locale, segments);
            }
            else if (Han.Is(c))
            {
                segments.Add(new Segment(SegmentKind.Syllable, i, i + 1, 1.0, Neutral, Onset: true, Coda: true));
                i++;
            }
            else if (IsWordChar(text, i))
            {
                var start = i;
                while (i < text.Length && IsWordChar(text, i) && !Han.Is(text[i]))
                {
                    i++;
                }

                Word(text, start, i, locale, segments);
            }
            else if (char.IsWhiteSpace(c))
            {
                var start = i;
                while (i < text.Length && char.IsWhiteSpace(text[i]))
                {
                    i++;
                }

                segments.Add(new Segment(SegmentKind.Space, start, i, 0.2));
            }
            else
            {
                var weight = c switch
                {
                    // A doubled mark, as Chinese writes them (…… and ——), is one pause.
                    '…' or '—' when i > 0 && text[i - 1] == c => 0.0,
                    '.' or '!' or '?' or '؟' or '…' or '。' or '！' or '？' => 2.0,
                    ',' or '،' or ';' or '؛' or ':' or '—' or '–' or '，' or '、' or '；' or '：' => 1.2,

                    // Spanish opening marks are not heard.
                    '¿' or '¡' => 0.0,
                    _ => 0.3,
                };
                segments.Add(new Segment(SegmentKind.Pause, i, i + 1, weight));
                i++;
            }
        }

        segments.Add(new Segment(SegmentKind.Pause, text.Length, text.Length, Tail));
        return segments;
    }

    private static bool IsWordChar(string text, int i)
    {
        var c = text[i];
        if (char.IsLetter(c) || IsArabicMark(c) || c == 'ـ' || IsAccent(c))
        {
            return true;
        }

        // An apostrophe between letters belongs to the word: "Year's", "l'heure".
        return c is '\'' or '’' && i > 0 && i < text.Length - 1 && char.IsLetter(text[i - 1]) && char.IsLetter(text[i + 1]);
    }

    /// <summary>An accent written apart from its letter, such as the stress mark in "замо́к".</summary>
    private static bool IsAccent(char c) => c is >= '\u0300' and <= '\u036F';

    private static bool IsCyrillic(char c) => c is >= '\u0400' and <= '\u04FF';

    private static bool IsSpanish(string locale) => locale.StartsWith("es", StringComparison.Ordinal);

    private static bool IsArabicMark(char c) => c is >= 'ً' and <= 'ْ' or 'ٰ';

    private static bool IsArabicLetter(char c) => c is >= 'ء' and <= 'ي';

    /// <summary>A number read out: its digits share the syllables it takes to say.</summary>
    private static void Digits(int start, int end, string locale, List<Segment> segments)
    {
        var digits = end - start;
        var isLong = IsSpanish(locale) || locale.StartsWith("ar", StringComparison.Ordinal) || locale.StartsWith("ru", StringComparison.Ordinal);
        var per = isLong ? LongDigitSyllables : DigitSyllables;
        var count = (int)Math.Ceiling(digits * per);
        for (var s = 0; s < count; s++)
        {
            var from = start + (digits * s / count);
            var to = start + (digits * (s + 1) / count);
            segments.Add(new Segment(SegmentKind.Syllable, from, to, 1.0, Neutral, Onset: true, Coda: true));
        }
    }

    /// <summary>Cuts one word into syllables: each vowel nucleus takes the consonants before it, and one after it when two or more stand between.</summary>
    private static void Word(string text, int start, int end, string locale, List<Segment> segments)
    {
        var length = end - start;
        if (length == 1 && IsCyrillic(text[start]) && CyrillicVowel(char.ToLowerInvariant(text[start])) is null)
        {
            // "в", "к" and "с" have no syllable of their own: they lean on the next word.
            segments.Add(new Segment(SegmentKind.Space, start, end, 0.2));
            return;
        }

        var sounds = new Sound[length];
        var shapes = new MouthShape[length];
        var arabic = false;
        var letters = 0;
        var marks = 0;
        for (var k = start; k < end; k++)
        {
            arabic |= IsArabicLetter(text[k]);
            letters += IsArabicLetter(text[k]) ? 1 : 0;
            marks += IsArabicMark(text[k]) ? 1 : 0;
        }

        // Vocalised only when the marks are written through the word: a lone fatha on a long word is a reading hint.
        var vocalised = arabic && marks * 2 >= letters;

        if (arabic)
        {
            ClassifyArabic(text, start, end, vocalised, sounds, shapes);
        }
        else
        {
            ClassifyLatin(text, start, end, locale, sounds, shapes);
        }

        // Nuclei: runs of vowels (skips inside a run do not break it).
        var nuclei = new List<(int First, int Last)>();
        for (var k = 0; k < length; k++)
        {
            if (sounds[k] != Sound.Vowel)
            {
                continue;
            }

            if (nuclei.Count > 0 && Only(sounds, nuclei[^1].Last + 1, k, Sound.Skip)
                && !Apart(text[start + nuclei[^1].Last], text[start + k], locale))
            {
                nuclei[^1] = (nuclei[^1].First, k);
            }
            else
            {
                nuclei.Add((k, k));
            }
        }

        var implied = arabic && !vocalised;
        if (nuclei.Count == 0)
        {
            var consonants = Count(sounds, 0, length, Sound.Consonant);
            if (consonants == 0)
            {
                return;
            }

            // A word with no vowel to see: "Mr", "hmm", an unvocalised كل; Arabic gets one implied vowel a pair.
            Implied(text, start, sounds, 0, length, implied ? (consonants + 1) / 2 : 1, segments);
            return;
        }

        var cursor = 0;
        for (var n = 0; n < nuclei.Count; n++)
        {
            var (first, last) = nuclei[n];
            var next = n + 1 < nuclei.Count ? nuclei[n + 1].First : length;
            var between = Count(sounds, last + 1, next, Sound.Consonant);
            var final = n + 1 == nuclei.Count;

            // Consonants this syllable keeps as its coda: all at the word's end, else one when two or more stand between.
            int codaEnd;
            if (final)
            {
                codaEnd = length;
                if (implied && between > 1)
                {
                    // ...unless an unvocalised cluster at the end hides syllables of its own.
                    codaEnd = AfterConsonants(sounds, last + 1, 1);
                }
            }
            else
            {
                codaEnd = between >= 2 ? AfterConsonants(sounds, last + 1, 1) : last + 1;
            }

            if (n == 0 && implied)
            {
                // Unvocalised: consonants before the first long vowel beyond its onset are syllables of their own.
                var lead = Count(sounds, 0, first, Sound.Consonant);
                if (lead > 1)
                {
                    var onsetAt = BeforeConsonants(sounds, first, 1);
                    Implied(text, start, sounds, 0, onsetAt, (lead - 1 + 1) / 2, segments);
                    cursor = onsetAt;
                }
            }

            var onset = Count(sounds, cursor, first, Sound.Consonant) > 0;
            var labial = onset && IsLabial(text[start + FirstOf(sounds, cursor, first, Sound.Consonant)]);
            var coda = Count(sounds, last + 1, codaEnd, Sound.Consonant) > 0;
            segments.Add(new Segment(SegmentKind.Syllable, start + cursor, start + codaEnd, 1.0, shapes[first], onset, labial, coda));
            cursor = codaEnd;

            if (implied)
            {
                // Unvocalised consonants between this vowel and the next (or the end) beyond coda and onset.
                var stop = final ? length : BeforeConsonants(sounds, next, 1);
                var spare = Count(sounds, cursor, stop, Sound.Consonant);
                if (spare > 0)
                {
                    Implied(text, start, sounds, cursor, stop, (spare + 1) / 2, segments);
                    cursor = stop;
                }
            }
        }
    }

    /// <summary>Whether two vowels side by side are two syllables: always in Cyrillic, and in Spanish when both are strong or one is í or ú.</summary>
    private static bool Apart(char first, char second, string locale)
    {
        if (IsCyrillic(second))
        {
            return true;
        }

        var (a, b) = (char.ToLowerInvariant(first), char.ToLowerInvariant(second));
        return IsSpanish(locale) && (IsStrong(a) || IsStrong(b))
            && ((IsStrong(a) && IsStrong(b)) || a is 'í' or 'ú' || b is 'í' or 'ú');
    }

    private static bool IsStrong(char c) => c is 'a' or 'á' or 'e' or 'é' or 'o' or 'ó';

    /// <summary>Syllables with an unwritten vowel, sharing the consonants in [from, to) between them.</summary>
    private static void Implied(string text, int start, Sound[] sounds, int from, int to, int count, List<Segment> segments)
    {
        var consonants = Count(sounds, from, to, Sound.Consonant);
        var at = from;
        for (var s = 0; s < count; s++)
        {
            var take = (consonants * (s + 1) / count) - (consonants * s / count);
            var stop = s == count - 1 ? to : AfterConsonants(sounds, at, take);
            var first = FirstOf(sounds, at, stop, Sound.Consonant);
            var labial = first >= 0 && IsLabial(text[start + first]);
            segments.Add(new Segment(SegmentKind.Syllable, start + at, start + stop, 1.0, Neutral, Onset: first >= 0, Labial: labial, Coda: take > 1));
            at = stop;
        }
    }

    private static void ClassifyLatin(string text, int start, int end, string locale, Sound[] sounds, MouthShape[] shapes)
    {
        for (var k = start; k < end; k++)
        {
            var c = char.ToLowerInvariant(text[k]);
            var j = k - start;
            if (!char.IsLetterOrDigit(c))
            {
                sounds[j] = Sound.Skip;
                continue;
            }

            // The u of "que" and "guerra" is silent.
            if (c == 'u' && IsSpanish(locale) && k > start && k + 1 < end
                && char.ToLowerInvariant(text[k - 1]) is 'q' or 'g' && char.ToLowerInvariant(text[k + 1]) is 'e' or 'é' or 'i' or 'í')
            {
                sounds[j] = Sound.Skip;
                continue;
            }

            // The Cyrillic hard and soft signs are not said.
            if (c is 'ь' or 'ъ')
            {
                sounds[j] = Sound.Skip;
                continue;
            }

            var shape = LatinVowel(c) ?? CyrillicVowel(c);
            // y before a vowel is a consonant ("year"), elsewhere a vowel ("rhythm", "my").
            if (c == 'y' && k + 1 < end && LatinVowel(char.ToLowerInvariant(text[k + 1])) is not null && char.ToLowerInvariant(text[k + 1]) != 'y')
            {
                shape = null;
            }

            sounds[j] = shape is null ? Sound.Consonant : Sound.Vowel;
            shapes[j] = shape ?? default;
        }

        // A silent final e (English and French): "Eve", "madame", "names"; never the word's only vowel ("the").
        if (locale.StartsWith("en", StringComparison.Ordinal) || locale.StartsWith("fr", StringComparison.Ordinal))
        {
            var last = end - start - 1;
            if (last >= 0 && char.ToLowerInvariant(text[end - 1]) == 's')
            {
                last--;
            }

            if (last >= 2 && char.ToLowerInvariant(text[start + last]) == 'e' && sounds[last - 1] == Sound.Consonant
                && Count(sounds, 0, last - 1, Sound.Vowel) > 0)
            {
                sounds[last] = Sound.Consonant;
            }
        }
    }

    private static MouthShape? LatinVowel(char c) =>
        c switch
        {
            'a' or 'à' or 'â' or 'á' or 'ä' => new MouthShape(1.0f, 0.25f, 0f),
            'e' or 'é' or 'è' or 'ê' or 'ë' => new MouthShape(0.7f, 0.6f, 0f),
            'i' or 'î' or 'ï' or 'í' or 'y' => new MouthShape(0.5f, 0.9f, 0f),
            'o' or 'ô' or 'ó' or 'ö' => new MouthShape(0.8f, 0f, 0.8f),
            'u' or 'ù' or 'û' or 'ú' or 'ü' => new MouthShape(0.5f, 0f, 0.9f),
            _ => null,
        };

    private static MouthShape? CyrillicVowel(char c) =>
        c switch
        {
            'а' or 'я' => new MouthShape(1.0f, 0.25f, 0f),
            'е' or 'э' or 'є' => new MouthShape(0.7f, 0.6f, 0f),
            'и' or 'ы' or 'і' or 'ї' => new MouthShape(0.5f, 0.9f, 0f),
            'о' or 'ё' => new MouthShape(0.8f, 0f, 0.8f),
            'у' or 'ю' => new MouthShape(0.5f, 0f, 0.9f),
            _ => null,
        };

    private static void ClassifyArabic(string text, int start, int end, bool vocalised, Sound[] sounds, MouthShape[] shapes)
    {
        var open = new MouthShape(1.0f, 0.25f, 0f);
        var round = new MouthShape(0.5f, 0f, 0.9f);
        var wide = new MouthShape(0.5f, 0.9f, 0f);
        for (var k = start; k < end; k++)
        {
            var c = text[k];
            var j = k - start;
            var previous = PreviousSound(sounds, j);
            sounds[j] = Sound.Consonant;
            if (vocalised)
            {
                switch (c)
                {
                    case 'َ' or 'ً' or 'ٰ':
                        (sounds[j], shapes[j]) = (Sound.Vowel, open);
                        break;
                    case 'ُ' or 'ٌ':
                        (sounds[j], shapes[j]) = (Sound.Vowel, round);
                        break;
                    case 'ِ' or 'ٍ':
                        (sounds[j], shapes[j]) = (Sound.Vowel, wide);
                        break;
                    case 'ّ' or 'ْ' or 'ـ':
                        sounds[j] = Sound.Skip;
                        break;
                    case 'ا' or 'ى' or 'و' or 'ي' when previous == Sound.Vowel:
                        // The long vowel after its mark lengthens it: one syllable.
                        sounds[j] = Sound.Skip;
                        break;
                    case 'آ':
                        (sounds[j], shapes[j]) = (Sound.Vowel, open);
                        break;
                    case 'ا' or 'أ' or 'إ' when j == 0 && (k + 1 >= end || !IsArabicMark(text[k + 1])):
                        (sounds[j], shapes[j]) = (Sound.Vowel, c == 'إ' ? wide : open);
                        break;
                }

                continue;
            }

            switch (c)
            {
                case 'ا' or 'آ' or 'ى':
                    (sounds[j], shapes[j]) = (Sound.Vowel, open);
                    break;
                case 'أ' or 'إ' when j == 0:
                    (sounds[j], shapes[j]) = (Sound.Vowel, c == 'إ' ? wide : open);
                    break;
                case 'و' or 'ي' when previous == Sound.Consonant && !(k + 1 < end && text[k + 1] == 'ا'):
                    (sounds[j], shapes[j]) = (Sound.Vowel, c == 'و' ? round : wide);
                    break;
                case 'ـ':
                    sounds[j] = Sound.Skip;
                    break;
                default:
                    if (IsArabicMark(c))
                    {
                        sounds[j] = Sound.Skip;
                    }

                    break;
            }
        }
    }

    private static Sound PreviousSound(Sound[] sounds, int j)
    {
        for (var k = j - 1; k >= 0; k--)
        {
            if (sounds[k] != Sound.Skip)
            {
                return sounds[k];
            }
        }

        return Sound.Skip;
    }

    private static bool IsLabial(char c) => char.ToLowerInvariant(c) is 'b' or 'm' or 'p' or 'ب' or 'م' or 'б' or 'м' or 'п';

    private static bool Only(Sound[] sounds, int from, int to, Sound kind)
    {
        for (var k = from; k < to; k++)
        {
            if (sounds[k] != kind)
            {
                return false;
            }
        }

        return true;
    }

    private static int Count(Sound[] sounds, int from, int to, Sound kind)
    {
        var count = 0;
        for (var k = Math.Max(0, from); k < to; k++)
        {
            count += sounds[k] == kind ? 1 : 0;
        }

        return count;
    }

    private static int FirstOf(Sound[] sounds, int from, int to, Sound kind)
    {
        for (var k = from; k < to; k++)
        {
            if (sounds[k] == kind)
            {
                return k;
            }
        }

        return -1;
    }

    /// <summary>The index just after the <paramref name="take"/>-th consonant from <paramref name="from"/>.</summary>
    private static int AfterConsonants(Sound[] sounds, int from, int take)
    {
        var k = from;
        while (k < sounds.Length && take > 0)
        {
            take -= sounds[k] == Sound.Consonant ? 1 : 0;
            k++;
        }

        return k;
    }

    /// <summary>The index of the <paramref name="take"/>-th consonant counting back from <paramref name="before"/>.</summary>
    private static int BeforeConsonants(Sound[] sounds, int before, int take)
    {
        var k = before;
        while (k > 0 && take > 0)
        {
            k--;
            take -= sounds[k] == Sound.Consonant ? 1 : 0;
        }

        return k;
    }
}
