using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Concessionaire.Core.Case;

/// <summary>
/// Decides whether a phrase found in an answer is denied or reported as someone else's claim ("not like a film", "he
/// says it needs no testing", "مش زي الفيلم", "il prétend que"), rather than asserted. Works on text folded by
/// <see cref="AnswerText.Normalise"/>.
/// <para>
/// The English, French and Arabic words apply before a term of any language. The Spanish, Russian and Chinese ones
/// apply only around a term authored in that language, because some are ordinary words elsewhere (Spanish "sin" and
/// "dice" in English, "ni" and "insiste" in French). Those three also know a denial that follows the claim in its own
/// clause ("trabajo gratis no hay", "работы меньше не становится", "省功是不可能的").
/// </para>
/// </summary>
internal static partial class AnswerGuards
{
    /// <summary>How many words before a match are searched for a word that denies or reports it.</summary>
    private const int Near = 4;

    /// <summary>How many words a reporting verb with its "that" reaches ("dice que", "говорит, что").</summary>
    private const int Far = 7;

    /// <summary>How many Chinese characters before a match are searched for a denial, and for a report.</summary>
    private const int HanNear = 6;
    private const int HanFar = 12;

    /// <summary>How much text before a match is looked at at all: enough for the windows above and the clause before.</summary>
    private const int HanReach = 48;

    /// <summary>Already folded: whole words, in English, Arabic (with Arabizi) and French.</summary>
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        // Denying.
        "not", "no", "never", "t", "unlike", "instead", "rather", "nor",
        "مش", "ما", "مو", "لا", "ليس", "مافيش", "بدل", "mesh", "msh", "mish",
        "pas", "ne", "n", "jamais", "non", "contrairement", "plutot", "lieu",

