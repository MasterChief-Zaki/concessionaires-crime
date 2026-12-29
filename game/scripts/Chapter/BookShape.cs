using System;
using Concessionaire.Core.Closing;
using Godot;

namespace Concessionaire.Game.Chapter;

/// <summary>
/// The measures of the case book, in metres, and the meshes of its paper. Everything is made for the half to the right of
/// the binding and mirrored for the other. Y is up, and the head of the book lies towards -Z.
/// </summary>
internal static class BookShape
{
    public const float PageWidth = 0.246f;
    public const float PageHeight = 0.282f;
    public const float Board = 0.0036f;

    /// <summary>How thick the leaves lie on either side of the binding: more of the book is written than is left.</summary>
    public const float WrittenStack = 0.0204f;
    public const float EmptyStack = 0.0164f;

    /// <summary>The spine, as wide as the shut book is thick.</summary>
    public const float Spine = (2 * Board) + WrittenStack + EmptyStack;

    /// <summary>The leaves fan out a little at the fore edge of the open book.</summary>
    private const float Fan = 0.0055f;

    private const int Along = 56;
    private const int Across = 16;

    /// <summary>
    /// The points along a page: close together at the binding, where the paper bends most. The curve itself is worked out
    /// in even steps, finer than these.
    /// </summary>
    private static readonly int[] Columns = MakeColumns();

    private const int Fine = 480;

    /// <summary>The top leaf of the pages lying at one side.</summary>
    public static void Page(ArrayMesh mesh, bool left, float stack, float flat)
    {
        Span<LeafPoint> curve = stackalloc LeafPoint[Fine + 1];
        LeafCurve.Lay(curve, PageWidth, 0, 0, flat);
        var sheet = new Sheet(Columns.Length, 2);
        for (var i = 0; i < Columns.Length; i++)
        {
            var p = curve[Columns[i]];
            var at = new Vector3((float)p.X, Board + stack + (float)p.Y, 0);
            for (var j = 0; j < 2; j++)
            {
                sheet.Put(i, j, at with { Z = (j - 0.5f) * PageHeight }, Columns[i] / (float)Fine, j);
            }
        }

        mesh.ClearSurfaces();
        sheet.Add(mesh, mirrored: left, up: !left);
    }

    /// <summary>The cut edges of the leaves at one side, from the top leaf down to the board: fore edge, head and tail.</summary>
    public static void Block(ArrayMesh mesh, bool left, float stack, float flat)
    {
        Span<LeafPoint> curve = stackalloc LeafPoint[Fine + 1];
        LeafCurve.Lay(curve, PageWidth, 0, 0, flat);
        var fan = Fan * (1 - flat);
        mesh.ClearSurfaces();
        var sheet = new Sheet(2, 2);
        var edge = (float)curve[Fine].X;
        var top = Board + stack + (float)curve[Fine].Y;
        for (var i = 0; i < 2; i++)
        {
            for (var j = 0; j < 2; j++)
            {
                sheet.Put(i, j, new Vector3(edge + (fan * i), Mathf.Lerp(top, Board, i), (j - 0.5f) * PageHeight), (j - 0.5f) * PageHeight, i);
            }
        }

        sheet.Add(mesh, mirrored: left, up: !left);
        foreach (var end in new[] { -0.5f, 0.5f })
        {
            sheet = new Sheet(Columns.Length, 2);
            for (var i = 0; i < Columns.Length; i++)
            {
                var p = curve[Columns[i]];
                var share = Columns[i] / (float)Fine;
                sheet.Put(i, 0, new Vector3((float)p.X, Board + stack + (float)p.Y, end * PageHeight), (float)p.X, 0);
                sheet.Put(i, 1, new Vector3((float)p.X + (fan * share), Board, end * PageHeight), (float)p.X, 1);
            }

            sheet.Add(mesh, mirrored: left, up: (end > 0) != left);
        }
    }

