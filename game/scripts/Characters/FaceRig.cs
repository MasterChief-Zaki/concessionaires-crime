using System;
using Godot;

namespace Concessionaire.Game.Characters;

/// <summary>
/// The procedural part of a face, laid over the animation each frame as a skeleton modifier: the head and neck turn
/// towards a point (eased, at most <see cref="MaxYawDegrees"/> to the side and <see cref="MaxPitchDegrees"/> up or down,
/// the neck taking <see cref="NeckShare"/> of it), the eyes follow within <see cref="MaxEyeDegrees"/>, and the jaw opens
/// by <see cref="JawOpen"/>. A point behind the shoulder (past <see cref="BehindDegrees"/>) is let go rather than turned
/// to, so the head never whips round. The look is relative to the upper chest (or the chest, or the spine, whichever
/// the rig has); bones the rig lacks are skipped, and the jaw works without the rest. Fades in and out with
/// <c>Influence</c>. Nothing is allocated per frame.
/// <para>Rig space: the model faces +Z, its up is +Y and its left +X (the glTF of a Blender character facing -Y).</para>
/// </summary>
public partial class FaceRig : SkeletonModifier3D
{
    public const float MaxYawDegrees = 70f;
    public const float MaxPitchDegrees = 30f;
    public const float MaxEyeDegrees = 25f;
    public const float MaxEyePitchDegrees = 18f;
    public const float NeckShare = 0.4f;

    /// <summary>The jaw's swing at <see cref="JawOpen"/> 1: enough for speech, short of a shout.</summary>
    public const float MaxJawDegrees = 7f;

    /// <summary>How long the head takes to settle on a new point, and the eyes.</summary>
    public const float HeadSeconds = 0.35f;
    public const float EyeSeconds = 0.07f;

    /// <summary>A target further round than this is behind: let go of it; picked up again once back within <see cref="FrontDegrees"/>.</summary>
    public const float BehindDegrees = 110f;
    public const float FrontDegrees = 100f;

    private const int Unresolved = -2;

    private int _chest = Unresolved;
    private int _neck;
    private int _head;
    private int _jaw;
    private int _eyeL;
    private int _eyeR;
    private Quaternion _chestRest;
    private Quaternion _headRest;
    private float _yaw;
    private float _pitch;
    private float _yawSpeed;
    private float _pitchSpeed;
    private float _eyeYaw;
    private float _eyePitch;
    private bool _behind;

    /// <summary>0 shut to 1 at <see cref="MaxJawDegrees"/>.</summary>
    public float JawOpen { get; set; }

    /// <summary>Where to look, in world space; ignored while <see cref="HasTarget"/> is false (the head then rests on the animation).</summary>
    public Vector3 Target { get; set; }

    public bool HasTarget { get; set; }

    /// <summary>How much of a look the head does (1 the usual share); the eyes do the rest. A persona's manner.</summary>
    public float LookScale { get; set; } = 1f;

    /// <summary>Forgets the look so far: the head starts again from the animation's facing (when the face wakes).</summary>
    public void ResetLook()
    {
        _yaw = _pitch = _yawSpeed = _pitchSpeed = _eyeYaw = _eyePitch = 0;
        _behind = false;
    }

    /// <summary>Whether the rig has a jaw and eyes to drive (an older model has neither).</summary>
    public bool HasFace => _jaw >= 0;

    public override void _ProcessModificationWithDelta(double delta)
    {
        var skeleton = GetSkeleton();
        if (skeleton is null)
        {
            return;
        }

        if (_chest == Unresolved)
        {
            Resolve(skeleton);
        }

        var dt = (float)Math.Clamp(delta, 0, 0.1);
        if (_head >= 0 && _neck >= 0 && _chest >= 0)
        {
            LookAround(skeleton, dt);
        }

        if (_jaw >= 0)
        {
            var open = Mathf.DegToRad(MaxJawDegrees) * Math.Clamp(JawOpen, 0f, 1f);
            var rest = skeleton.GetBoneRest(_jaw).Basis.GetRotationQuaternion();
            skeleton.SetBonePoseRotation(_jaw, (rest * new Quaternion(Vector3.Right, open)).Normalized());
        }
    }

    private void LookAround(Skeleton3D skeleton, float dt)
    {
        var local = skeleton.GlobalTransform.AffineInverse() * Target;
        var chestPose = skeleton.GetBoneGlobalPose(_chest).Basis.GetRotationQuaternion();
        var body = chestPose * _chestRest.Inverse();
        var headPose = skeleton.GetBoneGlobalPose(_head);

        // The head's aim, relative to where the chest faces.
        float yaw = 0, pitch = 0;
        var d = body.Inverse() * (local - headPose.Origin);
        var off = Mathf.RadToDeg(MathF.Abs(MathF.Atan2(d.X, d.Z)));
        _behind = _behind ? off > FrontDegrees : off > BehindDegrees;
        var looking = HasTarget && !_behind;
        if (looking)
        {
            var share = Math.Clamp(0.8f * LookScale, 0.35f, 1f);
            yaw = Math.Clamp(MathF.Atan2(d.X, d.Z) * share, -Mathf.DegToRad(MaxYawDegrees), Mathf.DegToRad(MaxYawDegrees));
            pitch = Math.Clamp(MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()) * share, -Mathf.DegToRad(MaxPitchDegrees), Mathf.DegToRad(MaxPitchDegrees));
        }

