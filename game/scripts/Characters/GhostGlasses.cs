using System;
using System.Collections.Generic;
using Concessionaire.Core.Animation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Characters;

/// <summary>
/// The ghost spectacles (<c>res://art/props/ghost_glasses/ghost_glasses.tscn</c>): browline frames hanging in the air
/// with nobody behind them. They face the node's own -Z, and the node marks the middle of the frame. Whoever uses them
/// moves the node; they float after it, and act through <see cref="Mood"/>, <see cref="Play"/>,
/// <see cref="LookAtPoint"/>, <see cref="VoiceLevel"/> and <see cref="Appear"/>, <see cref="Vanish"/>,
/// <see cref="FoldAway"/> and <see cref="Unfold"/>. Any of them may be called at any moment.
/// <list type="bullet">
/// <item>The acting is <see cref="GhostMotion"/>'s. It turns about an unseen neck behind and below the frame, so the
/// spectacles swing as if someone wore them.</item>
/// <item>The two glints on the lenses do the work of eyes; the lens shader places, widens and lids them.</item>
/// <item><see cref="Strength"/> is how much of a ghost it is. Up to <see cref="SpectralFrom"/> the frame is solid and
/// drawn with the world; beyond it the tortoiseshell turns see-through, the temples run out into nothing, and quick
/// movement leaves a second exposure behind.</item>
/// </list>
/// It is as small as real spectacles, so stage it close: its acting reads best at 0.6 to 1 m. Further off the glints
/// grow a little to stay readable, and past 2 m only its presence and its larger moves can be made out.
/// <see cref="Appear"/>, <see cref="Vanish"/> and <see cref="Snap"/> say whether it is there; the node's own
/// <c>Visible</c> is left to its owner, who may hide it at any time as with any node.
/// It has no body, collision or influence on the player, and throws no shadow. Reduced motion stills it (<see cref="UiTheme.ReducedMotion"/>),
/// and <see cref="UiTheme.SteadyInterface"/> holds its light steady.
/// </summary>
public partial class GhostGlasses : Node3D
{
    /// <summary>Above this strength the tortoiseshell is drawn see-through.</summary>
    public const float SpectralFrom = 0.3f;

    /// <summary>A move of the node longer than this in one frame is a placement, not a flight: nothing trails behind.</summary>
    public const float JumpDistance = 0.8f;

    private const int Echoes = 2;
    private const int History = 48;
    private const float MaxTrail = 0.3f;
    private const float RestingSlope = 12f;

    private static readonly StringName Ghost = "ghost";
    private static readonly StringName Here = "presence";
    private static readonly StringName Warmth = "warmth";
    private static readonly StringName Eyes = "eyes";
    private static readonly StringName Arrival = "arrival";
    private static readonly StringName Exposure = "exposure";
    private static readonly StringName GlintAt = "glint_at";
    private static readonly StringName GlintSize = "glint_size";
    private static readonly StringName GlintTilt = "glint_tilt";
    private static readonly StringName GlintEnergy = "glint_energy";
    private static readonly StringName UpperLid = "upper_lid";
    private static readonly StringName LowerLid = "lower_lid";
    private static readonly StringName Mist = "mist";
    private static readonly StringName Cut = "cut";

    // The glints at rest, in metres from the lens centre: low in the glass, as in the reference.
    private static readonly Vector2 GlintHome = new(0f, -0.0078f);
    private static readonly Vector2 GlintHalf = new(0.0062f, 0.0041f);

    private readonly List<ShaderMaterial> _materials = [];
    private readonly List<(MeshInstance3D Mesh, int Surface, ShaderMaterial Solid, ShaderMaterial Spectral)> _acetate = [];
    private readonly Moment[] _history = new Moment[History];
    private readonly Echo[] _echoes = new Echo[Echoes];
    private readonly List<GpuParticles3D> _wisps = [];

