using System;
using System.Collections.Generic;
using System.Diagnostics;
using Concessionaire.Core.Audio;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>
/// The walker's own footsteps, a child of the body. The body reports the ground it really covered each physics tick
/// (<see cref="Walked"/>); <see cref="StepCounter"/> turns that into footfalls, and <see cref="FloorMap"/>, read once
/// from the level's floor meshes, says what each lands on. Left and right fall a little to each side. They play on
/// the Room bus, so the hall rings and the library does not.
/// </summary>
public partial class Footsteps : Node3D
{
    /// <summary>Ground covered between footfalls, in metres.</summary>
    public const float Stride = 0.73f;

    /// <summary>A slow step is softer than one at full walk by this much.</summary>
    private const float SlowDb = -6f;

    private const float HalfStance = 0.16f;

    // Set against the beds: a step on marble stands a few dB over the rain and the music, one on a carpet just under them.
    private static readonly Dictionary<FloorSurface, float> LevelDb = new()
    {
        [FloorSurface.Stone] = -5f,
        [FloorSurface.Parquet] = -4f,
        [FloorSurface.Carpet] = -1f,
        [FloorSurface.WetStone] = -6f,
        [FloorSurface.Gravel] = -9f,
        [FloorSurface.WetGrass] = -3f,
    };

    /// <summary>How much water comes up with the foot, against the step itself.</summary>
    private static readonly Dictionary<FloorSurface, float> SplashDb = new()
    {
        [FloorSurface.WetStone] = -12f,
        [FloorSurface.WetGrass] = -17f,
        [FloorSurface.Gravel] = -21f,
    };

    /// <summary>A mesh is a floor by its name; anything finer than this is ornament and is not read.</summary>
    private const int MaxVertices = 60000;

    private static readonly string[] FloorNames = ["Floor", "Stair", "Runner", "Rug", "Carpet", "Shell", "Tread", "Step", "Landing", "Top", "Body", "Trim", "Threshold"];

    /// <summary>The ground outside the house, by the start of its meshes' names.</summary>
    private static readonly string[] GroundNames =
        ["Court", "Ground_", "Terrace", "WestWalk", "Yard", "PathEdges", "Road", "Pavement", "SideStreet", "Porch_Floor", "Porch_Steps", "Steps", "LowerSteps", "Kiosk", "Gardens"];

    private readonly StepCounter _counter;
    private readonly Dictionary<FloorSurface, AudioStream> _takes = [];
    private readonly AudioStreamPlayer3D[] _feet = new AudioStreamPlayer3D[2];
    private AudioStreamPlayer3D? _splash;
    private FloorMap? _floor;

    public Footsteps(float walkSpeed)
    {
        _counter = new StepCounter(Stride, walkSpeed);
    }

    public Footsteps()
        : this(1.9f)
    {
    }

    /// <summary>Out in the rain: the ground is the street's and the garden's, and it is wet.</summary>
    public bool Outdoors { get; init; }

    /// <summary>Footfalls so far, and what the last one landed on: for the test drives.</summary>
    public int Count { get; private set; }

    public FloorSurface LastSurface { get; private set; }

    public override void _Ready()
    {
        Name = "Footsteps";
        _takes[FloorSurface.Stone] = HandlingFoley.Takes("step_stone", 5, 0.8f, 1.5f);
        _takes[FloorSurface.Parquet] = HandlingFoley.Takes("step_parquet", 5, 0.8f, 1.5f);
        _takes[FloorSurface.Carpet] = HandlingFoley.Takes("step_carpet", 4, 0.8f, 1.5f);
        for (var i = 0; i < _feet.Length; i++)
        {
            _feet[i] = new AudioStreamPlayer3D
            {
                Name = i == 0 ? "Left" : "Right",
                Position = new Vector3(i == 0 ? -HalfStance : HalfStance, 0.02f, 0),
                Bus = AudioMix.RoomBus,

                // Always the same distance from her own ears: only the side is wanted, not the falling off.
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
                AttenuationFilterCutoffHz = 20500f,
                PanningStrength = 1f,
                MaxPolyphony = 2,
            };
            AddChild(_feet[i]);
        }

        if (Outdoors)
        {
            LastSurface = FloorSurface.WetStone;
            _takes[FloorSurface.WetStone] = _takes[FloorSurface.Stone];
            _takes[FloorSurface.WetGrass] = _takes[FloorSurface.Carpet];
            _takes[FloorSurface.Gravel] = Made(seed => Synth.StepGravel(seed));
            _splash = new AudioStreamPlayer3D
            {
                Name = "Splash",
                Stream = Made(seed => Synth.StepSplash(seed)),
                Bus = AudioMix.RoomBus,
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
                AttenuationFilterCutoffHz = 20500f,
                MaxPolyphony = 2,
            };
            AddChild(_splash);
        }
    }

