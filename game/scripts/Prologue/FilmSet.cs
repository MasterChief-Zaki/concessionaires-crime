using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Prologue;
using Concessionaire.Game.Player;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// What the opening film's camera sees, and the camera: the office as it is after midnight, with the three round
/// glasses where the investigator will find them, a silver tray in the dark, and last the tray in Nadia's own hands.
/// <see cref="Show"/> puts everything where it is at a moment of the film; it depends on nothing but that moment.
/// Nadia's camera is only ever read, never moved.
/// </summary>
public sealed partial class FilmSet : Node3D
{
    public const string OfficeScene = "res://levels/villa/rooms/office.tscn";

    private const string GlassDepth = "res://art/shaders/glass_depth.gdshader";

    /// <summary>Her own flute that the film comes out of: the nearest to her eyes, with nothing between.</summary>
    private const string FirstFlute = "Flute_4";

    // The same places as in the office the investigator walks into (office_aftermath.tscn).
    private static readonly Vector3 FirstGlass = new(-10.77f, 6.183f, -13.69f);
    private static readonly Vector3 SecondGlass = new(-9.45f, 5.405f, -12.95f);
    private static readonly Vector3 ThirdGlass = new(-9.35f, 5.402f, -11.15f);
    private const float DropsGlow = 0.7f;
    private const float DoorLight = 0.95f;
    private const float SecondYaw = 0.9f;
    private const float ThirdYaw = 2.6f;

    /// <summary>The way the third glass's bowl opens, and the drops left in it.</summary>
    private static readonly Vector3 Opening = new(MathF.Cos(ThirdYaw), 0, -MathF.Sin(ThirdYaw));
    private static readonly Vector3 Drops = ThirdGlass + (Opening * 0.049f) + new Vector3(0, 0.0045f, 0);

    /// <summary>Where the tray of two hangs in the dark: high above the house, clear of everything.</summary>
    private static readonly Vector3 TrayAt = new(-10f, 16f, -13f);

    /// <summary>What the silver and the glass mirror there and the camera does not see is on this layer.</summary>
    private const uint MirrorLayer = 1u << 18;

    /// <summary>The round glasses are on this one too, for lamps that shine on them and on nothing round them.</summary>
    private const uint GlassLayer = 1u << 16;

    /// <summary>Lamps behind the tray: across, up and away from it, and how big, in metres.</summary>
    private static readonly (float X, float Y, float Z, float Size)[] FarLamps =
    [
        (-1.55f, -0.62f, -3.0f, 0.034f), (-1.18f, -0.95f, -4.2f, 0.026f), (-0.98f, -0.40f, -3.9f, 0.022f), (-0.46f, -1.02f, -4.4f, 0.030f),
        (-0.10f, -0.55f, -3.4f, 0.024f), (0.32f, -0.88f, -4.4f, 0.028f), (0.78f, -0.30f, -3.2f, 0.026f), (0.92f, -0.98f, -4.6f, 0.034f),
        (1.30f, -0.66f, -3.4f, 0.034f), (1.72f, -0.36f, -4.4f, 0.026f), (-1.9f, -0.22f, -4.6f, 0.026f), (2.0f, -0.85f, -4.0f, 0.03f),
    ];

    /// <summary>What the office's lamps burn at after midnight, with only the desk lamp lit. The rain on the window is left as it is.</summary>
    private static readonly Dictionary<string, float> AfterMidnight = new(StringComparer.Ordinal)
    {
        ["Fan_bowl"] = 0.22f,
        ["Fill_office"] = 0.2f,
        ["Sconce_office_1"] = 0f,
        ["MapLight_nile"] = 0f,
        ["MapLight_canal"] = 0f,
        ["MapLight_delta"] = 0f,
    };

