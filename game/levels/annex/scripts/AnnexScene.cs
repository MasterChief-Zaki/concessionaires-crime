using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Concessionaire.Core.Flow;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Levels.Annex;

/// <summary>
/// The annex: a court with its walks, rooms and yard, walked as the investigator. Starts alone, with no case loaded; as
/// the last of the closing steps it takes an <see cref="AnnexVisit"/>, which holds all that belongs to that. Its model
/// carries baked bounce light; the layout file beside this scene lists what is solid, the doors, and the rooms with their
/// reflections and exposure. Plan coordinates are metres: x east, y north.
/// </summary>
public partial class AnnexScene : Node3D
{
    private const string LayoutPath = "res://levels/annex/annex_layout.json";
    private const float EyeHeight = 1.58f;

    /// <summary>Exposure in the open court, and how fast the eyes get used to another light (per second).</summary>
    private const float CourtExposure = 0.8f;
    private const float Adapt = 1.8f;

    /// <summary>The small room with its door shut: the picture is brighter, and the light baked for the open door is held back.</summary>
    private const float ShutExposure = 2.3f;
    private const float ShutLight = 0.7f;

    private static readonly string[] NoShadow = ["pane", "arch_glass", "dome_glass", "transom_glass", "door_pane", "swing_pane", "tumbler"];

    private readonly Dictionary<string, AnnexDoor> _doors = [];
    private readonly List<(Aabb Box, float Exposure, string Name)> _rooms = [];
    private readonly List<MeshInstance3D> _smallRoom = [];
    private CameraAttributesPractical _eyes = null!;
    private float _light = -1f;

    public InvestigatorController Investigator { get; private set; } = null!;

    public AnnexSun Sun { get; private set; } = null!;

    /// <summary>The aim dot, with no words of its own.</summary>
    public InteractPrompt Prompt { get; private set; } = null!;

    public IReadOnlyDictionary<string, AnnexDoor> Doors => _doors;

    /// <summary>The layout file, for the checks as well.</summary>
    public JsonElement Layout { get; private set; }

    public static Vector3 FromPlan(double x, double y, double z = 0) => new((float)x, (float)z, (float)-y);

    public override void _Ready()
    {
        Layout = JsonDocument.Parse(FileAccess.GetFileAsString(LayoutPath)).RootElement;
        var model = GetNode<Node3D>("Model");
        var meshes = model.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false).Cast<MeshInstance3D>().ToList();
        Dress(meshes);
        BuildSolids(meshes);
        HangDoors(meshes.ToDictionary(m => m.Name.ToString(), StringComparer.Ordinal));
        BuildRooms(meshes);

        Sun = new AnnexSun { Name = "Daylight" };
        AddChild(Sun);
        Investigator = new InvestigatorController { Name = "Investigator" };
        AddChild(Investigator);
        _eyes = new CameraAttributesPractical { ExposureMultiplier = ShutExposure };
        Investigator.Camera.Attributes = _eyes;
        var start = Numbers(Layout.GetProperty("start"));
        Investigator.PlaceAt(FromPlan(start[0], start[1], 0.02), Mathf.DegToRad((float)start[2]));

