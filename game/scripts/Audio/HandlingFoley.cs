using System;
using System.Collections.Generic;
using Concessionaire.Core.Audio;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>
/// The sound of things picked up and worked, a child of <see cref="AudioMix"/>. It listens to the investigation's own
/// events: a puzzle's prop or a piece of evidence sounds as the close-up reaches it, and an unfolded detail as it
/// opens. Anything else that is handled calls <see cref="Play"/>. The recordings play on the Room bus, under the
/// effects slider, never the same take twice running.
/// </summary>
public partial class HandlingFoley : Node
{
    private const float LevelDb = -3f;

    private static readonly Dictionary<HandlingSound, (string Name, int Takes)> Files = new()
    {
        [HandlingSound.Paper] = ("paper", 3),
        [HandlingSound.Book] = ("book", 2),
        [HandlingSound.Lid] = ("lid", 2),
        [HandlingSound.Metal] = ("metal", 2),
        [HandlingSound.Glass] = ("glass", 3),
        [HandlingSound.Cloth] = ("cloth", 3),
        [HandlingSound.Receiver] = ("receiver", 1),
    };

    private readonly Dictionary<HandlingSound, AudioStream> _streams = [];
    private AudioStreamPlayer _player = null!;
    private InvestigationScene? _house;
    private HandlingSound? _reaching;

    /// <summary>One recorded take after another, a shade higher or lower and louder or softer each time.</summary>
    public static AudioStreamRandomizer Takes(string name, int count, float semitones, float decibels)
    {
        var set = new AudioStreamRandomizer
        {
            PlaybackMode = AudioStreamRandomizer.PlaybackModeEnum.RandomNoRepeats,
            RandomPitchSemitones = semitones,
            RandomVolumeOffsetDb = decibels,
        };
        for (var i = 1; i <= count; i++)
        {
            set.AddStream(-1, GD.Load<AudioStream>($"res://audio/foley/{name}_{i}.ogg"));
        }

        return set;
    }

    /// <summary>Something is handled now.</summary>
    public void Play(HandlingSound sound)
    {
        if (!_streams.TryGetValue(sound, out var stream))
        {
            var (name, takes) = Files[sound];
            _streams[sound] = stream = Takes(name, takes, 0.6f, 1f);
        }

        _player.Stream = stream;
        _player.Play();
    }

    public override void _Ready()
    {
        Name = "HandlingFoley";
        ProcessMode = ProcessModeEnum.Pausable;
        _player = new AudioStreamPlayer { Name = "Hands", Bus = AudioMix.RoomBus, VolumeDb = LevelDb, MaxPolyphony = 2 };
        AddChild(_player);
    }

    public override void _ExitTree() => Leave();

    public override void _Process(double delta)
    {
        var house = InvestigationScene.Current;
        if (house == _house || house is { Session: null })
        {
            return;
        }

        Leave();
        _house = house;
        if (house is not null)
        {
            house.PropExamined += OnPropExamined;
            house.CloseUp.ArrivedAtProp += OnArrived;
            house.Inspection.DetailFound += OnDetailFound;
        }
    }

    private void Leave()
    {
        if (_house is not null && IsInstanceValid(_house))
        {
            _house.PropExamined -= OnPropExamined;
            _house.CloseUp.ArrivedAtProp -= OnArrived;
            _house.Inspection.DetailFound -= OnDetailFound;
        }

        _house = null;
        _reaching = null;
    }

    private void OnPropExamined(string slotId)
    {
        if (_house!.Props.TryGetValue(slotId, out var prop))
        {
            _reaching = HandlingSounds.ForPuzzle(prop.Type);
        }
    }

    /// <summary>
    /// The hand reaches it as the eye does. With reduced motion the eye is there at once, before the object is open in
    /// the hand, so the sound waits for the end of the frame.
    /// </summary>
    private void OnArrived() => Callable.From(Reach).CallDeferred();

    private void Reach()
    {
        if (_house is null || !IsInstanceValid(_house))
        {
            return;
        }

        var sound = _house.Inspection is { IsOpen: true, Prop: { } held } ? HandlingSounds.ForEvidence(held.Definition.Model) : _reaching;
        _reaching = null;
        if (sound is { } play)
        {
            Play(play);
        }
    }

    private void OnDetailFound(string detailId)
    {
        if (_house!.Inspection.Prop?.Definition is not { } held)
        {
            return;
        }

        foreach (var detail in held.Details)
        {
            if (string.Equals(held.DetailId(detail), detailId, StringComparison.Ordinal) && HandlingSounds.ForDetail(held.Model, detail.Action) is { } sound)
            {
                Play(sound);
            }
        }
    }
}
