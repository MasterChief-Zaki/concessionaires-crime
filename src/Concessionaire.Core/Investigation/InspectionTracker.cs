using System;
using System.Numerics;

namespace Concessionaire.Core.Investigation;

/// <summary>How each inspection action reads the player's input and when it counts as on target.</summary>
public static class InspectionRules
{
    /// <summary>Seconds a detail must be held on target before it is found.</summary>
    public const float DefaultHold = 0.6f;

    /// <summary>Degrees the object turns, or the lamp moves, per pixel the mouse is dragged.</summary>
    public const float DegreesPerPixel = 0.4f;

    /// <summary>Degrees per second at full stick (or with a key held).</summary>
    public const float DegreesPerSecond = 120f;

    /// <summary>Of a 0-to-1 (or -1-to-1) action, the share per pixel dragged and per second at full stick.</summary>
    public const float SharePerPixel = 0.004f;

    public const float SharePerSecond = 0.6f;

    /// <summary>How fast the reveal assist (a held key, for no fine motor input) brings the detail round: per second.</summary>
    public const float AssistDegreesPerSecond = 90f;

    public const float AssistSharePerSecond = 0.5f;

    /// <summary>The lamp's lowest and highest elevation, in degrees, so it never goes behind or under the object.</summary>
    public const float LampElevationMin = -80f;

    public const float LampElevationMax = 80f;

    /// <summary>Where the lamp starts: from the eye's side, above.</summary>
    public const float LampStartElevation = 40f;

    /// <summary>The default tolerance of an action, in its units: degrees, or a share.</summary>
    public static float DefaultTolerance(InspectionAction action) => action switch
    {
        InspectionAction.Rotate => 25f,
        InspectionAction.Light => 20f,
        InspectionAction.Mirror => 6f,
        InspectionAction.Unfold => 0.06f,
        _ => 0.08f,
    };

    /// <summary>How far beyond the tolerance the nearness cue falls to nothing, in the action's units.</summary>
    public static float Falloff(InspectionAction action) => action switch
    {
        InspectionAction.Rotate or InspectionAction.Light => 60f,
        InspectionAction.Mirror => 30f,
        InspectionAction.Unfold => 0.4f,
        _ => 0.5f,
    };

    /// <summary>Whether the action moves in degrees (rather than shares).</summary>
    public static bool InDegrees(InspectionAction action) => action is InspectionAction.Rotate or InspectionAction.Light or InspectionAction.Mirror;
}

/// <summary>
/// The pure state of one detail being looked for, with no engine in it. The game feeds it the player's input (a mouse
/// drag in pixels, a stick or keys in seconds at a strength) and the time passing, and reads back how the object should
/// stand, how near the detail is and when it is found.
/// <para>
/// Directions are in the view's frame: +X to the right of the screen, +Y up, +Z out of the screen towards the eye.
/// For <see cref="InspectionAction.Rotate"/>, <see cref="Orientation"/> is the turn applied, in that frame, on top of how
/// the object lay when it was picked up, and the detail is on target when its facing points at the eye. For
/// <see cref="InspectionAction.Light"/>, <see cref="Pose"/> is the lamp's azimuth and elevation in degrees (0, 0 is the
/// eye's side), and the detail is on target when the light comes from its <c>lightFrom</c>. For the others,
/// <see cref="Pose"/>.X is the mirror's tilt in degrees, the paper's opening from 0 to 1, or (with .Y) the second item's
/// offset from -1 to 1.
/// </para>
/// A detail is found once held on target for its <see cref="InspectionDetail.Hold"/>; moving off target starts the hold
/// again. The reveal assist (<see cref="Assist"/>) moves it towards the target by itself, for a player who cannot make
/// the fine movement.
/// </summary>
public sealed class InspectionTracker
{
    private readonly Vector3 _target;
    private readonly Vector2 _lampAim;
    private float _held;

    /// <param name="detail">The detail looked for.</param>
    /// <param name="targetInView">
    /// For Rotate, the detail's facing; for Light, the direction the light must come from: each in the view's frame as
    /// the object lies when picked up (the game turns the model's own direction into the view's). Ignored otherwise.
    /// </param>
    /// <param name="found">The detail was found before: it starts found, at its target.</param>
    public InspectionTracker(InspectionDetail detail, Vector3 targetInView, bool found = false)
    {
        ArgumentNullException.ThrowIfNull(detail);
        Detail = detail;
        Tolerance = detail.Tolerance ?? InspectionRules.DefaultTolerance(detail.Action);
        _target = targetInView.LengthSquared() > 1e-9f ? Vector3.Normalize(targetInView) : Vector3.UnitZ;
        if (detail.Action == InspectionAction.Light)
        {
            // An almost vertical authored angle should still be reachable with a narrow tolerance.
            _lampAim = Clamp(new Vector2(
                MathF.Atan2(_target.X, _target.Z) * 180f / MathF.PI,
                MathF.Asin(Math.Clamp(_target.Y, -1f, 1f)) * 180f / MathF.PI));
            _target = LampDirection(_lampAim.X, _lampAim.Y);
        }

        Pose = detail.Start ?? detail.Action switch
        {
            InspectionAction.Light => new Vector2(0, InspectionRules.LampStartElevation),
            InspectionAction.Compare => new Vector2(0.6f, -0.45f),
            _ => Vector2.Zero,
        };
        Pose = Clamp(Pose);
        if (found)
        {
            Found = true;
            SnapToTarget();
        }
    }

