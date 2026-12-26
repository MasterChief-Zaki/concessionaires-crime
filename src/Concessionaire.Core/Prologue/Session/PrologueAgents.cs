using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Concessionaire.Core.Agents;

namespace Concessionaire.Core.Prologue.Session;

/// <summary>
/// Who speaks for himself in the prologue: the agents' setting, and their profiles by speaker ID. An
/// <c>agent:*</c> speaker with no profile here is not put on the model; he keeps his seat and his written lines.
/// </summary>
public sealed record PrologueAgents(AgentSetting Setting, IReadOnlyDictionary<string, AgentProfile> Profiles)
{
    /// <summary>
    /// Reads the setting and the profiles. The written lines carry the prologue without a model, so a file that is
    /// missing or broken never stops the game, and nothing stands in for it: it goes to <paramref name="error"/>, and
    /// whoever needed it keeps to his written lines. For a profile that is its agent; for the setting it is all of
    /// them, and the result is null.
    /// </summary>
    /// <param name="speakers">The content's agent speakers; one left without a profile is an error too.</param>
    /// <param name="settingPath">The setting file.</param>
    /// <param name="profilePaths">The profile files, one agent each.</param>
    /// <param name="read">Reads a file's text; throws an <see cref="IOException"/> when it cannot.</param>
    /// <param name="error">Receives each problem.</param>
    public static PrologueAgents? Load(
        IEnumerable<string> speakers, string settingPath, IEnumerable<string> profilePaths, Func<string, string> read, Action<string> error)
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

        if (Try(settingPath, AgentSetting.FromJson) is { } setting)
        {
            return new PrologueAgents(setting, profiles);
        }

        error("Without a setting every agent keeps to his written lines.");
        return null;
    }
}
