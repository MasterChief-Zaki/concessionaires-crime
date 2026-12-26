using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Concessionaire.Core.Content;

namespace Concessionaire.Core.Tests.Story;

/// <summary>The story's text as it ships: the game's strings and each offline case's own lines, by text ID and language.</summary>
internal static class ShippedText
{
    public const string Strings = "strings.csv";
    public const string GameDevelopment = "tutorial/tutorial_text.json";
    public const string SimpleMachines = "simple-machines/text.json";

    /// <summary>Every file that tells the night, under <c>game/content</c>.</summary>
    public static readonly string[] Files = [Strings, GameDevelopment, SimpleMachines];

    private static readonly Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> Loaded =
        Files.ToDictionary(f => f, Load, StringComparer.Ordinal);

    /// <summary>Every line of <paramref name="file"/>: text ID, then language, then the words.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Lines(string file) => Loaded[file];

    public static string Line(string file, string id, string locale) => Loaded[file][id][locale];

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Load(string file)
    {
        var text = File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", file), Encoding.UTF8);
        if (file != Strings)
        {
            using var json = JsonDocument.Parse(text);
            return json.RootElement.GetProperty("lines").EnumerateObject().ToDictionary(
                line => line.Name,
                IReadOnlyDictionary<string, string> (line) => line.Value.EnumerateObject()
                    .ToDictionary(cell => cell.Name, cell => cell.Value.GetString()!, StringComparer.Ordinal),
                StringComparer.Ordinal);
        }

        var rows = CsvTable.Parse(text);
        return rows.Skip(1).ToDictionary(
            row => row[0],
            IReadOnlyDictionary<string, string> (row) => rows[0].Zip(row).Skip(1)
                .ToDictionary(cell => cell.First, cell => cell.Second, StringComparer.Ordinal),
            StringComparer.Ordinal);
    }
}
