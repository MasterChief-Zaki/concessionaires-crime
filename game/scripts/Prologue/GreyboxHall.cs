using System;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// GREYBOX stand-in for the villa's grand hall, used until the villa branch's hall scene is
/// available. It follows <c>art/source/rooms/villa_layout.py</c> on that branch (Blender
/// (x, y, z) is Godot (x, z, -y)) and carries the same marker names, so swapping in the real
/// hall needs no other change: <c>PlayerStart_prologue</c>, <c>NpcSeat_t1_a</c> to
/// <c>NpcSeat_t4_d</c>, <c>NpcStand_buffet_a</c> to <c>_d</c>, <c>FillerSpot_*</c>,
/// <c>OverhearZone_group1</c> to <c>_group5</c> (Area3D, radius 2.4 m) and
/// <c>PrologueStairGate</c> (StaticBody3D on collision layer 2). It adds
/// <c>PrologueExit</c>, an Area3D on the stair landing that ends the prologue.
/// </summary>
public partial class GreyboxHall : Node3D
{
    public const float ZoneRadius = 2.4f;

    private const float HallHeight = 9f;
    private const float LandingHeight = 2.7f;

    private static readonly (string Key, float X, float Y)[] Tables =
    [
        ("t1", -1.9f, 5.3f),
        ("t2", 1.9f, 5.3f),
        ("t3", -1.9f, 9.1f),
        ("t4", 1.9f, 9.1f),
    ];

    private static readonly (string Name, float X, float Y)[] FillerSpots =
    [
        ("FillerSpot_nook_a", -5.2f, 1.4f),
        ("FillerSpot_nook_b", -4.4f, 1.0f),
        ("FillerSpot_west_a", -5.6f, 4.2f),
        ("FillerSpot_west_b", -5.6f, 8.0f),
        ("FillerSpot_east_a", 5.6f, 3.0f),
        ("FillerSpot_east_b", 5.7f, 12.6f),
        ("FillerSpot_south_a", 1.2f, 1.0f),
        ("FillerSpot_stair_a", -4.6f, 13.6f),
    ];

    private StandardMaterial3D _floor = null!;
    private StandardMaterial3D _wall = null!;
    private StandardMaterial3D _wood = null!;
    private StandardMaterial3D _cloth = null!;
    private StandardMaterial3D _brass = null!;
    private StandardMaterial3D _velvet = null!;

    /// <summary>Converts a plan point (metres, X east, Y north) and a height to Godot space.</summary>
    public static Vector3 Plan(float x, float y, float z = 0) => new(x, z, -y);

    public override void _Ready()
    {
        _floor = Material(new Color(0.36f, 0.24f, 0.15f), 0.55f);
        _wall = Material(new Color(0.42f, 0.36f, 0.29f), 0.9f);
        _wood = Material(new Color(0.22f, 0.13f, 0.08f), 0.6f);
        _cloth = Material(new Color(0.86f, 0.82f, 0.72f), 0.85f);
        _brass = new StandardMaterial3D { AlbedoColor = new Color(0.66f, 0.5f, 0.24f), Metallic = 0.85f, Roughness = 0.35f };
        _velvet = Material(new Color(0.45f, 0.05f, 0.07f), 0.7f);

        BuildShell();
        BuildStair();
        BuildTables();
        BuildBuffet();
        BuildMarkers();
        BuildLights();
    }

    private static StandardMaterial3D Material(Color color, float roughness) => new() { AlbedoColor = color, Roughness = roughness };