    private GhostMotion _motion = new(GD.RandRange(0, 100000));
    private Node3D _neck = null!;
    private Node3D _model = null!;
    private MeshInstance3D _templeLeft = null!;
    private MeshInstance3D _templeRight = null!;
    private ShaderMaterial _lensLeft = null!;
    private ShaderMaterial _lensRight = null!;
    private OmniLight3D _glow = null!;
    private Vector3 _neckRest;
    private Transform3D _templeLeftRest;
    private Transform3D _templeRightRest;
    private float _glintEnergy;
    private bool? _spectral;
    private (float Eyes, float Strength, float Body, float Warmth)? _sent;

    private double _now;
    private int _latest = -1;
    private Vector3 _trail;
    private Vector3 _lastAnchor;
    private Vector3? _lookPoint;
    private Node3D? _watched;
    private IMouthTrack? _track;
    private double _trackStart;
    private float _voice;
    private double _breathLasts = double.NegativeInfinity;
    private GhostGesture? _playing;
    private bool _wasGone;
    private bool _wasArrived = true;

    /// <summary>It is wholly here, after <see cref="Appear"/>.</summary>
    [Signal]
    public delegate void AppearedEventHandler();

    /// <summary>It is wholly gone, after <see cref="Vanish"/>.</summary>
    [Signal]
    public delegate void VanishedEventHandler();

    /// <summary>A gesture ran to its end (<see cref="GhostGesture"/> as a number).</summary>
    [Signal]
    public delegate void GestureFinishedEventHandler(int gesture);

    /// <summary>
    /// How much of a ghost it is: 0 is a solid pair of spectacles that happens to float, 1 is plainly a spectre.
    /// The default stays close to the first.
    /// </summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float Strength { get; set; } = 0.18f;

    /// <summary>Here from the start; otherwise it waits for <see cref="Appear"/>.</summary>
    [Export]
    public bool StartsPresent { get; set; } = true;

    /// <summary>How it holds itself until told otherwise.</summary>
    public GhostMood Mood
    {
        get => _motion.Mood;
        set => _motion.Mood = value;
    }

    /// <summary>
    /// How loudly it is speaking, 0 to 1, for a caller that has its own level to feed in every frame. Ignored while a
    /// line given to <see cref="SetSpeaking"/> is running.
    /// </summary>
    public float VoiceLevel
    {
        get => _voice;
        set => _voice = float.IsFinite(value) ? Mathf.Clamp(value, 0f, 1f) : 0f;
    }

    /// <summary>Speaking a line given to <see cref="SetSpeaking"/> now.</summary>
    public bool IsSpeaking => _track is not null;

    /// <summary>Here, or on its way.</summary>
    public bool IsPresent => _motion.Presence.Wanted;

    /// <summary>Wholly here.</summary>
    public bool HasArrived => _motion.Presence.Arrived;

    /// <summary>Wholly gone: nothing of it is drawn.</summary>
    public bool IsGone => _motion.Presence.Gone;

    /// <summary>Folded, or on its way.</summary>
    public bool IsFolded => _motion.Presence.Folded;

    /// <summary>The pose as last drawn, for captures and logs.</summary>
    public GhostPose Pose => _motion.Pose;

