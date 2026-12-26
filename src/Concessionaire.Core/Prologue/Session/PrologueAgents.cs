using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Concessionaire.Core.Agents;

namespace Concessionaire.Core.Prologue.Session;

/// <summary>
/// Who may add a line of his own in the prologue: the agents' setting, their profiles by speaker ID, and the words none of
/// them may say. An <c>agent:*</c> speaker with no profile here is not put on the model; he keeps his seat and his written
/// lines.
/// </summary>
public sealed record PrologueAgents(AgentSetting Setting, IReadOnlyDictionary<string, AgentProfile> Profiles, UnsaidWords Unsaid)
{
    /// <summary>
    /// Reads the setting, the unsaid words and the profiles. The written lines carry the prologue without a model, so a
    /// file that is missing or broken never stops the game, and nothing stands in for it: it goes to
    /// <paramref name="error"/>, and whoever needed it keeps to his written lines. For a profile that is its agent; for
    /// the setting and the unsaid words it is all of them, and the result is null.
    /// </summary>
    /// <param name="speakers">The content's agent speakers; one left without a profile is an error too.</param>
    /// <param name="settingPath">The setting file.</param>
    /// <param name="unsaidPath">The file of words nobody may say (<see cref="UnsaidWords"/>).</param>
    /// <param name="profilePaths">The profile files, one agent each.</param>
    /// <param name="read">Reads a file's text; throws an <see cref="IOException"/> when it cannot.</param>
    /// <param name="error">Receives each problem.</param>
    public static PrologueAgents? Load(
        IEnumerable<string> speakers,
        string settingPath,
        string unsaidPath,
        IEnumerable<string> profilePaths,
        Func<string, string> read,
        Action<string> error)
    {
        ArgumentNullException.ThrowIfNull(speakers);
        ArgumentNullException.ThrowIfNull(profilePaths);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(error);

        T? Try<T>(string path, Func<string, T> parse)
            where T : class
        {
            try
            {
                return parse(read(path));
            }
            catch (Exception exception) when (exception is IOException or FormatException or JsonException or ArgumentException)
            {
                error($"{path}: {exception.Message}");
                return null;
            }
        }

        var profiles = new Dictionary<string, AgentProfile>(StringComparer.Ordinal);
        foreach (var path in profilePaths)
        {
            if (Try(path, AgentProfile.FromJson) is { } profile)
            {
                profiles[profile.Id] = profile;
            }
        }

        foreach (var speaker in new HashSet<string>(speakers, StringComparer.Ordinal))
        {
            if (!profiles.ContainsKey(speaker))
            {
                error($"{speaker} has no profile, so he keeps to his written lines.");
            }
        }

        var setting = Try(settingPath, AgentSetting.FromJson);
        var unsaid = Try(unsaidPath, UnsaidWords.FromJson);
        if (setting is not null && unsaid is not null)
        {
            return new PrologueAgents(setting, profiles, unsaid);
        }

        error("Without a setting and the words nobody may say every agent keeps to his written lines.");
        return null;
    }
}
