using System;
using Concessionaire.Game.Player;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The investigator: a <see cref="FirstPersonWalker"/> with nothing in hand (first-person arms
/// come later), at an unhurried walking pace. Each physics step it looks for an
/// <see cref="Interactable"/> under the centre of the view, within reach (<see cref="Focus"/>);
/// the interact key (E, or the pad's X) uses it. Like Nadia, the investigator moves only on
/// the player's input.
/// </summary>
public partial class InvestigatorController : FirstPersonWalker
{
    private const float StrollSpeed = 2.2f;

    /// <summary>What the investigator looks at and can reach, or null.</summary>
    public Interactable? Focus { get; private set; }

    /// <summary>Raised when <see cref="Focus"/> changes.</summary>
    public event Action<Interactable?>? FocusChanged;

    protected override float WalkSpeed => StrollSpeed;

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        var focus = InputEnabled ? Reached() : null;
        if (focus != Focus)
        {
            Focus = focus;
            FocusChanged?.Invoke(focus);
        }
    }

    /// <summary>What the investigator could use, looking as they look now. Must be called from the physics step.</summary>
    public Interactable? Reached() =>
        Interactable.Probe(Camera, this) is { } met && met.CanUseFrom(Camera, held: ReferenceEquals(met, Focus)) ? met : null;

    public override void _UnhandledInput(InputEvent @event)
    {
        base._UnhandledInput(@event);
        if (InputEnabled && @event.IsActionPressed("interact") && Focus is { } focus)
        {
            GetViewport().SetInputAsHandled();
            focus.Activate();
        }
    }
}
