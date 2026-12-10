using System;
using System.Globalization;
using System.IO;

namespace Concessionaire.Core.Case;

/// <summary>Saves generated cases as JSON files so they can be replayed, inspected and used in tests.</summary>
public sealed class CaseStore(string directory)
{
    private readonly string _directory = string.IsNullOrWhiteSpace(directory)
        ? throw new ArgumentException("The case directory is required.", nameof(directory))
        : directory;

    /// <summary>Writes <c>case-yyyyMMdd-HHmmss.json</c> (UTC creation time) and returns its path. A clash gets a numeric suffix.</summary>
    public string Save(GeneratedCase c)
    {
        ArgumentNullException.ThrowIfNull(c);
        Directory.CreateDirectory(_directory);
        var stem = "case-" + c.CreatedAt.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var path = Path.Combine(_directory, stem + ".json");
        for (var n = 2; File.Exists(path); n++)
        {
            path = Path.Combine(_directory, $"{stem}-{n}.json");
        }

        File.WriteAllText(path, CaseJson.Serialize(c));
        return path;
    }

    public GeneratedCase Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return CaseJson.DeserializeCase(File.ReadAllText(path));
    }
}
