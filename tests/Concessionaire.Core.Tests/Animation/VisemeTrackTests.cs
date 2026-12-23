using System;
using Concessionaire.Core.Animation;
using Xunit;

namespace Concessionaire.Core.Tests.Animation;

public class VisemeTrackTests
{
    /// <summary>How many times the mouth opens past half and closes again below a quarter.</summary>
    private static int Openings(IMouthTrack track)
    {
        var count = 0;
        var open = false;
        for (var t = 0.0; t < track.Seconds; t += 1.0 / 240)
        {
            var o = track.At(t).Open;
            if (!open && o > 0.5f)
            {
                open = true;
                count++;
            }
            else if (open && o < 0.25f)
            {
                open = false;
            }
        }

        return count;
    }

    private static MouthShape Peak(IMouthTrack track)
    {
        var best = default(MouthShape);
        for (var t = 0.0; t < track.Seconds; t += 1.0 / 240)
        {
            var s = track.At(t);
            if (s.Open > best.Open)
            {
                best = s;
            }
        }

        return best;
    }

    [Fact]
    public void Visemes_open_once_per_syllable_in_English()
    {
        // "Ba-na-na" has three syllables, each opening and closing on a consonant.
        var track = VisemeTrack.FromText("Banana", "en_GB", 1.2);

        Assert.Equal(3, VisemeTrack.Syllables("Banana", "en_GB"));
        Assert.Equal(3, Openings(track));
    }

    [Fact]
    public void Visemes_count_Arabic_vowel_marks()
    {
        // كَتَبَ: three short vowels, three syllables.
        Assert.Equal(3, VisemeTrack.Syllables("كَتَبَ", "ar_EG"));
        // مَدْرَسَة: ma-dra-sa(h); the sukun is not a vowel.
        Assert.Equal(3, VisemeTrack.Syllables("مَدْرَسَة", "ar_EG"));
    }

    [Fact]
    public void Visemes_estimate_unvocalised_Arabic_from_consonants()
    {
        // كتب (k-t-b) reads as about two syllables; كتاب (ki-taab) as two with a long vowel.
        Assert.Equal(2, VisemeTrack.Syllables("كتب", "ar_EG"));
        Assert.Equal(2, VisemeTrack.Syllables("كتاب", "ar_EG"));
        var track = VisemeTrack.FromText("كل حاجة، يا شيري؟ تاني", "ar_EG", 3.0);
        Assert.True(Openings(track) >= 5, $"only {Openings(track)} openings");
    }

    [Fact]
    public void Visemes_round_for_o_and_damma_wide_for_i_and_kasra()
    {
        var o = Peak(VisemeTrack.FromText("oo", "en_GB", 0.6));
        var i = Peak(VisemeTrack.FromText("ee", "en_GB", 0.6));
        Assert.True(o.Round > 0.5f && o.Wide < 0.2f, $"o: {o}");
        Assert.True(i.Wide > 0.5f && i.Round < 0.2f, $"i: {i}");

        var damma = Peak(VisemeTrack.FromText("بُ", "ar_EG", 0.6));
        var kasra = Peak(VisemeTrack.FromText("بِ", "ar_EG", 0.6));
        Assert.True(damma.Round > 0.5f, $"damma: {damma}");
        Assert.True(kasra.Wide > 0.5f, $"kasra: {kasra}");
    }

    [Fact]
    public void Visemes_close_at_punctuation_and_end()
    {
        const double Seconds = 3.0;
        const string Text = "Bonsoir. Bonsoir, madame.";
        var track = VisemeTrack.FromText(Text, "fr", Seconds);
        var stop = Text.IndexOf('.', StringComparison.Ordinal);
        var (start, end) = VisemeTrack.CharSpan(Text, "fr", stop, Seconds);
        var closest = 1f;
        for (var t = start; t <= end; t += 0.005)
        {
            closest = Math.Min(closest, track.At(t).Open);
        }

        Assert.True(closest < 0.1f, $"mouth stays at {closest:0.00} over the full stop");
        Assert.Equal(0f, track.At(Seconds - 0.001).Open, 2);
        Assert.Equal(default, track.At(Seconds));
        Assert.Equal(default, track.At(-0.5));
    }