    private readonly NadiaController _nadia;
    private readonly CameraAttributesPractical _lens = new();
    private readonly Dictionary<FilmShot, List<Light3D>> _lamps = [];
    private readonly List<GeometryInstance3D> _hers = [];
    private ShaderMaterial _depth = null!;
    private Node3D _office = null!;
    private Node3D _tray = null!;
    private Node3D _farLamps = null!;
    private ShaderMaterial? _trayWine;
    private ShaderMaterial? _herWine;
    private ShaderMaterial? _lastWine;
    private readonly List<(Light3D Light, float Specular)> _overHer = [];
    private Light3D _byTheDoor = null!;
    private Node3D? _herFlute;

    public FilmSet(NadiaController nadia) => _nadia = nadia;

    public FilmSet()
        : this(null!)
    {
    }

    public Camera3D Camera { get; private set; } = null!;

    /// <summary>One framing: where the camera stands, what it looks at, how wide it sees, and where it is sharp.</summary>
    private readonly record struct Framing(Vector3 At, Vector3 Look, float Fov, Vector3 Sharp, float Blur)
    {
        public static Framing Between(Framing a, Framing b, float t) => new(
            a.At.Lerp(b.At, t),
            a.Look.Lerp(b.Look, t),
            Mathf.Lerp(a.Fov, b.Fov, t),
            a.Sharp.Lerp(b.Sharp, t),
            Mathf.Lerp(a.Blur, b.Blur, t));
    }

    private static readonly Framing DeskFrom = new(new(-10.425f, 6.236f, -13.37f), new(-10.735f, 6.250f, -13.725f), 26, FirstGlass + new Vector3(0, 0.1f, 0), 0.1f);
    private static readonly Framing DeskTo = new(new(-10.465f, 6.240f, -13.395f), new(-10.737f, 6.250f, -13.725f), 26, FirstGlass + new Vector3(0, 0.1f, 0), 0.1f);

    private static readonly Framing TrayFrom = new(TrayAt + new Vector3(0.07f, 0.225f, 0.60f), TrayAt + new Vector3(0, 0.098f, 0), 31, TrayAt + new Vector3(0, 0.1f, 0), 0.14f);
    private static readonly Framing TrayTo = new(TrayAt + new Vector3(-0.03f, 0.215f, 0.56f), TrayAt + new Vector3(0, 0.1f, 0), 31, TrayAt + new Vector3(0, 0.1f, 0), 0.14f);

    // Both lying glasses are seen from the side, foot, stem and bowl: from the front they are only a ring of petals.
    private static readonly Vector3 FloorStart = new(-8.72f, 5.525f, -12.92f);
    private static readonly Vector3 FloorBend = new(-8.86f, 5.49f, -12.15f);
    private static readonly Vector3 FloorEnd = new(-9.285f, 5.47f, -11.71f);
    private static readonly Vector3 FloorRest = new(-9.335f, 5.463f, -11.615f);

    /// <summary>The still picture of the third glass, with the second behind it.</summary>
    private static readonly Framing FloorStill = new(new(-9.48f, 5.475f, -10.65f), new(-9.39f, 5.45f, -11.27f), 30, ThirdGlass + new Vector3(0, 0.05f, 0), 0.05f);

    private static readonly Framing DropsClose = new(Drops + (Opening * 0.034f) + new Vector3(0, 0.02f, 0), Drops, 24, Drops, 0.06f);