        _yaw = SmoothDamp(_yaw, yaw, ref _yawSpeed, HeadSeconds, dt);
        _pitch = SmoothDamp(_pitch, pitch, ref _pitchSpeed, HeadSeconds, dt);

        var neckParent = skeleton.GetBoneParent(_neck);
        var parentRot = neckParent >= 0 ? skeleton.GetBoneGlobalPose(neckParent).Basis.GetRotationQuaternion() : Quaternion.Identity;
        var neckRot = skeleton.GetBoneGlobalPose(_neck).Basis.GetRotationQuaternion();
        var headRot = headPose.Basis.GetRotationQuaternion();
        var turnNeck = body * Aim(_yaw * NeckShare, _pitch * NeckShare) * body.Inverse();
        var turnHead = body * Aim(_yaw, _pitch) * body.Inverse();
        var neckNew = (turnNeck * neckRot).Normalized();
        var headNew = (turnHead * headRot).Normalized();
        skeleton.SetBonePoseRotation(_neck, (parentRot.Inverse() * neckNew).Normalized());
        skeleton.SetBonePoseRotation(_head, (neckNew.Inverse() * headNew).Normalized());

        // The eyes make up what the head did not turn, relative to the head's new facing.
        float eyeYaw = 0, eyePitch = 0;
        var face = headNew * _headRest.Inverse();
        if (looking && _eyeL >= 0)
        {
            var eyes = skeleton.GetBoneGlobalPose(_eyeL).Origin;
            if (_eyeR >= 0)
            {
                eyes = (eyes + skeleton.GetBoneGlobalPose(_eyeR).Origin) * 0.5f;
            }

            var e = face.Inverse() * (local - eyes);
            eyeYaw = Math.Clamp(MathF.Atan2(e.X, e.Z), -Mathf.DegToRad(MaxEyeDegrees), Mathf.DegToRad(MaxEyeDegrees));
            eyePitch = Math.Clamp(MathF.Atan2(e.Y, new Vector2(e.X, e.Z).Length()), -Mathf.DegToRad(MaxEyePitchDegrees), Mathf.DegToRad(MaxEyePitchDegrees));
        }

        var k = 1f - MathF.Exp(-dt / EyeSeconds);
        _eyeYaw += (eyeYaw - _eyeYaw) * k;
        _eyePitch += (eyePitch - _eyePitch) * k;
        var turnEyes = face * Aim(_eyeYaw, _eyePitch) * face.Inverse();
        TurnChild(skeleton, _eyeL, headNew, turnEyes);
        TurnChild(skeleton, _eyeR, headNew, turnEyes);
    }

    /// <summary>A rotation taking the rig's forward (+Z) to the given yaw (to its left) and pitch (up).</summary>
    private static Quaternion Aim(float yaw, float pitch) => Quaternion.FromEuler(new Vector3(-pitch, yaw, 0));

    /// <summary>Critically damped approach to <paramref name="target"/>, settling in about <paramref name="time"/>.</summary>
    private static float SmoothDamp(float current, float target, ref float speed, float time, float dt)
    {
        var omega = 2f / Math.Max(1e-3f, time / 2f);
        var x = omega * dt;
        var exp = 1f / (1f + x + (0.48f * x * x) + (0.235f * x * x * x));
        var change = current - target;
        var temp = (speed + (omega * change)) * dt;
        speed = (speed - (omega * temp)) * exp;
        return target + ((change + temp) * exp);
    }

    /// <summary>Turns a child of the head by a rotation given in rig space, the head having moved to <paramref name="headNew"/>.</summary>
    private static void TurnChild(Skeleton3D skeleton, int bone, Quaternion headNew, Quaternion turn)
    {
        if (bone < 0)
        {
            return;
        }

        // From the rest pose: the clips key the eyes (and the jaw) at rest anyway, and posing from rest keeps the turn
        // independent of whatever a clip holds there.
        var global = headNew * skeleton.GetBoneRest(bone).Basis.GetRotationQuaternion();
        skeleton.SetBonePoseRotation(bone, (headNew.Inverse() * turn * global).Normalized());
    }

    private void Resolve(Skeleton3D skeleton)
    {
        _chest = skeleton.FindBone("UpperChest");
        _chest = _chest >= 0 ? _chest : skeleton.FindBone("Chest");
        _chest = _chest >= 0 ? _chest : skeleton.FindBone("Spine");
        _neck = skeleton.FindBone("Neck");
        _head = skeleton.FindBone("Head");
        _jaw = skeleton.FindBone("Jaw");
        _eyeL = skeleton.FindBone("LeftEye");
        _eyeR = skeleton.FindBone("RightEye");
        _chestRest = _chest >= 0 ? skeleton.GetBoneGlobalRest(_chest).Basis.GetRotationQuaternion() : Quaternion.Identity;
        _headRest = _head >= 0 ? skeleton.GetBoneGlobalRest(_head).Basis.GetRotationQuaternion() : Quaternion.Identity;
    }
}
