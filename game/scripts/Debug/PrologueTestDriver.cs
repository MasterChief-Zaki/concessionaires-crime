using System;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay. Verifies the prologue end to end for the debug capture: it plays
/// as a stand-in player by pressing the same input actions a player would (<c>move_*</c>,
/// <c>look_*</c>, as a gamepad does), walking Nadia to each conversation group, waiting until
/// it is heard, then up the stair. It never moves or turns her directly.
/// <para>
/// Only <see cref="ScreenshotRunner"/> creates it, and only in a debug build started with
/// <c>--test-drive --shots=DIR --scene=res://scenes/prologue/prologue.tscn</c>. It saves
/// captures of the start, an overheard line, the progress card, the stair opening and the end
/// card (file names carry the locale), then quits. Its routes follow the greybox hall.
/// </para>
/// </summary>
public partial class PrologueTestDriver : Node
{
    private const double GroupTimeout = 240;

    // Plan coordinates (metres, X east, Y north) of the greybox hall's aisles.
    private static readonly Vector2[] FromLobby = [new(5.0f, 15.6f), new(5.0f, 10.4f), new(0f, 10.4f)];
    private static readonly Vector2 StairFoot = new(0f, 10.4f);
    private static readonly Vector2 Landing = new(0f, 16.9f);
    private static readonly string[] Actions = ["move_forward", "move_back", "move_left", "move_right", "look_left", "look_right", "look_up", "look_down"];

    private readonly string _shots;
    private string _locale = "en_GB";
    private bool _ended;

    public PrologueTestDriver(string shots)
    {
        _shots = shots.TrimEnd('/', '\\');
    }

    public PrologueTestDriver()
        : this(string.Empty)
    {
    }

    private static PrologueScene Scene => PrologueScene.Current ?? throw new InvalidOperationException("No prologue scene.");

    public override void _Ready()
    {
        Name = "PrologueTestDriver";
        DirAccess.MakeDirRecursiveAbsolute(_shots);
        Callable.From(Start).CallDeferred();
    }

