using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Tutorial;

/// <summary>
/// One offline case in the Tutorial picker, as listed in <see cref="OfflineCaseIndex"/>. Paths are relative to the
/// game's content folder (<c>res://content/</c>): <see cref="Case"/> holds <c>{locale}</c> and <see cref="Npcs"/>
/// holds <c>{npc}</c>. <see cref="TitleKey"/> and <see cref="BlurbKey"/> are <c>ui.*</c> keys in the game's strings.
/// <see cref="Killers"/> lists who may be the killer; empty means every suspect of the template.
/// </summary>
public sealed record OfflineCaseInfo(
    string Id,
    string TitleKey,
    string BlurbKey,
    string Case,
    string Judge,
    string Text,
    string Npcs)
{
    public const string DefaultTemplate = "investigation/case_template.json";

    /// <summary>The six-slot template the case fills; the shared one unless the case names another.</summary>
    public string Template { get; init; } = DefaultTemplate;

    /// <summary>Optional experiments, separate from the case file identified by a save.</summary>
    public string? TryOuts { get; init; }

    /// <summary>The case's hands (<see cref="AuthoredHands"/>), separate for the same reason.</summary>
    public string? Hands { get; init; }

    /// <summary>
    /// The topic's field (<see cref="TopicField"/>), which decides the rooms its puzzles lie in. It is here and not in
    /// the case files because a save holds its case file's checksum.
    /// </summary>
    public string? Field { get; init; }

    public IReadOnlyList<string> Killers { get; init; } = [];

    /// <summary>The case file for a locale; unknown locales resolve to a shipped one.</summary>
    public string CasePath(string locale) => Case.Replace("{locale}", Locales.Resolve(locale).Code, StringComparison.Ordinal);

    /// <summary>The scripted menu of a witness or suspect.</summary>
    public string DialoguePath(string npcId) => Npcs.Replace("{npc}", npcId, StringComparison.Ordinal);
}

/// <summary>
/// The offline cases the Tutorial entry offers, in order, read from <see cref="Path"/>. Adding a case is adding its
/// content folder and an entry here (plus its title and blurb strings): nothing in code names a case but the
/// <see cref="DefaultId"/> that <c>--tutorial</c> starts. JSON shape:
/// <c>{"cases": [{"id": "...", "titleKey": "ui...", "blurbKey": "ui...", "case": "dir/case.{locale}.json",
/// "judge": "dir/judge.json", "text": "dir/text.json", "npcs": "dir/npcs/{npc}.json", "killers": ["gamal", "samir"]}]}</c>.
/// </summary>
public sealed partial class OfflineCaseIndex
{
    public const string Path = "offline_cases.json";

    /// <summary>The Game Development case: the one <c>--tutorial</c> starts.</summary>
    public const string DefaultId = "game-development";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private OfflineCaseIndex(IReadOnlyList<OfflineCaseInfo> cases) => Cases = cases;

    public IReadOnlyList<OfflineCaseInfo> Cases { get; }

    /// <summary>Parses and checks the index. Throws <see cref="FormatException"/> naming every problem.</summary>
    public static OfflineCaseIndex Parse(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        Root? root;
        try
        {
            root = JsonSerializer.Deserialize<Root>(json, Options);
        }
        catch (JsonException exception)
        {
            throw new FormatException($"The offline case index is not valid: {exception.Message}", exception);
        }

        var cases = root?.Cases ?? throw new FormatException("The offline case index has no cases.");
        var problems = new List<string>();
        if (cases.Count == 0)
        {
            problems.Add("The index lists no case.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < cases.Count; i++)
        {
            var c = cases[i];
            var at = $"cases[{i}]";
            if (c is null)
            {
                problems.Add($"{at}: is empty.");
                continue;
            }

            if (c.Id is null || !IdPattern().IsMatch(c.Id))
            {
                problems.Add($"{at}: the id '{c.Id}' must be lower-case letters, digits and dashes.");
            }
            else if (!seen.Add(c.Id))
            {
                problems.Add($"{at}: the id '{c.Id}' is listed twice.");
            }

            foreach (var (name, key) in new[] { ("titleKey", c.TitleKey), ("blurbKey", c.BlurbKey) })
            {
                if (key is null || !key.StartsWith("ui.", StringComparison.Ordinal))
                {
                    problems.Add($"{at}: {name} must be a ui.* string key.");
                }
            }

            foreach (var (name, path, token) in new[]
            {
                ("case", c.Case, "{locale}"), ("judge", c.Judge, null), ("text", c.Text, null), ("npcs", c.Npcs, "{npc}"), ("template", c.Template, null),
            })
            {
                if (!IsContentPath(path))
                {
                    problems.Add($"{at}: {name} '{path}' must be a relative .json path inside the content folder.");
                }
                else if (token is not null && !path!.Contains(token, StringComparison.Ordinal))
                {
                    problems.Add($"{at}: {name} '{path}' must hold {token}.");
                }
            }

            if (c.TryOuts is not null && !IsContentPath(c.TryOuts))
            {
                problems.Add($"{at}: tryOuts must be a relative .json path inside the content folder.");
            }

            if (c.Hands is not null && !IsContentPath(c.Hands))
            {
                problems.Add($"{at}: hands must be a relative .json path inside the content folder.");
            }

            if (c.Field is not null && TopicField.Parse(c.Field) != c.Field)
            {
                problems.Add($"{at}: '{c.Field}' is not a field.");
            }

            if (c.Killers is null || c.Killers.Any(string.IsNullOrWhiteSpace) || c.Killers.Distinct(StringComparer.Ordinal).Count() != c.Killers.Count)
            {
                problems.Add($"{at}: killers must be distinct suspect ids.");
            }
        }

        if (problems.Count > 0)
        {
            throw new FormatException("The offline case index does not hold together: " + string.Join(" ", problems));
        }

        return new OfflineCaseIndex(cases);
    }

    /// <summary>The case with <paramref name="id"/>, or null.</summary>
    public OfflineCaseInfo? Find(string? id) => Cases.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));

    /// <summary>Whether <paramref name="id"/> could name an offline case (and so a save file).</summary>
    public static bool IsValidId(string? id) => id is not null && IdPattern().IsMatch(id);

    private static bool IsContentPath(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && path.EndsWith(".json", StringComparison.Ordinal)
        && !path.Contains("://", StringComparison.Ordinal)
        && !path.StartsWith('/')
        && !path.Contains('\\', StringComparison.Ordinal)
        && !path.Split('/').Contains("..", StringComparer.Ordinal);

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex IdPattern();

    private sealed record Root(IReadOnlyList<OfflineCaseInfo>? Cases);
}
