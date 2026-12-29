using System.Threading.Tasks;
using Concessionaire.Core.Audio;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Levels.Annex;

/// <summary>
/// What a visit to the annex is heard by: the rain of the night before, going over into the water that runs down the slab
/// in the hall, and now and then a cup put down behind the hatch. The water is the made rain through another filter, in
/// two takes that run in step, the open one and the one behind a shut door. Its level is set by hand rather than by
/// distance, so that it is heard in the whole house and still has its place.
/// </summary>
public partial class AnnexWater : Node3D
{
    // Every buffer is rendered to −20 dBFS RMS, as the rain is. Behind his door the water stands where the rain stood.
    private const float RenderRmsDb = -20f;
    private const float NearDb = -5f;
    private const float FarDb = -13f;
    private const float BehindDoorDb = -9f;
    private const float NearMetres = 2.5f;
    private const float FarMetres = 19f;

    private const float RainInSeconds = 1.4f;
    private const float RainGoneDb = -60f;

    /// <summary>How fast the ear goes from the shut door to the open one.</summary>
    private const float DullPerSecond = 1.2f;

    /// <summary>In the yard a wall stands between.</summary>
    private const float YardDull = 0.7f;

    private const float CupDb = -17f;
    private const double FirstCup = 5;

    private static readonly Vector3 Slab = AnnexScene.FromPlan(6.0, 15.4, 1.1);
    private static readonly Vector3 Hatch = AnnexScene.FromPlan(13.35, 10.5, 1.3);

    private readonly Fade _in = new(1, fadingIn: true);
    private readonly Fade _out = new(1, fadingIn: false);
    private readonly RandomNumberGenerator _random = new() { Seed = 71 };
    private RainAmbience? _rain;

    /// <summary>The water is made while the rain falls in the black: it takes a second or two.</summary>
    private readonly Task<(float[] Open, float[] Shut)> _made = Task.Run(Make);
    private AudioStreamPlayer3D _open = null!;
    private AudioStreamPlayer3D _shut = null!;
    private AudioStreamPlayer3D _cup = null!;
    private SceneFader? _fader;
    private Vector3 _ear;
    private float _wanted = 1f;
    private bool _cups;
    private double _untilCup = FirstCup;
    private double _time;
    private double? _turn;
    private bool _runs;
    private bool _goes;

    /// <summary>How dull the water is, from 0 in the open to 1 behind the shut door.</summary>
    public float Dull { get; private set; } = 1f;

    /// <summary>The level of the water now, in dB before the mix, and whether the rain is still there: for the checks.</summary>
    public float LevelDb { get; private set; } = AudioMath.SilenceDb;

    public bool Rains => _rain is not null;

    public override void _Ready()
    {
        Name = "Water";
        _rain = new RainAmbience();
        AddChild(_rain);
        _rain.ComeIn(RainInSeconds);
        _open = Running("Open");
        _shut = Running("Shut");
        _cup = new AudioStreamPlayer3D
        {
            Name = "Cup",
            Stream = HandlingFoley.Takes("glass", 3, 1.5f, 3f),
            Bus = AudioMix.RoomBus,
            VolumeDb = CupDb,
            PitchScale = 0.86f,
            UnitSize = 5f,
            MaxDb = 0f,
            AttenuationFilterCutoffHz = 2600f,
            AttenuationFilterDb = -20f,
        };
        AddChild(_cup);
        _cup.GlobalPosition = Hatch;
        _fader = SceneFader.Instance;
        _fader.FadingOut += Leave;
    }

    public override void _ExitTree()
    {
        if (_fader is not null)
        {
            _fader.FadingOut -= Leave;
            _fader = null;
        }
    }

    /// <summary>The rain goes over into the water within <paramref name="seconds"/>, as soon as the water is made.</summary>
    public void Turn(double seconds) => _turn = seconds;

    private void Begin(double seconds)
    {
        _turn = null;
        _runs = true;
        _in.Restart(seconds, fadingIn: true);
        _rain?.Swell(RainGoneDb, seconds);
        var (open, shut) = _made.Result;
        _open.Stream = Wav.From(open, loop: true);
        _shut.Stream = Wav.From(shut, loop: true);
        _open.Play();
        _shut.Play();
        var gone = CreateTween();
        gone.TweenInterval(seconds);
        gone.TweenCallback(Callable.From(() =>
        {
            _rain?.QueueFree();
            _rain = null;
        }));
    }

    /// <summary>The water goes within <paramref name="seconds"/>, and stays away.</summary>
    public void Leave(double seconds)
    {
        if (!_goes)
        {
            _goes = true;
            _out.Restart(seconds, fadingIn: false);
        }
    }

    /// <summary>
    /// Where it is heard from: the ear at <paramref name="ear"/>, and how far the small room stands open, 0 to 1
    /// (<paramref name="door"/>). <paramref name="cups"/>: he can hear what goes on behind the hatch.
    /// </summary>
    public void Hear(Vector3 ear, bool inRoom, float door, bool inYard, bool cups)
    {
        _ear = ear;
        _wanted = inRoom ? 1f - door : inYard ? YardDull : 0f;
        _cups = cups;
    }

    /// <summary>It goes on by itself, so that it fades with the screen when the visit is left.</summary>
    public override void _Process(double delta)
    {
        _time += delta;
        Dull = Mathf.MoveToward(Dull, _wanted, DullPerSecond * (float)delta);
        if (_turn is { } seconds && _made.IsCompleted)
        {
            Begin(seconds);
        }

        if (!_runs)
        {
            return;
        }

        var far = Mathf.Clamp(Mathf.Log(Mathf.Max(_ear.DistanceTo(Slab), NearMetres) / NearMetres) / Mathf.Log(FarMetres / NearMetres), 0f, 1f);
        var level = Mathf.Lerp(NearDb, FarDb, far) + (AudioMath.Drift(_time, 7.9, 61) * 1.2f) + _in.Step(delta) + (_goes ? _out.Step(delta) : 0f);
        LevelDb = Mathf.Max(level, AudioMath.SilenceDb);
        _open.VolumeDb = Mathf.Max(level + AudioMath.GainToDb(1f - Dull), AudioMath.SilenceDb);
        _shut.VolumeDb = Mathf.Max(level - FarDb + BehindDoorDb + AudioMath.GainToDb(Dull), AudioMath.SilenceDb);

        _untilCup -= _cups && !_goes ? delta : 0;
        if (_untilCup <= 0)
        {
            _untilCup = _random.RandfRange(14f, 32f);
            _cup.Play();
        }
    }

    private static (float[] Open, float[] Shut) Make()
    {
        var open = Synth.RunningWater(seed: 27, seconds: 11f);
        var shut = Synth.BehindDoor(open);
        Synth.Normalise(open, RenderRmsDb);
        Synth.Normalise(shut, RenderRmsDb);
        return (open, shut);
    }

    private AudioStreamPlayer3D Running(string name)
    {
        var player = new AudioStreamPlayer3D
        {
            Name = name,
            Bus = AudioMix.AmbienceBus,
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
            AttenuationFilterCutoffHz = 20500f,
            PanningStrength = 0.6f,
            VolumeDb = AudioMath.SilenceDb,
        };
        AddChild(player);
        player.GlobalPosition = Slab;
        return player;
    }
}