    private void Solid(string name, Vector3 center, Vector3 size, Material material, bool collide = true)
    {
        var mesh = new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = size, Material = material }, Position = center };
        if (!collide)
        {
            AddChild(mesh);
            return;
        }

        var body = new StaticBody3D { Name = name, Position = center };
        mesh.Name = "Mesh";
        mesh.Position = Vector3.Zero;
        body.AddChild(mesh);
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
    }

    /// <summary>A box spanning plan rectangle (x0, y0)-(x1, y1) from height z0 to z1.</summary>
    private void Box(string name, float x0, float y0, float x1, float y1, float z0, float z1, Material material, bool collide = true) =>
        Solid(name, Plan((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new Vector3(Math.Abs(x1 - x0), Math.Abs(z1 - z0), Math.Abs(y1 - y0)), material, collide);

    private void BuildShell()
    {
        const float t = 0.25f;
        Box("HallFloor", -6.5f, 0f, 6.5f, 18f, -0.2f, 0f, _floor);
        Box("LobbyFloor", 6.5f, 14.4f, 9.6f, 16.6f, -0.2f, 0f, _floor);
        Box("Ceiling", -6.5f, 0f, 6.5f, 18f, HallHeight, HallHeight + 0.2f, _wall, collide: false);

        Box("WallSouth", -6.5f - t, -t, 6.5f + t, 0f, 0f, HallHeight, _wall);
        Box("WallNorth", -6.5f - t, 18f, 6.5f + t, 18f + t, 0f, HallHeight, _wall);
        Box("WallWest", -6.5f - t, 0f, -6.5f, 18f, 0f, HallHeight, _wall);
        // East wall, with the 1.4 m swing door to the service lobby at y 15.6.
        Box("WallEastSouth", 6.5f, 0f, 6.5f + t, 14.9f, 0f, HallHeight, _wall);
        Box("WallEastNorth", 6.5f, 16.3f, 6.5f + t, 18f, 0f, HallHeight, _wall);
        Box("WallEastLintel", 6.5f, 14.9f, 6.5f + t, 16.3f, 2.6f, HallHeight, _wall);

        Box("LobbySouth", 6.5f, 14.4f - t, 9.6f + t, 14.4f, 0f, 3.2f, _wall);
        Box("LobbyNorth", 6.5f, 16.6f, 9.6f + t, 16.6f + t, 0f, 3.2f, _wall);
        Box("LobbyEast", 9.6f, 14.4f, 9.6f + t, 16.6f, 0f, 3.2f, _wall);
        Box("LobbyCeiling", 6.5f, 14.4f, 9.6f, 16.6f, 3.2f, 3.4f, _wall, collide: false);

        // Colonnades between the nave and the side aisles.
        foreach (var x in new[] { -3.6f, 3.6f })
        {
            foreach (var y in new[] { 1.8f, 7.2f, 12.6f })
            {
                Solid($"Column_{(x < 0 ? "w" : "e")}_{y:0}", Plan(x, y, HallHeight / 2), new Vector3(0.5f, HallHeight, 0.5f), _wall);
            }
        }

        // Rugs under the tables, for a little colour.
        Box("Rug", -3.6f, 3.2f, 3.6f, 11.2f, 0f, 0.012f, Material(new Color(0.38f, 0.1f, 0.08f), 0.95f), collide: false);
    }

    private void BuildStair()
    {
        // Centre flight from y 11.1 (floor) up to the landing at y 15.6 (+2.70), as steps.
        const int steps = 16;
        const float run = (15.6f - 11.1f) / steps;
        const float rise = LandingHeight / steps;
        for (var i = 0; i < steps; i++)
        {
            Box($"Step_{i:00}", -1.95f, 11.1f + (i * run), 1.95f, 15.6f, i * rise, (i + 1) * rise, _wood, collide: false);
        }

        // One smooth ramp for walking: steps are visual, the slope is what she climbs.
        var ramp = new StaticBody3D { Name = "StairRamp" };
        var length = Mathf.Sqrt((4.5f * 4.5f) + (LandingHeight * LandingHeight));
        var angle = Mathf.Atan2(LandingHeight, 4.5f);
        ramp.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(3.9f, 0.1f, length) } });
        ramp.Position = Plan(0, (11.1f + 15.6f) / 2, (LandingHeight / 2) - 0.05f);
        ramp.Rotation = new Vector3(angle, 0, 0);
        AddChild(ramp);

        Box("Landing", -3.4f, 15.6f, 3.4f, 18f, LandingHeight - 0.3f, LandingHeight, _wood);
        // The return flights' masses close the sides of the centre flight.
        Box("ReturnWest", -3.4f, 11.1f, -2.05f, 15.6f, 0f, LandingHeight, _wood);
        Box("ReturnEast", 2.05f, 11.1f, 3.4f, 15.6f, 0f, LandingHeight, _wood);
        Box("NileWindow", -1.6f, 17.95f, 1.6f, 18f, 3.4f, 7.6f, Material(new Color(0.55f, 0.65f, 0.75f), 0.2f), collide: false);

        // The velvet rope on brass stanchions across the foot of the stair, y 10.85.
        var gate = new StaticBody3D { Name = "PrologueStairGate", CollisionLayer = 1u << 1, CollisionMask = 0, Position = Plan(0, 10.85f) };
        gate.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(3.9f, 2f, 0.3f) }, Position = new Vector3(0, 1, 0) });
        foreach (var x in new[] { -1.85f, 0f, 1.85f })
        {
            gate.AddChild(new MeshInstance3D
            {
                Name = "Stanchion",
                Mesh = new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.025f, Height = 0.95f, Material = _brass },
                Position = new Vector3(x, 0.475f, 0),
            });
        }

        foreach (var x in new[] { -0.925f, 0.925f })
        {
            gate.AddChild(new MeshInstance3D
            {
                Name = "Rope",
                Mesh = new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 1.85f, Material = _velvet },
                Position = new Vector3(x, 0.84f, 0),
                RotationDegrees = new Vector3(0, 0, 90),
            });
        }

        AddChild(gate);

        var exit = new Area3D { Name = "PrologueExit", Position = Plan(0, 16.8f, LandingHeight + 1f), Monitorable = false };
        exit.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(6.6f, 2f, 2.2f) } });
        AddChild(exit);
    }

    private void BuildTables()
    {
        foreach (var (key, x, y) in Tables)
        {
            var table = new StaticBody3D { Name = $"Table_{key}", Position = Plan(x, y) };
            table.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.75f, BottomRadius = 0.75f, Height = 0.04f, Material = _cloth }, Position = new Vector3(0, 0.76f, 0) });
            table.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.78f, BottomRadius = 0.82f, Height = 0.7f, Material = _cloth }, Position = new Vector3(0, 0.38f, 0) });
            table.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.08f, Height = 0.32f, Material = _brass }, Position = new Vector3(0, 0.94f, 0) });
            table.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.8f, Height = 0.8f }, Position = new Vector3(0, 0.4f, 0) });
            AddChild(table);

            var seats = "abcd";
            for (var i = 0; i < 4; i++)
            {
                // Seats on the diagonals, facing the table centre.
                var angle = Mathf.DegToRad(45 + (90 * i));
                var seat = Plan(x + (Mathf.Cos(angle) * 1.1f), y + (Mathf.Sin(angle) * 1.1f));
                var marker = new Marker3D { Name = $"NpcSeat_{key}_{seats[i]}", Position = seat };
                AddChild(marker);
                marker.LookAt(Plan(x, y), Vector3.Up);
                Solid($"Chair_{key}_{seats[i]}", seat + new Vector3(0, 0.23f, 0), new Vector3(0.46f, 0.46f, 0.46f), _wood);
            }

            AddChild(Zone($"OverhearZone_group{key[1]}", Plan(x, y)));
        }
    }

    private void BuildBuffet()
    {
        var (bx, by) = (6.05f, 9.0f);
        Box("Sideboard", bx - 0.3f, by - 1.6f, bx + 0.4f, by + 1.6f, 0f, 0.95f, _wood);
        for (var i = 0; i < 4; i++)
        {
            var marker = new Marker3D { Name = $"NpcStand_buffet_{"abcd"[i]}", Position = Plan(bx - 1.3f - (i % 2 * 0.6f), by - 1.2f + (i * 0.8f)) };
            AddChild(marker);
            marker.LookAt(Plan(bx - 1.8f, by), Vector3.Up);
        }

        AddChild(Zone("OverhearZone_group5", Plan(bx - 1.6f, by)));
    }

    private void BuildMarkers()
    {
        var start = new Marker3D { Name = "PlayerStart_prologue", Position = Plan(8.4f, 15.6f) };
        AddChild(start);
        start.LookAt(Plan(-6f, 15.6f), Vector3.Up);
        foreach (var (name, x, y) in FillerSpots)
        {
            var marker = new Marker3D { Name = name, Position = Plan(x, y) };
            AddChild(marker);
            marker.LookAt(Plan(0, 7.2f), Vector3.Up);
        }
    }

    private static Area3D Zone(string name, Vector3 position)
    {
        var zone = new Area3D { Name = name, Position = position, Monitorable = false };
        zone.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = ZoneRadius, Height = 3f }, Position = new Vector3(0, 1.5f, 0) });
        return zone;
    }

    private void BuildLights()
    {
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.03f, 0.025f, 0.02f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.5f, 0.4f, 0.3f),
                AmbientLightEnergy = 0.35f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
                GlowEnabled = true,
                GlowIntensity = 0.4f,
            },
        });

        // The lantern over the tables and a chandelier glow per table pair.
        foreach (var (x, y, energy, range) in new[] { (0f, 7.2f, 3.2f, 14f), (0f, 2.5f, 1.6f, 9f), (0f, 14f, 1.8f, 9f), (8.2f, 15.5f, 1.6f, 6f), (4.8f, 15.8f, 1.4f, 7f) })
        {
            AddChild(new OmniLight3D
            {
                Name = "Lamp",
                Position = Plan(x, y, x > 4 ? 2.6f : 6.5f),
                LightColor = new Color(1f, 0.78f, 0.52f),
                LightEnergy = energy,
                OmniRange = range,
                ShadowEnabled = energy > 3f,
            });
        }

        foreach (var (_, x, y) in Tables)
        {
            AddChild(new OmniLight3D { Name = "TableCandle", Position = Plan(x, y, 1.15f), LightColor = new Color(1f, 0.7f, 0.4f), LightEnergy = 0.6f, OmniRange = 2.6f });
        }
    }
}
