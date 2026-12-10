using System;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Player;

/// <summary>
/// First-person controller for Nadia, a waitress carrying a tray: WASD or the left stick to
/// walk at a careful carrying pace, the mouse or the right stick to look, with the player's
/// mouse sensitivity from Settings. The tray rides in front of the camera and sways gently
/// with her steps and turns. Esc releases the mouse; a click captures it again. She moves
/// only on the player's input: nothing in the game walks, steers or turns her.
/// <para>
/// Her first-person arms play FP_Idle and FP_Walk by her walking speed, lean into FP_Listen
/// while <see cref="Listening"/>, and fire FP_TrayWobble when she stops or turns sharply.
/// Only her own movement and hearing drive them.
/// </para>
/// <para>
/// The one exception, asked for by the user, is the prologue's stumble: <see cref="DropTray"/>
/// lets the discovery cut-scene take the tray and, for that moment only, the camera.
/// </para>
/// </summary>
public partial class NadiaController : CharacterBody3D
{
    /// <summary>
    /// Nadia's first-person arms with the serving tray. When this scene exists it replaces the
    /// placeholder tray; its root sits on the camera, as authored.
    /// </summary>
    public const string FirstPersonScene = "res://art/characters/nadia/nadia_fp.tscn";

    /// <summary>Collision layer of the prologue stair gate (layer 2), which blocks her until it opens.</summary>
    public const uint GateLayer = 1u << 1;

    private const float WalkSpeed = 1.9f;
    private const float Acceleration = 7f;
    private const float EyeHeight = 1.58f;
    private const float MouseRadiansPerPixel = 0.0022f;
    private const float StickRadiansPerSecond = 2.4f;
    private const float MaxPitch = 1.25f;
    private const float Gravity = 9.8f;
    private const float WobbleDeceleration = 2.2f;

    private Node3D _head = null!;
    private Camera3D _camera = null!;
    private Node3D _trayRig = null!;
    private Vector3 _trayRest;
    private Vector3 _trayRestRotation;
    private AnimationTree? _arms;
    private float _listen;
    private float _lastSpeed;
    private Vector2 _lookVelocity;
    private Vector2 _swayLook;
    private float _stepPhase;
    private float _pitch;
    private bool _trayDropped;

    /// <summary>When false she stands still and ignores input (cut-scenes, the end card).</summary>
    public bool InputEnabled { get; set; } = true;

    public Camera3D Camera => _camera;

    /// <summary>Whether she is listening in on a conversation; her arms settle into the listening pose.</summary>
    public bool Listening { get; set; }

    /// <summary>The tray she carries: the serving tray in her hands, or the placeholder salver.</summary>
    public Node3D Tray => _trayRig.FindChild("ServingTray", recursive: true, owned: false) as Node3D ?? _trayRig;

