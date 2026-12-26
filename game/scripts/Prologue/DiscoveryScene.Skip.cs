namespace Concessionaire.Game.Prologue;

/// <summary>What the skip needs of the door (<see cref="Core.GameFlow.SkipPrologue"/>).</summary>
public partial class DiscoveryScene
{
    /// <summary>There is nothing left to skip here: the end cards are up, and the keys are theirs.</summary>
    public bool IsOver => _phase is Phase.Cards or Phase.Failed;

    /// <summary>The prologue is skipped: she stands still, and the stumble does not begin behind the fade.</summary>
    public void Leave()
    {
        _phase = Phase.Failed;
        Player.InputEnabled = false;
    }
}
