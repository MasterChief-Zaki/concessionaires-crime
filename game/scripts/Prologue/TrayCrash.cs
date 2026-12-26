using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Prologue;
using Godot;
using NQuaternion = System.Numerics.Quaternion;
using NVector = System.Numerics.Vector3;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// Shows a <see cref="GlassFall"/>, in its own space: the tray and the flutes as they fall, the pieces they break into,
/// and the wine spreading. <see cref="Play"/> runs it, a little slower than life so that the eye can follow;
/// <see cref="ShowSettled"/> puts up its end at once. The pieces of one shape are drawn together.
/// </summary>
public partial class TrayCrash : Node3D
{
    /// <summary>How fast it runs against life.</summary>
    private const double Rate = 0.75;

    private const float SpillWidth = 0.5f;

    private readonly GlassFall _fall;
    private readonly Node3D _tray;
    private readonly Node3D[] _glasses;
    private readonly List<(MultiMesh Mesh, int[] Pieces)> _pieces = [];
    private readonly List<MeshInstance3D> _spills = [];
    private double _time;
    private bool _playing;
    private int _broken;
    private bool _landed;

    /// <param name="ware">Makes the pieces.</param>
    /// <param name="fall">The fall, in this node's space.</param>
    /// <param name="tray">The tray, which must be this node's child or share its space.</param>
    /// <param name="glasses">The whole glasses, in the order the fall has them. They go as they break.</param>
    public TrayCrash(Glassware ware, GlassFall fall, Node3D tray, IReadOnlyList<Node3D> glasses)
    {
        ArgumentNullException.ThrowIfNull(ware);
        ArgumentNullException.ThrowIfNull(fall);
        Name = "TrayCrash";
        _fall = fall;
        _tray = tray;
        _glasses = [.. glasses];

        for (var i = 0; i < fall.GlassCount; i++)
        {
            var spill = Glassware.Spill($"Spill_{i + 1}", SpillWidth, 3.7f + (i * 5.3f));
            spill.Position = Convert(fall.BreaksAt(i)) + new Vector3(0, 0.002f + (0.0008f * i), 0);
            AddChild(spill);
            _spills.Add(spill);
        }

        foreach (var shape in Enumerable.Range(0, fall.Pieces.Count).GroupBy(p => (fall.Pieces[p].Kind, Shape: Glassware.Shape(fall.Pieces[p].Kind, fall.Pieces[p].Variant))))
        {
            var members = shape.ToArray();
            var together = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = ware.Piece(shape.Key.Kind, shape.Key.Shape),
                InstanceCount = members.Length,
            };
            _pieces.Add((together, members));
            AddChild(new MultiMeshInstance3D
            {
                Name = $"{shape.Key.Kind}_{shape.Key.Shape}",
                Multimesh = together,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,

                // They fly: the bounds are those of the whole fall, not of the first frame.
                CustomAabb = new Aabb(Convert(fall.BreaksAt(0)) - new Vector3(2, 0.1f, 2), new Vector3(4, 2, 4)),
            });
        }

        Apply(0);
    }

    public TrayCrash()
        : this(new Glassware(), FallenTray.Fall(), new Node3D(), [])
    {
    }

    /// <summary>Raised as each glass breaks.</summary>
    public event Action? GlassBroke;

    /// <summary>Raised when the tray meets the floor.</summary>
    public event Action? TrayLanded;

    /// <summary>How long after <see cref="Play"/> the first glass breaks, in seconds.</summary>
    public double FirstBreakAfter => Enumerable.Range(0, _fall.GlassCount).Min(_fall.GlassLandsAt) / Rate;

    public void Play() => _playing = true;

    /// <summary>Everything as it lies at the end, silent.</summary>
    public void ShowSettled()
    {
        _playing = false;
        Apply(_fall.Settled);
    }

    public override void _Process(double delta)
    {
        if (!_playing)
        {
            return;
        }

        _time += delta * Rate;
        Apply(_time);
        while (_broken < _fall.GlassCount && _time >= Enumerable.Range(0, _fall.GlassCount).Select(_fall.GlassLandsAt).Order().ElementAt(_broken))
        {
            _broken++;
            GlassBroke?.Invoke();
        }

        if (!_landed && _time >= _fall.TrayLandsAt)
        {
            _landed = true;
            TrayLanded?.Invoke();
        }

        _playing = _time < _fall.Settled;
    }

    private static Vector3 Convert(NVector at) => new(at.X, at.Y, at.Z);

    private static Transform3D Convert(FallPose pose, float scale = 1)
    {
        var turn = new Quaternion(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z, pose.Rotation.W);
        return new Transform3D(new Basis(turn).Scaled(Vector3.One * scale), Convert(pose.Position));
    }

    /// <summary>Where a node is, for a fall to start from.</summary>
    public static FallPose PoseOf(Transform3D at)
    {
        var turn = at.Basis.GetRotationQuaternion();
        return new FallPose(new NVector(at.Origin.X, at.Origin.Y, at.Origin.Z), new NQuaternion(turn.X, turn.Y, turn.Z, turn.W));
    }

    private void Apply(double time)
    {
        _tray.Transform = Convert(_fall.Tray(time));
        for (var i = 0; i < _glasses.Length; i++)
        {
            if (_fall.Glass(i, time) is { } whole)
            {
                _glasses[i].Transform = Convert(whole);
            }

            _glasses[i].Visible = _fall.Glass(i, time) is not null;
        }

        for (var i = 0; i < _spills.Count; i++)
        {
            Glassware.Spread(_spills[i], _fall.Spread(i, time));
        }

        foreach (var (mesh, pieces) in _pieces)
        {
            for (var i = 0; i < pieces.Length; i++)
            {
                mesh.SetInstanceTransform(i, _fall.Piece(pieces[i], time) is { } pose
                    ? Convert(pose, _fall.Pieces[pieces[i]].Scale)
                    : new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero));
            }
        }
    }
}
