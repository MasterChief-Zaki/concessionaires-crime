using System;

namespace Concessionaire.Core.Animation;

/// <summary>
/// The ghost spectacles' acting, frame by frame: the hover, the mood, one gesture at a time, turning to look, blinking,
/// speaking and coming and going, put together into one <see cref="GhostPose"/>. Everything eases into everything else,
/// so any call may come at any moment. Seeded and allocation-free, and it knows nothing of the scene.
/// </summary>
public sealed class GhostMotion
{
    /// <summary>The longest step taken at once; a stall in the game does not fling the spectacles about.</summary>
    public const double MaxStep = 0.1;

    /// <summary>How far the body moves when reduced motion is asked for.</summary>
    public const float CalmScale = 0.3f;

    public const float MaxLookPitch = 40f;

    private const double Substep = 1.0 / 120;
    private const float MoodStiffness = 78f;
    private const float MoodDamping = 11.5f;
    private const float LookStiffness = 62f;
    private const float LookDamping = 11f;

    private readonly Random _random;
    private readonly BlinkSchedule _blinks;
    private readonly double _phase;

    private double _now;
    private GhostMood _mood;
    private double _moodStart;
    private GhostPose _held = GhostMoods.Held(GhostMood.Idle);
    private GhostPose _heldSpeed;

    private GhostGesture? _gesture;
    private double _gestureStart;
    private GhostPose _left;

    private float _aimYaw;
    private float _aimPitch;
    private float _yaw;
    private float _pitch;
    private float _yawSpeed;
    private float _pitchSpeed;
    private float _templeSwing;

    private double _nextBlink;
    private double _blinkStart = double.NegativeInfinity;

    private float _voice;
    private float _lastVoice;
    private float _breath;
    private float _accent;
    private float _accentTurn;
    private double _lastAccent = double.NegativeInfinity;

    public GhostMotion(int seed, bool present = true)
    {
        _random = new Random(seed);
        _blinks = new BlinkSchedule(seed);
        _phase = _random.NextDouble();
        _nextBlink = 1.0 + (_random.NextDouble() * 2.0);
        Presence = new GhostPresence(present);
    }

    /// <summary>Coming, going and folding.</summary>
    public GhostPresence Presence { get; }

    /// <summary>The pose as of the last <see cref="Advance"/>.</summary>
    public GhostPose Pose { get; private set; }

    /// <summary>Reduced motion: the body barely moves; the glints still act.</summary>
    public bool Calm { get; set; }

    /// <summary>How loudly it is speaking now, 0 to 1. Feed it a voice's loudness or a text's mouth track.</summary>
    public float Voice { get; set; }

    /// <summary>The gesture playing now, if any.</summary>
    public GhostGesture? Gesture => _gesture;

    public GhostMood Mood
    {
        get => _mood;
        set
        {
            if (_mood != value)
            {
                _mood = value;
                _moodStart = _now;
            }
        }
    }

    /// <summary>Plays a gesture once, over the mood. One already playing gives way to it.</summary>
    public void Play(GhostGesture gesture)
    {
        if (_gesture is { } current)
        {
            _left += GhostGestures.At(current, _now - _gestureStart);
        }

        _gesture = gesture;
        _gestureStart = _now;
    }

    /// <summary>
    /// Turns to face a direction, in degrees from its resting one: yaw to its own left, pitch up. The glints get there
    /// first. It takes the short way round.
    /// </summary>
    public void Look(float yaw, float pitch)
    {
        if (!float.IsFinite(yaw) || !float.IsFinite(pitch))
        {
            return;
        }

        _aimYaw = yaw;
        _aimPitch = Math.Clamp(pitch, -MaxLookPitch, MaxLookPitch);
    }

    /// <summary>Moves on by <paramref name="dt"/> seconds and returns the pose there.</summary>
    public GhostPose Advance(double dt)
    {
        if (!(dt > 0))
        {
            return Pose;
        }

        var left = Math.Min(dt, MaxStep);
        while (left > 0)
        {
            var step = Math.Min(left, Substep);
            Step((float)step);
            left -= step;
        }

        Pose = Compose();
        return Pose;
    }

    /// <summary>The shortest turn from one bearing to another, -180 to 180 degrees.</summary>
    public static float ShortWay(float from, float to)
    {
        var turn = (to - from) % 360f;
        return turn > 180f ? turn - 360f : turn < -180f ? turn + 360f : turn;
    }

