using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Case;

/// <summary>
/// Weaknesses a model often writes into puzzles that can still be played: a paper that prints its own answer or order,
/// that sends the player to objects lying only in the hand, or a clue that tells which card is false. Each is sent back
/// once. They never cost a case, a saved hand or the Tutorial anything, so they are not part of
/// <see cref="CaseValidator"/> or <see cref="HandChecks.Faults"/>.
/// </summary>
internal static class WritingChecks
{
    /// <summary>From this share of its words on, an expected answer can be copied off the paper. Measured on real answers.</summary>
    private const double Copied = 0.65;

    private const double Named = 0.6;
    private const int FewestWords = 8;

    /// <summary>Said in a clue, these tell that its card is the false one.</summary>
    private static readonly string[] Verdicts =
    [
        "false", "incorrect", "misconception", "not true", "is wrong", "common mistake", "common belief", "not part of", "not a step", "not what happens", "nothing to do with", "plays no part", "mistaken", "wrong start",
        "خاطئ", "خاطئة", "خاطئه", "غلط", "غير صحيح", "غير صحيحة", "مش صحيح", "مش جزء", "ليس جزءا", "ليست جزءا", "اعتقاد شائع", "فكرة شائعة", "لا علاقة له", "لا علاقة لها", "ملوش علاقة", "ملهاش علاقة",
        "est faux", "est fausse", "incorrect", "incorrecte", "idée reçue", "ne fait pas partie", "aucun rapport",
        "es falso", "es falsa", "incorrecto", "incorrecta", "error común", "no forma parte", "nada que ver",
        "неверно", "ошибочно", "заблуждение", "не входит в", "не имеет отношения", "错误", "误解", "不正确", "不属于", "无关",
    ];

    /// <summary>Said in a clue of The Run, these tell where its card goes.</summary>
    private static readonly string[] Order =
    [
        "it follows", "follows the", "comes after", "comes before", "comes first", "comes last", "happens first", "happens last", "first step", "last step",
        "يأتي بعد", "تأتي بعد", "ييجي بعد", "بييجي بعد", "بتيجي بعد", "يأتي قبل", "تأتي قبل", "الخطوة الأولى", "الخطوة الأخيرة", "أول خطوة", "آخر خطوة", "في البداية", "في النهاية", "في نهاية الدورة",
        "vient après", "vient avant", "première étape", "dernière étape", "viene después", "viene antes", "primer paso", "último paso",
        "идет после", "идёт после", "первый шаг", "последний шаг", "第一步", "最后一步",
    ];

    /// <summary>What is weak about the paper of a puzzle, worded for the model that wrote it.</summary>
    public static IEnumerable<string> Paper(PuzzleContent puzzle, SlotTemplate slot, IReadOnlyList<string> stepsInOrder, HandMechanic? mechanic, ForeignWords foreign)
    {
        ArgumentNullException.ThrowIfNull(puzzle);
        ArgumentNullException.ThrowIfNull(slot);
        if (Share(puzzle.ReferenceAnswer, puzzle.PropText) >= Copied)
        {
            yield return "propText states nearly the whole expected answer, so copying it would pass. Give a case, an observation or a claim to reason about, and ask for what the text does not say.";
        }

        if (slot.Type == PuzzleType.Sequence && TellsOrder(stepsInOrder, puzzle.PropText))
        {
            yield return "propText names the steps in their right order. Describe them in a mixed order, or say what each one needs.";
        }

        if (mechanic?.PaperNever.FirstOrDefault(w => HandChecks.Holds(puzzle.PropText, w) || HandChecks.Holds(puzzle.Question, w)
            || puzzle.Items.Any(i => HandChecks.Holds(i, w))) is { } word)
        {
            yield return $"The paper speaks of '{word}', which is only in the hand. propText, question, items and pairs must be whole without the hand: print there everything the question needs, and never mention the hand's objects.";
        }

        if (foreign.In([puzzle.PropText, puzzle.Question, puzzle.ReferenceAnswer, .. puzzle.Items]) is { } stray)
        {
            yield return ForeignWord(stray);
        }
    }

    /// <summary>What is weak about a hand that can be played.</summary>
    public static IEnumerable<string> Hand(PuzzleHand hand, ForeignWords foreign)
    {
        ArgumentNullException.ThrowIfNull(hand);
        var cards = HandMechanics.Find(hand.Mechanic)?.Cards(hand) ?? hand.Parts;
        if (hand.Mechanic is "slats" or "run")
        {
            foreach (var card in cards.Where(c => Verdicts.Any(w => HandChecks.Holds(c.Clue, w))))
            {
                yield return $"The clue of part '{card.Id}' tells that its card is false or out of place. Give a plain fact that lets the player find out.";
            }
        }

        if (hand.Mechanic == "run")
        {
            foreach (var card in cards.Where(c => Order.Any(w => HandChecks.Holds(c.Clue, w))))
            {
                yield return $"The clue of part '{card.Id}' tells where its card goes. Say what the step does or uses instead.";
            }
        }

        // Beside a machine the question is all the model writes, so it is all that can give the idea away.
        if (HandMechanics.Find(hand.Mechanic) is MachineMechanic && Share(hand.TurnAnswer, hand.Turn) >= Copied)
        {
            yield return "The turn already says nearly the whole turnAnswer. Ask about the situation without telling why it is so.";
        }

        if (foreign.In([.. cards.SelectMany(c => new[] { c.Text, c.Clue }), .. (hand.Shown ?? []).Select(s => s.Text), .. hand.Tests ?? [], hand.About, hand.Turn, hand.TurnAnswer]) is { } stray)
        {
            yield return ForeignWord(stray);
        }
    }