    public override void _Ready()
    {
        CollisionMask |= GateLayer;
        FloorMaxAngle = Mathf.DegToRad(50f);
        FloorSnapLength = 0.4f;

        AddChild(new CollisionShape3D
        {
            Name = "Body",
            Shape = new CapsuleShape3D { Radius = 0.28f, Height = 1.7f },
            Position = new Vector3(0, 0.85f, 0),
        });

        _head = new Node3D { Name = "Head", Position = new Vector3(0, EyeHeight, 0) };
        AddChild(_head);
        _camera = new Camera3D { Name = "Camera", Current = true, Fov = 72f, Near = 0.05f };
        _head.AddChild(_camera);

        _trayRig = LoadFirstPersonRig();
        _camera.AddChild(_trayRig);
        _trayRest = _trayRig.Position;
        _trayRestRotation = _trayRig.Rotation;
        _arms = _trayRig.GetNodeOrNull<AnimationTree>("AnimationTree");

        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public override void _ExitTree() => Input.MouseMode = Input.MouseModeEnum.Visible;

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!InputEnabled)
        {
            return;
        }

        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            var scale = MouseRadiansPerPixel * Sensitivity;
            Look(-motion.ScreenRelative.X * scale, -motion.ScreenRelative.Y * scale);
        }
        else if (@event.IsActionPressed("ui_cancel"))
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        else if (@event is InputEventMouseButton { Pressed: true } && Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        var dt = (float)delta;
        var wish = ReadMove();
        if (InputEnabled)
        {
            var stick = Input.GetVector("look_left", "look_right", "look_up", "look_down");
            if (stick != Vector2.Zero)
            {
                var speed = StickRadiansPerSecond * Sensitivity * dt;
                Look(-stick.X * speed, -stick.Y * speed);
            }
        }

        var velocity = Velocity;
        var horizontal = new Vector3(velocity.X, 0, velocity.Z).Lerp(wish * WalkSpeed, 1f - Mathf.Exp(-Acceleration * dt));
        velocity.X = horizontal.X;
        velocity.Z = horizontal.Z;
        velocity.Y = IsOnFloor() ? 0f : velocity.Y - Gravity * dt;
        Velocity = velocity;
        MoveAndSlide();

        Sway(dt, horizontal.Length() / WalkSpeed);
        Animate(dt, horizontal.Length());
    }

    /// <summary>
    /// Cut-scene only (the prologue's stumble): her arms jolt and she lets go of the tray. The
    /// tray is moved out of her hands into <paramref name="world"/>, where it was, for the scene
    /// to animate, and she stops swaying it. Returns the tray.
    /// </summary>
    public Node3D DropTray(Node world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var tray = Tray;
        if (tray == _trayRig)
        {
            _trayDropped = true;
        }

        tray.Reparent(world, keepGlobalTransform: true);
        if (_arms is not null)
        {
            _arms.Set("parameters/Wobble/request", (int)AnimationNodeOneShot.OneShotRequest.Fire);
        }

        return tray;
    }

    private static float Sensitivity => SettingsService.Instance.Current.MouseSensitivity;

    private static Node3D LoadFirstPersonRig()
    {
        if (ResourceLoader.Exists(FirstPersonScene))
        {
            return GD.Load<PackedScene>(FirstPersonScene).Instantiate<Node3D>();
        }

        return PlaceholderTray();
    }

    /// <summary>PLACEHOLDER tray (until Nadia's first-person scene lands): a brass salver with two glasses.</summary>
    private static Node3D PlaceholderTray()
    {
        var rig = new Node3D { Name = "PlaceholderTray", Position = new Vector3(0.2f, -0.36f, -0.55f), RotationDegrees = new Vector3(4, 0, 0) };
        var brass = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.47f, 0.22f), Metallic = 0.85f, Roughness = 0.32f };
        rig.AddChild(new MeshInstance3D
        {
            Name = "Salver",
            Mesh = new CylinderMesh { TopRadius = 0.2f, BottomRadius = 0.19f, Height = 0.014f, RadialSegments = 40 },
            MaterialOverride = brass,
        });
        var glass = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.85f, 0.9f, 0.92f, 0.35f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.05f,
        };
        foreach (var x in new[] { -0.07f, 0.06f })
        {
            rig.AddChild(new MeshInstance3D
            {
                Name = "Glass",
                Mesh = new CylinderMesh { TopRadius = 0.032f, BottomRadius = 0.026f, Height = 0.11f, RadialSegments = 20 },
                MaterialOverride = glass,
                Position = new Vector3(x, 0.062f, x * 0.4f),
            });
        }

        // A hand under the salver, so it reads as carried rather than floating.
        rig.AddChild(new MeshInstance3D
        {
            Name = "Hand",
            Mesh = new CapsuleMesh { Radius = 0.04f, Height = 0.3f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.38f, 0.28f), Roughness = 0.8f },
            Position = new Vector3(0.02f, -0.05f, 0.12f),
            RotationDegrees = new Vector3(70, 0, 0),
        });
        return rig;
    }

    private Vector3 ReadMove()
    {
        if (!InputEnabled)
        {
            return Vector3.Zero;
        }

        var input = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
        var basis = GlobalTransform.Basis;
        var wish = (basis.X * input.X) + (basis.Z * input.Y);
        wish.Y = 0;
        return wish.LengthSquared() > 1f ? wish.Normalized() : wish;
    }

    private void Look(float yaw, float pitch)
    {
        RotateY(yaw);
        _pitch = Mathf.Clamp(_pitch + pitch, -MaxPitch, MaxPitch);
        _head.Rotation = new Vector3(_pitch, 0, 0);
        _lookVelocity += new Vector2(yaw, pitch);
    }

    /// <summary>The tray lags a little behind turns and bobs with her steps.</summary>
    private void Sway(float dt, float walk)
    {
        if (_trayDropped)
        {
            return;
        }

        _stepPhase += dt * Mathf.Tau * 1.7f * walk;
        _swayLook = _swayLook.Lerp(_lookVelocity * 0.9f, 1f - Mathf.Exp(-10f * dt));
        _lookVelocity = Vector2.Zero;
        _swayLook = _swayLook.Clamp(new Vector2(-0.06f, -0.06f), new Vector2(0.06f, 0.06f));

        var bob = new Vector3(Mathf.Sin(_stepPhase) * 0.008f, -Mathf.Abs(Mathf.Cos(_stepPhase)) * 0.01f, 0) * walk;
        var target = _trayRest + bob + new Vector3(-_swayLook.X, -_swayLook.Y, 0) * 0.5f;
        _trayRig.Position = _trayRig.Position.Lerp(target, 1f - Mathf.Exp(-12f * dt));
        _trayRig.Rotation = _trayRestRotation + new Vector3(
            _swayLook.Y * 0.8f,
            _swayLook.X * 0.6f,
            (_swayLook.X * 1.2f) + (Mathf.Sin(_stepPhase * 0.5f) * 0.012f * walk));
    }

    /// <summary>Drives the first-person arms from her speed, her turning and her hearing.</summary>
    private void Animate(float dt, float speed)
    {
        if (_arms is null)
        {
            return;
        }

        _listen = Mathf.MoveToward(_listen, Listening ? 1f : 0f, dt * 2.5f);
        _arms.Set("parameters/Move/blend_position", speed);
        _arms.Set("parameters/Listen/blend_amount", _listen);
        var stopping = (_lastSpeed - speed) / Mathf.Max(dt, 1e-4f) > WobbleDeceleration && _lastSpeed > WalkSpeed * 0.5f;
        // The sway saturates on a sharp turn: the tray tips.
        var turning = Mathf.Abs(_swayLook.X) >= 0.057f && speed > 0.3f;
        if ((stopping || turning) && !(bool)_arms.Get("parameters/Wobble/active"))
        {
            _arms.Set("parameters/Wobble/request", (int)AnimationNodeOneShot.OneShotRequest.Fire);
        }

        _lastSpeed = speed;
    }
}
