using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The examine close-up, the one camera move play makes besides the office-door cut-scene (the user's ruling).
/// When a prop is examined, a camera of its own takes over from the investigator's eyes and eases to frame the
/// prop large in the middle of the screen, in a three-quarter view from above (<see cref="CloseUpFraming"/>);
/// when the puzzle is put down it eases back to exactly where the eyes are and hands the view back. The
/// investigator's own camera, and so the body, its heading and anything a save records, is never touched.
/// <para>
/// While it is close: anything small that stands between the camera and the prop (a lamp's pole, a chair, a mesh
/// with no collision for the wall check to find) is moved onto a render layer the close-up camera does not draw,
/// the prop's own key light is put out (from this close it would burn the prop white), and a soft fill rides with
/// the camera instead. All of it is put back when the view is handed back.
/// </para>
/// </summary>
public partial class ExamineCloseUp : Node3D
{
    /// <summary>How long the camera takes to get there, and back.</summary>
    public const double EaseSeconds = 0.6;

    /// <summary>The share of the screen kept clear on every side, and how much of the screen the prop fills.</summary>
    public const float Margin = 0.1f;
    public const float Fill = 0.65f;

    /// <summary>
    /// The close-up's (vertical) field of view: narrower than the eyes', for less distortion up close, widened in steps
    /// only for a prop too large to frame from <see cref="MaxReach"/>.
    /// </summary>
    private const float CloseUpFov = 50f;
    private const float WidestFov = 80f;
    private const float FovStep = 5f;

    /// <summary>The furthest back the camera stands before it widens its view instead.</summary>
    private const float MaxReach = 3f;

    /// <summary>The render layer (20) things in the way are moved to: the close-up camera does not draw it, the eyes do.</summary>
    private const uint HiddenLayer = 1u << 19;

    /// <summary>The most points of the prop's meshes framed: enough for its silhouette.</summary>
    private const int MaxPoints = 4000;

    /// <summary>
    /// The fill that rides with the camera: faint, warm, with no shadows or highlights, up and to the left of the lens
    /// and well back from the prop, so it lifts the shadow side without flattening the room's own light.
    /// </summary>
    private const float FillEnergy = 0.26f;

    /// <summary>The same over a puzzle, whose own key light is out in the close-up; its marker may ask for more.</summary>
    private const float PuzzleFillEnergy = 0.6f;

    /// <summary>The close-up's exposure, against the room's.</summary>
    private const float CloseUpExposure = 0.8f;
    private static readonly Vector3 FillDirection = new Vector3(-0.6f, 0.5f, 0.6f).Normalized();

    /// <summary>How far short of a wall the camera keeps when no clear view was found and it must come in.</summary>
    private const float WallGap = 0.08f;

    /// <summary>How far round the prop, in degrees, the close-up may swing from the investigator's side, in the order tried.</summary>
    private static readonly float[] Swings = [0f, 20f, -20f, 40f, -40f, 60f, -60f, 90f, -90f, 135f, -135f, 180f];

    /// <summary>The three-quarter pitches tried at each swing: the one from the eyes first, then the limits.</summary>
    private static readonly float?[] Pitches = [null, CloseUpFraming.PitchDownMax, CloseUpFraming.PitchDownMin];

    private readonly List<(GeometryInstance3D Node, uint Layers)> _hidden = [];
    private Camera3D _camera = null!;
    private float _minDistance = CloseUpFraming.MinDistance;
    private OmniLight3D _fill = null!;
    private Light3D? _key;
    private Camera3D? _eyes;
    private Tween? _tween;

    /// <summary>True from the moment it starts framing until the view is handed back.</summary>
    public bool Active { get; private set; }

    /// <summary>True once the camera has arrived at the prop (and until it starts back).</summary>
    public bool Arrived { get; private set; }

    /// <summary>The close-up camera, current while <see cref="Active"/>.</summary>
    public Camera3D Camera => _camera;

    /// <summary>The corners of the framed prop's meshes' bounds, in the world: for test tools to check the framing.</summary>
    public IReadOnlyList<Vector3> FramedCorners { get; private set; } = [];

    /// <summary>The points of the framed prop's meshes the framing fits (its silhouette), in the world.</summary>
    public IReadOnlyList<Vector3> FramedPoints { get; private set; } = [];

    /// <summary>How many things in the way the close-up stopped drawing.</summary>
    public int HiddenCount => _hidden.Count;

    /// <summary>Raised when the camera arrives at the prop.</summary>
    public event Action? ArrivedAtProp;

    public override void _Ready()
    {
        Name = "ExamineCloseUp";
        // A little under the room's exposure: a lamp's highlight that is fine across a room clips on a prop this close.
        _camera = new Camera3D
        {
            Name = "CloseUpCamera",
            Current = false,
            Near = 0.02f,
            Attributes = new CameraAttributesPractical { ExposureMultiplier = CloseUpExposure },
        };
        _camera.CullMask &= ~HiddenLayer;
        AddChild(_camera);
        _fill = new OmniLight3D
        {
            Name = "Fill",
            Position = FillDirection,
            LightColor = new Color(1f, 0.9f, 0.78f),
            LightEnergy = FillEnergy,
            OmniAttenuation = 1.2f,
            ShadowEnabled = false,
            LightSpecular = 0f,
            Visible = false,
        };
        _camera.AddChild(_fill);
    }

    public override void _ExitTree() => RestoreWorld();

    /// <summary>
    /// Takes the view from <paramref name="eyes"/> and eases it to a close-up of <paramref name="prop"/>.
    /// <paramref name="exclude"/> are the bodies the wall check looks past (the prop's, the walker's). An object picked up
    /// to examine is <paramref name="turnable"/>: it is framed by the sphere it sweeps as it turns, so it stays in view
    /// however it is turned, and may come as near as <paramref name="minDistance"/>.
    /// </summary>
    public void Frame(
        Camera3D eyes, Node3D prop, Godot.Collections.Array<Rid> exclude, bool turnable = false, float minDistance = CloseUpFraming.MinDistance)
    {
        ArgumentNullException.ThrowIfNull(eyes);
        ArgumentNullException.ThrowIfNull(prop);
        _tween?.Kill();
        _eyes = eyes;
        Active = true;
        Arrived = false;

        RestoreWorld();
        var shown = prop switch
        {
            PuzzleProp { Model: { } model } => model,
            InspectableProp { Model: { } model } => model,
            _ => prop,
        };
        FramedCorners = Corners(shown);
        var points = Silhouette(shown);
        if (turnable)
        {
            points = Sphere(points);
            FramedCorners = points;
        }

        FramedPoints = points;
        _minDistance = minDistance;
        var viewport = GetViewport().GetVisibleRect().Size;
        var aspect = viewport.X / Mathf.Max(viewport.Y, 1f);
        // An object set into its furniture comes out into the investigator's hand. Approaching its
        // origin instead could put the camera inside the cabinet or behind a coat.
        var mounted = prop is InspectableProp { FixedPose: true };
        var (target, fov) = mounted
            ? (eyes.GlobalTransform, Mathf.Min(eyes.Fov, 60f))
            : BestView(eyes.GlobalPosition, points, aspect, exclude);
        if (!mounted)
        {
            HideInTheWay(target.Origin, prop);
        }

        if (prop.GetNodeOrNull<Light3D>("Key") is { Visible: true } key)
        {
            _key = key;
            key.Visible = false;
        }

        var reach = target.Origin.DistanceTo(Centre(points));
        _fill.Position = FillDirection * Mathf.Max(reach * 0.8f, 0.6f);
        _fill.OmniRange = Mathf.Max(reach * 4f, 2.5f);
        _fill.LightEnergy = prop is PuzzleProp puzzle ? puzzle.CloseUpFill ?? PuzzleFillEnergy : FillEnergy;
        _fill.Visible = !mounted;

        var start = eyes.GlobalTransform;
        var startFov = eyes.Fov;
        _camera.GlobalTransform = start;
        _camera.Fov = startFov;
        _camera.MakeCurrent();
        Move(start, startFov, target, fov, () =>
        {
            Arrived = true;
            ArrivedAtProp?.Invoke();
        });
    }

    /// <summary>
    /// Eases back to the investigator's eyes, then hands the view back to them and calls <paramref name="done"/>.
    /// With nothing framed it calls <paramref name="done"/> at once.
    /// </summary>
    public void Release(Action done)
    {
        ArgumentNullException.ThrowIfNull(done);
        Arrived = false;
        if (!Active || _eyes is not { } eyes || !IsInstanceValid(eyes))
        {
            RestoreWorld();
            Active = false;
            done();
            return;
        }

        _tween?.Kill();
        Move(_camera.GlobalTransform, _camera.Fov, eyes.GlobalTransform, eyes.Fov, () =>
        {
            eyes.MakeCurrent();
            RestoreWorld();
            Active = false;
            done();
        });
    }

    private static System.Numerics.Vector3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);

    private static Vector3 FromNumerics(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    private static Vector3 Centre(List<Vector3> points) => points.Aggregate(Vector3.Zero, (sum, c) => sum + c) / points.Count;

    /// <summary>Points on the sphere round <paramref name="points"/>' bounds: what an object sweeps as it is turned about its middle.</summary>
    private static List<Vector3> Sphere(List<Vector3> points)
    {
        var box = new Aabb(points[0], Vector3.Zero);
        foreach (var point in points)
        {
            box = box.Expand(point);
        }

        var centre = box.GetCenter();
        var radius = Mathf.Max(points.Max(p => p.DistanceTo(centre)), 0.005f);
        var sphere = new List<Vector3>();
        for (var i = 0; i < 6; i++)
        {
            var axis = new Vector3(i % 3 == 0 ? 1 : 0, i % 3 == 1 ? 1 : 0, i % 3 == 2 ? 1 : 0) * (i < 3 ? 1 : -1);
            sphere.Add(centre + (axis * radius));
        }

        foreach (var x in new[] { -1f, 1f })
        {
            foreach (var y in new[] { -1f, 1f })
            {
                foreach (var z in new[] { -1f, 1f })
                {
                    sphere.Add(centre + (new Vector3(x, y, z).Normalized() * radius));
                }
            }
        }

        return sphere;
    }

    /// <summary>
    /// Points on every visible mesh under <paramref name="root"/>, in the world: the corners of its triangles, thinned
    /// to <see cref="MaxPoints"/>, so the framing fits what shows rather than loose bounding boxes. A geometry that is
    /// not a mesh gives its bounds' corners.
    /// </summary>
    private static List<Vector3> Silhouette(Node3D root)
    {
        var meshes = new List<(GeometryInstance3D Node, Vector3[] Local)>();
        foreach (var node in root.FindChildren("*", "GeometryInstance3D", recursive: true, owned: false))
        {
            var geometry = (GeometryInstance3D)node;
            if (!geometry.IsVisibleInTree())
            {
                continue;
            }

            if (geometry is MeshInstance3D { Mesh: { } mesh })
            {
                meshes.Add((geometry, mesh.GetFaces()));
            }
            else
            {
                var box = geometry.GetAabb();
                meshes.Add((geometry, Enumerable.Range(0, 8).Select(box.GetEndpoint).ToArray()));
            }
        }

        var total = meshes.Sum(m => m.Local.Length);
        var stride = Math.Max(1, total / MaxPoints);
        var points = new List<Vector3>();
        foreach (var (node, local) in meshes)
        {
            for (var i = 0; i < local.Length; i += stride)
            {
                points.Add(node.GlobalTransform * local[i]);
            }
        }

        return points.Count > 0 ? points : Corners(root);
    }

    /// <summary>
    /// Stops the close-up camera drawing what stands in the cone from <paramref name="camera"/> to the prop: anything
    /// whose bounds the cone meets, but not the prop itself, what it rests on, or a room's shell around it. A wall in
    /// the way has collision and was already ruled out by <see cref="Clearance"/>, so what is left here is furniture
    /// or a mesh with no collision.
    /// </summary>
    private void HideInTheWay(Vector3 camera, Node3D prop)
    {
        var points = FramedPoints;
        var centre = Centre(points.ToList());
        var radius = points.Max(p => p.DistanceTo(centre));
        var bottom = points.Min(p => p.Y);
        var under = new Vector3(centre.X, bottom - 0.03f, centre.Z);
        var length = camera.DistanceTo(centre);
        var steps = Math.Max(2, (int)(length / 0.04f));
        var scene = GetTree().CurrentScene ?? GetParent();
        foreach (var node in scene.FindChildren("*", "GeometryInstance3D", recursive: true, owned: false))
        {
            var geometry = (GeometryInstance3D)node;
            if (!geometry.IsVisibleInTree() || prop.IsAncestorOf(geometry) || (geometry.Layers & ~HiddenLayer) == 0)
            {
                continue;
            }

            var box = geometry.GlobalTransform * geometry.GetAabb();
            if (box.Grow(0.01f).HasPoint(under) || box.HasPoint(centre))
            {
                continue;
            }

            for (var i = 0; i <= steps; i++)
            {
                var t = (float)i / steps;
                if (box.Grow(radius * t).HasPoint(camera.Lerp(centre, t)) && t < 1f - (0.5f * radius / Mathf.Max(length, 0.01f)))
                {
                    _hidden.Add((geometry, geometry.Layers));
                    geometry.Layers = HiddenLayer;
                    break;
                }
            }
        }

        if (_hidden.Count > 0)
        {
            GD.Print($"[investigation] close-up: {_hidden.Count} thing(s) in the way are not drawn: {string.Join(", ", _hidden.Take(6).Select(h => h.Node.Name))}");
        }
    }

    /// <summary>Puts back what the close-up hid or put out, and puts its fill out.</summary>
    private void RestoreWorld()
    {
        foreach (var (node, layers) in _hidden)
        {
            if (IsInstanceValid(node))
            {
                node.Layers = layers;
            }
        }

        _hidden.Clear();
        if (_key is { } key && IsInstanceValid(key))
        {
            key.Visible = true;
        }

        _key = null;
        if (_fill is not null)
        {
            _fill.Visible = false;
        }
    }

    /// <summary>The corners of every visible mesh's bounds under <paramref name="root"/>, in the world: its meshes, not its lights.</summary>
    private static List<Vector3> Corners(Node3D root)
    {
        var corners = new List<Vector3>();
        foreach (var node in root.FindChildren("*", "GeometryInstance3D", recursive: true, owned: false))
        {
            var geometry = (GeometryInstance3D)node;
            if (!geometry.IsVisibleInTree())
            {
                continue;
            }

            var box = geometry.GetAabb();
            for (var i = 0; i < 8; i++)
            {
                corners.Add(geometry.GlobalTransform * box.GetEndpoint(i));
            }
        }

        if (corners.Count == 0)
        {
            var box = new Aabb(root.GlobalPosition - new Vector3(0.15f, 0, 0.15f), new Vector3(0.3f, 0.3f, 0.3f));
            for (var i = 0; i < 8; i++)
            {
                corners.Add(box.GetEndpoint(i));
            }
        }

        return corners;
    }

    /// <summary>
    /// The close-up from the investigator's side of the prop or, when furniture or a wall stands in the way, from
    /// round to either side or at another three-quarter pitch: the first view with a clear line to the prop, however
    /// far back the framing needs. If none is clear, the one that keeps furthest back, brought in short of what is in
    /// the way.
    /// </summary>
    private (Transform3D View, float Fov) BestView(Vector3 eye, List<Vector3> corners, float aspect, Godot.Collections.Array<Rid> exclude)
    {
        var points = corners.Select(ToNumerics).ToList();
        var centre = Centre(corners);
        var screen = new ScreenRect(-1f, 1f, -1f, 1f);
        var limit = MaxReach;
        var best = (default(Transform3D), CloseUpFov);
        var bestClear = -1f;
        foreach (var degrees in Swings)
        {
            var around = centre + (eye - centre).Rotated(Vector3.Up, Mathf.DegToRad(degrees));
            foreach (var pitch in Pitches)
            {
                var forward = CloseUpFraming.ViewDirection(ToNumerics(around), ToNumerics(centre), pitch);
                var (shot, fov) = Within(points, forward, aspect, screen, centre, limit, _minDistance);
                var wanted = FromNumerics(shot.Position);
                var basis = Basis.LookingAt(FromNumerics(shot.Forward), Vector3.Up);
                var clear = Clearance(centre, wanted, exclude);
                if (clear >= 1f)
                {
                    return (new Transform3D(basis, wanted), fov);
                }

                if (clear > bestClear)
                {
                    bestClear = clear;
                    var reach = Mathf.Max((centre.DistanceTo(wanted) * clear) - WallGap, _minDistance);
                    best = (new Transform3D(basis, centre + ((wanted - centre).Normalized() * reach)), fov);
                }
            }
        }

        GD.PushWarning("[investigation] close-up: no clear view of the prop; the camera comes in short of what is in the way.");
        return best;
    }

    /// <summary>The framing along <paramref name="forward"/> at the narrowest field of view that keeps the camera within <paramref name="limit"/> of the prop.</summary>
    private static (CloseUpShot Shot, float Fov) Within(
        List<System.Numerics.Vector3> points, System.Numerics.Vector3 forward, float aspect, ScreenRect screen, Vector3 centre, float limit, float minDistance)
    {
        var fov = CloseUpFov;
        while (true)
        {
            var shot = CloseUpFraming.Fit(points, forward, fov, aspect, screen, Margin, Fill, minDistance);
            if (fov >= WidestFov || FromNumerics(shot.Position).DistanceTo(centre) <= limit)
            {
                return (shot, fov);
            }

            fov += FovStep;
        }
    }

    /// <summary>
    /// The share of the line from the prop's centre to <paramref name="wanted"/> that is clear of the house (walls,
    /// floors, ceilings, furniture), looking from both ends: 1 when nothing is in the way.
    /// </summary>
    private float Clearance(Vector3 centre, Vector3 wanted, Godot.Collections.Array<Rid> exclude)
    {
        var length = centre.DistanceTo(wanted);
        var nearest = length + WallGap;
        var space = GetWorld3D().DirectSpaceState;
        var beyond = wanted + ((wanted - centre).Normalized() * WallGap);
        foreach (var (from, to) in new[] { (centre, beyond), (beyond, centre) })
        {
            var query = PhysicsRayQueryParameters3D.Create(from, to, Interactable.WorldLayer);
            query.Exclude = exclude;
            query.HitBackFaces = true;
            var hit = space.IntersectRay(query);
            if (hit.Count > 0)
            {
                nearest = Mathf.Min(nearest, centre.DistanceTo(hit["position"].AsVector3()));
            }
        }

        return nearest >= length + WallGap ? 1f : nearest / Mathf.Max(length, 0.01f);
    }

    private void Move(Transform3D from, float fromFov, Transform3D to, float toFov, Action arrived)
    {
        if (UiTheme.ReducedMotion)
        {
            Place(from, fromFov, to, toFov, 1f);
            arrived();
            return;
        }

        _tween = CreateTween();
        _tween.TweenMethod(
            Callable.From<float>(t => Place(from, fromFov, to, toFov, t)), 0f, 1f, EaseSeconds)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _tween.TweenCallback(Callable.From(arrived));
    }

    private void Place(Transform3D from, float fromFov, Transform3D to, float toFov, float t)
    {
        // The last step lands exactly, so the hand-back is seamless.
        _camera.GlobalTransform = t >= 1f ? to : from.InterpolateWith(to, t);
        _camera.Fov = t >= 1f ? toFov : Mathf.Lerp(fromFov, toFov, t);
    }
}
