using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public sealed class StaticLearningJudgeTests
{
    private static readonly TopicIdea Idea = new("tides", "Tides", "The moon pulls the sea.", "Names the moon and its pull.", ["wind"], 1);

    private static readonly PuzzleContent Puzzle = new(
        "The harbour master logs the water rising twice a day, as the moon passes.",
        "What makes the water rise and fall?",
        "The moon's gravity pulls the sea towards it.",
        []);

    private static readonly StaticLearningJudge Judge = new(Content());

    [Theory]
    [InlineData("AnswerText folds case and accents: Élève", " answertext folds case and accents eleve ")]
    [InlineData("القمرُ يجذبُ المياهَ", " القمر يجذب المياه ")]
    [InlineData("جاذبيّة", " جاذبيه ")]
    [InlineData("إجابة أولى آخر", " اجابه اولي اخر ")]
    [InlineData("٣ مرات", " 3 مرات ")]
    [InlineData("l'état—final", " l etat final ")]
    public void Normalise_folds_case_accents_and_arabic_variants(string text, string expected) =>
        Assert.Equal(expected, AnswerText.Normalise(text));

    [Theory]
    [InlineData("the moon pulls", "moon", true)]
    [InlineData("the moonlight", "=moon", false)]
    [InlineData("the moon pulls", "pull+moon", true)]
    [InlineData("the moon", "pull+moon", false)]
    public void Contains_supports_stems_whole_words_and_all_parts(string text, string term, bool expected) =>
        Assert.Equal(expected, AnswerText.Contains(AnswerText.Normalise(text), term));

    [Theory]
    [InlineData("it plays once like a film", "like a film", true)]
    [InlineData("it is not like a film", "like a film", false)]
    [InlineData("he says the game needs no testing", "needs no testing", false)]
    [InlineData("he says it is fine but it needs no testing", "needs no testing", true)]
    [InlineData("مش زي الفيلم", "زي الفيلم", false)]
    [InlineData("زي الفيلم بالظبط", "زي الفيلم", true)]
    [InlineData("il prétend que c'est leur faute", "leur faute", false)]
    [InlineData("c'est leur faute", "leur faute", true)]
    public void Asserts_skips_denied_and_reported_phrases(string text, string term, bool expected)
    {
        Assert.True(AnswerText.Contains(AnswerText.Normalise(text), term));
        Assert.Equal(expected, AnswerText.Asserts(AnswerText.Normalise(text), term));
    }

    [Fact]
    public async Task A_misconception_cited_to_refute_it_does_not_cost_a_correct_answer()
    {
        var verdict = await Judge.JudgeAsync(Idea, Puzzle, "Some say it is the wind, but the moon's gravity pulls the sea.", PuzzleVersion.Original, 0, "en_GB", CancellationToken.None);

        Assert.Equal(VerdictKind.Correct, verdict.Kind);
    }

    [Theory]
    [InlineData("The moon's gravity pulls the oceans.", VerdictKind.Correct)]
    [InlineData("La gravité de la lune attire la mer.", VerdictKind.Correct)]
    [InlineData("جاذبية القمر بتشد البحر", VerdictKind.Correct)]
    [InlineData("جاذبيه القمر بتشد البحر", VerdictKind.Correct)]
    [InlineData("It is the moon.", VerdictKind.Partial)]
    [InlineData("The wind pushes the water.", VerdictKind.Misconception)]
    [InlineData("No idea at all.", VerdictKind.Misconception)]
    [InlineData("What makes the water rise and fall?", VerdictKind.Misconception)]
    public async Task Judges_by_concept_groups_in_any_language(string answer, VerdictKind expected)
    {
        var verdict = await Judge.JudgeAsync(Idea, Puzzle, answer, PuzzleVersion.Original, 0, "en_GB", CancellationToken.None);

        Assert.Equal(expected, verdict.Kind);
    }

    [Theory]
    [InlineData("The moon's gravity pulls the sea, and the wind helps it.")]
    [InlineData("La gravité de la lune attire la mer, avec le vent.")]
    [InlineData("جاذبية القمر بتشد البحر مع الرياح")]
    public async Task Every_group_hit_alongside_a_misconception_is_partial(string answer)
    {
        var verdict = await Judge.JudgeAsync(Idea, Puzzle, answer, PuzzleVersion.Original, 0, "en_GB", CancellationToken.None);

        Assert.Equal(VerdictKind.Partial, verdict.Kind);
        Assert.Equal("en-partial", verdict.Feedback);
    }

    [Fact]
    public async Task A_misconception_with_a_group_missing_is_still_a_misconception()
    {
        var verdict = await Judge.JudgeAsync(Idea, Puzzle, "The moon and the wind.", PuzzleVersion.Original, 0, "en_GB", CancellationToken.None);

        Assert.Equal(VerdictKind.Misconception, verdict.Kind);
    }

    [Fact]
    public async Task Copying_the_prop_text_is_at_most_partial()
    {
        var copy = new PuzzleContent("The moon pulls the sea by its gravity.", Puzzle.Question, Puzzle.ReferenceAnswer, []);

        var verdict = await Judge.JudgeAsync(Idea, copy, "the moon pulls the sea by its gravity", PuzzleVersion.Original, 0, "en_GB", CancellationToken.None);

        Assert.Equal(VerdictKind.Partial, verdict.Kind);
    }

    [Fact]
    public async Task Hints_escalate_and_feedback_follows_the_locale()
    {
        var first = await Judge.JudgeAsync(Idea, Puzzle, "the moon", PuzzleVersion.Original, 0, "fr", CancellationToken.None);
        var second = await Judge.JudgeAsync(Idea, Puzzle, "the moon", PuzzleVersion.Original, 1, "fr", CancellationToken.None);
        var third = await Judge.JudgeAsync(Idea, Puzzle, "the moon", PuzzleVersion.Original, 2, "fr", CancellationToken.None);
        var capped = await Judge.JudgeAsync(Idea, Puzzle, "the moon", PuzzleVersion.Original, 3, "fr", CancellationToken.None);
        var correct = await Judge.JudgeAsync(Idea, Puzzle, "moon gravity", PuzzleVersion.Remedial, 2, "fr", CancellationToken.None);

        Assert.Equal("fr-h1 fr-h2 fr-h3 fr-h3", string.Join(" ", first.Hint, second.Hint, third.Hint, capped.Hint));
        Assert.Equal("fr-partial", first.Feedback);
        Assert.Null(correct.Hint);
        Assert.Equal("fr-correct", correct.Feedback);
    }

    [Fact]
    public async Task Misconception_on_the_original_gives_no_hint_then_escalates_on_the_remedial()
    {
        var original = await Judge.JudgeAsync(Idea, Puzzle, "the wind", PuzzleVersion.Original, 0, "ar_EG", CancellationToken.None);
        var remedial = await Judge.JudgeAsync(Idea, Puzzle, "the wind", PuzzleVersion.Remedial, 0, "ar_EG", CancellationToken.None);

        Assert.Null(original.Hint);
        Assert.Equal("ar-misconception", original.Feedback);
        Assert.Equal("ar-h1", remedial.Hint);
    }

    [Theory]
    [InlineData("b", "the moon and the harbour log", true, true)]
    [InlineData("b", "just a feeling", true, false)]
    [InlineData("a", "the moon and the harbour log", false, false)]
    public async Task Accusation_checks_the_killer_in_code_and_reasoning_by_groups(string accused, string explanation, bool killer, bool sound)
    {
        var c = Case("b");

        var verdict = await Judge.JudgeAccusationAsync(c, ["a", "b"], [], accused, explanation, null, c.Locale, CancellationToken.None);

        Assert.Equal(killer, verdict.KillerCorrect);
        Assert.Equal(sound, verdict.ReasoningSound);
        Assert.Equal(!killer ? "en-wrong" : sound ? "en-solved" : "en-weak", verdict.Feedback);
    }

    [Fact]
    public async Task Blank_answer_throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Judge.JudgeAsync(Idea, Puzzle, "  ", PuzzleVersion.Original, 0, "en_GB", CancellationToken.None));
    }

    [Fact]
    public void Validate_reports_missing_locales_and_unjudged_reference_answers()
    {
        var content = Content() with
        {
            Slots = [Content().Slots[0] with { Groups = [Group("moon", ["moon"], fr: false)] }],
        };
        var c = Case("b") with
        {
            Slots = [new SlotContent("slot1", "tides", Puzzle, Puzzle with { ReferenceAnswer = "The sun does it." })],
        };

        var problems = content.Validate([c]);

        Assert.Contains(problems, p => p.Contains("needs non-empty terms in fr", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("remedial: the reference answer is not judged correct", StringComparison.Ordinal));
    }

    [Fact]
    public void Content_parses_from_json()
    {
        var json = """
            {
              "slots": [{
                "ideaId": "tides",
                "groups": [{ "id": "moon", "terms": { "en_GB": ["moon"], "ar_EG": ["قمر"], "fr": ["lune"] } }],
                "misconceptions": [],
                "feedback": { "correct": { "en_GB": "c" }, "partial": { "en_GB": "p" }, "misconception": { "en_GB": "m" } },
                "hints": [{ "en_GB": "1" }, { "en_GB": "2" }, { "en_GB": "3" }]
              }],
              "accusation": {
                "killerId": "b", "minGroups": 1,
                "groups": [{ "id": "log", "required": false, "terms": { "en_GB": ["log"] } }],
                "feedback": { "solved": { "en_GB": "s" }, "weakReasoning": { "en_GB": "w" }, "wrongSuspect": { "en_GB": "x" } }
              }
            }
            """;

        var content = StaticJudgeContent.Parse(json);

        Assert.True(Assert.Single(content.Slots).Groups[0].Required);
        Assert.False(content.Accusation.Groups[0].Required);
        Assert.Throws<FormatException>(() => StaticJudgeContent.Parse("{\"slots\": []}"));
    }

    private static GeneratedCase Case(string killer) => new(
        1, "Tides", "en_GB", killer, "Hana", [Idea], [new SlotContent("slot1", "tides", Puzzle, Puzzle)], [], DateTimeOffset.UnixEpoch);

    private static Dictionary<string, string> Text(string stem) =>
        new() { ["en_GB"] = $"en-{stem}", ["ar_EG"] = $"ar-{stem}", ["fr"] = $"fr-{stem}" };

    private static ConceptGroup Group(string id, string[] en, string[]? ar = null, string[]? fr = null, bool required = true, bool frTerms = true)
    {
        var terms = new Dictionary<string, IReadOnlyList<string>> { ["en_GB"] = en, ["ar_EG"] = ar ?? en };
        if (frTerms)
        {
            terms["fr"] = fr ?? en;
        }

        return new ConceptGroup(id, terms, required);
    }

    private static ConceptGroup Group(string id, string[] en, bool fr) => Group(id, en, frTerms: fr);

    private static StaticJudgeContent Content() => new(
        [
            new SlotJudge(
                "tides",
                [
                    Group("moon", ["moon"], ["قمر"], ["lune"]),
                    Group("pull", ["pull", "gravit"], ["جاذبي", "بتشد", "يجذب"], ["attir", "gravit"]),
                ],
                [Group("wind", ["wind"], ["رياح", "هوا"], ["vent"])],
                new SlotFeedback(Text("correct"), Text("partial"), Text("misconception")),
                [Text("h1"), Text("h2"), Text("h3")]),
        ],
        new AccusationJudge(
            "b",
            2,
            [Group("moon", ["moon"], ["قمر"], ["lune"]), Group("log", ["harbour log", "log"], ["سجل"], ["registre"])],
            new AccusationFeedback(Text("solved"), Text("weak"), Text("wrong"))));
}
