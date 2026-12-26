using Concessionaire.Core.Audio;
using Concessionaire.Game.Arrival;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>
/// Which room the player hears, a child of <see cref="AudioMix"/>: it looks up the room a few times a second and
/// eases the Room bus's reverb to it, so a footstep rings in the marble hall and is dry among the books. The rain
/// (<see cref="RainAmbience"/>) takes its room from <see cref="Room"/>. A room with a clock has it ticking, until the
/// screen fades out on the scene.
/// </summary>
public partial class RoomSoundscape : Node
{
    private const double LookSeconds = 0.25;
    private const float ReverbPerSecond = 0.25f;
    private const float SizePerSecond = 1.2f;

    private double _look;
    private string _id = string.Empty;
    private Node? _scene;
    private Node? _roomScene;
    private AudioStreamPlayer3D? _clock;
    private SceneFader? _fader;

    /// <summary>The room she or he is standing in.</summary>
    public RoomSound Room { get; private set; } = RoomSounds.Plain;

    /// <summary>Its id, empty outside the house.</summary>
    public string RoomId => _id;

    public override void _Ready()
    {
        Name = "RoomSoundscape";
        ProcessMode = ProcessModeEnum.Pausable;
    }

    public override void _ExitTree()
    {
        if (_fader is not null)
        {
            _fader.FadingOut -= OnFadingOut;
            _fader = null;
        }
    }

    public override void _Process(double delta)
    {
        if (_fader is null)
        {
            _fader = SceneFader.Instance;
            _fader.FadingOut += OnFadingOut;
        }

        _look -= delta;
        var scene = GetTree().CurrentScene;
        if (_look <= 0 || scene != _scene)
        {
            _scene = scene;
            _look = LookSeconds;
            Enter(Locate());
        }

        var bus = AudioServer.GetBusIndex(AudioMix.RoomBus);
        if (bus >= 0 && AudioServer.GetBusEffect(bus, 0) is AudioEffectReverb reverb)
        {
            reverb.Wet = Mathf.MoveToward(reverb.Wet, Room.Reverb, ReverbPerSecond * (float)delta);
            reverb.RoomSize = Mathf.MoveToward(reverb.RoomSize, Room.Size, SizePerSecond * (float)delta);
        }
    }

    private static string Locate()
    {
        if (PrologueScene.Current is not null)
        {
            return RoomSounds.Hall;
        }

        if (DiscoveryScene.Current is not null)
        {
            return RoomSounds.Landing;
        }

        if (ArrivalScene.Current is not null)
        {
            return RoomSounds.Outdoors;
        }

        return InvestigationScene.Current is { Session: not null } house ? house.Rooms.Locate(house.Player.GlobalPosition) : string.Empty;
    }

    private void Enter(string id)
    {
        if (id == _id && _scene == _roomScene)
        {
            return;
        }

        _id = id;
        _roomScene = _scene;
        Room = PrologueScene.Current is not null ? RoomSounds.Reception : RoomSounds.For(id);
        if (_clock is not null && IsInstanceValid(_clock))
        {
            // Left behind in its room, it stops as the door does: it is far too soft to carry.
            _clock.QueueFree();
        }

        _clock = null;
        if (Room.ClockDb is not { } level || _scene is null)
        {
            return;
        }

        if (ClockPlace(id) is not { } place)
        {
            GD.PushWarning($"[sound] no place for the clock in {id}: it stays silent.");
            return;
        }

        _clock = new AudioStreamPlayer3D
        {
            Name = "Clock",
            Stream = Wav.From(Synth.ClockTick(), loop: true),
            Bus = AudioMix.AmbienceBus,
            VolumeDb = level,
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
            UnitSize = 3f,
            MaxDb = 0f,
            PanningStrength = 0.9f,
        };
        _scene.AddChild(_clock);
        _clock.GlobalPosition = place;
        _clock.Play();
    }

    /// <summary>The scene stays up behind the loading card: its clock must not go on ticking there.</summary>
    private void OnFadingOut(double seconds)
    {
        if (_clock is not null && IsInstanceValid(_clock))
        {
            _clock.CreateTween().TweenProperty(_clock, "volume_db", AudioMath.SilenceDb, seconds);
        }
    }

    /// <summary>Over the library's chimneypiece, between its two lamps; in the office, on the filing cabinets.</summary>
    private Vector3? ClockPlace(string id)
    {
        Vector3? At(string name) => _scene?.FindChild(name, recursive: true, owned: false) is Node3D node ? node.GlobalPosition : null;
        return id switch
        {
            RoomSounds.Library when At("Hearth_l") is { } left && At("Hearth_r") is { } right => (left + right) / 2,
            RoomSounds.Office => At("Placeholder_office_filing_labels"),
            _ => null,
        };
    }
}
