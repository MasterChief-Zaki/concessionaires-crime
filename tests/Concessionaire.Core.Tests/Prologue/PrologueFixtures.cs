using System.Collections.Generic;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Voice;

namespace Concessionaire.Core.Tests.Prologue;

/// <summary>Small hand-built content and fakes for the director tests.</summary>
internal static class PrologueFixtures
{
    /// <summary>Lines last 2 s; a listened-to group pauses 1 s between lines, an idle one 5 s.</summary>
    public static PrologueTiming Timing { get; } = new(LineSeconds: 2, LineGap: 1, RepeatDelay: 5, AmbientInterval: 4);

    /// <summary>
    /// g1 (scripted, zone Z1): beats b1, b2 by static:S1; chatter c1 by filler:f1 answers b1.
    /// g2 (agentic, zone Z2): beat b3 by agent:A, chatter c2 by filler:f2; starts 0.5 s later.
    /// </summary>
    public static PrologueContent TwoGroups(IReadOnlyList<LineSpec>? ambient = null) => new(
        IsPlaceholder: true,
        Timing,
        new Dictionary<string, string>
        {
            ["static:S1"] = "name.s1",
            ["agent:A"] = "name.a",
            ["filler:f1"] = "name.f1",
            ["filler:f2"] = "name.f2",
            ["filler:f3"] = "name.f3",
        },
        [
            new ConversationGroupSpec(
                "g1",
                "Z1",
                [new LineSpec("b1", "static:S1"), new LineSpec("b2", "static:S1")],
                [new LineSpec("c1", "filler:f1", After: "b1")],
                new Dictionary<string, string> { ["static:S1"] = "Seat_1a", ["filler:f1"] = "Seat_1b" }),
            new ConversationGroupSpec(
                "g2",
                "Z2",
                [new LineSpec("b3", "agent:A")],
                [new LineSpec("c2", "filler:f2")],
                new Dictionary<string, string> { ["agent:A"] = "Seat_2a", ["filler:f2"] = "Seat_2b" },
                StartOffset: 0.5),
        ],
        new Dictionary<string, IReadOnlyList<string>> { ["agent:A"] = ["a1", "a2"] },
        ambient ?? []);

    /// <summary>
    /// <see cref="TwoGroups"/> with a second beat b4 for agent:A in g2.
    /// </summary>
    public static PrologueContent AgentWithTwoBeats()
    {
        var content = TwoGroups();
        var g2 = content.Groups[1] with { Beats = [new LineSpec("b3", "agent:A"), new LineSpec("b4", "agent:A")] };
        return content with { Groups = [content.Groups[0], g2] };
    }

    /// <summary><see cref="TwoGroups"/> with g1's b1 lasting 10 s, to step in and out of one long beat.</summary>
    public static PrologueContent LongFirstBeat()
    {
        var content = TwoGroups();
        var g1 = content.Groups[0] with { Beats = [new LineSpec("b1", "static:S1", 10), new LineSpec("b2", "static:S1")] };
        return content with { Groups = [g1, content.Groups[1]] };
    }

    public sealed class Text : ILineText
    {
        public string Resolve(string lineId, string locale) => $"{lineId}@{locale}";
    }

    /// <summary>Recorded lines, by line ID, in every locale.</summary>
    public sealed class Clips(params (string LineId, double Seconds)[] clips) : IVoicedLines
    {
        public double? SecondsFor(string lineId, string locale)
        {
            foreach (var clip in clips)
            {
                if (clip.LineId == lineId)
                {
                    return clip.Seconds;
                }
            }

            return null;
        }
    }

    public sealed class Gate : IStairGate
    {
        public int Opened { get; private set; }

        public void Open() => Opened++;
    }

    public sealed class Ears : IOverhearListener
    {
        public List<OverheardLine> Lines { get; } = [];

        public void Overhear(OverheardLine line) => Lines.Add(line);
    }

    /// <summary>An agent host that answers only when told it is ready.</summary>
    public sealed class Agent : IAgentChatterSource
    {
        public bool Ready { get; set; }

        public List<AgentChatterRequest> Asked { get; } = [];

        public List<AgentChatterRequest> Requests { get; } = [];

        public void AskFor(AgentChatterRequest request) => Asked.Add(request);

        public bool TryGetChatter(AgentChatterRequest request, out AgentChatter chatter)
        {
            Requests.Add(request);
            chatter = new AgentChatter($"free speech {Requests.Count}");
            return Ready;
        }
    }
}