    /// <summary>Keeps the real mouse, keyboard and pad out of the run, so it plays the same each time.</summary>
    public override void _Input(InputEvent @event)
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        GetViewport().SetInputAsHandled();
    }

    public override void _ExitTree() => ReleaseAll();

    private static Vector2 PlanOf(Vector3 world) => new(world.X, -world.Z);

    private static void ReleaseAll()
    {
        foreach (var action in Actions)
        {
            Input.ActionRelease(action);
        }
    }

    private async void Start()
    {
        try
        {
            await Run();
        }
        catch (Exception exception)
        {
            GD.PushError($"[test-drive] failed: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task Run()
    {
        var scene = Scene;
        var director = scene.Director;
        _locale = director.Locale;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        director.BeatHeard += e => GD.Print($"[test-drive] heard {e.GroupId}/{e.Beat.LineId} ({e.HeardInGroup}/{e.RequiredInGroup}) at {scene.Now:0.0}s");
        director.GroupComplete += g => GD.Print($"[test-drive] group {g} complete at {scene.Now:0.0}s");
        director.AllComplete += () => GD.Print($"[test-drive] all heard, stair open at {scene.Now:0.0}s");
        scene.Finished += () => _ended = true;

        await Seconds(2.0);
        await Shot("01_start");

        foreach (var point in FromLobby)
        {
            await WalkTo(point);
        }

        var overheardShot = false;
        var progressShot = false;
        foreach (var group in director.Content.Groups)
        {
            var (centre, radius) = scene.Zone(group.Id);
            var stand = StandPoint(group.Id, centre, radius);
            await WalkTo(new Vector2(0, PlanOf(scene.Player.GlobalPosition).Y));
            await WalkTo(new Vector2(0, stand.Y));
            await WalkTo(stand);
            await TurnTo(PlanOf(centre));

            var started = scene.Now;
            while (!director.Progress.First(p => p.GroupId == group.Id).IsComplete && scene.Now - started < GroupTimeout)
            {
                if (!overheardShot && SubtitleShowing(scene))
                {
                    overheardShot = true;
                    await Seconds(0.8);
                    await Shot("02_overhear");
                }

                await Frame();
            }

            if (!progressShot)
            {
                progressShot = true;
                await Seconds(0.5);
                await Shot("03_progress");
            }
        }

        if (!director.IsStairOpen)
        {
            GD.PushError("[test-drive] the stair did not open.");
            GetTree().Quit(1);
            return;
        }

        await WalkTo(new Vector2(0, PlanOf(scene.Player.GlobalPosition).Y));
        await WalkTo(StairFoot);
        await TurnTo(new Vector2(0, 14f));
        await Seconds(0.6);
        await Shot("04_stair_open");

        await WalkTo(Landing);
        var wait = scene.Now;
        while (!_ended && scene.Now - wait < 10)
        {
            await Frame();
        }

        ReleaseAll();
        await Seconds(2.0);
        await Shot("05_end_card");
        GD.Print(_ended ? "[test-drive] prologue finished" : "[test-drive] the end card did not show");
        GetTree().Quit(_ended ? 0 : 1);
    }

    /// <summary>A spot off the table (south or north), as far as possible from the other zones.</summary>
    private static Vector2 StandPoint(string groupId, Vector3 centre, float radius)
    {
        var scene = Scene;
        var c = PlanOf(centre);
        var others = scene.Director.Content.Groups.Where(g => g.Id != groupId).Select(g => PlanOf(scene.Zone(g.Id).Centre)).ToArray();
        var offset = Mathf.Min(1.6f, radius * 0.66f);
        return new[] { c + new Vector2(0, -offset), c + new Vector2(0, offset * 0.82f) }
            .OrderByDescending(p => others.Length == 0 ? 0 : others.Min(o => o.DistanceTo(p)))
            .First();
    }

    private static bool SubtitleShowing(PrologueScene scene) =>
        scene.FindChild("Subtitles", recursive: true, owned: false) is SubtitleLayer { VisibleLines: > 0 } layer &&
        layer.GetChild<Control>(0).GetChildren().OfType<Control>().Any(row => row.Modulate.A > 0.6f);

    /// <summary>The signed yaw (radians) from her facing to a plan point; positive is to her left.</summary>
    private static float YawTo(Vector2 plan)
    {
        var player = Scene.Player;
        var forward = -player.GlobalBasis.Z;
        var to = new Vector3(plan.X, 0, -plan.Y) - player.GlobalPosition;
        return new Vector2(forward.X, forward.Z).AngleTo(new Vector2(to.X, to.Z)) * -1f;
    }

    /// <summary>Holds the look stick toward the point, like a player turning with a gamepad.</summary>
    private static void Steer(float yaw)
    {
        var strength = Mathf.Clamp(Mathf.Abs(yaw) * 2.5f, 0.15f, 1f);
        Input.ActionRelease("look_left");
        Input.ActionRelease("look_right");
        if (Mathf.Abs(yaw) > 0.03f)
        {
            Input.ActionPress(yaw > 0 ? "look_left" : "look_right", strength);
        }
    }

    private async Task TurnTo(Vector2 plan)
    {
        var started = Scene.Now;
        while (Mathf.Abs(YawTo(plan)) > 0.05f && Scene.Now - started < 5)
        {
            Steer(YawTo(plan));
            await Frame();
        }

        ReleaseAll();
    }

    private async Task WalkTo(Vector2 plan)
    {
        var player = Scene.Player;
        var started = Scene.Now;
        var best = (Distance: float.MaxValue, At: started);
        while (!_ended)
        {
            var offset = new Vector3(plan.X, 0, -plan.Y) - player.GlobalPosition;
            var distance = new Vector2(offset.X, offset.Z).Length();
            if (distance < 0.25f)
            {
                break;
            }

            if (distance < best.Distance - 0.05f)
            {
                best = (distance, Scene.Now);
            }
            else if (Scene.Now - best.At > 4)
            {
                GD.PushWarning($"[test-drive] stuck {distance:0.00} m from {plan}; going on.");
                break;
            }

            var yaw = YawTo(plan);
            Steer(yaw);
            Input.ActionRelease("move_forward");
            if (Mathf.Abs(yaw) < 0.6f)
            {
                Input.ActionPress("move_forward", Mathf.Clamp(distance / 0.8f, 0.3f, 1f));
            }

            await Frame();
        }

        ReleaseAll();
    }

    private async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async Task Shot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        var path = $"{_shots}/prologue_{name}_{_locale}.png";
        var error = image.SavePng(path);
        GD.Print(error == Error.Ok ? $"[test-drive] saved {image.GetWidth()}x{image.GetHeight()} {path}" : $"[test-drive] capture failed: {error}");
    }
}