    public InspectionDetail Detail { get; }

    public InspectionAction Action => Detail.Action;

    /// <summary>On target within this, in the action's units.</summary>
    public float Tolerance { get; }

    /// <summary>Rotate only: the turn applied to the object, in the view's frame.</summary>
    public Quaternion Orientation { get; private set; } = Quaternion.Identity;

    /// <summary>Every action but Rotate: the lamp, mirror, paper or second item, as described on the class.</summary>
    public Vector2 Pose { get; private set; }

    /// <summary>Whether the detail has been found (it stays found).</summary>
    public bool Found { get; private set; }

    /// <summary>How long it has been held on target, in seconds.</summary>
    public float Held => _held;

    /// <summary>How far from the target it is, in the action's units: 0 on it.</summary>
    public float Error
    {
        get
        {
            switch (Action)
            {
                case InspectionAction.Rotate:
                    return Degrees(Vector3.Transform(_target, Orientation), Vector3.UnitZ);
                case InspectionAction.Light:
                    return Degrees(LampDirection(Pose.X, Pose.Y), _target);
                case InspectionAction.Mirror:
                    return MathF.Abs(Pose.X - (Detail.Angle ?? 45f));
                case InspectionAction.Unfold:
                    return MathF.Abs(Pose.X - (Detail.Progress ?? 1f));
                default:
                    return Vector2.Distance(Pose, Detail.Offset ?? Vector2.Zero);
            }
        }
    }

    /// <summary>Whether it is within tolerance now.</summary>
    public bool OnTarget => Error <= Tolerance;

    /// <summary>1 on target, falling to 0 as it moves away: for a cue, and to fade a detail in.</summary>
    public float Nearness => Math.Clamp(1f - ((Error - Tolerance) / InspectionRules.Falloff(Action)), 0f, 1f);

    /// <summary>The direction the lamp shines from, in the view's frame, for an azimuth and elevation in degrees.</summary>
    public static Vector3 LampDirection(float azimuth, float elevation)
    {
        var a = azimuth * MathF.PI / 180f;
        var e = elevation * MathF.PI / 180f;
        return new Vector3(MathF.Sin(a) * MathF.Cos(e), MathF.Sin(e), MathF.Cos(a) * MathF.Cos(e));
    }

    /// <summary>A mouse drag of <paramref name="dx"/>, <paramref name="dy"/> pixels (screen y grows downwards).</summary>
    public void Drag(float dx, float dy)
    {
        var rate = InspectionRules.InDegrees(Action) ? InspectionRules.DegreesPerPixel : InspectionRules.SharePerPixel;
        Move(dx * rate, dy * rate);
    }

    /// <summary>A stick or keys held for <paramref name="seconds"/> at <paramref name="x"/>, <paramref name="y"/> (each -1 to 1, y down).</summary>
    public void Steer(float x, float y, float seconds)
    {
        var rate = InspectionRules.InDegrees(Action) ? InspectionRules.DegreesPerSecond : InspectionRules.SharePerSecond;
        Move(Math.Clamp(x, -1f, 1f) * rate * seconds, Math.Clamp(y, -1f, 1f) * rate * seconds);
    }