    private void Step(float dt)
    {
        _now += dt;
        Presence.Advance(dt);

        // The mood arrives on a soft spring and overshoots a touch, as a head does.
        var pull = ((GhostMoods.Held(_mood) - _held) * MoodStiffness) - (_heldSpeed * MoodDamping);
        _heldSpeed += pull * dt;
        _held += _heldSpeed * dt;

        var turn = ShortWay(_yaw, _aimYaw);
        _yawSpeed += ((turn * LookStiffness) - (_yawSpeed * LookDamping)) * dt;
        _pitchSpeed += (((_aimPitch - _pitch) * LookStiffness) - (_pitchSpeed * LookDamping)) * dt;
        _yaw = ShortWay(0, _yaw + (_yawSpeed * dt));
        _pitch += _pitchSpeed * dt;

        // The temples are loose on their hinges and trail behind a quick turn.
        _templeSwing += ((Math.Clamp(_yawSpeed * 0.05f, -10f, 10f)) - _templeSwing) * Share(9, dt);

        _left *= 1 - Share(11, dt);
        if (_gesture is { } gesture && _now - _gestureStart >= GhostGestures.Seconds(gesture))
        {
            _gesture = null;
        }

        if (_now >= _nextBlink)
        {
            _blinkStart = _now;
            _nextBlink = _now + _blinks.NextInterval();
        }

        Speak(dt);
    }

    /// <summary>Follows the voice: quick to open, slower to close, a small push of the head on each stressed syllable.</summary>
    private void Speak(float dt)
    {
        var level = float.IsFinite(Voice) ? Math.Clamp(Voice, 0f, 1f) : 0f;
        _voice += (level - _voice) * Share(level > _voice ? 26 : 11, dt);
        _breath += (Math.Min(1f, _voice * 1.7f) - _breath) * Share(level > 0.05f ? 1.1 : 0.45, dt);
        if (_voice > 0.45f && _lastVoice <= 0.45f && _now - _lastAccent > 0.28)
        {
            _lastAccent = _now;
            _accent = 1f;
            _accentTurn = ((float)_random.NextDouble() * 2f) - 1f;
        }

        _lastVoice = _voice;
        _accent *= 1 - Share(7, dt);
    }

    private GhostPose Compose()
    {
        var moving = GhostMoods.Hover(_now, _phase) * (_mood == GhostMood.Attentive ? 0.55f : 1f);
        moving += GhostMoods.Stir(_mood, _now - _moodStart) + _left;
        if (_gesture is { } gesture)
        {
            moving += GhostGestures.At(gesture, _now - _gestureStart);
        }

        moving += new GhostPose(
            Y: (0.0022f * _voice) + (0.0016f * _accent),
            Yaw: 1.6f * _accent * _accentTurn,
            Pitch: (1.6f * _voice) - (3.4f * _accent),
            Roll: 1.3f * _accent * _accentTurn,
            TempleLeft: (-2.5f * _voice) - _templeSwing,
            TempleRight: (-2.5f * _voice) + _templeSwing);

        // Asleep or not yet here, it is nearly still. Reduced motion keeps the attitude and stills the movement.
        var presence = Presence.Pose;
        var awake = 1f - (Math.Max(presence.TempleLeft, 0f) / GhostPresence.FoldedLeft);
        var still = 0.25f + (0.75f * awake);
        var acting = moving.Calmed(still * (Calm ? CalmScale : 1f)) + _held.Calmed(still);

        // Folded shut, the temples lie where they fold to and nowhere else.
        acting = acting with { TempleLeft = acting.TempleLeft * awake, TempleRight = acting.TempleRight * awake };

        var turn = ShortWay(_yaw, _aimYaw);
        var blink = Math.Max(BlinkSchedule.Closure((_now - _blinkStart) * 0.7), 0f);
        acting += new GhostPose(
            Yaw: _yaw,
            Pitch: _pitch,
            GlanceX: Math.Clamp(turn / 22f, -1f, 1f),
            GlanceY: Math.Clamp((_aimPitch - _pitch) / 18f, -1f, 1f),
            Widen: 0.16f * _voice,
            LowerLid: 0.16f * _voice,
            UpperLid: -0.1f * _voice,
            Warmth: 0.75f * _voice,
            Mist: 0.8f * _breath);
        acting += presence;
        return (acting with
        {
            UpperLid = Math.Max(acting.UpperLid, blink * 0.88f),
            LowerLid = Math.Max(acting.LowerLid, blink * 0.12f),
        }).Limited();
    }

    /// <summary>The share of a gap closed in a step, at <paramref name="rate"/> per second, whatever the step.</summary>
    private static float Share(double rate, float dt) => (float)(1 - Math.Exp(-rate * dt));
}