    [Fact]
    public void Visemes_never_jump_more_than_a_frame_step()
    {
        var track = VisemeTrack.FromText("Rain on New Year's Eve, and the whole of Zamalek dancing.", "en_GB", 4.0);
        var last = track.At(0);
        for (var t = 1.0 / 60; t < track.Seconds; t += 1.0 / 60)
        {
            var s = track.At(t);
            Assert.True(Math.Abs(s.Open - last.Open) < 0.35f, $"open jumps {last.Open:0.00} -> {s.Open:0.00} at {t:0.00}");
            Assert.True(Math.Abs(s.Wide - last.Wide) < 0.35f && Math.Abs(s.Round - last.Round) < 0.35f);
            Assert.InRange(s.Open, 0f, 1f);
            last = s;
        }
    }

    [Fact]
    public void Visemes_of_empty_text_are_shut()
    {
        Assert.Equal(default, VisemeTrack.FromText(string.Empty, "en_GB", 2).At(1));
        Assert.Equal(default, VisemeTrack.FromText("...", "en_GB", 2).At(1));
        Assert.Equal(0.0, VisemeTrack.FromText("Hello", "en_GB", 0).Seconds);
    }

    [Fact]
    public void Visemes_count_digits_as_spoken_numbers()
    {
        Assert.True(VisemeTrack.Syllables("1922", "en_GB") >= 4, $"{VisemeTrack.Syllables("1922", "en_GB")}");
        Assert.True(VisemeTrack.Syllables("١٩٢٢", "ar_EG") >= 4, $"{VisemeTrack.Syllables("١٩٢٢", "ar_EG")}");
        Assert.True(VisemeTrack.Syllables("1922", "ar_EG") > VisemeTrack.Syllables("1922", "en_GB"));
        Assert.True(Openings(VisemeTrack.FromText("1922", "en_GB", 1.5)) >= 4);
    }

    [Fact]
    public void Visemes_close_at_Arabic_punctuation()
    {
        const double Seconds = 3.0;
        const string Text = "أيوه، طبعًا؟ كنت هنا";
        var track = VisemeTrack.FromText(Text, "ar_EG", Seconds);
        foreach (var mark in new[] { '،', '؟' })
        {
            var (start, end) = VisemeTrack.CharSpan(Text, "ar_EG", Text.IndexOf(mark, StringComparison.Ordinal), Seconds);
            var closest = 1f;
            for (var t = start; t <= end; t += 0.005)
            {
                closest = Math.Min(closest, track.At(t).Open);
            }

            Assert.True(closest < 0.15f, $"mouth stays at {closest:0.00} over {mark}");
        }
    }

    [Theory]
    [InlineData("es", "Día", 2)]
    [InlineData("es", "leer", 2)]
    [InlineData("es", "tiene", 2)]
    [InlineData("es", "guerra", 2)]
    [InlineData("es", "¿Quién? ¡Aquí!", 3)]
    [InlineData("es", "PINGÜINO", 3)]
    [InlineData("ru", "моя", 2)]
    [InlineData("ru", "поэтому", 4)]
    [InlineData("ru", "Здравствуйте", 3)]
    [InlineData("ru", "замо\u0301к", 2)]
    [InlineData("ru", "в доме", 2)]
    [InlineData("ru", "дверь", 1)]
    [InlineData("zh_CN", "晚上好，先生。", 5)]
    [InlineData("zh_CN", "看AI机器", 4)]
    public void Visemes_count_Spanish_Russian_and_Chinese_syllables(string locale, string text, int expected) =>
        Assert.Equal(expected, VisemeTrack.Syllables(text, locale));