    public override void _Ready()
    {
        _neck = GetNode<Node3D>("Neck");
        _model = GetNode<Node3D>("Neck/Model");
        _glow = GetNode<OmniLight3D>("Neck/Glow");
        _neckRest = _neck.Position;
        var frame = _model.GetNode<MeshInstance3D>("Frame");
        _templeLeft = _model.GetNode<MeshInstance3D>("Temple_L");
        _templeRight = _model.GetNode<MeshInstance3D>("Temple_R");
        _templeLeftRest = _templeLeft.Transform;
        _templeRightRest = _templeRight.Transform;

        Prepare(frame, new Vector2(0f, 0.55f), new Vector3(0.13f, 0.31f, 0.02f));
        Prepare(_templeLeft, new Vector2(0.5f, 1f), new Vector3(0.62f, 0.10f, 0.45f));
        Prepare(_templeRight, new Vector2(0.5f, 1f), new Vector3(0.27f, 0.74f, 0.88f));
        _lensLeft = PrepareLens("Lens_L");
        _lensRight = PrepareLens("Lens_R");
        _glintEnergy = (float)_lensLeft.GetShaderParameter(GlintEnergy); // ghost_lens.tres holds it

        // Breath coming off the temples, where a strong ghost runs out.
        var wisps = GD.Load<PackedScene>("res://art/props/ghost_glasses/ghost_wisps.tscn");
        foreach (var temple in new[] { _templeLeft, _templeRight })
        {
            var breath = wisps.Instantiate<GpuParticles3D>();
            temple.AddChild(breath);
            _wisps.Add(breath);
        }

        for (var i = 0; i < Echoes; i++)
        {
            _echoes[i] = new Echo(this, frame, _templeLeft, _templeRight);
        }

        _motion.Presence.Snap(StartsPresent);
        _wasGone = !StartsPresent;
        _wasArrived = StartsPresent;
        _lastAnchor = GlobalPosition;
        Draw(_motion.Pose);
    }

    /// <summary>
    /// Starts the acting afresh from <paramref name="seed"/>, so that the same calls at the same times give the same
    /// movement; for captures.
    /// </summary>
    public void Reseed(int seed)
    {
        _motion = new GhostMotion(seed, _motion.Presence.Wanted);
        _now = 0;
        _breathLasts = double.NegativeInfinity;
        _latest = -1;
        _playing = null;
    }

    /// <summary>Plays a gesture once, over the mood. One already playing gives way to it.</summary>
    public void Play(GhostGesture gesture)
    {
        _motion.Play(gesture);
        _playing = gesture;
    }

    /// <summary>Turns to a point in the world and stays on it.</summary>
    public void LookAtPoint(Vector3 point)
    {
        _watched = null;
        _lookPoint = point;
    }

    /// <summary>Keeps its eyes on something that moves (the camera, a character's head) until told otherwise.</summary>
    public void Watch(Node3D target)
    {
        _watched = target;
        _lookPoint = null;
    }

    /// <summary>Faces the way the node does again.</summary>
    public void LookAhead()
    {
        _watched = null;
        _lookPoint = null;
        _motion.Look(0f, 0f);
    }

    /// <summary>
    /// Speaks a line from its mouth track, made from the text or from recorded audio; the same call as
    /// <see cref="CharacterActor.SetSpeaking"/>. Only the loudness is used: there is no mouth.
    /// <paramref name="elapsed"/> is how far into the line it already is.
    /// </summary>
    public void SetSpeaking(bool speaking, IMouthTrack? track, double elapsed = 0)
    {
        _track = speaking && track is not null && track.Seconds > Math.Max(0, elapsed) ? track : null;
        _trackStart = _now - Math.Max(0, elapsed);
    }

    /// <summary>Comes out of the air: glints first, then the wire, then the tortoiseshell. <see cref="Appeared"/> follows.</summary>
    public void Appear() => _motion.Presence.Appear();

    /// <summary>Goes the same way back, the glints last. <see cref="Vanished"/> follows.</summary>
    public void Vanish() => _motion.Presence.Vanish();

    /// <summary>Here, or gone, at once.</summary>
    public void Snap(bool present) => _motion.Presence.Snap(present);

    /// <summary>Shuts its temples and its glints and hangs there asleep.</summary>
    public void FoldAway() => _motion.Presence.Fold();

    /// <summary>Opens again.</summary>
    public void Unfold() => _motion.Presence.Unfold();

    public override void _Process(double delta) => Advance(delta);

