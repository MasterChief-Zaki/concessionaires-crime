using System;
using System.Threading.Tasks;
using Concessionaire.Core.Flow;
using Concessionaire.Game.Levels.Annex;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay: goes the whole way through a visit to the annex as a player does who looks at everything
/// once, with the walking actions and the hand's key, up to the far end. <paramref name="seen"/> is told what has just
/// come into the picture.
/// </summary>
public sealed class AnnexWalk(Node host, Func<string, Task> seen)
{
    /// <summary>From the first black to the last picture. Throws a <see cref="WalkFailure"/> naming what did not come.</summary>
    public async Task ToTheEnd()
    {
        var annex = host.GetTree().CurrentScene as AnnexScene ?? throw new WalkFailure("the annex is not on the screen");
        var visit = annex.GetNodeOrNull<AnnexVisit>("Visit") ?? throw new WalkFailure("the annex has no visit");
        var him = annex.Investigator;
        var walker = new InputWalker(host, () => (him, him.Camera), "annex walk");
        await Until(() => visit.Course.Part == VisitPart.Room && visit.Darkness <= 0.02f, "the first picture did not come");
        await seen("annex_first");
        await Until(() => visit.First is null, "the first pair did not go");
        await seen("annex_lights");
        await Walk(walker, new Vector2(6.0f, -4.1f));
        await Open(annex, walker, "small_room", new Vector3(6.0f, 1.3f, 2.76f));
        await seen("annex_court");
        await Walk(walker, new(6.0f, -1.4f), new(-1.35f, -1.35f), new(-1.35f, 8.6f));
        await Open(annex, walker, "yard", new Vector3(-1.35f, 1.3f, -10.05f));
        await Walk(walker, new(-1.32f, 11.4f), new(-1.42f, 13.4f));
        await Until(() => visit.Second is { HasArrived: true }, "nobody came in the yard");
        await seen("annex_yard");
        await Walk(walker, new Vector2(-1.42f, 18.3f));
        await Until(() => visit.Course.Part is VisitPart.Ending or VisitPart.Over, "the far end is not the end");
    }

    private static async Task Walk(InputWalker walker, params Vector2[] points)
    {
        if (await walker.WalkVia(points, pace: 1f) != WalkOutcome.Arrived)
        {
            throw new WalkFailure($"the annex cannot be walked to {points[^1]}");
        }
    }

    private async Task Open(AnnexScene annex, InputWalker walker, string name, Vector3 at)
    {
        await walker.LookAt(at);
        await KeyPresses.Send(host, "e");
        await Until(() => annex.Doors[name].IsOpen && annex.Doors[name].Openness > 0.95f, $"the door {name} did not open by hand");
    }

    private async Task Until(Func<bool> met, string failure)
    {
        var until = Time.GetTicksMsec() + 40_000;
        while (!met())
        {
            if (Time.GetTicksMsec() > until)
            {
                throw new WalkFailure(failure);
            }

            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
}