    /// <summary>
    /// Moves by <paramref name="right"/> and <paramref name="down"/> in the action's units: right turns the object's
    /// front to the right, or brings the lamp round to the right; down tips its front down, or lowers the lamp. A
    /// one-way action (mirror, unfold) takes right or up as more.
    /// </summary>
    public void Move(float right, float down)
    {
        if (Found)
        {
            return;
        }

        switch (Action)
        {
            case InspectionAction.Rotate:
                var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, right * MathF.PI / 180f)
                    * Quaternion.CreateFromAxisAngle(Vector3.UnitX, down * MathF.PI / 180f);
                Orientation = Quaternion.Normalize(turn * Orientation);
                break;
            case InspectionAction.Light:
            case InspectionAction.Compare:
                Pose = Clamp(Pose + new Vector2(right, -down));
                break;
            default:
                Pose = Clamp(Pose + new Vector2(right - down, 0));
                break;
        }
    }

    /// <summary>
    /// The reveal assist, while its key is held: brings the detail towards its target by itself, at a steady pace, so
    /// it can be found with no fine movement. It is then held as usual.
    /// </summary>
    public void Assist(float seconds)
    {
        if (Found || seconds <= 0)
        {
            return;
        }

        var degrees = InspectionRules.AssistDegreesPerSecond * seconds;
        var share = InspectionRules.AssistSharePerSecond * seconds;
        switch (Action)
        {
            case InspectionAction.Rotate:
                var facing = Vector3.Transform(_target, Orientation);
                var angle = Degrees(facing, Vector3.UnitZ);
                if (angle > 1e-3f)
                {
                    var step = MathF.Min(1f, degrees / angle);
                    Orientation = Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, FromTo(facing, Vector3.UnitZ), step) * Orientation);
                }

                break;
            case InspectionAction.Light:
                var gap = new Vector2(Wrap(_lampAim.X - Pose.X), _lampAim.Y - Pose.Y);
                Pose = Clamp(Pose + Toward(gap, degrees));
                break;
            case InspectionAction.Mirror:
                Pose = Clamp(Pose + Toward(new Vector2((Detail.Angle ?? 45f) - Pose.X, 0), degrees));
                break;
            case InspectionAction.Unfold:
                Pose = Clamp(Pose + Toward(new Vector2((Detail.Progress ?? 1f) - Pose.X, 0), share));
                break;
            default:
                Pose = Clamp(Pose + Toward((Detail.Offset ?? Vector2.Zero) - Pose, share));
                break;
        }
    }

    /// <summary>Lets <paramref name="seconds"/> pass: counts the hold while on target. Returns true at the moment it is found.</summary>
    public bool Update(float seconds)
    {
        if (Found)
        {
            return false;
        }

        _held = OnTarget ? _held + MathF.Max(0f, seconds) : 0f;
        if (_held + 1e-6f < Detail.Hold)
        {
            return false;
        }

        Found = true;
        SnapToTarget();
        return true;
    }

    private static Vector2 Toward(Vector2 gap, float most) =>
        gap.Length() <= most ? gap : Vector2.Normalize(gap) * most;

    private void SnapToTarget()
    {
        if (Action == InspectionAction.Rotate)
        {
            Orientation = FromTo(_target, Vector3.UnitZ);
            return;
        }

        Pose = Clamp(Action switch
        {
            InspectionAction.Light => _lampAim,
            InspectionAction.Mirror => new Vector2(Detail.Angle ?? 45f, 0),
            InspectionAction.Unfold => new Vector2(Detail.Progress ?? 1f, 0),
            _ => Detail.Offset ?? Vector2.Zero,
        });
    }

    private Vector2 Clamp(Vector2 pose) => Action switch
    {
        InspectionAction.Light => new Vector2(Wrap(pose.X), Math.Clamp(pose.Y, InspectionRules.LampElevationMin, InspectionRules.LampElevationMax)),
        InspectionAction.Mirror => new Vector2(Math.Clamp(pose.X, 0f, 90f), 0f),
        InspectionAction.Unfold => new Vector2(Math.Clamp(pose.X, 0f, 1f), 0f),
        InspectionAction.Compare => Vector2.Clamp(pose, -Vector2.One, Vector2.One),
        _ => pose,
    };

    /// <summary>An angle in degrees brought into -180 to 180.</summary>
    private static float Wrap(float degrees)
    {
        var wrapped = (degrees + 180f) % 360f;
        return (wrapped < 0 ? wrapped + 360f : wrapped) - 180f;
    }

    private static float Degrees(Vector3 a, Vector3 b) =>
        MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f)) * 180f / MathF.PI;

    /// <summary>The shortest turn taking direction <paramref name="from"/> onto <paramref name="to"/>.</summary>
    private static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        from = Vector3.Normalize(from);
        to = Vector3.Normalize(to);
        var dot = Vector3.Dot(from, to);
        if (dot > 0.999999f)
        {
            return Quaternion.Identity;
        }

        if (dot < -0.999999f)
        {
            // Half a turn about any axis square to it: up, unless it lies along up.
            var axis = Vector3.Cross(Vector3.UnitY, from);
            if (axis.LengthSquared() < 1e-6f)
            {
                axis = Vector3.Cross(Vector3.UnitX, from);
            }

            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.PI);
        }

        var cross = Vector3.Cross(from, to);
        return Quaternion.Normalize(new Quaternion(cross, 1f + dot));
    }
}
