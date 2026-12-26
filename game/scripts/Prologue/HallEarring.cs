using Concessionaire.Core.Audio;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// Madame Nawal's earring, lying at the foot of the grand stair. A small glint is all that gives it away. The player
/// may look at it and pick it up with the interact key (<see cref="Interactable"/>), as anything in the
/// investigation; nobody is ever sent to it. <see cref="PrologueScene"/> says when it may be taken.
/// </summary>
public partial class HallEarring : Interactable
{
    /// <summary>On the bare floor between the end of the runner and the bottom step, where Yassin has a clear view of it.</summary>
    public static readonly Vector3 Spot = new(0.1f, 0, -10.6f);

    private const string GlintShader = "res://art/shaders/glint.gdshader";
    private const float RustleDb = -14f;

    private Node3D _model = null!;
    private MeshInstance3D _glint = null!;
    private ShaderMaterial _shine = null!;
    private StaticBody3D _reach = null!;

    /// <inheritdoc/>
    public override string VerbKey => "ui.interact.pick_up";

    public override void _Ready()
    {
        Name = "HallEarring";
        _model = GD.Load<PackedScene>(DiscoveryScene.EarringScene).Instantiate<Node3D>();
        AddChild(_model);
        _model.Transform = new Transform3D(new Basis(Vector3.Up, 0.7f) * new Basis(Vector3.Right, -Mathf.Pi / 2), new Vector3(0, 0.006f, 0));

        _shine = new ShaderMaterial { Shader = GD.Load<Shader>(GlintShader) };
        Still(UiTheme.ReducedMotion);
        _glint = new MeshInstance3D
        {
            Name = "Glint",
            Mesh = new QuadMesh { Size = new Vector2(0.05f, 0.05f), Material = _shine },
            Position = new Vector3(0, 0.02f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-0.3f, -0.3f, -0.3f), new Vector3(0.6f, 0.6f, 0.6f)),
        };
        AddChild(_glint);
        _reach = AddReach(new Aabb(new Vector3(-0.02f, 0, -0.02f), new Vector3(0.04f, 0.02f, 0.04f)), 0.11f);
    }

    /// <summary>Whether <paramref name="camera"/> has it in view.</summary>
    public bool IsSeenBy(Camera3D camera) => camera.IsPositionInFrustum(GlobalPosition);

    /// <summary>With reduced motion the glint glows steadily; without, it flashes.</summary>
    public void Still(bool still) => _shine.SetShaderParameter("steady", still);

    /// <summary>It can no longer be picked up: it stops glinting, and lies there until it goes.</summary>
    public void Fade()
    {
        _glint.Visible = false;
        _reach.CollisionLayer = 0;
    }

    /// <summary>Into her apron: it comes up out of the foot of the view, or is simply gone with reduced motion.</summary>
    public void Take(Camera3D camera)
    {
        Fade();
        PlayRustle(camera);
        if (UiTheme.ReducedMotion)
        {
            QueueFree();
            return;
        }

        Reparent(camera, keepGlobalTransform: true);
        var up = CreateTween().SetParallel();
        up.TweenProperty(this, "position", new Vector3(0.04f, -0.24f, -0.42f), 0.3).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        up.Chain().TweenProperty(this, "position", new Vector3(0.1f, -0.6f, -0.3f), 0.28).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        up.Chain().TweenCallback(Callable.From(QueueFree));
    }

    /// <summary>A soft rustle of cloth, by the paper swish of the menu, low and slow.</summary>
    private static void PlayRustle(Node at)
    {
        var rustle = new AudioStreamPlayer
        {
            Name = "Rustle",
            Stream = Wav.From(Synth.Swish(41, 0.45f, 0.26f)),
            VolumeDb = RustleDb,
            Bus = AudioMix.SfxBus,
        };
        at.AddChild(rustle);
        rustle.Finished += rustle.QueueFree;
        rustle.Play();
    }
}