    /// <summary>Moves on by <paramref name="delta"/> seconds. The game does this every frame; a capture may do it by hand.</summary>
    public void Advance(double delta)
    {
        _now += delta;
        _motion.Calm = UiTheme.ReducedMotion;
        if (_track is { } track)
        {
            var t = _now - _trackStart;
            _motion.Voice = track.At(t).Open;
            _track = t < track.Seconds ? track : null;
        }
        else
        {
            _motion.Voice = _voice;
        }

        Look();
        Follow((float)delta);
        var pose = _motion.Advance(delta);
        Draw(pose);
        Expose();
        Announce();
    }

    private void Look()
    {
        if (_watched is not null)
        {
            if (IsInstanceValid(_watched) && _watched.IsInsideTree())
            {
                _lookPoint = _watched.GlobalPosition;
            }
            else
            {
                _watched = null;
            }
        }

        if (_lookPoint is { } point)
        {
            var to = GlobalTransform.AffineInverse() * point;
            var flat = new Vector2(to.X, to.Z).Length();
            if (flat > 0.02f)
            {
                _motion.Look(Mathf.RadToDeg(Mathf.Atan2(-to.X, -to.Z)), Mathf.RadToDeg(Mathf.Atan2(to.Y, flat)));
            }
        }
    }

    /// <summary>The frame floats after the node rather than riding on it, and catches up smoothly.</summary>
    private void Follow(float delta)
    {
        var anchor = GlobalPosition;
        var moved = anchor - _lastAnchor;
        _lastAnchor = anchor;
        if (moved.Length() > JumpDistance)
        {
            _trail = Vector3.Zero;
            _latest = -1;
            return;
        }

        _trail = ((_trail - moved) * Mathf.Exp(-delta * (UiTheme.ReducedMotion ? 14f : 5.5f))).LimitLength(MaxTrail);
    }

    private void Draw(GhostPose pose)
    {
        var presence = _motion.Presence;
        _neck.Visible = !presence.Gone;
        if (presence.Gone)
        {
            return;
        }

        var strength = Mathf.Clamp(Strength, 0f, 1f);
        var trail = GlobalBasis.Orthonormalized().Inverse() * _trail;
        var turn = new Basis(Vector3.Up, Mathf.DegToRad(pose.Yaw))
            * new Basis(Vector3.Right, Mathf.DegToRad(pose.Pitch))
            * new Basis(Vector3.Back, -Mathf.DegToRad(pose.Roll));
        _neck.Transform = new Transform3D(turn, _neckRest + trail + new Vector3(-pose.X, pose.Y, -pose.Z));
        _templeLeft.Transform = _templeLeftRest.RotatedLocal(Vector3.Up, Mathf.DegToRad(pose.TempleLeft));
        _templeRight.Transform = _templeRightRest.RotatedLocal(Vector3.Up, -Mathf.DegToRad(pose.TempleRight));

        Dress(strength > SpectralFrom);
        var warmth = UiTheme.SteadyInterface ? 0f : pose.Warmth;
        // Shut, it still smoulders a little: folded in a dark room it is asleep, not gone.
        var open = 1f - (0.6f * Mathf.Clamp(pose.UpperLid + pose.LowerLid, 0f, 1f));
        var eyes = presence.Glints * (UiTheme.SteadyInterface ? 1f : open * (1f + (0.4f * pose.Widen)));
        var values = (eyes, strength, presence.Body, warmth);
        if (_sent != values)
        {
            _sent = values;
            foreach (var material in _materials)
            {
                material.SetShaderParameter(Eyes, eyes);
                material.SetShaderParameter(Ghost, strength);
                material.SetShaderParameter(Here, presence.Body);
                material.SetShaderParameter(Warmth, warmth);
            }
        }

        Glint(_lensLeft, pose, 1f, warmth);
        Glint(_lensRight, pose, -1f, warmth);

        var breathing = Mathf.SmoothStep(SpectralFrom, 0.9f, strength) * presence.Body;
        if (breathing > 0.05f)
        {
            _breathLasts = _now + _wisps[0].Lifetime;
        }

        foreach (var breath in _wisps)
        {
            breath.Visible = _now < _breathLasts;
            breath.Emitting = breathing > 0.05f;
            breath.AmountRatio = 0.4f + (0.6f * breathing); // few puffs would read as blots, so they thin out instead
            breath.Transparency = 0.7f * (1f - breathing);
        }

        var light = presence.Body * ((0.05f * strength) + (0.22f * strength * strength) + (warmth * strength * 0.15f));
        // Near a solid pair nothing is lit: the glints are bright enough alone. A lamp costs the same however dim.
        _glow.Visible = strength > SpectralFrom && light > 0.02f;
        _glow.LightEnergy = light;
    }

