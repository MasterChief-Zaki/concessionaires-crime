using System;
using Concessionaire.Game.Player;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The investigator: a <see cref="FirstPersonWalker"/> with nothing in hand (first-person arms
/// come later), at an unhurried walking pace. Each physics step it looks for an
/// <see cref="Interactable"/> under the centre of the view, within reach (<see cref="InReach"/>);
/// the interact key (E, or the pad's X) uses it if it can be used from that view (<see cref="Focus"/>), and does
/// nothing if not. Like Nadia, the investigator moves only on the player's input.
/// </summary>
public partial class InvestigatorController : FirstPersonWalker
{
    private const float StrollSpeed = 2.2f;

    /// <summary>What the investigator looks at, within reach, or null. It may not be usable from there: see <see cref="Focus"/>.</summary>
    public Interactable? InReach { get; private set; }

    /// <summary>What the interact key would use now: <see cref="InReach"/> if the view allows it, else null.</summary>
    public Interactable? Focus { get; private set; }

    /// <summary>Raised when <see cref="InReach"/> or <see cref="Focus"/> changes.</summary>
    public event Action? OfferChanged;

    protected override float WalkSpeed => StrollSpeed;

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        var inReach = InputEnabled ? Interactable.Probe(Camera, this) : null;
        var focus = Usable(inReach);
        if (inReach != InReach || focus != Focus)
        {
            InReach = inReach;
            Focus = focus;
            OfferChanged?.Invoke();
        }
    }

    /// <summary>What the investigator could use, looking as they look now. Must be called from the physics step.</summary>
    public Interactable? Reached() => Usable(Interactable.Probe(Camera, this));

    public override void _UnhandledInput(InputEvent @event)
    {
        base._UnhandledInput(@event);
        if (InputEnabled && @event.IsActionPressed("interact") && Focus is { } focus)
        {
            GetViewport().SetInputAsHandled();
            focus.Activate();
        }
    }

    private Interactable? Usable(Interactable? met) =>
        met is not null && met.CanUseFrom(Camera, held: ReferenceEquals(met, Focus)) ? met : null;
}
