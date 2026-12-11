using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Concessionaire.Core.Tests;

/// <summary>
/// Linux file systems are case-sensitive and Windows is not, so a <c>res://</c> path whose case differs
/// from the file on disk works on Windows and fails on Linux. Every literal in the game's sources must
/// match the disk exactly, segment by segment; this runs on both systems so Windows catches it first.
/// </summary>
public sealed partial class ResPathCaseTests
{
    private static readonly string[] Extensions = [".cs", ".tscn", ".tres", ".godot", ".cfg", ".gdshader", ".json", ".csv"];

    [Fact]
    public void ResPathLiteralsMatchTheCaseOnDisk()
    {
        var game = Path.Combine(RepoPaths.Root, "game");
        var checkedPaths = 0;
        var mismatches = new List<string>();
        foreach (var file in SourceFiles(game))
        {
            foreach (Match match in ResLiteral().Matches(File.ReadAllText(file)))
            {
                // An interpolated path is checked up to its first placeholder.
                var path = match.Groups["path"].Value.Split('{')[0];
                if (path.StartsWith(".godot/", StringComparison.Ordinal) || path.Length == 0)
                {
                    continue;
                }

                checkedPaths++;
                if (CaseMismatch(game, path) is { } wrong)
                {
                    mismatches.Add($"{Path.GetRelativePath(RepoPaths.Root, file)}: res://{path} ({wrong})");
                }
            }
        }

        Assert.True(checkedPaths > 100, $"Only {checkedPaths} res:// literals were found; the scan is looking in the wrong place.");
        Assert.True(mismatches.Count == 0, "res:// paths whose case differs from the disk:\n" + string.Join('\n', mismatches));
    }

    [Fact]
    public void ACaseMismatchIsFound()
    {
        var game = Path.Combine(RepoPaths.Root, "game");

        Assert.Null(CaseMismatch(game, "project.godot"));
        Assert.Equal("'Project.godot' is 'project.godot' on disk", CaseMismatch(game, "Project.godot"));
        Assert.Null(CaseMismatch(game, "no_such_folder/at_all.tscn"));
    }

    /// <summary>
    /// Null when every segment of <paramref name="path"/> that exists matches the disk ordinally, or
    /// when it does not exist at all (an optional file is not a case error); otherwise what is wrong.
    /// </summary>
    private static string? CaseMismatch(string root, string path)
    {
        var current = root;
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Directory.Exists(current))
            {
                return null;
            }

            var names = Directory.EnumerateFileSystemEntries(current).Select(Path.GetFileName).ToList();
            if (names.Contains(segment, StringComparer.Ordinal))
            {
                current = Path.Combine(current, segment);
                continue;
            }

            var onDisk = names.FirstOrDefault(n => string.Equals(n, segment, StringComparison.OrdinalIgnoreCase));
            return onDisk is null ? null : $"'{segment}' is '{onDisk}' on disk";
        }

        return null;
    }

    private static IEnumerable<string> SourceFiles(string game) =>
        Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories)
            .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !Path.GetRelativePath(game, f).Replace('\\', '/').StartsWith(".godot/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    [GeneratedRegex("""res://(?<path>[^"'\s)\]]*)""")]
    private static partial Regex ResLiteral();
}