    private void Glint(ShaderMaterial lens, GhostPose pose, float side, float warmth)
    {
        var at = GlintHome + new Vector2(pose.GlanceX * 0.0100f, pose.GlanceY * (pose.GlanceY > 0 ? 0.0175f : 0.0055f));
        lens.SetShaderParameter(GlintAt, at);
        lens.SetShaderParameter(GlintSize, new Vector2(GlintHalf.X * (1f + (0.6f * pose.Widen)), GlintHalf.Y * (1f + (1.5f * pose.Widen))));
        lens.SetShaderParameter(GlintTilt, -side * Mathf.DegToRad(RestingSlope + pose.Slant));
        lens.SetShaderParameter(GlintEnergy, _glintEnergy * _motion.Presence.Glints * (1f + (0.35f * warmth)));
        lens.SetShaderParameter(UpperLid, pose.UpperLid);
        lens.SetShaderParameter(LowerLid, pose.LowerLid);
        lens.SetShaderParameter(Mist, pose.Mist);
    }

    /// <summary>Swaps the tortoiseshell between its solid and its see-through material; at the change both look alike.</summary>
    private void Dress(bool spectral)
    {
        if (_spectral == spectral)
        {
            return;
        }

        _spectral = spectral;
        foreach (var (mesh, surface, solid, ghostly) in _acetate)
        {
            mesh.SetSurfaceOverrideMaterial(surface, spectral ? ghostly : solid);
        }
    }

    /// <summary>The second exposures: where the frame was a moment ago, as bright as it has moved since.</summary>
    private void Expose()
    {
        var film = Mathf.SmoothStep(SpectralFrom, 0.9f, Mathf.Clamp(Strength, 0f, 1f)) * _motion.Presence.Body;
        if (film <= 0 || UiTheme.ReducedMotion || !IsVisibleInTree())
        {
            foreach (var echo in _echoes)
            {
                echo.Hide();
            }

            _latest = -1;
            return;
        }

        if (_latest < 0)
        {
            for (var i = 0; i < History; i++)
            {
                _history[i] = Capture();
            }
        }

        _latest = (_latest + 1) % History;
        _history[_latest] = Capture();
        for (var i = 0; i < Echoes; i++)
        {
            var then = Recall(_now - (0.05 * (i + 1)));
            var span = new Vector3(0.07f, 0f, 0f);
            var gone = (then.Model * span).DistanceTo(_model.GlobalTransform * span) + (then.Model * -span).DistanceTo(_model.GlobalTransform * -span);
            _echoes[i].Show(then, film * Mathf.SmoothStep(0.006f, 0.05f, gone) * (i == 0 ? 1f : 0.55f));
        }
    }

    private Moment Capture() => new(_now, _model.GlobalTransform, _templeLeft.Transform, _templeRight.Transform);

    private Moment Recall(double when)
    {
        for (var back = 0; back < History; back++)
        {
            var moment = _history[(_latest - back + History) % History];
            if (moment.Time <= when)
            {
                return moment;
            }
        }

        return _history[(_latest + 1) % History];
    }

