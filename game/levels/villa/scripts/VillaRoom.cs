using System.Collections.Generic;
using System.Linq;
using Concessionaire.Game.World;
using Godot;

namespace Concessionaire.Game.Levels.Villa;

/// <summary>
/// Root of a villa room scene (built by <c>art/source/rooms/build_*.py</c>). On ready it turns
/// the GLB's prototype meshes into MultiMeshes: <c>Proto_Book</c> along the book rows and
/// <c>Proto_Baluster</c> along the baluster runs. It also gives small <c>Detail*</c> meshes a
/// visibility range, sets each lit lamp fixture flickering with its light, and fills the
/// <see cref="DustMin"/>..<see cref="DustMax"/> boxes with slow dust motes.
/// </summary>
public partial class VillaRoom : Node3D
{
    /// <summary>Render layer of lamp glass, which the room lights do not light.</summary>
    private const uint LampGlassLayer = 1u << 19;

    /// <summary>
    /// Render layer (11) the room shell is on as well as layer 1. The grime decals (<c>cull_mask</c>
    /// in the room scene) project onto it alone, so soot and scuffs stay off the props, runners and figures.
    /// </summary>
    private const uint ShellLayer = 1u << 10;

    /// <summary>Group every room of the villa is in.</summary>
    public const string RoomGroup = "villa_rooms";

    /// <summary>Start of each shelf row, on the shelf's front edge.</summary>
    [Export]
    public Vector3[] BookRowStarts { get; set; } = [];

    /// <summary>End of each shelf row.</summary>
    [Export]
    public Vector3[] BookRowEnds { get; set; } = [];

    /// <summary>Direction the spines face (out of the shelf) for each row.</summary>
    [Export]
    public Vector3[] BookRowOutward { get; set; } = [];

    /// <summary>Clear height of each shelf.</summary>
    [Export]
    public float[] BookRowHeights { get; set; } = [];

    /// <summary>Start of each baluster run, on the string or floor the balusters stand on.</summary>
    [Export]
    public Vector3[] BalusterStarts { get; set; } = [];

    /// <summary>End of each baluster run.</summary>
    [Export]
    public Vector3[] BalusterEnds { get; set; } = [];

    /// <summary>Centre-to-centre baluster spacing in metres.</summary>
    [Export]
    public float BalusterSpacing { get; set; } = 0.14f;

    /// <summary>Lower corner of each box of drifting dust.</summary>
    [Export]
    public Vector3[] DustMin { get; set; } = [];

    /// <summary>Upper corner of each box of drifting dust.</summary>
    [Export]
    public Vector3[] DustMax { get; set; } = [];

    /// <summary>Dust motes per cubic metre.</summary>
    [Export]
    public float DustDensity { get; set; } = 0.9f;

    /// <summary>Distance beyond which small details and books are culled.</summary>
    [Export]
    public float DetailRange { get; set; } = 24f;

    /// <summary>
    /// Keys of the room's hinged doors (<see cref="VillaDoor"/>) that stand open in this scene. A door not listed is
    /// shut and solid, so a scene that loads the room alone has no way out of it.
    /// </summary>
    [Export]
    public string[] OpenDoors { get; set; } = [];

    /// <summary>
    /// How strongly the lamps that were lit for the guests burn (<c>Pool_*</c>, <c>Pendant_aisle_*</c>, <c>Pendant_narthex_*</c>):
    /// 1 at the party, less once the house has gone quiet. The other lamps always light the way.
    /// </summary>
    [Export(PropertyHint.Range, "0,1")]
    public float PartyLight { get; set; } = 1f;

    /// <summary>
    /// Render layer (a bit mask) that this room's meshes, props and grime are on instead of the usual ones, for a room that
    /// must be dark when its own lamps are out: the lamps of the other rooms that throw no shadow, and so shine through
    /// walls, no longer reach it. 0 leaves the room on the shared layers.
    /// </summary>
    [Export(PropertyHint.Layers3DRender)]
    public uint RoomLayer { get; set; }

    /// <summary>Render layer of the meshes named <c>Back_*</c>, which even the room's own lamps leave dark. Used with <see cref="RoomLayer"/>.</summary>
    [Export(PropertyHint.Layers3DRender)]
    public uint BackLayer { get; set; }

