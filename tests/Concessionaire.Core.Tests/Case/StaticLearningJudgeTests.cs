using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;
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
    [InlineData("¿Ningún señor?", " ningun senor ")]
    [InlineData("Чужой ёж", " чужои еж ")]
    [InlineData("他说：“省力”，不省功。３米", " 他说省力 不省功 3米 ")]
    public void Normalise_folds_case_accents_and_arabic_variants(string text, string expected) =>
        Assert.Equal(expected, AnswerText.Normalise(text));

    [Theory]
    [InlineData("the moon pulls", "moon", true)]
    [InlineData("the moonlight", "=moon", false)]
    [InlineData("the moon pulls", "pull+moon", true)]
    [InlineData("the moon", "pull+moon", false)]
    [InlineData("三次的功都一样", "功+一样", true)]
    [InlineData("成功的人都一样", "功+一样", false)]
    [InlineData("滑轮省功", "省功", true)]
    [InlineData("滑轮省功夫", "省功", false)]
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
        Assert.Equal(expected, AnswerText.Asserts(FoldedAnswer.Of(text, "en_GB"), term, "en_GB"));
    }

    [Theory]
    // Spanish: the denials and reports, and the ordinary words that hold them.
    [InlineData("es", "Ninguna máquina crea energía", "crea energía", false)]
    [InlineData("es", "Nada ni nadie crea energía", "crea energía", false)]
    [InlineData("es", "En vez de menos trabajo, hay más distancia", "menos trabajo", false)]
    [InlineData("es", "Cada vez que tira, crea energía", "crea energía", true)]
    [InlineData("es", "En primer lugar, crea energía", "crea energía", true)]
    [InlineData("es", "Gira sin que la máquina crea energía", "crea energía", false)]
    [InlineData("es", "Sin motor crea energía", "crea energía", true)]
    [InlineData("es", "De la nada crea energía", "crea energía", true)]
    [InlineData("es", "Es decir, crea energía", "crea energía", true)]
    [InlineData("es", "Es falso que la polea crea energía", "crea energía", false)]
    [InlineData("es", "No sube sola, sino que crea energía", "crea energía", true)]
    [InlineData("es", "Dice que va bien, pero la máquina crea energía", "crea energía", true)]
    [InlineData("es", "El doctor se equivoca, la grasa añade fuerza", "añade fuerza", true)]
    [InlineData("es", "Según el doctor, nada puede reducir el rozamiento, pero el aceite lo baja", "nada puede reducir el rozamiento", false)]
    [InlineData("es", "El chico se equivoca al decir que la rampa más empinada es más fácil", "empinada es más fácil", false)]
    [InlineData("es", "La polea pide menos trabajo", "menos trabajo", true)]
    [InlineData("es", "El inventor asegura que su maravillosa máquina crea energía", "crea energía", false)]
    // Spanish: a denial after the claim, in its clause, or far before it.
    [InlineData("es", "Trabajo gratis no hay", "trabajo gratis", false)]
    [InlineData("es", "Energía gratis no existe", "energía gratis", false)]
    [InlineData("es", "La fricción desaparece solo en parte", "la fricción desaparece", false)]
    [InlineData("es", "La fricción desaparece, solo en parte", "la fricción desaparece", true)]
    [InlineData("es", "La polea crea energía, no hay truco", "crea energía", true)]
    [InlineData("es", "La polea crea energía y no hay truco", "crea energía", true)]
    [InlineData("es", "La polea crea energía en parte", "crea energía", true)]
    [InlineData("es", "No es que haya que hacer mucho menos trabajo", "menos trabajo", false)]
    [InlineData("es", "No puede subir y la polea crea energía", "crea energía", true)]
    [InlineData("es", "Él solo no puede levantarlo, la barra crea fuerza", "crea fuerza", true)]
    // Russian, with й and ё typed either way.
    [InlineData("ru", "Никакой механизм не создаёт энергию", "создает энергию", false)]
    [InlineData("ru", "Изобретатель уверяет, что эта новая большая машина создаёт энергию", "создаёт энергию", false)]
    [InlineData("ru", "Мальчик считал, будто машина создаёт энергию", "создаёт энергию", false)]
    [InlineData("ru", "По словам доктора, смазка добавляет силы", "добавляет силы", false)]
    [InlineData("ru", "Не экономит, а создаёт энергию", "создаёт энергию", true)]
    [InlineData("ru", "Проще говоря, машина создаёт энергию", "создаёт энергию", true)]
    [InlineData("ru", "Доктор ошибается: смазка добавляет силы", "добавляет силы", true)]
    [InlineData("ru", "Машина создает энергию", "создаёт энергию", true)]
    [InlineData("ru", "Нельзя сказать, что смазка добавляет силы", "добавляет силы", false)]
    [InlineData("ru", "Дети решили, что лом добавляет силы, но это не так", "добавляет силы", false)]
    [InlineData("ru", "Инженер решил задачу: лом добавляет силы", "добавляет силы", true)]
    [InlineData("ru", "Мол, лом добавляет силы", "добавляет силы", false)]
    [InlineData("ru", "Доктор хвастается, но смазка добавляет силы", "добавляет силы", true)]
    [InlineData("ru", "Подъёмник требует меньше работы", "меньше работы", true)]
    [InlineData("ru", "Работы меньше не становится", "работы меньше", false)]
    [InlineData("ru", "Выигрыш в работе невозможен", "выигрыш в работе", false)]
    [InlineData("ru", "Выигрыш в работе равен нулю", "выигрыш в работе", false)]
    [InlineData("ru", "Трение исчезает не полностью", "трение исчезает", false)]
    [InlineData("ru", "Трение исчезает, не надо толкать", "трение исчезает", true)]
    [InlineData("ru", "Работы меньше, не будет тяжело", "работы меньше", true)]
    [InlineData("ru", "Работы меньше и не будет тяжело", "работы меньше", true)]
    [InlineData("ru", "Сила не может появиться просто так из ничего", "из ничего", false)]
    [InlineData("ru", "Он не может поднять сам, а лом добавляет силы", "добавляет силы", true)]
    // Chinese: denials.
    [InlineData("zh_CN", "任何机械都不可能既省力又省功", "省功", false)]
    [InlineData("zh_CN", "我不同意机器能创造能量", "能创造能量", false)]
    [InlineData("zh_CN", "不同的机器能创造能量", "能创造能量", true)]
    [InlineData("zh_CN", "省功是不可能的", "省功", false)]
    [InlineData("zh_CN", "省功是做不到的", "省功", false)]
    [InlineData("zh_CN", "省功是不行的", "省功", false)]
    [InlineData("zh_CN", "省功是没有的事", "省功", false)]
    [InlineData("zh_CN", "推着不累因为斜坡省功", "省功", true)]
    [InlineData("zh_CN", "不是因为斜坡省功", "省功", false)]
    [InlineData("zh_CN", "不是因为省力而是因为斜坡省功", "省功", true)]
    [InlineData("zh_CN", "并不因为省功", "省功", false)]
    [InlineData("zh_CN", "没有因为省力而省功", "省功", false)]
    [InlineData("zh_CN", "没因为斜坡省功", "省功", false)]
    [InlineData("zh_CN", "完全没有摩擦是不可能的", "完全没有摩擦", false)]
    [InlineData("zh_CN", "滑轮省功，不可能费力", "省功", true)]
    [InlineData("zh_CN", "机器不能创造能量", "创造能量", false)]
    [InlineData("zh_CN", "没有任何一台这样的机器能创造能量", "能创造能量", false)]
    [InlineData("zh_CN", "机器不错，能创造能量", "能创造能量", true)]
    [InlineData("zh_CN", "机器不断创造能量", "创造能量", true)]
    [InlineData("zh_CN", "机器非常能创造能量", "能创造能量", true)]
    [InlineData("zh_CN", "机器不省力，而是能创造能量", "能创造能量", true)]
    [InlineData("zh_CN", "机器不用燃料就能创造能量", "能创造能量", true)]
    [InlineData("zh_CN", "机器不会坏，它能创造能量", "能创造能量", true)]
    // Chinese: reports by any speaker, and 说 inside other words.
    [InlineData("zh_CN", "发明者说机器能创造能量", "能创造能量", false)]
    [InlineData("zh_CN", "博士说：“机器能创造能量”", "能创造能量", false)]
    [InlineData("zh_CN", "司机说，机器能创造能量", "能创造能量", false)]
    [InlineData("zh_CN", "小伙子说陡坡更轻松，他错了", "陡坡更轻松", false)]
    [InlineData("zh_CN", "小水手说一个滑轮能减少一半，不对", "一个滑轮能减少一半", false)]
    [InlineData("zh_CN", "这说明机器能创造能量", "能创造能量", true)]
    [InlineData("zh_CN", "小说里机器能创造能量", "能创造能量", true)]
    [InlineData("zh_CN", "也就是说机器能创造能量", "能创造能量", true)]
    [InlineData("zh_CN", "我认为机器能创造能量", "能创造能量", true)]
    [InlineData("zh_CN", "博士坚持没有什么能减少摩擦，可是油可以", "没有什么能减少摩擦", false)]
    [InlineData("zh_CN", "想要省功就用滑轮", "省功", true)]
    [InlineData("zh_CN", "机器可以为我们创造能量", "创造能量", true)]
    // Chinese: a flat rejection right after the claim.
    [InlineData("zh_CN", "陡坡更轻松是错的", "陡坡更轻松", false)]
    [InlineData("zh_CN", "陡坡更轻松的说法不对", "陡坡更轻松", false)]
    [InlineData("zh_CN", "陡坡更轻松，这话不对。", "陡坡更轻松", false)]
    [InlineData("zh_CN", "陡坡更轻松，不对吗", "陡坡更轻松", true)]
    [InlineData("zh_CN", "陡坡更轻松对不对", "陡坡更轻松", true)]
    [InlineData("zh_CN", "陡坡更轻松，博士错了", "陡坡更轻松", true)]
    [InlineData("zh_CN", "陡坡更轻松，缓坡更轻松是错的", "陡坡更轻松", true)]
    public void Asserts_knows_each_languages_denials_and_reports(string locale, string text, string term, bool expected)
    {
        Assert.True(AnswerText.Contains(AnswerText.Normalise(text), term));
        Assert.Equal(expected, AnswerText.Asserts(FoldedAnswer.Of(text, locale), term, locale));
    }

    [Theory]
    [InlineData("en_GB", "A sin wheel makes free work", "free work")]
    [InlineData("en_GB", "The dice show it is recorded", "recorded")]
    [InlineData("fr", "Il insiste, c'est leur faute", "leur faute")]
    [InlineData("fr", "Ni plus ni moins, c'est leur faute", "leur faute")]
    public void The_new_languages_guards_leave_English_and_French_terms_alone(string locale, string text, string term)
    {
        Assert.True(AnswerText.Asserts(FoldedAnswer.Of(text, locale), term, locale));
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

        var verdict = await Judge.JudgeAccusationAsync(c, ["a", "b"], [], ["b-1", "b-2"], accused, explanation, null, c.Locale, CancellationToken.None);

        Assert.Equal(killer, verdict.KillerCorrect);
        Assert.Equal(sound, verdict.ReasoningSound);
        Assert.Equal(!killer ? "en-wrong" : sound ? "en-solved" : "en-weak", verdict.Feedback);
    }

    [Theory]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "b-1" }, false)]
    [InlineData(new[] { "b-2" }, false)]
    [InlineData(new[] { "b-1", "b-2" }, true)]
    public async Task Accusation_counts_only_groups_whose_evidence_was_revealed(string[] revealed, bool sound)
    {
        var c = Case("b");

        var verdict = await Judge.JudgeAccusationAsync(c, ["a", "b"], [], revealed, "b", "the moon and the harbour log", null, c.Locale, CancellationToken.None);

        Assert.True(verdict.KillerCorrect);
        Assert.Equal(sound, verdict.ReasoningSound);
    }

    [Fact]
    public async Task Each_killer_is_judged_by_their_own_accusation_judge()
    {
        var c = Case("a");

        var sound = await Judge.JudgeAccusationAsync(c, ["a", "b"], [], ["a-1", "a-2"], "a", "the wind and the sail", null, c.Locale, CancellationToken.None);
        var weak = await Judge.JudgeAccusationAsync(c, ["a", "b"], [], ["a-1", "a-2"], "a", "the moon and the harbour log", null, c.Locale, CancellationToken.None);

        Assert.True(sound.Solved);
        Assert.Equal("en-a-solved", sound.Feedback);
        Assert.False(weak.ReasoningSound);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Judge.JudgeAccusationAsync(Case("z"), ["a", "z"], [], [], "a", "anything at all", null, "en_GB", CancellationToken.None));
    }

    [Fact]
    public void Validate_wants_one_accusation_per_killer_naming_that_killers_evidence()
    {
        var template = new CaseTemplate(
            ["a", "b", "c"],
            [],
            [],
            new Dictionary<string, IReadOnlyList<EvidencePiece>>
            {
                ["a"] = [new("a-1", "k", "a", null)],
                ["b"] = [new("b-1", "k", "b", null), new("b-2", "k", "b", null)],
            },
            new Dictionary<string, string>(),
            new Dictionary<string, string>());
        var content = Content() with
        {
            Accusations = [.. Content().Accusations, Content().Accusations[1] with { Groups = [Group("free", ["free"])] }],
        };

        var problems = content.Validate([], ["a", "b", "c"], template);

        Assert.Contains(problems, p => p.Contains("killer 'c' needs exactly one accusation judge, not 0", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("killer 'b' needs exactly one accusation judge, not 2", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("'a-2' is not evidence in the a run", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("group 'free': names no evidence", StringComparison.Ordinal));
        Assert.Empty(Content().Validate([], ["a", "b"]));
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
              "accusations": [{
                "killerId": "b", "minGroups": 1,
                "groups": [{ "id": "log", "required": false, "evidence": ["b-2"], "terms": { "en_GB": ["log"] } }],
                "feedback": { "solved": { "en_GB": "s" }, "weakReasoning": { "en_GB": "w" }, "wrongSuspect": { "en_GB": "x" } }
              }]
            }
            """;

        var content = StaticJudgeContent.Parse(json);

        Assert.True(Assert.Single(content.Slots).Groups[0].Required);
        Assert.False(content.AccusationFor("b")!.Groups[0].Required);
        Assert.Equal(["b-2"], content.AccusationFor("b")!.Groups[0].Evidence);
        Assert.Null(content.AccusationFor("a"));
        Assert.Throws<FormatException>(() => StaticJudgeContent.Parse("{\"slots\": []}"));
    }

    private static GeneratedCase Case(string killer) => new(
        1, "Tides", "en_GB", killer, "Hana", [Idea], [new SlotContent("slot1", "tides", Puzzle, Puzzle)], [], DateTimeOffset.UnixEpoch);

    private static Dictionary<string, string> Text(string stem) =>
        Locales.All.ToDictionary(l => l.Code, l => $"{l.Code[..2]}-{stem}");

    private static ConceptGroup Group(string id, string[] en, string[]? ar = null, string[]? fr = null, bool required = true, bool frTerms = true)
    {
        var terms = Locales.All.ToDictionary(l => l.Code, IReadOnlyList<string> (_) => en);
        terms["ar_EG"] = ar ?? en;
        if (frTerms)
        {
            terms["fr"] = fr ?? en;
        }
        else
        {
            terms.Remove("fr");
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
        [
            new AccusationJudge(
                "a",
                2,
                [Group("wind", ["wind"], ["رياح"], ["vent"]) with { Evidence = ["a-1"] }, Group("sail", ["sail"], ["شراع"], ["voile"]) with { Evidence = ["a-2"] }],
                new AccusationFeedback(Text("a-solved"), Text("a-weak"), Text("a-wrong"))),
            new AccusationJudge(
                "b",
                2,
                [
                    Group("moon", ["moon"], ["قمر"], ["lune"]) with { Evidence = ["b-1"] },
                    Group("log", ["harbour log", "log"], ["سجل"], ["registre"]) with { Evidence = ["b-2"] },
                ],
                new AccusationFeedback(Text("solved"), Text("weak"), Text("wrong"))),
        ]);
}
