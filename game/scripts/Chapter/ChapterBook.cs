using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Chapter;

/// <summary>What lies open on one page: one side of a double page, or nothing.</summary>
/// <param name="Canvas">The double page it is written on; null for an empty page.</param>
/// <param name="First">Its first side in reading order.</param>
public readonly record struct PageFace(ChapterCanvas? Canvas, bool First)
{
    public static PageFace Empty => default;
}

/// <summary>
/// The case book on the desk: two boards and a spine (<c>art/props/casebook</c>), the leaves on either side of the binding,
/// and the leaves that turn. The node stands on the desk under the binding of the open book. A pose is set, never
/// played: <see cref="Opened"/>, <see cref="Lay"/> and <see cref="Turn"/> show a moment, and the scene has the clock.
/// <para>It is built as a book bound on the left. For one bound on the right (<see cref="BoundOnRight"/>) the whole node is
/// mirrored, and the paper reads its picture the other way round.</para>
/// </summary>
public partial class ChapterBook : Node3D
{
    /// <summary>How many leaves can be in the air at once.</summary>
    public const int MostLeaves = 3;

    /// <summary>What keeps leaves that lie on one another apart: a little more than real paper.</summary>
    private const float Sheet = 0.00035f;

    private static readonly StringName Ink = "ink";
    private static readonly StringName Written = "written";
    private static readonly StringName Side = "side";

    private readonly List<Leaf> _leaves = [];
    private Node3D _swing = null!;
    private Node3D _hinge = null!;
    private Node3D _emptyHalf = null!;
    private MeshInstance3D _firstPage = null!;
    private MeshInstance3D _secondPage = null!;
    private MeshInstance3D _firstBlock = null!;
    private MeshInstance3D _secondBlock = null!;
    private Node3D _writtenLeaves = null!;
    private float _opened = -1;
    private bool _boundOnRight;

    /// <summary>Bound on the right, as an Arabic book is.</summary>
    public bool BoundOnRight
    {
        get => _boundOnRight;
        set
        {
            _boundOnRight = value;
            Scale = new Vector3(value ? -1 : 1, 1, 1);
        }
    }

    /// <summary>+1 where the later pages lie to the right of the binding on the screen, -1 where to the left.</summary>
    public int Onward => _boundOnRight ? -1 : 1;

    /// <summary>From shut (0) to lying open (1).</summary>
    public float Opened
    {
        get => _opened;
        set
        {
            if (!Mathf.IsEqualApprox(value, _opened))
            {
                _opened = value;
                Pose();
            }
        }
    }

    public override void _Ready()
    {
        var model = GD.Load<PackedScene>("res://art/props/casebook/casebook.glb").Instantiate<Node3D>();
        var board = model.GetNode<MeshInstance3D>("Board").Mesh;
        var spine = model.GetNode<MeshInstance3D>("Spine").Mesh;
        model.Free();

        _emptyHalf = new Node3D { Name = "EmptyHalf" };
        AddChild(_emptyHalf);
        _emptyHalf.AddChild(new MeshInstance3D { Name = "Board", Mesh = board, Position = new Vector3(BookShape.Spine / 2, 0, 0) });
        _hinge = new Node3D { Name = "Hinge", Position = new Vector3(BookShape.Spine / 2, 0, 0) };
        AddChild(_hinge);
        _hinge.AddChild(new MeshInstance3D { Name = "Spine", Mesh = spine, Position = new Vector3(-BookShape.Spine / 2, 0, 0) });
        _swing = new Node3D { Name = "WrittenHalf" };
        AddChild(_swing);
        _swing.AddChild(new MeshInstance3D { Name = "Board", Mesh = board, Scale = new Vector3(-1, 1, 1) });
        _writtenLeaves = new Node3D { Name = "Leaves" };
        _swing.AddChild(_writtenLeaves);

        _firstPage = Paper(_writtenLeaves, "FirstPage");
        _firstBlock = Paper(_writtenLeaves, "FirstBlock", edges: true);
        _secondPage = Paper(_emptyHalf, "SecondPage");
        _secondBlock = Paper(_emptyHalf, "SecondBlock", edges: true);
        for (var i = 0; i < MostLeaves; i++)
        {
            _leaves.Add(new Leaf(this, i));
        }

        Opened = 0;
    }

    /// <summary>The double page that lies open: <paramref name="first"/> on the written side, <paramref name="second"/> facing it.</summary>
    public void Lay(PageFace first, PageFace second)
    {
        Show((ShaderMaterial)_firstPage.MaterialOverride, first, first: true);
        Show((ShaderMaterial)_secondPage.MaterialOverride, second, first: false);
    }

