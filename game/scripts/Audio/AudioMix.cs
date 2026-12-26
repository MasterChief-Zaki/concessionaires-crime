using System;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Settings;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>
/// Autoload that runs the mix: applies the master slider on a perceptual curve and ducks the
/// Music and Ambience buses under speech. Speech is whatever <see cref="SpeechPresence"/>
/// reports (the prologue's subtitles, 0 to 1) or anything playing on the Voice bus.
/// Buses are laid out in <c>default_bus_layout.tres</c>: Master ← Music, Ambience, Voice, SFX, Murmur; Music ← Party
/// (the reception, dulled when it is heard through the floor); SFX ← Room (footsteps and things handled, with the
/// room's reverb).
/// Murmur carries the wordless voices of the party: it follows the Voice slider, but it is not
/// speech, so it never ducks the mix.
/// <para>
/// The limiter on Master lifts the finished mix by its pre-gain, 8 dB: levels elsewhere are given before it. It comes after
/// every other bus and before the sliders' master level, so it moves neither the balance nor what a slider does. With the
/// default settings a walk through the house then reads near −23 LUFS and the reception near −25, and only the hardest
/// transients (the tray, a glass) reach the ceiling.
/// </para>
/// <para>It also keeps what sounds in every scene, as its children: the music, the room, the hands and the voices.</para>
/// </summary>
public partial class AudioMix : Node
{
    public const string MasterBus = "Master";
    public const string MusicBus = "Music";
    public const string AmbienceBus = "Ambience";
    public const string VoiceBus = "Voice";
    public const string SfxBus = "SFX";
    public const string MurmurBus = "Murmur";
    public const string RoomBus = "Room";
    public const string PartyBus = "Party";

    /// <summary>How far music drops under full speech; ambience drops by <see cref="AmbienceDuckDb"/>.</summary>
    public const float MusicDuckDb = -9f;
    public const float AmbienceDuckDb = -5f;

    /// <summary>Duck in quickly so the first words are clear; recover slowly so it never pumps.</summary>
    private const double AttackSeconds = 0.12;
    private const double ReleaseSeconds = 0.9;

    /// <summary>Voice-bus peaks from this level up count as speech, fully so by <see cref="VoiceFullDb"/>.</summary>
    private const float VoiceFloorDb = -50f;
    private const float VoiceFullDb = -30f;

    private static AudioMix? _instance;
    private float _musicDuckDb;
    private float _ambienceDuckDb;

    /// <summary>
    /// The slider levels for the two ducked buses, in dB. <c>_Process</c> chains the duck onto these,
    /// so a slider change and the ducking never overwrite each other.
    /// </summary>
    private static float _baseMusicDb;
    private static float _baseAmbienceDb;

    public static AudioMix? Instance => _instance;

    /// <summary>The music of the scenes in play.</summary>
    public SceneMusic Music { get; } = new();

    /// <summary>The room the player is standing in, as it sounds.</summary>
    public RoomSoundscape Room { get; } = new();

    /// <summary>Things picked up and worked.</summary>
    public HandlingFoley Handling { get; } = new();

    /// <summary>The recorded lines.</summary>
    public VoicePlayer Voices { get; } = new();

    /// <summary>A scene that shows speech sets this to report how present it is, 0 to 1; clear it on exit.</summary>
    public Func<float>? SpeechPresence { get; set; }

    /// <summary>Applies a 0-1 master slider: square-law taper to dB, and a hard mute at 0.</summary>
    public static void ApplyMasterVolume(float slider)
    {
        var master = AudioServer.GetBusIndex(MasterBus);
        AudioServer.SetBusMute(master, AudioMath.IsSilent(slider));
        AudioServer.SetBusVolumeDb(master, AudioMath.SliderToDb(slider));
    }

    /// <summary>
    /// Applies a 0-1 slider to one bus on the same taper as master, with a hard mute at 0. Music and
    /// Ambience keep the level as their base and are ducked from it each frame; Voice and SFX are set directly.
    /// </summary>
    public static void ApplyBusVolume(VolumeBus bus, float slider)
    {
        var db = AudioMath.SliderToDb(slider);
        var name = BusName(bus);
        switch (bus)
        {
            case VolumeBus.Music:
                _baseMusicDb = db;
                break;
            case VolumeBus.Ambience:
                _baseAmbienceDb = db;
                break;
            default:
                SetBus(name, db);
                break;
        }

        var index = AudioServer.GetBusIndex(name);
        if (index >= 0)
        {
            AudioServer.SetBusMute(index, AudioMath.IsSilent(slider));
        }

        if (bus == VolumeBus.Voice)
        {
            SetBus(MurmurBus, db);
            var murmur = AudioServer.GetBusIndex(MurmurBus);
            if (murmur >= 0)
            {
                AudioServer.SetBusMute(murmur, AudioMath.IsSilent(slider));
            }
        }
    }

    public override void _EnterTree() => _instance = this;

    public override void _ExitTree()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        AddChild(Music);
        AddChild(Room);
        AddChild(Handling);
        AddChild(Voices);
    }

    public override void _Process(double delta)
    {
        var presence = Math.Max(SpeechPresence?.Invoke() ?? 0f, VoicePresence());
        _musicDuckDb = AudioMath.FollowDb(_musicDuckDb, AudioMath.DuckDb(presence, MusicDuckDb), delta, AttackSeconds, ReleaseSeconds);
        _ambienceDuckDb = AudioMath.FollowDb(_ambienceDuckDb, AudioMath.DuckDb(presence, AmbienceDuckDb), delta, AttackSeconds, ReleaseSeconds);
        SetBus(MusicBus, AudioMath.ChainDb(_baseMusicDb, _musicDuckDb));
        SetBus(AmbienceBus, AudioMath.ChainDb(_baseAmbienceDb, _ambienceDuckDb));
    }

    private static float VoicePresence()
    {
        var voice = AudioServer.GetBusIndex(VoiceBus);
        if (voice < 0)
        {
            return 0f;
        }

        var peak = Math.Max(AudioServer.GetBusPeakVolumeLeftDb(voice, 0), AudioServer.GetBusPeakVolumeRightDb(voice, 0));
        return Mathf.SmoothStep(VoiceFloorDb, VoiceFullDb, peak);
    }

    private static string BusName(VolumeBus bus) => bus switch
    {
        VolumeBus.Music => MusicBus,
        VolumeBus.Ambience => AmbienceBus,
        VolumeBus.Voice => VoiceBus,
        VolumeBus.Sfx => SfxBus,
        _ => throw new ArgumentOutOfRangeException(nameof(bus), bus, "Unknown volume bus."),
    };

    private static void SetBus(string name, float db)
    {
        var index = AudioServer.GetBusIndex(name);
        if (index >= 0)
        {
            AudioServer.SetBusVolumeDb(index, db);
        }
    }
}
