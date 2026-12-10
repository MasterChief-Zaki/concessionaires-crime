using Concessionaire.Core.Prologue;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// PLACEHOLDER body for an NPC until character models land: a low-poly figure, seated or
/// standing, tinted by role (agentic, scripted, filler). Placed on a level marker and facing
/// the way the marker faces.
/// </summary>
public partial class StandInNpc : Node3D
{
    private static readonly Color Agent = new(0.5f, 0.12f, 0.12f);
    private static readonly Color Static = new(0.16f, 0.22f, 0.3f);
    private static readonly Color Filler = new(0.26f, 0.23f, 0.2f);
    private static readonly Color Skin = new(0.56f, 0.4f, 0.3f);

    public StandInNpc(string speakerId, bool seated)
    {
        SpeakerId = speakerId;
        Seated = seated;
        Name = "Npc_" + speakerId.Replace(':', '_');
    }

    public StandInNpc()
        : this("filler:anon", seated: false)
    {
    }

    public string SpeakerId { get; }

    public bool Seated { get; }

    public override void _Ready()
    {
        var tint = SpeakerIds.IsAgent(SpeakerId) ? Agent : SpeakerIds.IsStatic(SpeakerId) ? Static : Filler;
        var clothes = new StandardMaterial3D { AlbedoColor = tint, Roughness = 0.8f };
        var skin = new StandardMaterial3D { AlbedoColor = Skin, Roughness = 0.7f };
        var hip = Seated ? 0.48f : 0.95f;

        if (!Seated)
        {
            AddChild(new MeshInstance3D { Name = "Legs", Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.12f, Height = hip, RadialSegments = 8, Material = clothes }, Position = new Vector3(0, hip / 2, 0) });
        }
        else
        {
            AddChild(new MeshInstance3D { Name = "Lap", Mesh = new BoxMesh { Size = new Vector3(0.34f, 0.14f, 0.42f), Material = clothes }, Position = new Vector3(0, hip + 0.04f, -0.12f) });
        }

        AddChild(new MeshInstance3D { Name = "Torso", Mesh = new CapsuleMesh { Radius = 0.2f, Height = 0.72f, RadialSegments = 10, Rings = 2, Material = clothes }, Position = new Vector3(0, hip + 0.34f, 0) });
        AddChild(new MeshInstance3D { Name = "Head", Mesh = new SphereMesh { Radius = 0.11f, Height = 0.24f, RadialSegments = 10, Rings = 6, Material = skin }, Position = new Vector3(0, hip + 0.82f, 0) });
    }
}
