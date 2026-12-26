using Concessionaire.Game.Audio;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Player;

/// <summary>
/// The first-person body the player walks in: WASD or the left stick to walk, the mouse or the
/// right stick to look, with the player's mouse sensitivity from Settings. Esc releases the
/// mouse; a click captures it again. It moves only on the player's input: nothing in the game
/// walks, steers or turns it. Subclasses add what is carried in front of the camera.
/// </summary>
public abstract partial class FirstPersonWalker : CharacterBody3D
{
    private const float Acceleration = 7f;
    private const float EyeHeight = 1.58f;
    private const float MouseRadiansPerPixel = 0.0022f;
    private const float StickRadiansPerSecond = 2.4f;
    private const float MaxPitch = 1.25f;
    private const float Gravity = 9.8f;

    private Node3D _head = null!;
    private Camera3D _camera = null!;
    private Footsteps _steps = null!;
    private float _pitch;

    /// <summary>When false it stands still and ignores input (cut-scenes, cards, panels).</summary>
    public bool InputEnabled { get; set; } = true;

    /// <summary>Walking outside in the rain, on wet ground.</summary>
    public bool Outdoors { get; init; }

    public Camera3D Camera => _camera;

    /// <summary>Its footsteps, counted from the ground it covers.</summary>
    public Footsteps Steps => _steps;

    /// <summary>The heading, in radians, as <see cref="PlaceAt"/> takes it.</summary>
    public float Yaw => Rotation.Y;

    /// <summary>How far the view looks up (positive) or down, in radians, as <see cref="PlaceAt"/> takes it.</summary>
    public float Pitch => _pitch;

    /// <summary>Walking speed in metres a second.</summary>
    protected abstract float WalkSpeed { get; }

    private static float Sensitivity => SettingsService.Instance.Current.MouseSensitivity;

    public override void _Ready()
    {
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
        _steps = new Footsteps(WalkSpeed) { Outdoors = Outdoors };
        AddChild(_steps);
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
        else if (@event is InputEventKey && @event.IsActionPressed("ui_cancel"))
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
        var from = GlobalPosition;
        MoveAndSlide();
        _steps.Walked(GlobalPosition - from, delta, IsOnFloor());

        Moved(dt, horizontal.Length());
    }

    /// <summary>
    /// Stands it at <paramref name="position"/>, upright, heading <paramref name="yaw"/> and looking
    /// <paramref name="pitch"/> up or down. For spawning, and for test tools; play never calls it.
    /// </summary>
    public void PlaceAt(Vector3 position, float yaw, float pitch = 0f)
    {
        GlobalPosition = position;
        Rotation = new Vector3(0, yaw, 0);
        Velocity = Vector3.Zero;
        _pitch = Mathf.Clamp(pitch, -MaxPitch, MaxPitch);
        if (_head is not null)
        {
            _head.Rotation = new Vector3(_pitch, 0, 0);
        }
    }

    /// <summary>After each physics step, with the walking speed it reached.</summary>
    protected virtual void Moved(float dt, float speed)
    {
    }

    /// <summary>After each turn of the view, by the yaw and pitch it turned.</summary>
    protected virtual void Looked(float yaw, float pitch)
    {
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
        Looked(yaw, pitch);
    }
}
