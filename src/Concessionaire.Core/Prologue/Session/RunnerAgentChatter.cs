using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Prologue.Session;

/// <summary>
/// Lines of their own from the agents on the runner, never blocking. Asked for one, the agent is cued to think, once; what
/// it says is held by <see cref="HeldAgentSpeech"/> until its moment, and said under the agent's own command ID. If it has
/// nothing by then, or only what has been said at the table already, or something in a language the player has since
/// changed, nothing is said, and a thought still under way is stopped. An agent speaker who is not on the runner never has
/// a line of his own.
/// </summary>
public sealed class RunnerAgentChatter : IAgentChatterSource
{
    private readonly AgentRunner _runner;
    private readonly HeldAgentSpeech _speech;

    /// <summary>The language each agent was asked in. A held line names the game's language when it came, which may be another.</summary>
    private readonly Dictionary<string, string> _askedIn = new(StringComparer.Ordinal);

    public RunnerAgentChatter(AgentRunner runner, HeldAgentSpeech speech)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(speech);
        _runner = runner;
        _speech = speech;
    }

    public void AskFor(AgentChatterRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_runner.Has(request.SpeakerId))
        {
            _askedIn[request.SpeakerId] = request.Locale;
            _runner.Cue(request.SpeakerId);
        }
    }

    public bool TryGetChatter(AgentChatterRequest request, [MaybeNullWhen(false)] out AgentChatter chatter)
    {
        ArgumentNullException.ThrowIfNull(request);
        chatter = null;
        if (_speech.TakeHeld(request.SpeakerId) is { Payload: MessagePayload.Say say } held)
        {
            if (_askedIn.GetValueOrDefault(request.SpeakerId) == request.Locale && !WasSaid(say.Text, request))
            {
                chatter = new AgentChatter(say.Text, CommandId: held.CommandId);
            }
        }
        else if (_runner.Has(request.SpeakerId))
        {
            _runner.Invalidate(request.SpeakerId);
        }

        return chatter is not null;
    }

    /// <summary>Whether the line only repeats one from the table, word for word or as a part of the other.</summary>
    private static bool WasSaid(string text, AgentChatterRequest request)
    {
        var line = PhraseLeakGuard.Normalise(text);
        return request.Ledger.Select(m => m.Command.Payload).OfType<MessagePayload.Say>().Select(s => PhraseLeakGuard.Normalise(s.Text))
            .Any(said => said.Contains(line, StringComparison.Ordinal) || line.Contains(said, StringComparison.Ordinal));
    }
}
