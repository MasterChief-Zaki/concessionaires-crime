namespace Concessionaire.Game.Prologue;

/// <summary>What the skip needs of the reception (<see cref="Core.GameFlow.SkipPrologue"/>).</summary>
public partial class PrologueScene
{
    /// <summary>There is nothing left to skip here.</summary>
    public bool IsOver => _left;

    /// <summary>
    /// The prologue is skipped: she stands still and the guests think of nothing more to say, so no model call is made
    /// for a scene nobody is in. What is on the screen goes with its fade, and so does the opening film if it still runs.
    /// <see cref="Finished"/> is not raised, for she has not gone up the stair.
    /// </summary>
    public void Leave()
    {
        _left = true;
        Player.InputEnabled = false;
        StopSession();
    }
}
