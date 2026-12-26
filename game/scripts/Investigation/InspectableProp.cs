using System.Collections.Generic;
using Concessionaire.Core.Investigation;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// Something lying in the house to pick up and examine for scene evidence (<see cref="Inspectable"/>, from
/// <c>content/investigation/inspectables.json</c>): its model, set on its marker as the content says it lies, with
/// whatever its details attach. Once the physics space is up it settles onto the surface under the marker, resting on
/// its lowest point. A faint warm glint lets it catch the eye across a room.
/// </summary>
public partial class InspectableProp : Interactable
{
    private const float SettleFrom = 0.35f;
    private const float SettleDepth = 2.5f;

    /// <summary>The reach volume round so small a thing: generous, so it is easy to aim at on a floor.</summary>
    private const float ReachMargin = 0.14f;

    private readonly Dictionary<string, Node3D> _details = new(System.StringComparer.Ordinal);
    private int _waitFrames = 2;

    public InspectableProp(Inspectable definition, bool fixedPose = false)
    {
        Definition = definition;
        FixedPose = fixedPose;
        Name = "Inspectable_" + definition.Id;
    }

    public InspectableProp()
        : this(new Inspectable("inspectable", "evidence", "res://", "marker", "name", []))
    {
    }

    public Inspectable Definition { get; }

    /// <summary>Use the model’s authored origin for items on hooks, in pockets or on a particular page.</summary>
    public bool FixedPose { get; }

    public override string VerbKey => "ui.interact.examine";

    /// <summary>The model, turned and lit while examined; put back as it lay afterwards.</summary>
    public Node3D Model { get; private set; } = null!;

    /// <summary>The node that shows a detail (one it attached, or one the model names), by detail id; absent if neither.</summary>
    public IReadOnlyDictionary<string, Node3D> DetailNodes => _details;

    public override void _Ready()
    {
        if (ResourceLoader.Load<PackedScene>(Definition.Model) is { } scene)
        {
            Model = scene.Instantiate<Node3D>();
        }
        else
        {
            GD.PushWarning($"[investigation] {Definition.Id}: the model {Definition.Model} did not load; showing a small box.");
            Model = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.03f, 0.01f, 0.03f) } };
        }

        Model.Name = "Model";
        AddChild(Model);
        Model.RotationDegrees = new Vector3(Definition.Rest.X, Definition.Rest.Y, Definition.Rest.Z);
        Model.Scale = Vector3.One * Definition.Scale;
        foreach (var detail in Definition.Details)
        {
            if (detail.Attach is { } path)
            {
                if (ResourceLoader.Load<PackedScene>(path)?.Instantiate<Node3D>() is { } extra)
                {
                    extra.Name = "Detail_" + detail.Id;
                    Model.AddChild(extra);
                    extra.Position = new Vector3(detail.At.X, detail.At.Y, detail.At.Z);
                    extra.RotationDegrees = new Vector3(detail.AttachRotation.X, detail.AttachRotation.Y, detail.AttachRotation.Z);
                    _details[detail.Id] = extra;
                }
                else
                {
                    GD.PushWarning($"[investigation] {Definition.Id}.{detail.Id}: {path} did not load.");
                }
            }
            else if (detail.Node is { } name && Model.FindChild(name, recursive: true, owned: false) is Node3D named)
            {
                _details[detail.Id] = named;
            }
        }

        if (FixedPose)
        {
            SetPhysicsProcess(false);
        }
        else
        {
            Model.Position -= new Vector3(0, Bounds(this).Position.Y, 0);
        }

        var bounds = Bounds(this);
        AddReach(bounds, ReachMargin);
        var centre = bounds.GetCenter();
        AddChild(new OmniLight3D
        {
            Name = "Key",
            Position = new Vector3(centre.X + 0.05f, bounds.End.Y + 0.25f, centre.Z + 0.12f),
            LightColor = new Color(1f, 0.85f, 0.62f),
            LightEnergy = 0.15f,
            OmniRange = 0.7f,
            OmniAttenuation = 1.0f,
            ShadowEnabled = false,
            LightSpecular = 0.05f,
        });
    }

    /// <summary>The world position of a point given in the model's own space (a detail's <c>at</c>).</summary>
    public Vector3 ModelPoint(System.Numerics.Vector3 local) => Model.GlobalTransform * new Vector3(local.X, local.Y, local.Z);

    /// <summary>The prop's own collision bodies, for rays that must look past it.</summary>
    public Godot.Collections.Array<Rid> OwnBodies() => Bodies(this);

    public override void _PhysicsProcess(double delta)
    {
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
            GD.PushWarning($"[investigation] {Definition.Id}: nothing under its marker to rest on.");
        }
    }
}
