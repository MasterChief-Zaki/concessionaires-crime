using System;
using System.Collections.Generic;
using Concessionaire.Core.Animation;
using Concessionaire.Core.Voice;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Core;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Characters;

/// <summary>
/// Says a line of <see cref="GlassesLines"/>: the recording, from no place in the room, its caption without a name, and
/// the glasses' own movement when a pair is there. Add it to the scene once; it lies above the panels of the house. A
/// line gives way to the next, holds with the game on pause and goes with its scene.
/// </summary>
public partial class GlassesVoice : CanvasLayer
{
    /// <summary>Above the investigation's panels and the coach's cards.</summary>
    private const int AbovePanels = 20;

    private SubtitleLayer _captions = null!;
    private GhostGlasses? _glasses;
    private double _now;
    private double _until;

    /// <summary>The line being said, or null.</summary>
    public string? Line { get; private set; }

    public override void _Ready()
    {
        Layer = AbovePanels;
        _captions = new SubtitleLayer(() => _now, _ => 1f, new Dictionary<string, string>());
        AddChild(_captions);
    }

    /// <summary>
    /// Says <paramref name="line"/>, a key of <see cref="GlassesLines"/>, with or without a pair of glasses to be seen.
    /// Returns how long it lasts, caption and all: 0, with nothing said, while the screen is changing.
    /// </summary>
    public double Say(GhostGlasses? glasses, string line)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(line);
        Hush();
        if (SceneFader.Instance.IsBusy)
        {
            return 0;
        }

        var locale = SettingsService.Instance.CurrentLocale.Code;
        var text = Tr(line);
        var voices = AudioMix.Instance?.Voices;
        var heard = voices is not null && voices.Say(line, locale);
        var track = (heard ? voices!.MouthFor(line, locale) : null) ?? (IMouthTrack)SpeechTiming.Track(text, locale);

        // A caption may take longer to read than the recording takes to say it.
        var seconds = Math.Max(track.Seconds, SpeechTiming.EstimateSeconds(text, locale));
        _captions.Caption(line, seconds);
        glasses?.SetSpeaking(true, track);
        _glasses = glasses;
        _until = _now + seconds;
        Line = line;
        return seconds;
    }

    /// <summary>Cuts the line short, caption and all. Nothing happens when none is being said.</summary>
    public void Hush()
    {
        if (Line is not { } line)
        {
            return;
        }

        Line = null;
        _captions.Clear();
        if (AudioMix.Instance?.Voices is { } voices && voices.Speaking == line)
        {
            voices.Hush();
        }

        if (_glasses is not null && IsInstanceValid(_glasses))
        {
            _glasses.SetSpeaking(false, null);
        }

        _glasses = null;
    }

    public override void _Process(double delta)
    {
        _now += delta;
        if (_now >= _until)
        {
            Line = null;
        }
    }

    public override void _Notification(int what)
    {
        // The pause card lies below this layer.
        if (what == NotificationPaused)
        {
            Visible = false;
        }
        else if (what == NotificationUnpaused)
        {
            Visible = true;
        }
    }
}
