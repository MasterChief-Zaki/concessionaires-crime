using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The object that holds a puzzle, set on its slot marker: a prop from the kit chosen by the
/// puzzle's type (<see cref="PuzzleProps"/>), facing the way the marker faces. Once the physics
/// space is up it settles onto the surface under the marker (a table, a sideboard, the
/// floor), so markers need only be placed roughly above where it rests.
/// </summary>
public partial class PuzzleProp : Interactable
{
    /// <summary>How far above the marker the settling ray starts, and how far down it looks.</summary>
    private const float SettleFrom = 0.35f;
    private const float SettleDepth = 2.5f;

    /// <summary>The key light: just above and in front of the prop (the kit's props face +Z), short and soft.</summary>
    private const float KeyHeight = 0.35f;
    private const float KeyForward = 0.3f;
    private const float KeyEnergy = 0.6f;
    private const float KeyRange = 1.3f;

    /// <summary>
    /// Render layer (21) the prop is on as well. Its key light lights this layer alone, so what stands behind the prop is not
    /// lit with it; the lamps of the rooms with a layer of their own (archive, games room) reach the prop through it.
    /// </summary>
    private const uint KeyLayer = 1u << 20;

    private int _waitFrames = 2;

    private readonly string? _named;

    /// <param name="slotId">The slot whose puzzle it holds.</param>
    /// <param name="type">The kind of puzzle.</param>
    /// <param name="named">A prop of the kit to show instead of the kind's usual one, or null.</param>
    public PuzzleProp(string slotId, PuzzleType type, string? named = null)
    {
        _named = named;
        SlotId = slotId;
        Type = type;
        Name = "Puzzle_" + slotId;
    }

    public PuzzleProp()
        : this("slot", PuzzleType.Document)
    {
    }

    public string SlotId { get; }

    public PuzzleType Type { get; }

    /// <summary>The energy of the close-up's fill light here, or null for the usual: more where the room's light falls behind the prop.</summary>
    public float? CloseUpFill { get; init; }

    public override string VerbKey => "ui.interact.examine";

    /// <summary>The prop shown (the kit's scene, or a plain stand-in if it is missing).</summary>
    public Node3D Model { get; private set; } = null!;

    public override void _Ready()
    {
        var path = _named is null ? PuzzleProps.Scene(Type) : PuzzleProps.Named(_named);
        if (ResourceLoader.Load<PackedScene>(path) is { } scene)
        {
            Model = scene.Instantiate<Node3D>();
        }
        else
        {
            GD.PushWarning($"[investigation] {SlotId}: the prop {path} did not load; showing a plain box.");
            Model = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.25f, 0.06f, 0.33f) },
                Position = new Vector3(0, 0.03f, 0),
            };
        }

        Model.Name = "Model";
        AddChild(Model);
        AddReach(Bounds(this), 0.12f);

        foreach (var node in Model.FindChildren("*", nameof(GeometryInstance3D), true, false).Append(Model))
        {
            if (node is GeometryInstance3D geometry)
            {
                geometry.Layers |= KeyLayer;
            }
        }

        // A faint warm key, so the prop reads in a dim room without looking spot-lit.
        var top = Bounds(this).End.Y;
        AddChild(new OmniLight3D
        {
            Name = "Key",
            Position = new Vector3(0, top + KeyHeight, KeyForward),
            LightColor = new Color(1f, 0.78f, 0.55f),
            LightEnergy = KeyEnergy,
            OmniRange = KeyRange,
            OmniAttenuation = 1.6f,
            ShadowEnabled = false,
            LightSpecular = 0.2f,
            LightCullMask = KeyLayer,
        });
    }

    /// <summary>The prop's own collision bodies, for rays that must look past it.</summary>
    public Godot.Collections.Array<Rid> OwnBodies() => Bodies(this);

    public override void _PhysicsProcess(double delta)
    {
        // The house's bodies reach the physics space's broadphase only after a step or two.
        if (--_waitFrames > 0)
        {
            return;
        }

        SetPhysicsProcess(false);
        var from = GlobalPosition + (Vector3.Up * SettleFrom);
        var query = PhysicsRayQueryParameters3D.Create(from, from + (Vector3.Down * SettleDepth), WorldLayer);
        query.Exclude = Bodies(this);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0)
        {
            GlobalPosition = hit["position"].AsVector3();
        }
        else
        {
            GD.PushWarning($"[investigation] {SlotId}: nothing under its marker to rest on.");
        }
    }
}
