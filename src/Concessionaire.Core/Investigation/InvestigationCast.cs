using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// The five people the investigator meets in the house, by persona id: the translation key of each one's display name
/// (the same names the prologue uses) and the character model that stands in the scene.
/// </summary>
public static class InvestigationCast
{
    private static readonly Dictionary<string, string> NameKeys = new(StringComparer.Ordinal)
    {
        ["gamal"] = "npc.agent_a.name",
        ["samir"] = "npc.agent_b.name",
        ["fouad"] = "npc.static_s1.name",
        ["yassin"] = "npc.static_s2.name",
        ["nawal"] = "npc.static_s3.name",
    };

    /// <summary>The persona ids of everyone in the house.</summary>
    public static IReadOnlyCollection<string> Ids => NameKeys.Keys;

    /// <summary>The translation key of the display name of <paramref name="npcId"/>.</summary>
    /// <exception cref="ArgumentException">Not one of the five.</exception>
    public static string NameKey(string npcId) =>
        NameKeys.TryGetValue(npcId, out var key) ? key : throw new ArgumentException($"'{npcId}' is not in the investigation's cast.", nameof(npcId));

    /// <summary>
    /// The persona id whose display name is <paramref name="nameKey"/>, or null. The prologue names its speakers by the
    /// same keys (<c>agent:A</c> is <c>npc.agent_a.name</c>, Gamal), so this finds the model a prologue speaker wears.
    /// </summary>
    public static string? IdForNameKey(string nameKey)
    {
        foreach (var (id, key) in NameKeys)
        {
            if (key == nameKey)
            {
                return id;
            }
        }

        return null;
    }

    /// <summary>The character scene of <paramref name="npcId"/> (a <c>res://</c> path).</summary>
    /// <exception cref="ArgumentException">Not one of the five.</exception>
    public static string ModelScene(string npcId)
    {
        _ = NameKey(npcId);
        return $"res://art/characters/{npcId}/{npcId}.tscn";
    }
}
