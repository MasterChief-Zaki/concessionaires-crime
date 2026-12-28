using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Concessionaire.Core.Content;
using Concessionaire.Core.Localization;
using Xunit;

namespace Concessionaire.Core.Tests;

public class StringsCsvTests
{
    private static readonly string[] ExpectedHeader = ["keys", "en_GB", "ar_EG", "fr", "es", "ru", "zh_CN"];

    private static IReadOnlyList<IReadOnlyList<string>> Rows { get; } =
        CsvTable.Parse(File.ReadAllText(RepoPaths.StringsCsv, Encoding.UTF8));

    [Fact]
    public void HeaderListsEveryShippedLocale()
    {
        Assert.Equal(ExpectedHeader, Rows[0]);
        Assert.Equal(Locales.All.Select(l => l.Code), Rows[0].Skip(1));
    }

    [Fact]
    public void EveryKeyHasNonEmptyTextInEveryLocale()
    {
        var problems = new List<string>();
        foreach (var row in Rows.Skip(1))
        {
            if (row.Count != ExpectedHeader.Length)
            {
                problems.Add($"{(row.Count > 0 ? row[0] : "<empty row>")}: expected {ExpectedHeader.Length} columns, found {row.Count}");
                continue;
            }

            for (var col = 0; col < ExpectedHeader.Length; col++)
            {
                if (string.IsNullOrWhiteSpace(row[col]))
                {
                    problems.Add($"{row[0]}: empty {ExpectedHeader[col]}");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void KeysAreUnique()
    {
        var duplicates = Rows.Skip(1)
            .GroupBy(r => r[0])
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();
        Assert.Empty(duplicates);
    }

    [Fact]
    public void KeysAreNamespacedAndTrimmed()
    {
        foreach (var row in Rows.Skip(1))
        {
            Assert.Matches(@"^[a-z0-9_]+(\.[a-z0-9_-]+)+$", row[0]);
            Assert.All(row, cell => Assert.Equal(cell.Trim(), cell));
        }
    }

    [Theory]
    [InlineData("ui.menu.campaign")]
    [InlineData("ui.menu.tutorial")]
    [InlineData("ui.menu.options")]
    [InlineData("ui.menu.credits")]
    [InlineData("ui.menu.quit")]
    public void MainMenuKeysExist(string key)
    {
        Assert.Contains(Rows.Skip(1), r => r[0] == key);
    }

    [Fact]
    public void EveryLanguageFillsTheSameGaps()
    {
        foreach (var row in Rows.Skip(1))
        {
            var gaps = row.Skip(1).Select(cell => string.Join(' ', Regex.Matches(cell, @"\{\d\}").Select(m => m.Value).Distinct().Order(System.StringComparer.Ordinal)));
            Assert.True(gaps.Distinct().Count() == 1, $"{row[0]} fills different gaps");
        }
    }

    [Theory]
    [InlineData("ui.report.mark.excellent")]
    [InlineData("ui.report.mark.very_good")]
    [InlineData("ui.report.mark.good")]
    [InlineData("ui.report.mark.good_start")]
    [InlineData("ui.report.mark.open")]
    public void EveryMarkOfTheReportHasAWord(string key) => Assert.Contains(Rows, r => r[0] == key);

    [Fact]
    public void PlaceholdersNameTheirOwnKey()
    {
        foreach (var row in Rows.Skip(1))
        {
            Assert.All(
                row.Skip(1).Where(cell => cell.Contains("PLACEHOLDER", System.StringComparison.Ordinal)),
                cell => Assert.Equal($"[PLACEHOLDER {row[0]}]", cell));
        }
    }

    [Fact]
    public void ArabicColumnIsActuallyArabic()
    {
        // Placeholders awaiting real text are the same in every language.
        foreach (var row in Rows.Skip(1).Where(r => !r[0].StartsWith("ui.key.", System.StringComparison.Ordinal) &&
            r[2] != $"[PLACEHOLDER {r[0]}]"))
        {
            Assert.True(row[2].Any(c => c is >= '؀' and <= 'ۿ'), $"{row[0]} has no Arabic letters in ar_EG");
        }
    }
}
