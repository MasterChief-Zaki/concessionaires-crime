using System;
using System.Diagnostics.CodeAnalysis;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Prologue.Session;

/// <summary>
/// Free chatter from the agent runner, polled by the director and never blocking. A line the
/// agent already said (held by <see cref="HeldAgentSpeech"/>) is used at once, under the agent's
/// own command ID. Otherwise an idle agent is cued to think, and the slot is filled from the
/// scripted fallback while the thought is pending.
/// </summary>
public sealed class RunnerAgentChatter : IAgentChatterSource
{
    private readonly AgentRunner _runner;
    private readonly HeldAgentSpeech _speech;
    private readonly IAgentChatterSource _fallback;

    public RunnerAgentChatter(AgentRunner runner, HeldAgentSpeech speech, IAgentChatterSource fallback)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(speech);
        ArgumentNullException.ThrowIfNull(fallback);
        _runner = runner;
        _speech = speech;
        _fallback = fallback;
    }

    public bool TryGetChatter(AgentChatterRequest request, [MaybeNullWhen(false)] out AgentChatter chatter)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_speech.TakeHeld(request.SpeakerId) is { Payload: MessagePayload.Say say } held)
        {
            chatter = new AgentChatter(say.Text, CommandId: held.CommandId);
            return true;
        }

        if (!_runner.IsBusy(request.SpeakerId) && !_runner.HasPending(request.SpeakerId))
        {
            _runner.Cue(request.SpeakerId);
        }

        return _fallback.TryGetChatter(request, out chatter);
    }
}