    public override void _EnterTree() => AddToGroup(RoomGroup);

    public override void _Ready()
    {
        SetDoors();
        var model = GetNodeOrNull<Node3D>("Model");
        if (model is null)
        {
            return;
        }

        var book = model.FindChild("Proto_Book", true, false) as MeshInstance3D;
        var baluster = model.FindChild("Proto_Baluster", true, false) as MeshInstance3D;
        if (book is not null)
        {
            AddMultiMesh("Books", book.Mesh, BuildBooks(), true);
            book.QueueFree();
        }

        if (baluster is not null)
        {
            AddMultiMesh("Balusters", baluster.Mesh, BuildBalusters(), false);
            baluster.QueueFree();
        }

        foreach (var node in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            if (!mesh.Name.ToString().Contains("Runner", System.StringComparison.Ordinal))
            {
                mesh.Layers |= ShellLayer;
            }
        }

        if (RoomLayer != 0)
        {
            KeepToOwnLayers(model);
        }

        foreach (var node in model.FindChildren("Detail*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            mesh.VisibilityRangeEnd = DetailRange;
            mesh.VisibilityRangeEndMargin = 2f;
            mesh.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
        }

        // Window and vitrine glass lets the cold light from outside and the lamps through. Window panes
        // (*_Glass) also ignore the room lamps, which would otherwise flare on them like a moon; so do
        // the panes and mirrors a room asks for by name (*_IndoorGlass, which get no rain).
        foreach (var node in model.FindChildren("*Glass*", "MeshInstance3D", true, false))
        {
            var glass = (MeshInstance3D)node;
            glass.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            var name = glass.Name.ToString();
            if (name.EndsWith("_Glass", System.StringComparison.Ordinal)
                || name.EndsWith("_IndoorGlass", System.StringComparison.Ordinal))
            {
                glass.Layers = LampGlassLayer;
            }
        }

        DimPartyLamps();
        AttachFlicker();
        AddDust();
    }

    /// <summary>Moves the room to <see cref="RoomLayer"/> and takes that layer from every other room's shadowless lamps.</summary>
    private void KeepToOwnLayers(Node3D model)
    {
        Node?[] parts = [model, GetNodeOrNull("PropSlots")];
        foreach (var part in parts)
        {
            foreach (var node in part?.FindChildren("*", nameof(GeometryInstance3D), true, false) ?? [])
            {
                var behind = BackLayer != 0 && node.Name.ToString().StartsWith("Back_", System.StringComparison.Ordinal);
                ((GeometryInstance3D)node).Layers = behind ? BackLayer : RoomLayer;
            }
        }

        foreach (var node in FindChildren("*", nameof(Decal), true, false))
        {
            ((Decal)node).CullMask = RoomLayer;
        }

        foreach (var room in GetTree().GetNodesInGroup(RoomGroup))
        {
            if (room == this)
            {
                continue;
            }

            foreach (var node in room.FindChildren("*", nameof(Light3D), true, false))
            {
                if (node is Light3D { ShadowEnabled: false } lamp)
                {
                    lamp.LightCullMask &= ~(RoomLayer | BackLayer);
                }
            }
        }
    }

    /// <summary>Opens the doors listed in <see cref="OpenDoors"/> and shuts the others.</summary>
    private void SetDoors()
    {
        var wanted = new HashSet<string>(OpenDoors);
        foreach (var node in FindChildren("Swing_*", nameof(Node3D), true, false))
        {
            if (node is VillaDoor door)
            {
                door.SetOpen(wanted.Remove(door.Key));
            }
        }

        foreach (var key in wanted)
        {
            GD.PushError($"{Name} has no hinged door {key} to open.");
        }
    }

    /// <summary>
    /// Pairs every light with the lamp fixture (a prop slot whose prop has a <c>Glow</c> mesh)
    /// hanging closest above or beside it, and lets a <see cref="LampFlicker"/> drive both. Props
    /// that bring their own light and flicker (the banker lamps) are left to it.
    /// </summary>
    private void AttachFlicker()
    {
        var lights = GetNodeOrNull<Node3D>("Lights");
        var slots = GetNodeOrNull<Node3D>("PropSlots");
        if (lights is null || slots is null)
        {
            return;
        }

        var fixtures = new List<Node3D>();
        foreach (var child in slots.GetChildren())
        {
            if (child is Node3D slot && slot.FindChild("Glow", true, false) is MeshInstance3D glow)
            {
                // The lamp sits inside its own glass: the glass must not shadow it, and the
                // room lights leave it alone so it glows by its own emission, not blown out.
                glow.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                glow.Layers = LampGlassLayer;
                foreach (var own in slot.FindChildren("*", "Light3D", true, false))
                {
                    ((Light3D)own).LightCullMask &= ~LampGlassLayer;
                }

                if (slot.FindChild("Flicker", true, false) is null)
                {
                    fixtures.Add(slot);
                }
            }
        }

        var rng = new RandomNumberGenerator { Seed = (ulong)Name.ToString().Hash() };
        foreach (var child in lights.GetChildren())
        {
            if (child is Light3D any)
            {
                any.LightCullMask &= ~LampGlassLayer;
            }

            // Lamps are omni lights, or a downward pool under a pendant; long-range spots (the
            // cold key through the windows) are never a fixture's.
            if (child is not Light3D light || child is DirectionalLight3D
                || (child is SpotLight3D spot && spot.SpotRange > 10f))
            {
                continue;
            }

            Node3D? best = null;
            var bestDistance = 1.3f;
            foreach (var slot in fixtures)
            {
                var d = slot.GlobalPosition.DistanceTo(light.GlobalPosition);
                if (d < bestDistance)
                {
                    best = slot;
                    bestDistance = d;
                }
            }

            if (best is null)
            {
                continue;
            }

            fixtures.Remove(best);
            best.AddChild(new LampFlicker
            {
                Name = "Flicker",
                Light = light.GetPath(),
                GlowMesh = "Glow",
                Amount = rng.RandfRange(0.03f, 0.06f),
                Speed = rng.RandfRange(1.1f, 1.7f),
            });
        }
    }

    private void DimPartyLamps()
    {
        string[] party = ["Pool_*", "Pendant_aisle_*", "Pendant_narthex_*"];
        foreach (var lamp in PartyLight < 1f && GetNodeOrNull("Lights") is { } lights ? party.SelectMany(p => lights.FindChildren(p, nameof(Light3D), true, false)) : [])
        {
            ((Light3D)lamp).LightEnergy *= PartyLight;
        }
    }

    private void AddDust()
    {
        var count = Mathf.Min(DustMin.Length, DustMax.Length);
        for (var i = 0; i < count; i++)
        {
            var size = (DustMax[i] - DustMin[i]).Abs();
            var centre = (DustMax[i] + DustMin[i]) / 2f;
            var dust = new GpuParticles3D
            {
                Name = $"Dust{i + 1}",
                Amount = Mathf.Clamp((int)(size.X * size.Y * size.Z * DustDensity), 16, 1200),
                Lifetime = 24,
                Preprocess = 24,
                ProcessMaterial = DustProcess(size / 2f),
                DrawPass1 = DustMote(),
                VisibilityAabb = new Aabb(-size / 2f - Vector3.One, size + Vector3.One * 2f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityRangeEnd = 30f,
            };
            AddChild(dust);
            dust.Position = centre;
        }
    }

    private static ParticleProcessMaterial DustProcess(Vector3 extents)
    {
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 0));
        fade.SetColor(1, new Color(1, 1, 1, 0));
        fade.AddPoint(0.15f, Colors.White);
        fade.AddPoint(0.85f, Colors.White);
        return new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = extents,
            Gravity = new Vector3(0, -0.004f, 0),
            Direction = new Vector3(0.3f, 0.1f, 0.2f),
            Spread = 180f,
            InitialVelocityMin = 0.005f,
            InitialVelocityMax = 0.03f,
            TurbulenceEnabled = true,
            TurbulenceNoiseStrength = 0.6f,
            TurbulenceNoiseScale = 6f,
            TurbulenceNoiseSpeed = new Vector3(0.02f, 0.01f, 0.02f),
            TurbulenceInfluenceMin = 0.01f,
            TurbulenceInfluenceMax = 0.04f,
            ScaleMin = 0.6f,
            ScaleMax = 1.4f,
            ColorRamp = new GradientTexture1D { Gradient = fade },
        };
    }

    private static QuadMesh DustMote()
    {
        var mote = new StandardMaterial3D
        {
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.95f, 0.9f, 0.8f, 0.5f),
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
            Roughness = 1f,
            AlbedoTexture = new GradientTexture2D
            {
                Width = 32,
                Height = 32,
                Fill = GradientTexture2D.FillEnum.Radial,
                FillFrom = new Vector2(0.5f, 0.5f),
                FillTo = new Vector2(1f, 0.5f),
                Gradient = new Gradient
                {
                    Offsets = [0f, 1f],
                    Colors = [new Color(1, 1, 1, 1), new Color(1, 1, 1, 0)],
                },
            },
        };
        return new QuadMesh { Size = new Vector2(0.018f, 0.018f), Material = mote };
    }

    private void AddMultiMesh(string name, Mesh mesh, List<(Transform3D Transform, Color Custom)> items, bool culled)
    {
        if (items.Count == 0)
        {
            return;
        }

        var multi = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = mesh,
            InstanceCount = items.Count,
        };
        for (var i = 0; i < items.Count; i++)
        {
            multi.SetInstanceTransform(i, items[i].Transform);
            multi.SetInstanceCustomData(i, items[i].Custom);
        }

        var instance = new MultiMeshInstance3D { Name = name, Multimesh = multi };
        if (culled)
        {
            instance.VisibilityRangeEnd = DetailRange;
            instance.VisibilityRangeEndMargin = 2f;
            instance.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
        }

        AddChild(instance);
    }

    private List<(Transform3D, Color)> BuildBooks()
    {
        var items = new List<(Transform3D, Color)>();
        var rows = Mathf.Min(Mathf.Min(BookRowStarts.Length, BookRowEnds.Length),
            Mathf.Min(BookRowOutward.Length, BookRowHeights.Length));
        for (var r = 0; r < rows; r++)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)(r * 7919 + 17) };
            var start = BookRowStarts[r];
            var along = BookRowEnds[r] - start;
            var length = along.Length();
            var dir = along / length;
            var outward = BookRowOutward[r].Normalized();
            var pos = rng.RandfRange(0f, 0.04f);
            while (pos < length - 0.03f)
            {
                if (rng.Randf() < 0.04f)
                {
                    pos += rng.RandfRange(0.05f, 0.16f);
                    continue;
                }

                var width = rng.RandfRange(0.022f, 0.065f);
                if (pos + width > length)
                {
                    break;
                }

                var height = BookRowHeights[r] * rng.RandfRange(0.68f, 0.97f);
                var depth = rng.RandfRange(0.15f, 0.23f);
                var tilt = new Basis(outward, rng.RandfRange(-0.02f, 0.02f));
                var basis = tilt * new Basis(dir * width, Vector3.Up * height, outward * depth);
                var centre = start + dir * (pos + width / 2f) - outward * (depth / 2f + rng.RandfRange(0.01f, 0.035f));
                var custom = new Color(rng.RandiRange(0, 15), rng.RandfRange(0.8f, 1.1f), 0f, 0f);
                items.Add((new Transform3D(basis, centre), custom));
                pos += width + rng.RandfRange(0f, 0.004f);
            }
        }

        return items;
    }

    private List<(Transform3D, Color)> BuildBalusters()
    {
        var items = new List<(Transform3D, Color)>();
        var runs = Mathf.Min(BalusterStarts.Length, BalusterEnds.Length);
        for (var r = 0; r < runs; r++)
        {
            var along = BalusterEnds[r] - BalusterStarts[r];
            var flat = new Vector3(along.X, 0f, along.Z).Length();
            var count = Mathf.Max(1, Mathf.FloorToInt(flat / BalusterSpacing));
            for (var i = 0; i < count; i++)
            {
                var p = BalusterStarts[r] + along * ((i + 0.5f) / count);
                items.Add((new Transform3D(Basis.Identity, p), new Color(0f, 1f, 0f, 0f)));
            }
        }

        return items;
    }
}
