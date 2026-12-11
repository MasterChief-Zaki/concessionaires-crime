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
        Assert.InRange(VisemeTrack.Syllables("كتب", "ar_EG"), 1, 3);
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
    public void JawTrack_is_a_mouth_track()
    {
        IMouthTrack track = JawTrack.FromText("Hello there", "en_GB", 1.5);
        var peak = Peak(track);

        Assert.True(peak.Open > 0.4f);
        Assert.Equal(0f, peak.Wide);
        Assert.Equal(0f, peak.Round);
    }
}
