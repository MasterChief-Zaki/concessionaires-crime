using System;
using System.IO;

namespace Concessionaire.Core.Tests;

internal static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    public static string StringsCsv => Path.Combine(Root, "game", "content", "strings.csv");

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Concessionaire.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Could not find the repository root.");
    }
}