    /// <summary>The body moved by <paramref name="motion"/> in <paramref name="seconds"/>.</summary>
    public void Walked(Vector3 motion, double seconds, bool onFloor)
    {
        // Read on the first tick, while the scene is still coming up, so the first step does not wait for it.
        if (_floor is null && GetTree().CurrentScene is { } level)
        {
            _floor = Read(level, Outdoors);
        }

        if (_counter.Walk(new Vector2(motion.X, motion.Z).Length(), seconds, onFloor) is not { } step)
        {
            return;
        }

        var at = GlobalPosition;
        Count++;

        // A floor the map has missed sounds like the one she came off.
        LastSurface = _floor?.At(at.X, at.Y, at.Z) ?? LastSurface;
        var foot = _feet[step.Left ? 0 : 1];
        foot.Stream = _takes[LastSurface];
        foot.VolumeDb = LevelDb[LastSurface] + (SlowDb * (1f - step.Pace));
        foot.Play();
        if (_splash is not null && SplashDb.TryGetValue(LastSurface, out var water))
        {
            _splash.Position = foot.Position;
            _splash.VolumeDb = water + (SlowDb * (1f - step.Pace));
            _splash.Play();
        }
    }

    /// <summary>Six synthesised takes, a shade different each time.</summary>
    private static AudioStreamRandomizer Made(Func<int, float[]> make)
    {
        var set = new AudioStreamRandomizer
        {
            PlaybackMode = AudioStreamRandomizer.PlaybackModeEnum.RandomNoRepeats,
            RandomPitchSemitones = 1.2f,
            RandomVolumeOffsetDb = 1.5f,
        };
        for (var i = 0; i < 6; i++)
        {
            set.AddStream(-1, Wav.From(make(61 + (i * 7))));
        }

        return set;
    }

    /// <summary>Reads the floors, stairs and carpets of a level into a map.</summary>
    private static FloorMap Read(Node level, bool outdoors)
    {
        var watch = Stopwatch.StartNew();
        var map = new FloorMap();
        foreach (var node in level.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false))
        {
            if (node is MeshInstance3D { Mesh: { } mesh } instance && instance.IsVisibleInTree() && (outdoors ? IsGround(instance) : IsFloor(instance)))
            {
                Read(map, instance, mesh, outdoors);
            }
        }

        GD.Print($"[footsteps] read {map.Count} floor triangles in {watch.ElapsedMilliseconds} ms");
        return map;
    }

    private static bool IsFloor(MeshInstance3D instance)
    {
        var name = instance.Name.ToString();
        foreach (var floor in FloorNames)
        {
            if (name.Contains(floor, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsGround(MeshInstance3D instance)
    {
        var name = instance.Name.ToString();
        return Array.Exists(GroundNames, ground => name.StartsWith(ground, StringComparison.Ordinal));
    }

    private static void Read(FloorMap map, MeshInstance3D instance, Mesh mesh, bool outdoors)
    {
        for (var s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var material = instance.GetActiveMaterial(s);
            var name = NameOf(material);
            if ((outdoors ? FloorSurfaces.FromOutdoorMaterial(name) : FloorSurfaces.FromMaterial(name)) is not { } surface)
            {
                continue;
            }

            if (mesh is ArrayMesh array && (array.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles || array.SurfaceGetArrayLen(s) > MaxVertices))
            {
                continue;
            }

            var arrays = mesh.SurfaceGetArrays(s);
            var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            var painted = surface == FloorSurface.Gravel ? arrays[(int)Mesh.ArrayType.Color].AsColorArray() : [];
            var to = instance.GlobalTransform;
            var count = indices.Length > 0 ? indices.Length : vertices.Length;
            for (var i = 0; i + 2 < count; i += 3)
            {
                int At(int k) => indices.Length > 0 ? indices[k] : k;

                (float X, float Y, float Z) Corner(int k)
                {
                    var v = to * vertices[At(k)];
                    return (v.X, v.Y, v.Z);
                }

                // The garden's paths are painted on its ground in red.
                var under = painted.Length == vertices.Length
                    ? FloorSurfaces.GardenAt((painted[At(i)].R + painted[At(i + 1)].R + painted[At(i + 2)].R) / 3f)
                    : surface;
                map.Add(Corner(i), Corner(i + 1), Corner(i + 2), under);
            }
        }
    }

    private static string? NameOf(Material? material) =>
        material is null ? null
            : !string.IsNullOrEmpty(material.ResourceName) ? material.ResourceName
            : material.ResourcePath.GetFile();
}
