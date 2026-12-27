using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Levels.Annex;

/// <summary>
/// A door of the annex that opens and shuts by hand with the interact key. Its leaves turn on their hinges; a leaf is solid
/// at rest, and lets the walker by while it moves, so that nobody is ever pushed or caught by it.
/// </summary>
public partial class AnnexDoor : Interactable
{
    private const double Swing = 1.5;

    /// <summary>How near the walker may stand to a leaf that has come to rest before it turns solid again.</summary>
    private const float Clear = 0.36f;

    private readonly List<Leaf> _leaves = [];
    private Tween? _tween;
    private bool _waiting;

    /// <summary>No words belong to it: the scene shows the aim dot alone.</summary>
    public override string VerbKey => string.Empty;

    public bool IsOpen { get; private set; }

    /// <summary>How far it stands open, from 0 to 1.</summary>
    public float Openness => _leaves.Count == 0 ? 0f : _leaves[0].Openness;

    /// <summary>
    /// Hangs a leaf: gathers <paramref name="parts"/>, which share one origin on the hinge, under a pivot. The first is
    /// the board, which gives the leaf its body. Angles are headings about the hinge, in degrees.
    /// </summary>
    public void Hang(IReadOnlyList<MeshInstance3D> parts, float shut, float open)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var pivot = new Node3D { Name = $"Leaf{_leaves.Count}" };
        AddChild(pivot);
        pivot.GlobalTransform = parts[0].GlobalTransform.Orthonormalized();
        foreach (var part in parts)
        {
            part.Reparent(pivot);
        }

        var bounds = parts[0].Transform * parts[0].Mesh.GetAabb();
        var body = new StaticBody3D { Name = "Body", CollisionLayer = WorldLayer | ReachLayer, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Name = "Shape", Shape = new BoxShape3D { Size = bounds.Size }, Position = bounds.GetCenter() });
        pivot.AddChild(body);
        _leaves.Add(new Leaf(pivot, body, Mathf.DegToRad(shut), Mathf.DegToRad(open), bounds.Size.X));
    }

    public override void _Ready() => Activated += _ => SetOpen(!IsOpen);

    /// <summary>Opens or shuts it, at once or at a hand's pace.</summary>
    public void SetOpen(bool open, bool atOnce = false)
    {
        IsOpen = open;
        _tween?.Kill();
        if (atOnce)
        {
            _leaves.ForEach(l => l.Turn(open ? 1f : 0f));
            return;
        }

        _waiting = false;
        _tween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        foreach (var leaf in _leaves)
        {
            leaf.Body.CollisionLayer = ReachLayer;
            _tween.TweenMethod(Callable.From<float>(leaf.Turn), leaf.Openness, open ? 1f : 0f, Swing);
        }

        _tween.Finished += () => _waiting = true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_waiting || GetViewport().GetCamera3D() is not { } camera)
        {
            return;
        }

        foreach (var leaf in _leaves.Where(l => l.Body.CollisionLayer == ReachLayer && l.Distance(camera.GlobalPosition) > Clear))
        {
            leaf.Body.CollisionLayer = ReachLayer | WorldLayer;
        }

        _waiting = _leaves.Any(l => l.Body.CollisionLayer == ReachLayer);
    }

    private sealed class Leaf(Node3D pivot, StaticBody3D body, float shut, float open, float width)
    {
        public StaticBody3D Body => body;

        public float Openness { get; private set; }

        public void Turn(float amount)
        {
            Openness = amount;
            pivot.Rotation = new Vector3(0, Mathf.Lerp(shut, open, amount), 0);
        }

        /// <summary>From a point to the leaf, in plan.</summary>
        public float Distance(Vector3 point)
        {
            var local = pivot.ToLocal(point);
            return new Vector2(local.X - Mathf.Clamp(local.X, 0f, width), local.Z).Length();
        }
    }
}
