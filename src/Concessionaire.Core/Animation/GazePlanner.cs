using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Animation;

/// <summary>What a character can see this frame.</summary>
/// <param name="SelfId">The character's own ID; never a gaze target.</param>
/// <param name="SpeakerId">Who is speaking now, or null.</param>
/// <param name="PlayerNear">The investigator is close enough to be looked at.</param>
/// <param name="Present">Other characters in the group or room.</param>
public sealed record GazeInputs(string SelfId, string? SpeakerId, bool PlayerNear, IReadOnlyList<string> Present);

/// <summary>Where to look and for how much longer; a null target means idle, forward.</summary>
public readonly record struct GazeChoice(string? TargetId, double HoldSeconds);

/// <summary>
/// Chooses whom a character looks at. Listeners look at the speaker, with rare short glances away; a new speaker
/// draws the eyes at once. Idle characters share their gaze between the player (when near), others and the middle
/// distance, holding each for 2–4 s. The character never looks at itself. Eyes and head only: nothing moves the body.
/// </summary>
public sealed class GazePlanner(int seed)
{
    public const string PlayerId = "player";
    public const double MinHold = 2.0;
    public const double MaxHold = 4.0;
    public const double PlayerChance = 0.4;
    public const double OtherChance = 0.3;
    public const double GlanceAwayChance = 0.15;

    private readonly Random _random = new(seed);
    private string? _target;
    private string? _lastSpeaker;
    private double _hold;

    public GazeChoice Update(double dt, GazeInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        _hold -= double.IsFinite(dt) ? Math.Max(0, dt) : 0;
        var speaker = inputs.SpeakerId;
        var listening = speaker is not null && speaker != inputs.SelfId;

        if (speaker != _lastSpeaker)
        {
            _lastSpeaker = speaker;
            _hold = 0;
        }

        // The player is dropped when far, except while speaking: a listener keeps looking at whoever talks.
        if (_target == inputs.SelfId || (_target == PlayerId && !inputs.PlayerNear && _target != speaker))
        {
            _hold = 0;
        }

        if (_hold <= 0)
        {
            if (listening && (_target != speaker || _random.NextDouble() >= GlanceAwayChance))
            {
                _target = speaker;
                _hold = Hold();
            }
            else if (listening)
            {
                _target = inputs.PlayerNear ? PlayerId : null;
                _hold = 0.5 + (_random.NextDouble() * 0.5);
            }
            else
            {
                _target = PickIdle(inputs);
                _hold = Hold();
            }
        }

        return new GazeChoice(_target, _hold);
    }

    private double Hold() => MinHold + (_random.NextDouble() * (MaxHold - MinHold));

    private string? PickIdle(GazeInputs inputs)
    {
        var roll = _random.NextDouble();
        if (inputs.PlayerNear && roll < PlayerChance)
        {
            return PlayerId;
        }

        if (roll < PlayerChance + OtherChance)
        {
            var others = 0;
            foreach (var id in inputs.Present)
            {
                others += id != inputs.SelfId && id != PlayerId ? 1 : 0;
            }

            if (others > 0)
            {
                var pick = _random.Next(others);
                foreach (var id in inputs.Present)
                {
                    if (id != inputs.SelfId && id != PlayerId && pick-- == 0)
                    {
                        return id;
                    }
                }
            }
        }

        return null;
    }
}
