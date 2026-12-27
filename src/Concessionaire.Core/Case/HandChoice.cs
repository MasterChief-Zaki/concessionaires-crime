using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>
/// Which mechanic each slot of a case is asked for. A slot whose kind has one puzzle always asks for it, and the writer
/// leaves it out where the idea does not fit. Where several could serve, Core takes the first in its own order that the
/// model named for the idea. No mechanic comes twice, at most two are machines, and Take One Away and The Three Sheets
/// are never in one case. What is left stays on paper.
/// </summary>
public static class HandChoice
{
    public const int MostMachines = 2;

    /// <summary>A definition, or a before and after. Fitting machines go first, then The Notched Cards.</summary>
    private static readonly IReadOnlyList<HandMechanic> Definition =
    [
        HandMechanics.Knight,
        HandMechanics.Arm,
        HandMechanics.Taps,
        HandMechanics.Valves,
        HandMechanics.Shadows,
        HandMechanics.Records,
        HandMechanics.Drum,
        HandMechanics.Star,
        HandMechanics.Rods,
        HandMechanics.Sheets,
    ];

    /// <summary>Several causes of one result. Fitting machines go last.</summary>
    private static readonly IReadOnlyList<HandMechanic> Causes =
    [
        HandMechanics.Remove,
        HandMechanics.Knight,
        HandMechanics.Arm,
        HandMechanics.Taps,
        HandMechanics.Valves,
        HandMechanics.Shadows,
        HandMechanics.Records,
        HandMechanics.Drum,
        HandMechanics.Star,
    ];

    /// <summary>The mechanic of every slot, in order; null where the slot stays on paper.</summary>
    public static IReadOnlyList<HandMechanic?> For(CaseTemplate template, IReadOnlyList<TopicIdea> ideas)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(ideas);
        var chosen = new List<HandMechanic?>();
        for (var i = 0; i < template.Slots.Count; i++)
        {
            var named = i < ideas.Count ? ideas[i]?.Mechanics ?? [] : [];
            chosen.Add(Order(template, i).FirstOrDefault(m => (m.Suits.Length == 0 || named.Contains(m.Id, StringComparer.Ordinal)) && Fits(m)));
        }

        return chosen;

        bool Fits(HandMechanic m) =>
            !chosen.Contains(m)
            && (!m.IsMachine || chosen.Count(c => c?.IsMachine == true) < MostMachines)
            && (m is not MarksMechanic || !chosen.OfType<MarksMechanic>().Any());
    }

    /// <summary>What a slot's idea mainly is, as told to the model that orders the ideas.</summary>
    public static string Kind(CaseTemplate template, int index) => Role(template, index) switch
    {
        SlotRole.Last => "a common wrong belief that all the earlier ideas together answer",
        SlotRole.Steps => "steps that depend on each other",
        SlotRole.Kinds => "kinds easily confused",
        SlotRole.Belief => "a common wrong belief",
        SlotRole.Definition => "a definition, or a before and after",
        _ => "several causes of one result",
    };

    private static IReadOnlyList<HandMechanic> Order(CaseTemplate template, int index) => Role(template, index) switch
    {
        SlotRole.Last => [HandMechanics.Own],
        SlotRole.Steps => [HandMechanics.Run],
        SlotRole.Kinds => [HandMechanics.Trays],
        SlotRole.Belief => [HandMechanics.Slats],
        SlotRole.Definition => Definition,
        _ => Causes,
    };

    private static SlotRole Role(CaseTemplate template, int index)
    {
        ArgumentNullException.ThrowIfNull(template);

        // Three earlier ideas are the least the closing puzzle can join.
        return index == template.Slots.Count - 1 && index >= 3 ? SlotRole.Last
            : template.Slots[index].Type switch
            {
                PuzzleType.Sequence => SlotRole.Steps,
                PuzzleType.Match => SlotRole.Kinds,
                PuzzleType.Contradiction => SlotRole.Belief,
                _ => index == 0 ? SlotRole.Definition : SlotRole.Causes,
            };
    }

    private enum SlotRole
    {
        Definition,
        Steps,
        Kinds,
        Belief,
        Causes,
        Last,
    }
}
