using System;
using Godot;

namespace Concessionaire.Game.World;

/// <summary>
/// Synthesised room tone for the hall, so the menu needs no audio files: rain on the high
/// window, the odd drip, the grandfather clock's tick-tock in step with its pendulum, and
/// a roll of thunder after each lightning flash. Plays on the Master bus, so the volume
/// setting applies.
/// </summary>
public partial class HallAmbience : Node
{
    private const int MixRate = 44100;

    private readonly Random _random = new(1927);
    private AudioStreamPlayer _player = null!;
    private AudioStreamGeneratorPlayback? _playback;

    private double _clock;
    private double _nextTick;
    private bool _tock;
    private float _rainLowL;
    private float _rainLowR;
    private float _rainHighPrevL;
    private float _rainHighPrevR;
    private float _gust;
    private float _gustTarget = 0.7f;
    private double _tickAge = 10;
    private float _tickPitch = 1f;
    private double _dripAge = 10;
    private float _dripFreq = 3000f;
    private double _thunderAge = -1;
    private float _thunderLow;
    private float _thunderLow2;
    private double _thunderLength = 4;

    /// <summary>Seconds between ticks; half the pendulum period.</summary>
    public double TickInterval { get; set; } = 1.0;

    public override void _Ready()
    {
        _player = new AudioStreamPlayer
        {
            Stream = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.25f },
            VolumeDb = -4f,
        };
        AddChild(_player);
        _player.Play();
        _playback = (AudioStreamGeneratorPlayback)_player.GetStreamPlayback();
        _nextTick = TickInterval * 0.5;
    }

    /// <summary>Starts a roll of thunder after a short delay (sound travels slower than light).</summary>
    public void Thunder(double delaySeconds)
    {
        _thunderAge = -delaySeconds;
        _thunderLength = 3.5 + _random.NextDouble() * 2.5;
    }

    public override void _Process(double delta)
    {
        if (_playback is null)
        {
            return;
        }

        var frames = _playback.GetFramesAvailable();
        const float dt = 1f / MixRate;
        for (var i = 0; i < frames; i++)
        {
            _clock += dt;

            // Rain: two decorrelated noise beds (a soft wash and a brighter hiss) under slow gusts.
            if (_random.NextDouble() < 0.00005)
            {
                _gustTarget = 0.45f + (float)_random.NextDouble() * 0.6f;
            }

            _gust += (_gustTarget - _gust) * 0.00002f;
            var nl = Noise();
            var nr = Noise();
            _rainLowL += (nl - _rainLowL) * 0.18f;
            _rainLowR += (nr - _rainLowR) * 0.18f;
            var hissL = nl - _rainHighPrevL;
            var hissR = nr - _rainHighPrevR;
            _rainHighPrevL = nl;
            _rainHighPrevR = nr;
            var rainL = (_rainLowL * 0.16f + hissL * 0.025f) * _gust;
            var rainR = (_rainLowR * 0.16f + hissR * 0.025f) * _gust;

            // Drips on the sill.
            if (_random.NextDouble() < 4.0 / MixRate)
            {
                _dripAge = 0;
                _dripFreq = 1800f + (float)_random.NextDouble() * 2600f;
            }

            _dripAge += dt;
            var drip = _dripAge < 0.05
                ? MathF.Sin((float)(Math.Tau * _dripFreq * _dripAge * (1 + _dripAge * 6))) * MathF.Exp((float)(-_dripAge * 90)) * 0.05f
                : 0f;

            // Clock: a woody click with two resonances, alternating tick and tock.
            if (_clock >= _nextTick)
            {
                _nextTick += TickInterval;
                _tickAge = 0;
                _tock = !_tock;
                _tickPitch = _tock ? 0.86f : 1f;
            }

            _tickAge += dt;
            var tick = 0f;
            if (_tickAge < 0.08)
            {
                var a = (float)_tickAge;
                var env = MathF.Exp(-a * 70f);
                tick = (MathF.Sin(MathF.Tau * 2100f * _tickPitch * a) * 0.6f +
                        MathF.Sin(MathF.Tau * 3400f * _tickPitch * a) * 0.3f +
                        Noise() * MathF.Exp(-a * 400f) * 0.5f) * env * 0.16f;
            }

            // Thunder: brown noise through two low-pass stages with a swelling, rolling envelope.
            var thunder = 0f;
            if (_thunderAge > -100)
            {
                _thunderAge += dt;
                if (_thunderAge > 0)
                {
                    var t = (float)(_thunderAge / _thunderLength);
                    if (t >= 1)
                    {
                        _thunderAge = -1000;
                    }
                    else
                    {
                        _thunderLow += (Noise() - _thunderLow) * 0.012f;
                        _thunderLow2 += (_thunderLow - _thunderLow2) * 0.02f;
                        var env = MathF.Min(1f, t * 6f) * MathF.Pow(1f - t, 1.6f) * (0.7f + 0.3f * MathF.Sin(t * 19f));
                        thunder = _thunderLow2 * env * 7f;
                    }
                }
            }

            var left = rainL + drip * 0.7f + tick * 0.55f + thunder;
            var right = rainR + drip + tick + thunder;
            _playback.PushFrame(new Vector2(Math.Clamp(left, -1f, 1f), Math.Clamp(right, -1f, 1f)));
        }
    }

    private float Noise() => (float)(_random.NextDouble() * 2.0 - 1.0);
}
