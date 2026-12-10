using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Levels.Villa;

/// <summary>
/// Root of a villa room scene (built by <c>art/source/rooms/build_*.py</c>). On ready it turns
/// the GLB's prototype meshes into MultiMeshes: <c>Proto_Book</c> along the book rows and
/// <c>Proto_Baluster</c> along the baluster runs. It also gives small <c>Detail*</c> meshes a
/// visibility range.
/// </summary>
public partial class VillaRoom : Node3D
{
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

    /// <summary>Distance beyond which small details and books are culled.</summary>
    [Export]
    public float DetailRange { get; set; } = 24f;

    public override void _Ready()
    {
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

        foreach (var node in model.FindChildren("Detail*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            mesh.VisibilityRangeEnd = DetailRange;
            mesh.VisibilityRangeEndMargin = 2f;
            mesh.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
        }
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