        // Reporting someone else's claim.
        "says", "said", "say", "claims", "claimed", "claim", "thinks", "thought", "believes", "believed", "writes", "wrote",
        "insists", "insisted", "argues", "argued", "asks", "asked", "wants", "wanted", "requests", "requested",
        "بيقول", "يقول", "قال", "بيدعي", "يدعي", "ادعي", "بيزعم", "زعم", "فاكر", "كاتب", "كتب", "بيطلب", "يطلب", "طلب", "عايز",
        "bey2ol", "bi2ol", "2al",
        "dit", "pretend", "affirme", "croit", "pense", "ecrit", "declare", "assure", "demande", "reclame", "veut",
    };

    private static readonly WordGuards Spanish = new(
        that: "que",
        denials:
        [
            "nunca", "jamás", "tampoco", "ni", "ningún", "ninguna", "ninguno", "ningunas", "ningunos", "nada", "nadie",
            "en vez", "en lugar", "sin que", "falso que", "mentira que", "equivoca al", "equivocan al", "equivocó al",
        ],
        reports:
        [
            "dice", "dicen", "dijo", "decía", "decir", "afirma", "afirman", "afirmó", "afirmaba", "cree", "creen", "creía", "creer",
            "piensa", "piensan", "pensaba", "pensar", "sostiene", "insiste", "insistía", "escribe", "escribió",
            "jura", "juraba", "presume", "presumía", "según",
        ],

        // Ordinary verbs without their "that": "pide menos trabajo" is the player's own claim.
        quoted: ["asegura que", "aseguraba que", "quiere que", "pide que"],

        // "Sin" denies only what it touches: "sin motor crea energía" still claims it.
        adjacent: "sin",

        // "Out of nothing", "that is" and "it means" neither deny nor report.
        innocent: ["la nada", "es decir", "quiere decir"],
        turns: ["pero", "sino", "embargo"],
        clauseDenials: ["no es que", "no puede", "no pueden", "no se puede", "es imposible"],
        links: ["porque", "y"],
        SpanishRejected(),
        SpanishInPart());

    private static readonly WordGuards Russian = new(
        that: "что",
        denials:
        [
            "не", "нет", "ни", "никогда", "никак", "нельзя", "никто", "ничто", "ничего", "никакой", "никакая", "никакое", "никакие",
            "вместо", "якобы", "будто", "мол", "дескать", "неправда что", "ложь что", "неверно что",
        ],
        reports:
        [
            "говорит", "говорят", "говорил", "говорила", "говорили", "говоря", "сказал", "сказала", "сказали",
            "утверждает", "утверждают", "утверждал", "утверждала", "утверждали", "утверждая",
            "уверяет", "уверяют", "уверял", "уверяла", "уверяли", "заявляет", "заявляют", "заявлял", "заявил", "заявила", "заявили",
            "полагает", "полагают", "полагал", "полагала", "полагали", "полагая",
            "считает", "считают", "считал", "считала", "считали", "считая", "думает", "думают", "думал", "думала", "думали", "думая",
            "верит", "верят", "верил", "верила", "верили", "пишет", "пишут", "писал", "писала", "написал", "написала", "написали",
            "настаивает", "настаивал", "настаивала", "хвастается", "хвастаются", "хвастался", "хвасталась", "клянётся",
            "по словам", "по мнению", "согласно",
        ],

        // "Требует меньше работы" and "решил задачу" are not reports.
        quoted:
        [
            "решил что", "решила что", "решили что", "просит чтобы", "просил чтобы", "просила чтобы",
            "требует чтобы", "требовал чтобы", "требовала чтобы", "хочет чтобы", "хотел чтобы", "хотела чтобы",
        ],
        adjacent: null,

        // "In short", "in other words", "strictly speaking".
        innocent: ["короче говоря", "иначе говоря", "проще говоря", "собственно говоря", "вообще говоря", "строго говоря"],
        turns: ["но", "а", "зато", "однако"],
        clauseDenials: ["не может", "не могут", "не мог", "не могла", "нельзя", "невозможно", "никогда не"],
        links: ["потому", "и"],
        RussianRejected(),
        RussianInPart());

    /// <summary>
    /// Whether the phrase at [<paramref name="start"/>, <paramref name="end"/>) of the folded answer, a term written in
    /// <paramref name="termLocale"/>, is denied or reported.
    /// </summary>
    public static bool Cover(FoldedAnswer answer, int start, int end, string termLocale)
    {
        var text = answer.Text;
        switch (termLocale)
        {
            case "es":
                return Spanish.Cover(answer, start, end);
            case "ru":
                return Russian.Cover(answer, start, end);
            case "zh_CN" when CoverHan(text[Math.Max(0, start - HanReach)..start], text[end..]):
                return true;
            default:
                return Words(text[..start]).TakeLast(Near).Any(Common.Contains);
        }
    }

    private static string[] Words(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    // ---------------------------------------------------------------- Chinese, which has no spaces to count words by

    private static bool CoverHan(string before, string after)
    {
        if (HanRejectedHere().IsMatch(after) || HanRejectedNext().IsMatch(after))
        {
            return true;
        }

        // Blank out words that only look like a guard, one mark a character so that distances stay true.
        var clean = HanInnocent().Replace(before, m => new string('_', m.Length));

        // The clause the phrase stands in, with a clause before it that only names a speaker ("他说，").
        var from = clean.LastIndexOf(' ') + 1;
        if (from > 1 && HanSpeaker().IsMatch(clean[..(from - 1)]))
        {
            from = clean.LastIndexOf(' ', from - 2) + 1;
        }

        var clause = clean[from..].Replace(" ", string.Empty, StringComparison.Ordinal);
        if (HanReport().IsMatch(Last(clause, HanFar)))
        {
            return true;
        }

        // A denial does not reach past a turn: "不省力，而是创造能量" asserts what follows 而是.
        var denied = clause[HanTurn().Match(clause).Length..];
        return HanDenial().IsMatch(Last(denied, HanNear)) || HanWideDenial().IsMatch(Last(denied, HanFar));
    }

    private static string Last(string text, int count) => text[Math.Max(0, text.Length - count)..];

    /// <summary>
    /// Words holding a guard's characters without its meaning: "constantly", "not only", "very", "unlimited", "others",
    /// "shows that", "novel", "that is to say", "can … for"; the speaker's own view ("我认为"); and "even without …"
    /// (不用燃料就能), which denies the means and not the claim.
    /// </summary>
    [GeneratedRegex(
        "不得不|不错|不同(?!意)|不过|不但|不仅|不管|不论|不断|不停|不光|不只|不少|不久|不禁|不愧|差不多|非常|非洲|除非|无非|没错|没准|"
        + "无论|无限|无穷|无数|无比|无疑|无尽|无所谓|未来|特别|区别|分别|个别|级别|类别|性别|差别|别人|别的|别处|"
        + "说明|说服|说不定|小说|说到|说白|说真|说实|说起|来说|就是说|可以说|应该说|换句话说|老实说|比如说|例如说|比方说|按理说|一般说|这么说|这样说|那么说|"
        + "[可所足难]以为|"
        + "(?<![对跟和向给诉])(?:我们?|咱们?)(?:个人|也|都|就|还是|还|一直|真的|自己)*(?:认为|觉得|相信|说|想要|主张)|"
        + "(?:不用|不需要?|不必|不靠|不加|不费|不花|没有?|无需|无须)[^ ]{0,8}?(?:就|也|却|照样)(?=能|会|可|$)",
        RegexOptions.CultureInvariant)]
    private static partial Regex HanInnocent();

    [GeneratedRegex(
        "说|声称|宣称|自称|号称|谎称|坚称|坚持|据称|认为|以为|觉得|相信|坚信|认定|断言|吹嘘|吹牛|主张|写道|写着|所谓|[他她们人者士生师]表示",
        RegexOptions.CultureInvariant)]
    private static partial Regex HanReport();

    [GeneratedRegex("(?:说|说法|认为|觉得|以为|声称|坚称|写道|看来)$", RegexOptions.CultureInvariant)]
    private static partial Regex HanSpeaker();

    [GeneratedRegex("[不没沒非无未别否]", RegexOptions.CultureInvariant)]
    private static partial Regex HanDenial();

    /// <summary>"No … at all" and "cannot possibly" govern their whole clause: 没有任何一台机器能…, 不可能既省力又省功, 没有因为省力而省功.</summary>
    [GeneratedRegex("没有(?:任何|哪|一|什么)|任何.*[都也][不没无]|不可能|无法|没法|没办法|(?:不是|不|没有|没)因为", RegexOptions.CultureInvariant)]
    private static partial Regex HanWideDenial();

    [GeneratedRegex("^.*(?:而是|反而|但|却|所以|因此|(?<!不是|不|没有|没)因为)", RegexOptions.CultureInvariant)]
    private static partial Regex HanTurn();

    private const string Flatly =
        "(?:都|也|并|完全|根本|显然|明显|其实|当然)*(?<![对不没])(?:不对|不正确|不成立|不是真的|是错的|是错误的|是不对的|是不正确的|是假的|"
        + "是?不可能的?|是?做不到的?|是?办不到的?|是?不存在的?|是不行的|是?没有的事";

    /// <summary>
    /// A flat rejection straight after the claim, in its clause: "…是错的", "…的说法不对". It must end the clause, so
    /// the tag questions "不对吗" and "对不对" are not one.
    /// </summary>
    [GeneratedRegex("^(?:的[^ ]{1,4}?|这[^ ]{0,4}?)?" + Flatly + ")(?= |$)", RegexOptions.CultureInvariant)]
    private static partial Regex HanRejectedHere();

    /// <summary>The same as the whole of the next clause: "…，不对", "…，这话是错的". One that names its own subject ("…，博士错了") rejects something else.</summary>
    [GeneratedRegex(
        "^(?:的[^ ]{1,4})? (?:[这那](?:[种个句]?(?:说法|想法|看法|观点|话))?)?" + Flatly + "|错了?|大错特错)(?= |$)",
        RegexOptions.CultureInvariant)]
    private static partial Regex HanRejectedNext();

    // ---------------------------------------------------------------- languages written with spaces

    // Up to two words of the same clause may stand between the claim and its denial ("выигрыш в работе здесь
    // невозможен"), but not one that starts another thought ("и", "y"). A bare "no hay" or "не будет" must also end the
    // clause or go on to a place or time, or it may be denying something else; and "не может" counts only when the
    // claim is its own verb ("трение исчезнуть не может").
    [GeneratedRegex(
        "\\G\\w*(?: (?!(?:y|e|o|u|que|pero|porque|si|cuando|para|pues|asi) )\\w+){0,2} (?:"
        + "no (?:hay|existen?|ocurren?|pasa|se (?:consigue|obtiene|logra|crea))(?= ?$| (?:nunca|jamas|en|aqui|tampoco) )"
        + "|(?:es|son) (?:imposibles?|falso|mentira)\\b|no (?:es (?:posible|verdad|cierto|asi)|puede ser)\\b)",
        RegexOptions.CultureInvariant)]
    private static partial Regex SpanishRejected();

    [GeneratedRegex(
        "(?:desaparec|elimin|quita|suprim|acaba).*? (?:(?:solo |solamente )?(?:en parte|parcialmente)|(?:no|nunca) (?:del todo|por completo|completamente))\\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex SpanishInPart();

    [GeneratedRegex(
        "\\G(?:\\w*(?: (?!(?:и|а|но|или|что|чтобы|если|когда|потому|поэтому|значит) )\\w+){0,2} (?:"
        + "(?:не (?:становится|стало|станет|бывает|будет|получается|получится|появляется|появится|выходит|выидет|существует|происходит"
        + "|бер[уе]тся|созда[ею]тся|возника[ею]т)|отсутству[ею]т|нет)"
        + "(?= ?$| (?:от|при|из|в|на|за|никогда|нигде|тут|здесь) )"
        + "|невозмож(?:ен|на|но|ны)\\b|неправда\\b|неверно\\b|не может быть\\b|рав(?:ен|на|но|ны) нулю\\b)"
        + "|\\w*(?:(?<=т[ьи]|чь)|(?<=ться))(?: (?:совсем|полностью|целиком|никак|просто|вообще|никогда)){0,2} не мо(?:жет|гут)(?= ?$))",
        RegexOptions.CultureInvariant)]
    private static partial Regex RussianRejected();

    [GeneratedRegex(
        "(?:исчез|устран|убира|уничтож|пропада).*? (?:не (?:полностью|целиком|совсем|до конца)|(?:только |лишь )?(?:частично|отчасти))\\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex RussianInPart();

    /// <summary>One language's guards. Entries may be phrases, and are folded here, so they are written as spelt.</summary>
    private sealed class WordGuards
    {
        private readonly string[] _near;
        private readonly string[] _far;
        private readonly string? _adjacent;
        private readonly string[] _innocent;
        private readonly HashSet<string> _turns;
        private readonly string[] _clauseDenials;
        private readonly HashSet<string> _links;
        private readonly Regex _rejected;
        private readonly Regex _inPart;

        public WordGuards(
            string that,
            string[] denials,
            string[] reports,
            string[] quoted,
            string? adjacent,
            string[] innocent,
            string[] turns,
            string[] clauseDenials,
            string[] links,
            Regex rejected,
            Regex inPart)
        {
            _clauseDenials = [.. clauseDenials.Select(AnswerText.Normalise)];
            _links = [.. links];
            _rejected = rejected;
            _inPart = inPart;
            _near = [.. denials.Concat(reports).Select(AnswerText.Normalise)];
            _far = [.. reports.Select(r => $"{r} {that}").Concat(quoted).Select(AnswerText.Normalise)];
            _adjacent = adjacent;
            _innocent = [.. innocent.Select(AnswerText.Normalise)];
            _turns = [.. turns];
        }

        public bool Cover(FoldedAnswer answer, int start, int end)
        {
            // "It disappears only in part" says that it does not disappear.
            var stop = answer.ClauseEnd(end);
            if (_rejected.IsMatch(answer.Text[..stop], answer.AfterWord(end)) || _inPart.IsMatch(answer.Text[start..stop]))
            {
                return true;
            }

            var clause = Words(answer.ClauseBefore(start));
            clause = clause[(Array.FindLastIndex(clause, w => _turns.Contains(w) || _links.Contains(w)) + 1)..];
            return Holds(clause.TakeLast(Far), _clauseDenials) || CoverBefore(answer.Text[..start]);
        }

        private bool CoverBefore(string before)
        {
            foreach (var phrase in _innocent)
            {
                before = before.Replace(phrase, " _ ", StringComparison.Ordinal);
            }

            // Nothing said before a "but" reaches past it.
            var words = Words(before);
            words = words[(Array.FindLastIndex(words, _turns.Contains) + 1)..];
            if (words.Length == 0)
            {
                return false;
            }

            var near = words.TakeLast(Near).ToList();
            return near.Any(Common.Contains)
                || near[^1] == _adjacent
                || Holds(near, _near)
                || Holds(words.TakeLast(Far), _far);
        }

        private static bool Holds(IEnumerable<string> words, string[] guards)
        {
            var window = $" {string.Join(' ', words)} ";
            return guards.Any(g => window.Contains(g, StringComparison.Ordinal));
        }
    }
}
