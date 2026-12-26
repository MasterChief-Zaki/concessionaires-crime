using System;
using System.Diagnostics.CodeAnalysis;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Prologue.Session;

/// <summary>
/// Free chatter from the agent runner, polled by the director and never blocking. The director
/// asks only while Nadia is at the table and it still has beats for her. A line the agent already
/// said (held by <see cref="HeldAgentSpeech"/>) is used at once, under the agent's own command ID.
/// Otherwise an idle agent is cued to think and nothing is said this time: the table goes on with
/// its authored lines, so its scripted replies are always heard. An agent speaker who is not on the
/// runner never has a line of his own.
/// </summary>
public sealed class RunnerAgentChatter : IAgentChatterSource
{
    private readonly AgentRunner _runner;
    private readonly HeldAgentSpeech _speech;

    public RunnerAgentChatter(AgentRunner runner, HeldAgentSpeech speech)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(speech);
        _runner = runner;
        _speech = speech;
    }

    public bool TryGetChatter(AgentChatterRequest request, [MaybeNullWhen(false)] out AgentChatter chatter)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_speech.TakeHeld(request.SpeakerId) is { Payload: MessagePayload.Say say } held)
        {
            chatter = new AgentChatter(say.Text, CommandId: held.CommandId);
            return true;
        }

        if (_runner.Has(request.SpeakerId) && !_runner.IsBusy(request.SpeakerId) && !_runner.HasPending(request.SpeakerId))
        {
            _runner.Cue(request.SpeakerId);
        }

        chatter = null;
        return false;
    }
}
