using System;
using System.Collections.Generic;
using Concessionaire.Core.World;

namespace Concessionaire.Core.Seam.Rules;

/// <summary>
/// Admits a message only while its sender stands in the conversation's location.
/// Exempt senders, such as a narrator delivering observations, skip the check.
/// </summary>
public sealed class SameLocationRule : IMessageRule
{
    private static readonly MessageRejection _notHere =
        new(RejectionCode.NotSameLocation, "Move to the conversation's location to speak.");

    private readonly WorldState _world;
    private readonly HashSet<string> _exempt;

    public SameLocationRule(WorldState world, LocationId location, IEnumerable<string>? exemptSenders = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        _world = world;
        Location = location;
        _exempt = new HashSet<string>(exemptSenders ?? [], StringComparer.Ordinal);
    }

    public LocationId Location { get; }

    public MessageRejection? Validate(SendCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.SenderId is null || _exempt.Contains(command.SenderId))
        {
            return null;
        }

        return _world.LocationOf(new ActorId(command.SenderId)) == Location ? null : _notHere;
    }
}