    [Fact]
    public void Visemes_shape_Cyrillic_and_accented_vowels()
    {
        Assert.True(Peak(VisemeTrack.FromText("ую", "ru", 0.6)).Round > 0.5f);
        Assert.True(Peak(VisemeTrack.FromText("ии", "ru", 0.6)).Wide > 0.5f);
        Assert.True(Peak(VisemeTrack.FromText("ú", "es", 0.6)).Round > 0.5f);
    }

    [Fact]
    public void Visemes_shut_on_Cyrillic_labials_and_open_once_a_syllable()
    {
        Assert.Equal(3, Openings(VisemeTrack.FromText("бабама", "ru", 1.2)));

        // The lips meet for the м of мама's second syllable, but not for the н of нана's.
        Assert.True(Lowest("мама", 'м') < Lowest("нана", 'н'));

        static float Lowest(string word, char consonant)
        {
            var track = VisemeTrack.FromText(word, "ru", 1.2);
            var (start, end) = VisemeTrack.CharSpan(word, "ru", word.LastIndexOf(consonant), 1.2);
            var low = 1f;
            for (var t = start; t <= end; t += 0.005)
            {
                low = Math.Min(low, track.At(t).Open);
            }

            return low;
        }
    }

    [Fact]
    public void Visemes_open_once_per_Chinese_character_and_pause_at_full_width_marks()
    {
        const string Text = "晚上好，先生。请进！是谁？";
        const double Seconds = 5.0;
        var track = VisemeTrack.FromText(Text, "zh_CN", Seconds);

        foreach (var mark in new[] { '，', '。', '！' })
        {
            var (start, end) = VisemeTrack.CharSpan(Text, "zh_CN", Text.IndexOf(mark, StringComparison.Ordinal), Seconds);
            Assert.True(track.At(end - 0.02).Open < 0.15f, $"mouth open at {mark}");
            Assert.True(end - start > 0.2);
        }

        Assert.Equal(3, Openings(VisemeTrack.FromText("请进来", "zh_CN", 1.2)));
    }

    [Fact]
    public void Doubled_marks_are_one_pause_and_opening_marks_none()
    {
        Assert.Equal(VisemeTrack.PauseWeight("好…", "zh_CN"), VisemeTrack.PauseWeight("好……", "zh_CN"), 6);
        Assert.Equal(VisemeTrack.PauseWeight("好—好", "zh_CN"), VisemeTrack.PauseWeight("好——好", "zh_CN"), 6);
        Assert.Equal(VisemeTrack.PauseWeight("Quién?", "es"), VisemeTrack.PauseWeight("¿Quién?", "es"), 6);
        Assert.True(VisemeTrack.FromText("¿Quién?", "es", 1).At(0.3).Open > 0f);
    }

    [Fact]
    public void Visemes_add_up_across_mixed_script()
    {
        var latin = VisemeTrack.Syllables("Mister Sabri", "ar_EG");
        var arabic = VisemeTrack.Syllables("قال كتاب", "ar_EG");

        Assert.Equal(latin + arabic, VisemeTrack.Syllables("Mister Sabri قال كتاب", "ar_EG"));
        Assert.Equal(4, latin);
    }

    [Fact]
    public void Visemes_treat_a_single_mark_as_unvocalised()
    {
        // One fatha on three letters is not a vocalised word: كَتب is estimated like كتب, not read as one syllable.
        Assert.Equal(VisemeTrack.Syllables("كتب", "ar_EG"), VisemeTrack.Syllables("كَتب", "ar_EG"));
        // Marks on most letters still count as written: مَدْرَسَة stays ma-dra-sa.
        Assert.Equal(3, VisemeTrack.Syllables("مَدْرَسَة", "ar_EG"));
    }

    [Fact]
    public void JawTrack_is_a_mouth_track()
    {
        IMouthTrack track = JawTrack.FromText("Hello there", "en_GB", 1.5);
        var peak = Peak(track);

        Assert.True(peak.Open > 0.4f);
        Assert.Equal(0f, peak.Wide);
        Assert.Equal(0f, peak.Round);
    }
}
