using System;
using Concessionaire.Core.Investigation;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// A studio portrait of one of the cast, rendered live from their character model in a world of
/// its own: head and shoulders under a warm key lamp, as a Cairo studio would have lit a sitter in
/// the 1940s, with a soft fill and a rim from behind against a dark backdrop, graded down toward a
/// toned print. The pose is the idle's, held still. <see cref="Texture"/> is the picture; the
/// studio renders only while <see cref="Active"/>.
/// </summary>
public partial class PortraitStudio : SubViewport
{
    /// <summary>Where the face is when the rig has no head bone to find: a standing adult's.</summary>
    private static readonly Vector3 FallbackHead = new(0, 1.62f, 0);

    private readonly string _npcId;
    private readonly Vector2I _size;
    private Camera3D _camera = null!;
    private Node3D? _model;
    private int _settleFrames;

    public PortraitStudio(string npcId, Vector2I size)
    {
        _npcId = npcId;
        _size = size;
        Size = size;
        Name = "Portrait_" + npcId;
    }

    public PortraitStudio()
        : this("gamal", new Vector2I(300, 380))
    {
    }

    /// <summary>The live picture.</summary>
    public ViewportTexture Texture => GetTexture();

    /// <summary>Renders while true; holds its last picture otherwise.</summary>
    public bool Active
    {
        get => RenderTargetUpdateMode != UpdateMode.Disabled;
        set
        {
            if (value)
            {
                Size = _size;
            }

            RenderTargetUpdateMode = value ? UpdateMode.Always : UpdateMode.Disabled;
        }
    }

    /// <summary>Lets go of the picture and its render buffers, about 14 MB a portrait, until the studio is next <see cref="Active"/>.</summary>
    public void Release()
    {
        Active = false;
        Size = new Vector2I(2, 2);
    }

    public override void _Ready()
    {
        OwnWorld3D = true;
        TransparentBg = false;
        Msaa3D = Viewport.Msaa.Msaa4X;
        RenderTargetUpdateMode = UpdateMode.Disabled;

        var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            // The studio's backdrop: lamp-black warmed a little, so the lit side of the face reads against it.
            BackgroundColor = new Color(0.13f, 0.09f, 0.07f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.55f, 0.42f, 0.33f),
            AmbientLightEnergy = 0.35f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = 0.92f,
            AdjustmentEnabled = true,
            AdjustmentSaturation = 0.62f,
            AdjustmentContrast = 1.12f,
            AdjustmentBrightness = 1.0f,
        };
        AddChild(new WorldEnvironment { Environment = environment });

        // The sitter faces -Z. A warm key high at their right, a dim fill at their left, a rim behind.
        AddChild(Light(new Vector3(1.4f, 2.6f, -1.6f), new Color(1.0f, 0.78f, 0.55f), 1.7f, shadows: true));
        AddChild(Light(new Vector3(-1.6f, 1.7f, -1.4f), new Color(0.95f, 0.8f, 0.65f), 0.35f, shadows: false));
        AddChild(Light(new Vector3(-0.9f, 2.2f, 1.8f), new Color(1.0f, 0.7f, 0.45f), 1.1f, shadows: false));

        _camera = new Camera3D { Current = true, Fov = 24f, Near = 0.05f, Far = 20f };
        AddChild(_camera);
        _model = LoadModel();
        if (_model is not null)
        {
            AddChild(_model);
        }

        Frame(FallbackHead);
        _settleFrames = 3;
    }

    public override void _Process(double delta)
    {
        // The rig takes its pose over the first frames; then the camera finds the head.
        if (_settleFrames <= 0)
        {
            return;
        }

        if (--_settleFrames == 0)
        {
            Frame(Head() ?? FallbackHead);
        }
    }

    private static DirectionalLight3D Light(Vector3 from, Color colour, float energy, bool shadows)
    {
        var light = new DirectionalLight3D { LightColor = colour, LightEnergy = energy, ShadowEnabled = shadows };
        light.LookAtFromPosition(from, new Vector3(0, 1.5f, 0), Vector3.Up);
        return light;
    }

    private void Frame(Vector3 head)
    {
        // A three-quarter view from a touch above the eyes, the face a little above the middle of the frame.
        var target = head + new Vector3(0, -0.06f, 0);
        var eye = target + new Vector3(0.32f, 0.04f, -1.18f);
        _camera.LookAtFromPosition(eye, target, Vector3.Up);
    }

    private Node3D? LoadModel()
    {
        try
        {
            if (ResourceLoader.Load<PackedScene>(InvestigationCast.ModelScene(_npcId)) is not { } scene)
            {
                return null;
            }

            var model = scene.Instantiate<Node3D>();
            model.Name = "Sitter";
            if (model.GetNodeOrNull<AnimationPlayer>("Model/AnimationPlayer") is { } player && player.HasAnimation("Idle_Stand"))
            {
                player.Autoplay = string.Empty;
                Callable.From(() =>
                {
                    // Held still, as for an exposure.
                    player.Play("Idle_Stand");
                    player.Seek(player.GetAnimation("Idle_Stand").Length * 0.3, update: true);
                    player.Pause();
                }).CallDeferred();
            }

            return model;
        }
        catch (ArgumentException exception)
        {
            GD.PushWarning($"[portrait] {_npcId}: {exception.Message}");
            return null;
        }
    }

    /// <summary>The head bone's place, if the rig has one.</summary>
    private Vector3? Head()
    {
        if (_model?.FindChild("Skeleton3D", recursive: true, owned: false) is not Skeleton3D skeleton)
        {
            return null;
        }

        for (var i = 0; i < skeleton.GetBoneCount(); i++)
        {
            if (skeleton.GetBoneName(i).Equals("head", StringComparison.OrdinalIgnoreCase)
                || skeleton.GetBoneName(i).EndsWith("_head", StringComparison.OrdinalIgnoreCase)
                || skeleton.GetBoneName(i).EndsWith(":head", StringComparison.OrdinalIgnoreCase))
            {
                return (skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(i)).Origin + new Vector3(0, 0.08f, 0);
            }
        }

        return null;
    }
}