    /// <summary>Whether <paramref name="answer"/> is made only of sentences that stand in <paramref name="paper"/>.</summary>
    public static bool OnlyCopies(string answer, string paper)
    {
        var said = answer.Split(['.', '!', '?', '؟', '。', '！', '？', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => AnswerText.Normalise(s).Trim().Length > 0).ToList();
        var text = AnswerText.Normalise(paper);
        return said.Count > 0 && said.All(s => text.Contains(AnswerText.Normalise(s), StringComparison.Ordinal));
    }

    /// <summary>
    /// Whether <paramref name="said"/> gives the expected answer away: a run of its words that neither the learner nor
    /// the question had used.
    /// </summary>
    public static bool Tells(string said, string expected, IReadOnlyList<string> known)
    {
        const int run = 5;
        var words = AnswerText.Normalise(expected).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var text = AnswerText.Normalise(said);
        return Enumerable.Range(0, Math.Max(0, words.Length - run + 1)).Select(i => $" {string.Join(' ', words.Skip(i).Take(run))} ")
            .Any(r => text.Contains(r, StringComparison.Ordinal) && !known.Any(k => AnswerText.Normalise(k).Contains(r, StringComparison.Ordinal)));
    }

    private static string ForeignWord(string word) => $"'{word}' is not in the language asked for. Write every word in that language.";

    /// <summary>Whether most steps are named in the text, each after the one before it.</summary>
    private static bool TellsOrder(IReadOnlyList<string> steps, string text)
    {
        var words = Stems(text);
        var found = new List<int>();
        foreach (var step in steps.Select(s => Stems(s).ToHashSet(StringComparer.Ordinal)).Where(s => s.Count > 0))
        {
            var (share, at) = Enumerable.Range(0, words.Count)
                .Select(i => (Share: (double)words.Skip(i).Take(step.Count + 2).Distinct(StringComparer.Ordinal).Count(step.Contains) / step.Count, At: i))
                .DefaultIfEmpty().MaxBy(m => m.Share);
            if (share >= Named)
            {
                found.Add(at);
            }
        }

        return found.Count >= Math.Max(3, steps.Count - 1) && found.Zip(found.Skip(1)).All(p => p.First < p.Second);
    }

    /// <summary>The share of the phrase's longer words that the text has too; 0 for a short phrase or one in Chinese, which has no spaces to tell words by.</summary>
    private static double Share(string phrase, string text)
    {
        var words = Stems(phrase).Distinct(StringComparer.Ordinal).ToList();
        return words.Count < FewestWords ? 0 : (double)words.Count(Stems(text).ToHashSet(StringComparer.Ordinal).Contains) / words.Count;
    }

    private static List<string> Stems(string text) =>
        AnswerText.Normalise(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 3 && !w.Any(Han.Is)).Select(Stem).ToList();

    /// <summary>The first letters, which survive most endings; Arabic words lose their article and joined particles before.</summary>
    private static string Stem(string word)
    {
        if (word[0] is < '\u0600' or > '\u06ff')
        {
            return word[..Math.Min(5, word.Length)];
        }

        var prefix = new[] { "وال", "بال", "فال", "لل", "ال", "و", "ي", "ت" }.FirstOrDefault(p => word.StartsWith(p, StringComparison.Ordinal) && word.Length - p.Length >= 3) ?? string.Empty;
        return word[prefix.Length..Math.Min(prefix.Length + 4, word.Length)];
    }
}

/// <summary>
/// Finds a word in another script than the case's language, as models slip in. Names and formulas in capitals pass in
/// every language, and so does a script the topic itself uses.
/// </summary>
internal sealed class ForeignWords(string locale, string topic, IReadOnlyList<TopicIdea> ideas)
{
    private readonly HashSet<Script> _own = [OfLocale(locale), .. ideas.SelectMany(i => new[] { i.Title, i.Explanation, i.Rubric }).Append(topic).SelectMany(Words).Select(w => w.Script)];

    private enum Script
    {
        Latin,
        Arabic,
        Cyrillic,
        Chinese,
    }

    /// <summary>The first such word, or null.</summary>
    public string? In(IEnumerable<string?> texts) => texts.OfType<string>().SelectMany(Words).FirstOrDefault(w => !_own.Contains(w.Script)).Word;

    private static Script OfLocale(string locale) => locale switch
    {
        "ar_EG" => Script.Arabic,
        "ru" => Script.Cyrillic,
        "zh_CN" => Script.Chinese,
        _ => Script.Latin,
    };

    /// <summary>Latin counts only as a word of four small letters or more: units, symbols and names are used in every script.</summary>
    private static IEnumerable<(string Word, Script Script)> Words(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var start = i;
            if (Of(text[i]) is not { } script)
            {
                continue;
            }

            while (i + 1 < text.Length && Of(text[i + 1]) == script)
            {
                i++;
            }

            var word = text[start..(i + 1)];
            if (script != Script.Latin || (word.Length >= 4 && word.All(char.IsLower)))
            {
                yield return (word, script);
            }
        }
    }

    private static Script? Of(char c) => c switch
    {
        _ when !char.IsLetter(c) => null,
        < '\u0250' => Script.Latin,
        >= '\u0400' and <= '\u052f' => Script.Cyrillic,
        >= '\u0600' and <= '\u06ff' => Script.Arabic,
        _ when Han.Is(c) => Script.Chinese,
        _ => null,
    };
}
