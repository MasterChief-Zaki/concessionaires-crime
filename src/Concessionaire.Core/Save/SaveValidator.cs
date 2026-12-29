using System;
using System.Collections.Generic;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Save;

/// <summary>
/// Checks a loaded save against the case and template it claims to continue, before the session is resumed. The
/// progress rules are <see cref="ProgressValidator"/>'s, the same ones a resume enforces (a Tutorial save is offline);
/// this adds the save-level checks: the topic of a written case, the killer of an offline one, and the case path.
/// A stray board pin is not a problem: the board drops it. An empty list means the save fits.
/// </summary>
public static class SaveValidator
{
    public static IReadOnlyList<string> Validate(SaveGame s, GeneratedCase c, CaseTemplate t)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(t);
        var problems = new List<string>();
        // The topic of an offline case is only its title, in the language of the save.
        if (s.Mode == SaveMode.Campaign && !string.Equals(s.Topic, c.Topic, StringComparison.Ordinal))
        {
            problems.Add("The save's topic does not match the case.");
        }

        if (!SaveGame.IsGodotPath(s.CaseFile))
        {
            problems.Add($"The case file '{s.CaseFile}' is not a user:// or res:// path.");
        }

        if (s.Mode == SaveMode.Tutorial && !string.Equals(s.KillerId, c.KillerId, StringComparison.Ordinal))
        {
            problems.Add($"The save's killer '{s.KillerId}' is not the case's killer '{c.KillerId}'.");
        }

        problems.AddRange(ProgressValidator.Validate(s.Progress, c, t, offline: s.Mode == SaveMode.Tutorial));
        return problems.AsReadOnly();
    }
}
