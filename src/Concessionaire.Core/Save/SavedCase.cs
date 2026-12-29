using System;
using System.Collections.Generic;
using System.Text.Json;
using Concessionaire.Core.Case;
using Concessionaire.Core.Flow;

namespace Concessionaire.Core.Save;

/// <summary>
/// The one rule for which case a save, its backup and the closed case beside it belong to. A case written by a model is
/// its file, to the letter. An offline case is its id, its killer and its structure
/// (<see cref="CaseWording.Structure"/>): it has a file in every language, and a corrected word must not cost a save.
/// </summary>
public static class SavedCase
{
    private const string StructurePrefix = "structure:";

    /// <summary>
    /// The structure of every offline case from its first version until saves began to hold it. A save from before that
    /// holds the hash of the case file instead, and is of this structure. These stay as they are when a case changes.
    /// </summary>
    private static readonly Dictionary<string, string> BeforeStructures = new(StringComparer.Ordinal)
    {
        ["game-development"] = "8d1879d978e258044dd0662217fdccfd82023cad0f962ebf98dead89fd9a827d",
        ["simple-machines"] = "25b4b1ffe892e4c60cc92d84b16ea9f808f7fd92f41dcb12a757c0ba1fadb067",
    };

    /// <summary>What a save holds of its case file (<see cref="SaveGame.CaseHash"/>).</summary>
    /// <exception cref="JsonException">The text is no case.</exception>
    /// <exception cref="ArgumentException">The case lacks a part.</exception>
    public static string HashOf(SaveMode mode, string caseJson)
    {
        ArgumentNullException.ThrowIfNull(caseJson);
        return mode == SaveMode.Tutorial
            ? StructurePrefix + SaveJson.Sha256(CaseWording.Structure(CaseJson.DeserializeCase(caseJson)))
            : SaveJson.Sha256(caseJson);
    }

    /// <summary>Whether <paramref name="game"/> continues the case whose file now reads <paramref name="caseJson"/>. The killer is checked where the case is loaded.</summary>
    internal static bool Fits(SaveGame game, string caseJson)
    {
        // Untouched since the save: always for a written case, and for an offline one from before structures were kept.
        if (Same(SaveJson.Sha256(caseJson), game.CaseHash))
        {
            return true;
        }

        try
        {
            return game.Mode == SaveMode.Tutorial && Same(HashOf(game.Mode, caseJson), Known(game.CaseHash, game.OfflineCaseId));
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or FormatException)
        {
            return false;
        }
    }

    internal static bool Same(SaveGame a, SaveGame b) =>
        Same(a.Mode, a.OfflineCaseId, a.KillerId, a.CaseHash, b)
        && (a.Mode == SaveMode.Tutorial || string.Equals(a.CaseFile, b.CaseFile, StringComparison.Ordinal));

    internal static bool Same(ClosedCase closed, SaveGame game) =>
        Same(closed.Mode, closed.OfflineCaseId, closed.Debrief.KillerId, closed.CaseHash, game);

    private static bool Same(SaveMode mode, string? offlineCaseId, string? killerId, string hash, SaveGame game) =>
        mode == game.Mode
        && string.Equals(offlineCaseId, game.OfflineCaseId, StringComparison.Ordinal)
        && (mode != SaveMode.Tutorial || string.Equals(killerId, game.KillerId, StringComparison.Ordinal))
        && Same(Known(hash, offlineCaseId), Known(game.CaseHash, game.OfflineCaseId));

    private static string Known(string hash, string? offlineCaseId) =>
        offlineCaseId is not null && !hash.StartsWith(StructurePrefix, StringComparison.Ordinal) && BeforeStructures.TryGetValue(offlineCaseId, out var structure)
            ? StructurePrefix + structure
            : hash;

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