    /// <summary>Which page each side of leaf <paramref name="index"/> carries: the one on top before it turns, and after.</summary>
    public void Print(int index, PageFace before, PageFace after)
    {
        Show(_leaves[index].Before, before, first: false);
        Show(_leaves[index].After, after, first: true);
    }

    /// <summary>
    /// Shows leaf <paramref name="index"/> of <paramref name="count"/> on its way over, 0 to 1; null puts it away. Leaves
    /// that wait or have landed lie on one another in order.
    /// </summary>
    public void Turn(int index, int count, float? turned)
    {
        var leaf = _leaves[index];
        leaf.Node.Visible = turned is not null;
        if (turned is { } t && t != leaf.Turned)
        {
            leaf.Turned = t;
            BookShape.Leaf(leaf.Mesh, t, Sheet * Mathf.Lerp(count - index, index + 1, t));
            leaf.Node.SetSurfaceOverrideMaterial(0, leaf.Before);
            leaf.Node.SetSurfaceOverrideMaterial(1, leaf.After);
        }
    }

    /// <summary>
    /// Shut, the written half lies face down on the other. It swings over the spine, which goes down with it, and the
    /// leaves, pressed flat until then, spring up at the binding.
    /// </summary>
    private void Pose()
    {
        var o = Mathf.Clamp(_opened, 0, 1);
        var stand = Mathf.Pi / 2 * (1 - o);
        _hinge.Rotation = new Vector3(0, 0, -stand);

        // The far end of the spine carries the written half.
        var end = new Vector3(BookShape.Spine / 2, 0, 0) + (new Vector3(-Mathf.Cos(stand), Mathf.Sin(stand), 0) * BookShape.Spine);
        _swing.Position = end;
        _swing.Rotation = new Vector3(0, 0, -Mathf.Pi * (1 - o));

        // The leaves are sewn to the middle of the spine, not to the boards.
        var drawn = BookShape.Spine / 2 * o;
        _writtenLeaves.Position = new Vector3(drawn, 0, 0);
        foreach (var part in new[] { _secondPage, _secondBlock })
        {
            part.Position = new Vector3((BookShape.Spine / 2) - drawn, 0, 0);
        }

        var flat = 1 - Mathf.SmoothStep(0.25f, 1f, o);
        BookShape.Page((ArrayMesh)_firstPage.Mesh, left: true, BookShape.WrittenStack, flat);
        BookShape.Block((ArrayMesh)_firstBlock.Mesh, left: true, BookShape.WrittenStack, flat);
        BookShape.Page((ArrayMesh)_secondPage.Mesh, left: false, BookShape.EmptyStack, flat);
        BookShape.Block((ArrayMesh)_secondBlock.Mesh, left: false, BookShape.EmptyStack, flat);
    }

    private static MeshInstance3D Paper(Node3D parent, string name, bool edges = false)
    {
        var paper = new MeshInstance3D { Name = name, Mesh = new ArrayMesh(), MaterialOverride = Skin(edges) };
        parent.AddChild(paper);
        return paper;
    }

    private static ShaderMaterial Skin(bool edges = false, bool airy = false)
    {
        var skin = new ShaderMaterial { Shader = GD.Load<Shader>("res://art/shaders/book_paper.gdshader") };
        skin.SetShaderParameter("stock", GD.Load<Texture2D>("res://ui/textures/paper_doc_tile.png"));
        skin.SetShaderParameter("page", new Vector2(BookShape.PageWidth, BookShape.PageHeight));
        skin.SetShaderParameter("edges", edges);
        if (airy)
        {
            skin.SetShaderParameter("through", new Color(0.4f, 0.33f, 0.24f));
        }

        return skin;
    }

    private void Show(ShaderMaterial skin, PageFace face, bool first)
    {
        skin.SetShaderParameter(Written, face.Canvas is not null);
        skin.SetShaderParameter(Ink, face.Canvas?.GetTexture() ?? default(Variant));
        var right = face.First == _boundOnRight;

        // The paper is measured outwards from the binding, so a page that lies on the side it was written for reads straight.
        skin.SetShaderParameter(Side, (face.Canvas is null ? first == _boundOnRight : right) ? 1f : -1f);
    }

    /// <summary>One leaf in the air, with a face on each side.</summary>
    private sealed class Leaf
    {
        public Leaf(Node3D book, int index)
        {
            Node = new MeshInstance3D { Name = $"Leaf{index}", Mesh = Mesh, Visible = false };
            book.AddChild(Node);
        }

        public MeshInstance3D Node { get; }

        public ArrayMesh Mesh { get; } = new();

        public ShaderMaterial Before { get; } = Skin(airy: true);

        public ShaderMaterial After { get; } = Skin(airy: true);

        public float Turned { get; set; } = -1;
    }
}
