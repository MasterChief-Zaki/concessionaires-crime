using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Prologue.Session;

/// <summary>
/// The words the evening turns on, in every language the game speaks: whom and what the written lines are about, and
/// anything that would point ahead. A line of an agent's own that has one of them in it is not said, whether it tells a
/// secret, gets ahead of the story or makes something up; what is left to it is small talk. It guards a locked secret of
/// the agent's as any other speech is guarded (<see cref="PhraseLeakGuard"/>).
/// <para>
/// The list is content: a JSON object of word lists by language. All of it applies whatever language is being spoken. A
/// word is matched whole, without case, accents or punctuation; <c>*</c> at its start or end stands for whatever is joined
/// to it there. Chinese has no spaces, so a word with Chinese characters is found anywhere.
/// </para>
/// </summary>
public sealed class UnsaidWords : ILeakGuard
{
    private readonly PhraseLeakGuard _secrets = new();
    private readonly List<(string Word, string Find, bool Unspaced)> _words;

    /// <exception cref="FormatException">There are no words, or one of them is blank.</exception>
    public UnsaidWords(IEnumerable<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        _words = words.Select(Read).ToList();
        if (_words.Count == 0)
        {
            throw new FormatException("The list of words nobody may say is empty.");
        }
    }

    /// <summary>Reads the word lists (JSON, by language).</summary>
    /// <exception cref="FormatException">The file is not such a list, or a list or a word in it is blank.</exception>
    public static UnsaidWords FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        Dictionary<string, string[]?>? lists;
        try
        {
            lists = JsonSerializer.Deserialize<Dictionary<string, string[]?>>(json);
        }
        catch (JsonException exception)
        {
            throw new FormatException($"The list of words nobody may say is not valid JSON: {exception.Message}", exception);
        }

        if (lists?.FirstOrDefault(l => l.Value is null or { Length: 0 }).Key is { } empty)
        {
            throw new FormatException($"The list of words nobody may say has none in '{empty}'.");
        }

        return new UnsaidWords(lists?.Values.SelectMany(l => l!) ?? []);
    }

    /// <summary>The first word in <paramref name="text"/> that nobody may say, or null.</summary>
    public string? Find(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var spoken = PhraseLeakGuard.Normalise(text);
        var unspaced = spoken.Replace(" ", string.Empty, StringComparison.Ordinal);
        return _words.Find(w => (w.Unspaced ? unspaced : spoken).Contains(w.Find, StringComparison.Ordinal)).Word;
    }

    public AgentSecret? FindLeak(string text, IEnumerable<AgentSecret> lockedSecrets) =>
        _secrets.FindLeak(text, lockedSecrets)
        ?? (Find(text) is { } word ? new AgentSecret("unsaid", word, SecretPolicy.Guard) : null);

    private static (string Word, string Find, bool Unspaced) Read(string word)
    {
        var core = PhraseLeakGuard.Normalise(word ?? string.Empty).Trim();
        if (core.Length == 0)
        {
            throw new FormatException("The list of words nobody may say has a blank one.");
        }

        return core.Any(Han.Is)
            ? (word!, core.Replace(" ", string.Empty, StringComparison.Ordinal), true)
            : (word!, (word!.StartsWith('*') ? string.Empty : " ") + core + (word.EndsWith('*') ? string.Empty : " "), false);
    }
}