        var hud = new CanvasLayer { Name = "Hud" };
        AddChild(hud);
        Prompt = new InteractPrompt();
        hud.AddChild(Prompt);
        if (GameFlow.Closing is { Step: ClosingStep.Annex })
        {
            AddChild(new AnnexVisit());
        }
    }

    public override void _Process(double delta)
    {
        var open = _doors["small_room"].Openness;
        var light = Mathf.Lerp(ShutLight, 1f, open);
        if (!Mathf.IsEqualApprox(light, _light))
        {
            _light = light;
            _smallRoom.ForEach(m => m.SetInstanceShaderParameter("light_scale", light));
        }

        var at = Investigator.Camera.GlobalPosition;
        var room = _rooms.FirstOrDefault(r => r.Box.HasPoint(at));
        var wanted = room.Name is null ? CourtExposure : room.Exposure;
        if (room.Name == "small_room")
        {
            wanted = Mathf.Lerp(ShutExposure, wanted, open);
        }

        _eyes.ExposureMultiplier = Mathf.Lerp(_eyes.ExposureMultiplier, wanted, 1f - Mathf.Exp(-Adapt * (float)delta));
    }

    private static double[] Numbers(JsonElement list) => list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Number).Select(e => e.GetDouble()).ToArray();

    private static string[] Words(JsonElement list) => list.EnumerateArray().Select(e => e.GetString()!).ToArray();

    /// <summary>Whether a mesh is one of <paramref name="names"/>, or a numbered copy of it (<c>chair_003</c>).</summary>
    private static bool IsOneOf(string mesh, string[] names) =>
        names.Any(n => mesh == n || (mesh.StartsWith(n + "_", StringComparison.Ordinal) && char.IsDigit(mesh[^1])));

    private static bool Starts(string mesh, string[] names) => names.Any(n => mesh.StartsWith(n, StringComparison.Ordinal));

    private void Dress(List<MeshInstance3D> meshes)
    {
        var materials = new AnnexMaterials();
        var (eyeSees, eyeStops, discSees) = (Words(Layout.GetProperty("eyeSees")), Words(Layout.GetProperty("eyeStops")), Words(Layout.GetProperty("slideSees")));
        foreach (var mesh in meshes)
        {
            var name = mesh.Name.ToString();
            for (var s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
            {
                var mapped = mesh.Mesh is ArrayMesh array && (array.SurfaceGetFormat(s) & Mesh.ArrayFormat.FormatTexUV) != 0;
                mesh.SetSurfaceOverrideMaterial(s, materials.For(mesh.Mesh.SurfaceGetMaterial(s)?.ResourceName ?? string.Empty, mapped));
            }

            mesh.Layers |= (Starts(name, eyeSees) ? AnnexSun.EyeSees : 0)
                | (Starts(name, eyeStops) ? AnnexSun.EyeStops : 0)
                | (Starts(name, discSees) ? AnnexSun.DiscSees : 0)
                | (Starts(name, ["wash_arch", "door_leaf"]) ? AnnexSun.DiscStops : 0);
            if (Starts(name, NoShadow) || name.EndsWith("_water", StringComparison.Ordinal))
            {
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
        }
    }

    private void BuildSolids(List<MeshInstance3D> meshes)
    {
        var root = new Node3D { Name = "Solids" };
        AddChild(root);
        void Add(string name, Transform3D at, Shape3D shape)
        {
            var body = new StaticBody3D { Name = name, CollisionLayer = Interactable.WorldLayer, CollisionMask = 0 };
            body.AddChild(new CollisionShape3D { Shape = shape });
            root.AddChild(body);
            body.GlobalTransform = at;
        }

        var hung = Layout.GetProperty("doors").EnumerateArray().SelectMany(d => d.GetProperty("leaves").EnumerateArray()).SelectMany(l => Words(l.GetProperty("parts"))).ToHashSet(StringComparer.Ordinal);
        var (solid, box) = (Words(Layout.GetProperty("solid")), Words(Layout.GetProperty("box")));
        foreach (var mesh in meshes.Where(m => !hung.Contains(m.Name.ToString())))
        {
            var name = mesh.Name.ToString();
            if (IsOneOf(name, solid))
            {
                var shape = mesh.Mesh.CreateTrimeshShape();
                shape.BackfaceCollision = true;
                Add(name, mesh.GlobalTransform, shape);
            }
            else if (IsOneOf(name, box))
            {
                var bounds = mesh.Mesh.GetAabb();
                Add(name, mesh.GlobalTransform * new Transform3D(Basis.Identity, bounds.GetCenter()), new BoxShape3D { Size = bounds.Size.Max(Vector3.One * 0.02f) });
            }
        }

        foreach (var entry in Layout.GetProperty("blocks").EnumerateArray())
        {
            var n = Numbers(entry);
            var (a, b) = (FromPlan(n[0], n[1], n[2]), FromPlan(n[3], n[4], n[5]));
            Add(entry[0].GetString()!, new Transform3D(Basis.Identity, (a + b) / 2), new BoxShape3D { Size = (b - a).Abs() });
        }

        foreach (var entry in Layout.GetProperty("cyls").EnumerateArray())
        {
            var n = Numbers(entry);
            Add(entry[0].GetString()!, new Transform3D(Basis.Identity, FromPlan(n[0], n[1], (n[3] / 2) - 0.08)), new CylinderShape3D { Radius = (float)n[2], Height = (float)n[3] });
        }

        // Hidden wedges along the kerbs, so that a slow walker is not stopped by the step.
        foreach (var entry in Layout.GetProperty("ramps").EnumerateArray())
        {
            var n = Numbers(entry);
            var points = new List<Vector3>();
            for (var i = 0; i < 4; i++)
            {
                points.Add(FromPlan(n[i * 2], n[(i * 2) + 1], i < 2 ? n[8] : n[9]));
                points.Add(FromPlan(n[i * 2], n[(i * 2) + 1], n[8] - 0.2));
            }

            Add(entry[0].GetString()!, Transform3D.Identity, new ConvexPolygonShape3D { Points = [.. points] });
        }
    }

    private void HangDoors(Dictionary<string, MeshInstance3D> meshes)
    {
        foreach (var entry in Layout.GetProperty("doors").EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString()!;
            var door = new AnnexDoor { Name = "Door_" + name };
            AddChild(door);
            foreach (var leaf in entry.GetProperty("leaves").EnumerateArray())
            {
                door.Hang([.. Words(leaf.GetProperty("parts")).Select(p => meshes[p])], leaf.GetProperty("shut").GetSingle(), leaf.GetProperty("open").GetSingle());
            }

            door.SetOpen(entry.GetProperty("starts").GetString() == "open", atOnce: true);
            _doors[name] = door;
        }
    }

    private void BuildRooms(List<MeshInstance3D> meshes)
    {
        foreach (var entry in Layout.GetProperty("rooms").EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString()!;
            var n = Numbers(entry.GetProperty("box"));
            var size = new Vector3((float)(n[2] - n[0]), (float)n[4], (float)(n[3] - n[1]));
            var box = new Aabb(FromPlan(n[0], n[3]), size);
            _rooms.Add((box.Grow(0.02f), entry.GetProperty("exposure").GetSingle(), name));

            // Reflections only: the bounce light is baked, so the probe adds no ambient of its own.
            AddChild(new ReflectionProbe
            {
                Name = "Probe_" + name,
                Position = box.GetCenter() with { Y = Mathf.Min(EyeHeight + 0.2f, size.Y / 2) },
                OriginOffset = Vector3.Zero,
                Size = size with { Y = 2 * Mathf.Max(size.Y - EyeHeight - 0.2f, EyeHeight + 0.4f) },
                Interior = entry.GetProperty("shut").GetBoolean(),
                BoxProjection = true,
                UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
                AmbientMode = ReflectionProbe.AmbientModeEnum.Disabled,
                BlendDistance = 0.05f,
            });
            if (name == "small_room")
            {
                _smallRoom.AddRange(meshes.Where(m => box.HasPoint(m.GlobalTransform * m.Mesh.GetAabb().GetCenter())));
            }
        }
    }
}
