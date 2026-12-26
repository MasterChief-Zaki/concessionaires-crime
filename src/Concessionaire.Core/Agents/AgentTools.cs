using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Agents;

/// <summary>The tools offered to agent models.</summary>
public static class AgentTools
{
    public const string Say = "say";
    public const string SayBeat = "say_beat";
    public const string Ask = "ask";
    public const string Pass = "pass";
    public const string Reveal = "reveal";
    public const string NoteBelief = "note_belief";
    public const string AdjustAttitude = "adjust_attitude";
    public const string MoveTo = "move_to";

    public static IReadOnlyList<ToolDefinition> All { get; } =
    [
        new(Say,
            "Speak in character, in the output locale, to everyone present or to one actor. Ends your turn.",
            """{"type":"object","properties":{"text":{"type":"string","description":"What you say aloud, 1-3 sentences."},"to":{"type":"string","description":"Optional actor id to address."}},"required":["text"]}"""),
        new(SayBeat,
            "Speak an authored story line by its beat id. Prefer this for required beats. Ends your turn.",
            """{"type":"object","properties":{"beat_id":{"type":"string"},"to":{"type":"string","description":"Optional actor id to address."}},"required":["beat_id"]}"""),
        new(Ask,
            "Ask a scripted character one question from their menu. Ends your turn.",
            """{"type":"object","properties":{"npc":{"type":"string","description":"The scripted character's id."},"question_id":{"type":"string"}},"required":["npc","question_id"]}"""),
        new(Pass,
            "Stay silent this turn. Ends your turn.",
            """{"type":"object","properties":{}}"""),
        new(Reveal,
            "Share a clue you know, by fact id, when your secrets allow it. Then say something.",
            """{"type":"object","properties":{"fact_id":{"type":"string"}},"required":["fact_id"]}"""),
        new(NoteBelief,
            "Privately record or update a belief.",
            """{"type":"object","properties":{"key":{"type":"string"},"text":{"type":"string"},"confidence":{"type":"number","minimum":0,"maximum":1}},"required":["key","text","confidence"]}"""),
        new(AdjustAttitude,
            "Privately adjust your trust (-1..1) and fear (0..1) of an actor by small deltas.",
            """{"type":"object","properties":{"actor":{"type":"string"},"trust_delta":{"type":"number"},"fear_delta":{"type":"number"}},"required":["actor","trust_delta","fear_delta"]}"""),
        new(MoveTo,
            "Walk to a connected place by location id. Ends your turn.",
            """{"type":"object","properties":{"location":{"type":"string"}},"required":["location"]}"""),
    ];

    /// <summary>All an agent is offered when it is only asked for a passing remark: to make it, or not.</summary>
    public static IReadOnlyList<ToolDefinition> Remark { get; } =
    [
        new(Say,
            "Make your remark aloud, in character, in the output locale. Ends your turn.",
            """{"type":"object","properties":{"text":{"type":"string","description":"The words you say aloud: one short sentence."}},"required":["text"]}"""),
        All.Single(t => t.Name == Pass),
    ];
}