    /// <summary>
    /// A leaf on its way over from the right (0) to the left (1), as two faces: surface 0 is the one that lay on top,
    /// surface 1 the one that will. Its lower corner goes ahead. <paramref name="lift"/> keeps it off the pages below.
    /// </summary>
    public static void Leaf(ArrayMesh mesh, double turned, float lift)
    {
        Span<LeafPoint> curve = stackalloc LeafPoint[Fine + 1];
        var sheet = new Sheet(Columns.Length, Across);

        // Both stacks have their own height, and the leaf goes from the one to the other.
        var from = Mathf.Lerp(EmptyStack, WrittenStack, Mathf.SmoothStep(0f, 1f, (float)turned));
        for (var j = 0; j < Across; j++)
        {
            var v = j / (Across - 1f);
            LeafCurve.Lay(curve, PageWidth, turned, 0.16 * (v - 0.45));
            for (var i = 0; i < Columns.Length; i++)
            {
                var p = curve[Columns[i]];
                sheet.Put(i, j, new Vector3((float)p.X, Board + from + lift + (float)p.Y, (v - 0.5f) * PageHeight), Columns[i] / (float)Fine, v);
            }
        }

        mesh.ClearSurfaces();
        sheet.Add(mesh, mirrored: false, up: true);
        sheet.Add(mesh, mirrored: false, up: false);
    }

    private static int[] MakeColumns()
    {
        var columns = new int[Along];
        for (var i = 0; i < Along; i++)
        {
            var t = i / (Along - 1.0);
            columns[i] = Math.Max(i, (int)Math.Round(Math.Pow(t, 1.7) * Fine));
        }

        return columns;
    }

    /// <summary>A bent rectangle of points, turned into a surface with smooth normals.</summary>
    private sealed class Sheet(int columns, int rows)
    {
        private readonly Vector3[] _points = new Vector3[columns * rows];
        private readonly Vector2[] _places = new Vector2[columns * rows];

        public void Put(int column, int row, Vector3 point, float u, float v)
        {
            _points[(row * columns) + column] = point;
            _places[(row * columns) + column] = new Vector2(u, v);
        }

        /// <param name="mesh">The mesh it becomes a surface of.</param>
        /// <param name="mirrored">Put on the other side of the binding.</param>
        /// <param name="up">Seen from above as it was put down; otherwise from below.</param>
        public void Add(ArrayMesh mesh, bool mirrored, bool up)
        {
            var points = new Vector3[_points.Length];
            var normals = new Vector3[_points.Length];
            var tangents = new float[_points.Length * 4];
            var turn = mirrored ? new Vector3(-1, 1, 1) : Vector3.One;
            for (var row = 0; row < rows; row++)
            {
                for (var column = 0; column < columns; column++)
                {
                    var k = (row * columns) + column;
                    var along = _points[(row * columns) + Math.Min(column + 1, columns - 1)] - _points[(row * columns) + Math.Max(column - 1, 0)];
                    var down = _points[(Math.Min(row + 1, rows - 1) * columns) + column] - _points[(Math.Max(row - 1, 0) * columns) + column];
                    var normal = down.Cross(along).Normalized();
                    points[k] = _points[k] * turn;

                    // Mirroring turns a face over, and so does looking at it from below.
                    normals[k] = normal * turn * (up != mirrored ? 1 : -1);
                    var tangent = along.Normalized() * turn;
                    (tangents[k * 4], tangents[(k * 4) + 1], tangents[(k * 4) + 2], tangents[(k * 4) + 3]) = (tangent.X, tangent.Y, tangent.Z, 1);
                }
            }

            var indices = new int[(columns - 1) * (rows - 1) * 6];
            var n = 0;
            for (var row = 0; row < rows - 1; row++)
            {
                for (var column = 0; column < columns - 1; column++)
                {
                    var a = (row * columns) + column;
                    var (b, c, d) = (a + 1, a + columns, a + columns + 1);
                    int[] quad = up ? [a, b, d, a, d, c] : [a, d, b, a, c, d];
                    quad.CopyTo(indices, n);
                    n += 6;
                }
            }

            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = points;
            arrays[(int)Mesh.ArrayType.Normal] = normals;
            arrays[(int)Mesh.ArrayType.Tangent] = tangents;
            arrays[(int)Mesh.ArrayType.TexUV] = _places;
            arrays[(int)Mesh.ArrayType.Index] = indices;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        }
    }
}
