using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Arrival;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Player;
using Concessionaire.Game.Prologue;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay. Measures, with no window, where what stops the player and what the player sees do not agree.
/// It opens a real scene with all that the game puts in it, walks everywhere the player can (<see cref="WalkerFlood"/>)
/// and lists what one walks into, what stops one with nothing there, gaps that look open and are not, floors that are not
/// where they are seen (<see cref="CollisionFindings"/>), and what does not touch the thing it stands on (<see cref="RestCheck"/>).
/// <para>
/// Run res://scenes/dev/collision_check.tscn with <c>--headless</c> and, after <c>--</c>:
/// <c>--place=investigation --part=ground|upper|rest --offline-case=simple-machines</c>, <c>--place=prologue</c>,
/// <c>--place=discovery</c> or <c>--place=arrival --part=outside</c>. <c>--out=FILE</c> writes the list as text with tabs,
/// <c>--reached=FILE</c> every place reached. A run takes one to two minutes.
/// </para>
/// </summary>
public partial class CollisionCheck : Node
{
    /// <summary>A run that has not ended by now has gone wrong.</summary>
    private const double LongestRun = 900;

    /// <summary>The head of the library's own stair: no other way leads to its gallery but from the floor below.</summary>
    private static readonly Vector3 LibraryGallery = new(-9.9f, 4.9f, -4.6f);

    private const string UpperStart = "Entry_hall_stair_head_west";

    private static readonly Aabb House = new(new Vector3(-20, -1.5f, -20), new Vector3(48, 11, 27));

    private readonly List<string> _lines = [];
    private Node3D _scene = null!;
    private FirstPersonWalker _walker = null!;

    public override async void _Ready()
    {
        var tree = GetTree();
        try
        {
            tree.CreateTimer(LongestRun, processAlways: true).Timeout += () => tree.Quit(99);
            await Open(Arg("place") ?? "investigation");
            var part = Arg("part") ?? "all";
            if (part == "rest")
            {
                await Rest();
            }
            else
            {
                await Walk(part);
            }

            if (Arg("out") is { } path)
            {
                await File.WriteAllLinesAsync(path, _lines);
            }

            tree.Quit(0);
        }
        catch (Exception exception)
        {
            GD.PushError($"[collision] {exception}");
            tree.Quit(1);
        }
    }

    private static string? Arg(string name)
    {
        var prefix = $"--{name}=";
        return OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
    }

    private static FirstPersonWalker? Walker() =>
        InvestigationScene.Current?.Player ?? ArrivalScene.Current?.Player ?? (FirstPersonWalker?)PrologueScene.Current?.Player ?? DiscoveryScene.Current?.Player;

    /// <summary>Opens the scene as the game does, beside this node, and waits until all in it has settled.</summary>
    private async Task Open(string place)
    {
        var path = place switch
        {
            "investigation" => InvestigationScene.ScenePath,
            "prologue" => "res://scenes/prologue/prologue.tscn",
            "discovery" => DiscoveryScene.ScenePath,
            "arrival" => ArrivalScene.ScenePath,
            _ => throw new ArgumentException($"--place={place} is not a place"),
        };
        var tree = GetTree();
        tree.CurrentScene = null;
        await Frames(3);
        tree.ChangeSceneToFile(path);
        for (var i = 0; i < 1200 && (tree.CurrentScene is null || Walker() is null); i++)
        {
            await Frames(1);
        }

        _scene = tree.CurrentScene as Node3D ?? throw new InvalidOperationException($"{path} did not open");
        _walker = Walker() ?? throw new InvalidOperationException($"there is no player in {path}");
        PrologueScene.Current?.Film?.Stop();

        // The way up is shut until the prologue's work is done.
        foreach (var gate in _scene.FindChildren("PrologueStairGate", nameof(StaticBody3D), true, false).Cast<StaticBody3D>())
        {
            gate.CollisionLayer = 0;
            gate.Visible = false;
        }

        await Frames(40);
    }

    private async Task Walk(string part)
    {
        var within = part switch
        {
            "ground" => new Aabb(House.Position, House.Size with { Y = 4.1f }),
            "upper" => new Aabb(House.Position with { Y = 2.6f }, House.Size with { Y = 6.9f }),
            "all" => House,
            "outside" => new Aabb(new Vector3(-60, -6, -70), new Vector3(120, 14, 150)),
            _ => throw new ArgumentException($"--part={part} is not a part"),
        };
        IEnumerable<Vector3> starts = part == "upper" && _scene.FindChild(UpperStart, true, false) is Marker3D head
            ? [head.GlobalPosition, LibraryGallery]
            : [_walker.GlobalPosition];

        // Bodies can be pushed only in a physics step.
        await Frames(1);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var flood = new WalkerFlood(_scene, _walker, within, part == "outside" ? 0.25f : 0.1f);
        flood.Run(starts);
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"[collision] {flood.Places.Count} places reached in {clock.Elapsed.TotalSeconds:0} s"));
        if (flood.Places.Count == 0)
        {
            throw new InvalidOperationException("the walker could not stand at its start");
        }

        var reached = flood.Places.Aggregate(new Aabb(flood.Places[0].At, Vector3.Zero), (box, p) => box.Expand(p.At));
        var seen = VisibleTriangles.Of(_scene, reached.Grow(1.5f), _walker);
        var findings = new CollisionFindings(_scene, flood, seen);
        var walkedInto = findings.WalkedInto();
        Report([.. walkedInto, .. findings.StoppedEarly(), .. findings.LooksOpen(), .. findings.Floors(walkedInto), .. findings.Traps()]);
        GD.Print($"[collision] reached: {string.Join(", ", findings.Rooms())}");
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"[collision] {seen.Count} triangles compared, {clock.Elapsed.TotalSeconds:0} s"));
        if (Arg("reached") is { } path)
        {
            await File.WriteAllLinesAsync(path, flood.Places.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.At.X:0.000} {p.At.Y:0.000} {p.At.Z:0.000} {p.Floor.Y:0.000}")));
        }
    }

    private async Task Rest()
    {
        Report(new RestCheck(_scene, VisibleTriangles.Of(_scene, House, _walker)).Objects());

        // The puzzles and the evidence of this case go, so that every kind can be tried at every place.
        _scene.GetNodeOrNull("Puzzles")?.Free();
        _scene.GetNodeOrNull("SceneEvidence")?.Free();
        await Frames(3);
        var check = new RestCheck(_scene, VisibleTriangles.Of(_scene, House, _walker));
        Report(check.Tops(_walker.CollisionMask));
        Report(await check.Settled(
            InvestigationScene.LoadContent().Template,
            RoomMix.Parse(FileAccess.GetFileAsString(RoomMix.Path)),
            InspectableContent.Parse(FileAccess.GetFileAsString(InvestigationScene.InspectablesPath))));
    }

    private void Report(IEnumerable<Finding> findings)
    {
        foreach (var kind in findings.GroupBy(f => f.Kind))
        {
            GD.Print($"[collision] {kind.Key}: {kind.Count()}");
            foreach (var finding in kind.OrderByDescending(f => f.Size * (f.Area + 0.1f)))
            {
                _lines.Add(finding.ToString());
                GD.Print("[collision]   " + finding);
            }
        }
    }

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }
}
