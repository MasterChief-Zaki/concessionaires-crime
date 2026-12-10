using System.Globalization;
using Godot;

namespace Concessionaire.Game.Dev;

/// <summary>
/// Dev-only first-person walker for the villa: WASD, mouse look, Shift to run, Esc to free
/// the mouse. Placeholder until the real player controller exists.
/// <para>
/// Command-line user arguments: <c>--spawn=MarkerName</c> starts at a named marker
/// (e.g. <c>PlayerStart_prologue</c>); <c>--view=x,y,z,yaw,pitch</c> freezes the camera at villa
/// coordinates (x east, y north, z up; yaw 0 looks north, 90 west) for captures;
/// <c>--gate=open</c> removes the prologue stair gate.
/// </para>
/// </summary>
public partial class WalkthroughController : CharacterBody3D
{
    private const float LookSensitivity = 0.0025f;

    private Camera3D _camera = null!;
    private bool _frozen;

    /// <summary>Walking speed in metres per second.</summary>
    [Export]
    public float WalkSpeed { get; set; } = 1.6f;

    /// <summary>Speed while Shift is held.</summary>
    [Export]
    public float RunSpeed { get; set; } = 3.6f;

    public override void _Ready()
    {
        _camera = GetNode<Camera3D>("Camera");
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--spawn=", System.StringComparison.Ordinal))
            {
                Callable.From(() => SpawnAt(arg[8..])).CallDeferred();
            }
            else if (arg.StartsWith("--view=", System.StringComparison.Ordinal))
            {
                Freeze(arg[7..]);
            }
            else if (arg == "--gate=open")
            {
                Callable.From(() => GetTree().Root.FindChild("PrologueStairGate", true, false)?.QueueFree()).CallDeferred();
            }
        }

        if (!_frozen && System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--fps") < 0)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            RotateY(-motion.Relative.X * LookSensitivity);
            var pitch = Mathf.Clamp(_camera.Rotation.X - motion.Relative.Y * LookSensitivity, -1.45f, 1.45f);
            _camera.Rotation = new Vector3(pitch, 0f, 0f);
        }
        else if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        else if (@event is InputEventMouseButton { Pressed: true })
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_frozen)
        {
            return;
        }

        var input = new Vector2(
            (Input.IsPhysicalKeyPressed(Key.D) ? 1f : 0f) - (Input.IsPhysicalKeyPressed(Key.A) ? 1f : 0f),
            (Input.IsPhysicalKeyPressed(Key.S) ? 1f : 0f) - (Input.IsPhysicalKeyPressed(Key.W) ? 1f : 0f));
        Move(input, Input.IsPhysicalKeyPressed(Key.Shift), (float)delta);
    }

    /// <summary>Moves with a local input vector (x right, y back); used by the walk and the tour.</summary>
    public void Move(Vector2 input, bool run, float delta)
    {
        var wish = Transform.Basis * new Vector3(input.X, 0f, input.Y);
        wish.Y = 0f;
        var speed = run ? RunSpeed : WalkSpeed;
        var velocity = Velocity;
        var target = wish.LimitLength(1f) * speed;
        velocity.X = Mathf.MoveToward(velocity.X, target.X, 20f * delta);
        velocity.Z = Mathf.MoveToward(velocity.Z, target.Z, 20f * delta);
        velocity.Y = IsOnFloor() ? 0f : velocity.Y - 9.8f * delta;
        Velocity = velocity;
        MoveAndSlide();
    }

    private void SpawnAt(string marker)
    {
        if (GetTree().Root.FindChild(marker, true, false) is Node3D node)
        {
            GlobalPosition = node.GlobalPosition with { Y = node.GlobalPosition.Y + 0.05f };
            var forward = -node.GlobalBasis.Z;
            Rotation = new Vector3(0f, Mathf.Atan2(-forward.X, -forward.Z), 0f);
        }
    }

    private void Freeze(string spec)
    {
        var v = System.Array.ConvertAll(spec.Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));
        if (v.Length < 5)
        {
            return;
        }

        _frozen = true;
        GetNode<CollisionShape3D>("Shape").Disabled = true;
        GlobalPosition = new Vector3(v[0], v[2] - _camera.Position.Y, -v[1]);
        Rotation = new Vector3(0f, Mathf.DegToRad(v[3]), 0f);
        _camera.Rotation = new Vector3(Mathf.DegToRad(v[4]), 0f, 0f);
    }
}