    private void Announce()
    {
        if (_playing is { } gesture && _motion.Gesture is null)
        {
            _playing = null;
            EmitSignal(SignalName.GestureFinished, (int)gesture);
        }

        var presence = _motion.Presence;
        if (presence.Arrived && !_wasArrived)
        {
            EmitSignal(SignalName.Appeared);
        }

        if (presence.Gone && !_wasGone)
        {
            EmitSignal(SignalName.Vanished);
        }

        _wasArrived = presence.Arrived;
        _wasGone = presence.Gone;
    }

    // ---------------------------------------------------------------- materials

    /// <summary>Gives a mesh its own copies of the shared materials, and the tortoiseshell its see-through twin.</summary>
    private void Prepare(MeshInstance3D mesh, Vector2 arrival, Vector3 cut)
    {
        var spectral = GD.Load<Shader>("res://art/shaders/ghost_acetate_spectral.gdshader");
        mesh.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
        mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        for (var s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
        {
            if (mesh.Mesh.SurfaceGetMaterial(s) is not ShaderMaterial shared)
            {
                GD.PushWarning($"[ghost glasses] {mesh.Name}: surface {s} has no shader material.");
                continue;
            }

            var own = Own(shared, arrival, cut);
            mesh.SetSurfaceOverrideMaterial(s, own);
            if (shared.Shader.ResourcePath.EndsWith("ghost_acetate.gdshader", StringComparison.Ordinal))
            {
                var twin = Own(shared, arrival, cut);
                twin.Shader = spectral;
                _acetate.Add((mesh, s, own, twin));
            }
        }
    }

    private ShaderMaterial Own(ShaderMaterial shared, Vector2 arrival, Vector3 cut)
    {
        var own = (ShaderMaterial)shared.Duplicate();
        own.SetShaderParameter(Arrival, arrival);
        own.SetShaderParameter(Cut, cut);
        _materials.Add(own);
        return own;
    }

    private ShaderMaterial PrepareLens(string name)
    {
        var mesh = _model.GetNode<MeshInstance3D>(name);
        mesh.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
        mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        // Drawn just after the see-through frame around it, whichever way the pair is turned.
        mesh.SortingOffset = 0.04f;
        var own = (ShaderMaterial)mesh.Mesh.SurfaceGetMaterial(0).Duplicate();
        mesh.SetSurfaceOverrideMaterial(0, own);
        _materials.Add(own);
        return own;
    }

    /// <summary>Where the frame and its temples were at one time.</summary>
    private readonly record struct Moment(double Time, Transform3D Model, Transform3D Left, Transform3D Right);

    /// <summary>One second exposure: the same meshes again, in one additive material, wherever they were.</summary>
    private sealed class Echo
    {
        private readonly Node3D _root;
        private readonly Node3D _left;
        private readonly Node3D _right;
        private readonly ShaderMaterial _material;

        public Echo(Node3D owner, MeshInstance3D frame, MeshInstance3D left, MeshInstance3D right)
        {
            _material = (ShaderMaterial)GD.Load<ShaderMaterial>("res://art/props/ghost_glasses/ghost_afterimage.tres").Duplicate();
            _root = new Node3D { Name = "Echo", TopLevel = true, Visible = false };
            _root.AddChild(Copy(frame));
            _left = Copy(left);
            _right = Copy(right);
            _root.AddChild(_left);
            _root.AddChild(_right);
            owner.AddChild(_root);
        }

        public void Hide() => _root.Visible = false;

        public void Show(Moment then, float exposure)
        {
            _root.Visible = exposure > 0.01f;
            if (_root.Visible)
            {
                _root.GlobalTransform = then.Model;
                _left.Transform = then.Left;
                _right.Transform = then.Right;
                _material.SetShaderParameter(Exposure, exposure);
                _material.SetShaderParameter(Ghost, 1f);
            }
        }

        private MeshInstance3D Copy(MeshInstance3D mesh) => new()
        {
            Mesh = mesh.Mesh,
            Transform = mesh.Transform,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
        };
    }
}