    public override void _Ready()
    {
        Name = "FilmSet";
        _depth = new ShaderMaterial { Shader = GD.Load<Shader>(GlassDepth), RenderPriority = 100 };

        // Let go of at once, or it would stay in memory until the next garbage collection.
        using (var office = GD.Load<PackedScene>(OfficeScene))
        {
            _office = office.Instantiate<Node3D>();
        }

        AddChild(_office);
        foreach (var (name, energy) in AfterMidnight)
        {
            if (_office.FindChild(name, recursive: true, owned: false) is Light3D light)
            {
                light.LightEnergy = energy;
            }
        }

        var ware = new Glassware();
        Stand(ware.Coupe("FirstGlass", mouthful: true), FirstGlass, 0.35f, 0.5f);
        Stand(ware.LyingCoupe("SecondGlass"), SecondGlass, SecondYaw, 0.35f);
        _lastWine = Stand(new Glassware().LyingCoupe("ThirdGlass"), ThirdGlass, ThirdYaw, DropsGlow);

        _tray = GD.Load<PackedScene>(FallenTray.TrayScene).Instantiate<Node3D>();
        _tray.Name = "TrayOfTwo";
        AddChild(_tray);
        _tray.Position = TrayAt;

        // The places she carries them at, upstairs.
        var flutes = new Glassware().Serve(_tray, ("Flute_guest", new Vector2(0.065f, -0.035f)), ("Flute_host", new Vector2(-0.07f, 0.02f)));
        foreach (var flute in flutes)
        {
            Mark(flute);
        }

        _trayWine = WineOf(flutes[0]);
        _trayWine?.SetShaderParameter("glow", 0.22f);

        _herFlute = _nadia.Tray.FindChild(FirstFlute, recursive: true, owned: false) as Node3D;
        _herWine = _herFlute is null ? null : WineOf(_herFlute);

        // The desk lamp, turned low: seen out of focus it must stay amber, not burn out white.
        if (_office.FindChild("PropSlot_banker_lamp_01", recursive: true, owned: false)?.FindChild("Glow", recursive: true, owned: false) is MeshInstance3D shade)
        {
            shade.MaterialOverride = Glowing(new Color(1f, 0.6f, 0.22f), 1.1f);
        }

        // The hall's lamps, far below and out of focus behind the tray.
        _farLamps = new Node3D { Name = "FarLamps" };
        AddChild(_farLamps);
        _farLamps.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(16, 10), Material = Glowing(new Color(0.02f, 0.011f, 0.007f), 1) },
            Position = TrayAt + new Vector3(0, 0, -5),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        foreach (var (x, y, z, size) in FarLamps)
        {
            var ball = new SphereMesh { Radius = size, Height = size * 2, Material = Glowing(new Color(1f, 0.52f, 0.18f), 0.7f + (((size * 1000) % 7) * 0.24f)) };
            _farLamps.AddChild(new MeshInstance3D { Name = "FarLamp", Mesh = ball, Position = TrayAt + new Vector3(x, y, z), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }

        BuildMirror();
        var warm = new Color(1f, 0.74f, 0.44f);
        var cold = new Color(0.5f, 0.64f, 1f);
        Light(FilmShot.Desk, new(-11.05f, 6.75f, -14.35f), FirstGlass + new Vector3(0, 0.08f, 0), 18, 4f, warm, shadow: true);
        Light(FilmShot.Desk, new(-10.0f, 6.5f, -14.6f), FirstGlass + new Vector3(0, 0.08f, 0), 14, 1.4f, cold);
        Light(FilmShot.Tray, TrayAt + new Vector3(-0.6f, 0.55f, -0.75f), TrayAt + new Vector3(0, 0.07f, 0), 26, 3.6f, warm, shadow: true).LightSpecular = 0.22f;
        Light(FilmShot.Tray, TrayAt + new Vector3(0.8f, 0.6f, 0.1f), TrayAt + new Vector3(0, 0.07f, 0), 24, 0.9f, warm).LightSpecular = 0.12f;
        Light(FilmShot.Floor, new(-9.95f, 6.1f, -12.1f), SecondGlass, 36, 2.3f, warm, shadow: true);
        _byTheDoor = Light(FilmShot.Floor, new(-9.0f, 5.8f, -10.55f), ThirdGlass + new Vector3(0, 0.02f, 0), 42, DoorLight, warm, shadow: true);
        Light(FilmShot.Floor, new(-9.2f, 6.5f, -15.4f), new(-9.4f, 5.4f, -12.0f), 24, 0.65f, cold);

        // The bare boards between them, which it turns over.
        Light(FilmShot.Floor, new(-9.7f, 6.7f, -11.2f), new(-9.05f, 5.4f, -11.75f), 30, 1.5f, warm, shadow: true).LightSpecular = 0.15f;

        // Clear glass on a dark floor shows by its edges: lamps behind each, for the glass alone.
        foreach (var (at, glass, energy, colour) in new[]
        {
            (new Vector3(-10.05f, 5.95f, -12.75f), SecondGlass, 1.6f, warm),
            (new Vector3(-9.75f, 5.75f, -10.5f), ThirdGlass, 1.7f, warm),
            (new Vector3(-8.95f, 5.65f, -11.35f), ThirdGlass, 0.9f, cold),
        })
        {
            Light(FilmShot.Floor, at, glass + new Vector3(0, 0.05f, 0), 20, energy, colour).LightCullMask = GlassLayer;
        }

        Camera = new Camera3D { Name = "FilmCamera", Near = 0.004f, Attributes = _lens };
        Camera.CullMask &= ~MirrorLayer;
        AddChild(Camera);
        Camera.MakeCurrent();
        RoundLens(true);
    }

    public override void _ExitTree() => RoundLens(false);

    /// <summary>Lamps out of focus are round while the film runs; in the project's own setting they are six-sided. Nothing else in the prologue blurs.</summary>
    private static void RoundLens(bool on)
    {
        const string Lens = "rendering/camera/depth_of_field/depth_of_field_";
        RenderingServer.CameraAttributesSetDofBlurBokehShape(on
            ? RenderingServer.DofBokehShape.Circle
            : (RenderingServer.DofBokehShape)ProjectSettings.GetSetting(Lens + "bokeh_shape").AsInt32());
        RenderingServer.CameraAttributesSetDofBlurQuality(
            on ? RenderingServer.DofBlurQuality.High : (RenderingServer.DofBlurQuality)ProjectSettings.GetSetting(Lens + "bokeh_quality").AsInt32(),
            on || ProjectSettings.GetSetting(Lens + "use_jitter").AsBool());
    }

    /// <summary>Puts the picture where it is at <paramref name="at"/> seconds of <paramref name="cut"/>. Black is the desk, waiting.</summary>
    public void Show(FilmCut cut, double at)
    {
        ArgumentNullException.ThrowIfNull(cut);
        var part = cut.PartAt(at);
        var shot = part.Shot is FilmShot.Black ? FilmShot.Desk : at < cut.PartyShownFrom && part.Shot is FilmShot.Party ? FilmShot.Floor : part.Shot;
        var t = part.Shot is FilmShot.Black ? 0f : cut.Moves ? (float)part.Progress(at) : 0.5f;
        _office.Visible = shot is not (FilmShot.Party or FilmShot.Tray);
        _tray.Visible = _farLamps.Visible = shot is FilmShot.Tray;
        foreach (var (owner, lamps) in _lamps)
        {
            var lit = owner == shot || (owner is FilmShot.Floor && shot is FilmShot.Drops);
            lamps.ForEach(l => l.Visible = lit);
        }

        // The room darkens round the last drops as they take the light.
        var nearing = shot is FilmShot.Drops ? t * t : 0;
        _lastWine?.SetShaderParameter("glow", DropsGlow + (nearing * 1.6f));
        _byTheDoor.LightEnergy = DoorLight * (1 - (nearing * 0.65f));

        Tremble(shot is FilmShot.Tray && cut.Moves ? at - 4.4 : -1);
        switch (shot)
        {
            case FilmShot.Desk:
                Frame(Framing.Between(DeskFrom, DeskTo, t));
                break;
            case FilmShot.Tray:
                Frame(Framing.Between(TrayFrom, TrayTo, t));
                break;
            case FilmShot.Floor:
                Frame(cut.Moves ? AlongTheFloor(at - part.From, part.To - part.From) : FloorStill);
                break;
            case FilmShot.Drops:
                Frame(IntoTheDrops(t));
                break;
            default:
                Party(cut, at);
                break;
        }
    }

    /// <summary>The same slow drift as over the desk, along the floor: past the second glass, over the boards, and to rest at the third.</summary>
    private static Framing AlongTheFloor(double since, double length)
    {
        const double Arrives = 2.4, Leaves = 0.7, Turned = 1.95;
        var s = Smooth((float)(since / Arrives));
        if (since >= Arrives)
        {
            var on = (float)((since - Arrives) / (length - Arrives));
            return FloorFraming(FloorEnd.Lerp(FloorRest, on), 1);
        }

        // One bend, so it goes round the second glass.
        var at = FloorStart.Lerp(FloorBend, s).Lerp(FloorBend.Lerp(FloorEnd, s), s);
        return FloorFraming(at, Smooth((float)((since - Leaves) / (Turned - Leaves))));
    }

    /// <summary>The view along the floor, <paramref name="turn"/> of the way round from the second glass to the third: turned evenly, as a head turns.</summary>
    private static Framing FloorFraming(Vector3 at, float turn)
    {
        var middle = new Vector3(0, 0.045f, 0);
        var (second, third) = (SecondGlass + middle - at, ThirdGlass + middle - at);
        var look = at + (second.Normalized().Slerp(third.Normalized(), turn) * Mathf.Lerp(second.Length(), third.Length(), turn));
        return new Framing(at, look, 32, look, Mathf.Lerp(0.07f, 0.09f, turn));
    }

    /// <summary>The eye goes to the drops first; then the camera follows, slow at first, until there is nothing else.</summary>
    private static Framing IntoTheDrops(float t)
    {
        var from = FloorFraming(FloorRest, 1);
        var near = Framing.Between(from, DropsClose, Mathf.Pow(Mathf.Clamp(t * 1.12f, 0, 1), 1.9f));
        var look = from.Look.Lerp(DropsClose.Look, Smooth(t * 1.7f));
        return near with { Look = look, Sharp = look };
    }

    /// <summary>
    /// Out of the wine in one of her flutes, back and up to her eyes. The end is her camera, read again each frame, so
    /// hers can take over with nothing changing. In still pictures it is hers from the start.
    /// </summary>
    private void Party(FilmCut cut, double at)
    {
        var hers = _nadia.Camera.GlobalTransform;
        var part = cut.Part(FilmShot.Party);
        var t = cut.Moves ? (float)Math.Clamp((at - part.From) / (cut.RestsAt - part.From), 0, 1) : 1f;
        if (t >= 1 || _herFlute is null)
        {
            Camera.GlobalTransform = hers;
            Camera.Fov = _nadia.Camera.Fov;
            Camera.Near = _nadia.Camera.Near;
            _lens.DofBlurFarEnabled = _lens.DofBlurNearEnabled = false;

            // If her hands are out they come in while the picture rests, not at once: the light on them changes with it.
            LetGo(Mathf.Min(_nadia.HandsOut, 1 - Smooth((float)((at - cut.RestsAt) / (cut.Length - cut.RestsAt)))));
            return;
        }

        if (_hers.Count == 0)
        {
            // The way out of her glass is measured in metres.
            _nadia.HandsOut = 1;
            _hers.AddRange(Mark(_herFlute));
            FindLampsOverHer();
        }

        // Straight through the bowl, level, the way she faces.
        var forward = -hers.Basis.Z;
        var bowl = _herFlute.GlobalPosition + (_herFlute.GlobalBasis.Y.Normalized() * 0.132f);
        var from = bowl - (forward * 0.05f);
        var back = Eased(t);
        var turn = Eased(Mathf.Clamp(t * 1.04f, 0, 1));
        var first = new Transform3D(hers.Basis, from);
        Camera.GlobalTransform = new Transform3D(first.Basis.Slerp(hers.Basis, turn), from.Lerp(hers.Origin, back));
        Camera.Fov = Mathf.Lerp(30, _nadia.Camera.Fov, back);
        Camera.Near = 0.004f;

        // The lens opens up to the whole hall as it goes back.
        var distance = Camera.GlobalPosition.DistanceTo(bowl);
        var clear = Smooth(Mathf.InverseLerp(0.25f, 0.92f, t));
        Focus(distance + (clear * 3f), 0.12f + (clear * 12f), Mathf.Lerp(0.1f, 0f, clear));
        _herWine?.SetShaderParameter("glow", 0.55f * (1 - Smooth(t * 1.4f)));

        // From low down her silver tray would throw the lamp over her straight into the lens.
        foreach (var (light, specular) in _overHer)
        {
            light.LightSpecular = specular * Smooth(Mathf.InverseLerp(0.55f, 1f, t));
        }
    }

    private void Frame(Framing framing)
    {
        Camera.LookAtFromPosition(framing.At, framing.Look, Vector3.Up);
        Camera.Fov = framing.Fov;
        Camera.Near = 0.004f;
        var depth = (framing.Sharp - framing.At).Dot(-Camera.GlobalBasis.Z);
        Focus(depth, Mathf.Clamp(depth * 0.18f, 0.012f, 0.12f), framing.Blur);
    }

    /// <summary>Sharp at <paramref name="distance"/>, give or take <paramref name="give"/>, and soft on both sides.</summary>
    private void Focus(float distance, float give, float blur)
    {
        var on = blur > 0.001f;
        _lens.DofBlurFarEnabled = on;
        _lens.DofBlurNearEnabled = on && distance - give > 0.01f;
        _lens.DofBlurFarDistance = distance + give;
        _lens.DofBlurFarTransition = Mathf.Max(distance * 1.1f, 0.05f);
        _lens.DofBlurNearDistance = Mathf.Max(distance - give, 0.01f);
        _lens.DofBlurNearTransition = Mathf.Max(distance * 0.6f, 0.02f);
        _lens.DofBlurAmount = blur;
    }

    /// <summary>The tray as it is carried up a step: it dips a little, once, and the wine takes a moment to lie level.</summary>
    private void Tremble(double since)
    {
        var s = (float)since;
        var dip = s <= 0 ? 0 : -0.0035f * Mathf.Exp(-5f * s) * Mathf.Sin(s * 17f);
        var tip = s <= 0 ? 0 : 0.075f * Mathf.Exp(-2.6f * s) * Mathf.Sin(s * 23f);
        _tray.Position = TrayAt + new Vector3(0, dip, 0);
        _trayWine?.SetShaderParameter("slosh", tip);
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp(t, 0, 1);
        return t * t * (3 - (2 * t));
    }

    /// <summary>Slower still at both ends.</summary>
    private static float Eased(float t)
    {
        t = Mathf.Clamp(t, 0, 1);
        return t * t * t * ((t * ((6 * t) - 15)) + 10);
    }

    private ShaderMaterial? Stand(Node3D glass, Vector3 at, float yaw, float glow)
    {
        AddChild(glass);
        glass.Position = at;
        glass.Rotation = new Vector3(0, yaw, 0);
        foreach (var mesh in Mark(glass))
        {
            mesh.Layers |= GlassLayer;
        }

        var wine = WineOf(glass);
        wine?.SetShaderParameter("glow", glow);
        return wine;
    }

    /// <summary>The hall's lamps within reach of her tray.</summary>
    private void FindLampsOverHer()
    {
        const float Reach = 7;
        _overHer.AddRange(_nadia.GetParent().FindChildren("*", "OmniLight3D", recursive: true, owned: false).OfType<Light3D>()
            .Where(l => !IsAncestorOf(l) && l.GlobalPosition.DistanceTo(_nadia.Tray.GlobalPosition) < Reach)
            .Select(l => (l, l.LightSpecular)));
    }

    /// <summary>Lets the lens see how far away a glass is.</summary>
    private MeshInstance3D[] Mark(Node3D glass)
    {
        var meshes = glass.FindChildren("*", "MeshInstance3D", recursive: true, owned: false).OfType<MeshInstance3D>().ToArray();
        foreach (var mesh in meshes)
        {
            mesh.MaterialOverlay = _depth;
        }

        return meshes;
    }

    /// <summary>Leaves her own glasses as they were, with nothing of the film on them, and her hands no further out than told.</summary>
    public void LetGo(float handsOut = 0)
    {
        foreach (var mesh in _hers.Where(IsInstanceValid))
        {
            mesh.MaterialOverlay = null;
        }

        _hers.Clear();
        foreach (var (light, specular) in _overHer.Where(l => IsInstanceValid(l.Light)))
        {
            light.LightSpecular = specular;
        }

        _overHer.Clear();
        _herWine?.SetShaderParameter("glow", 0f);
        if (IsInstanceValid(_nadia))
        {
            _nadia.HandsOut = handsOut;
        }
    }

    private static ShaderMaterial? WineOf(Node3D glass) =>
        (glass.FindChild("Wine", recursive: true, owned: false) as MeshInstance3D)?.Mesh?.SurfaceGetMaterial(0) as ShaderMaterial;

    /// <summary>
    /// Silver in the dark is only what it mirrors. A long soft light over the tray and a lower one at its side are there
    /// for the tray and the glasses alone: they are caught once, before the film starts, and the camera does not see them.
    /// </summary>
    private void BuildMirror()
    {
        foreach (var (at, size, colour, energy) in new[]
        {
            (new Vector3(-0.35f, 1.0f, -0.9f), new Vector2(1.5f, 0.35f), new Color(1f, 0.8f, 0.56f), 1.7f),
            (new Vector3(1.1f, 0.45f, -0.1f), new Vector2(0.3f, 0.9f), new Color(1f, 0.72f, 0.42f), 1.4f),
            (new Vector3(-1.1f, 0.35f, 0.3f), new Vector2(0.18f, 0.8f), new Color(0.66f, 0.76f, 1f), 0.7f),
        })
        {
            var card = new MeshInstance3D
            {
                Name = "MirrorCard",
                Mesh = new QuadMesh { Size = size, Material = Glowing(colour, energy) },
                Layers = MirrorLayer,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            };
            AddChild(card);

            // A quad shows its +Z side: turned to the tray.
            card.LookAtFromPosition(TrayAt + at, TrayAt, Vector3.Up, useModelFront: true);
        }

        AddChild(new ReflectionProbe
        {
            Name = "Mirror",
            Position = TrayAt + new Vector3(0, 0.12f, 0),
            Size = new Vector3(4, 4, 4),
            Interior = true,
            UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
            CullMask = MirrorLayer,
            AmbientMode = ReflectionProbe.AmbientModeEnum.Color,
            AmbientColor = new Color(1f, 0.75f, 0.5f),
            AmbientColorEnergy = 0.05f,
            MaxDistance = 6,
        });
    }

    private static StandardMaterial3D Glowing(Color colour, float energy) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = new Color(colour.R * energy, colour.G * energy, colour.B * energy),
    };

    private SpotLight3D Light(FilmShot shot, Vector3 at, Vector3 to, float angle, float energy, Color colour, bool shadow = false)
    {
        var light = new SpotLight3D
        {
            Name = $"{shot}Light",
            LightColor = colour,
            LightEnergy = energy,
            SpotAngle = angle,
            SpotRange = at.DistanceTo(to) * 2.2f,
            ShadowEnabled = shadow,
            LightVolumetricFogEnergy = 0.3f,
        };
        AddChild(light);
        light.LookAtFromPosition(at, to, Mathf.Abs((to - at).Normalized().Y) > 0.98f ? Vector3.Right : Vector3.Up);
        if (!_lamps.TryGetValue(shot, out var lamps))
        {
            _lamps[shot] = lamps = [];
        }

        lamps.Add(light);
        return light;
    }
}
