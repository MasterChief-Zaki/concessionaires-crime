using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Prologue;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// Subtitles for overheard speech, in the Affiche style: the speaker's name on a crimson
/// brush tag, the line in the Subtitle face on a lamp-black band. Lines fade in and out with
/// time, and fade with how well she hears them: full near the group's centre, faint at the
/// zone's edge, gone once she is out. Right-to-left in Arabic. Holds at most two lines, and never
/// the same line twice. The band sits clear of the tray she carries.
/// </summary>
public partial class SubtitleLayer : Control, IOverhearListener
{
    private const int MaxLines = 2;
    private const double FadeIn = 0.2;
    private const double FadeOut = 0.45;
    private const float ScrimAlpha = 0.82f;

    /// <summary>Speaker ID of a caption for a sound, which nobody says: it has no name on it.</summary>
    private const string Sound = "sound";

    private readonly List<Entry> _entries = [];
    private readonly Func<double> _now;
    private readonly Func<string?, float> _audibility;
    private readonly IReadOnlyDictionary<string, string> _speakerNames;
    private VBoxContainer _column = null!;
    private long _sounds;

    /// <param name="now">The director's clock.</param>
    /// <param name="audibility">0-1 for a group ID (null: the hall's ambient chatter).</param>
    /// <param name="speakerNames">Speaker ID to the translation key of their display name.</param>
    public SubtitleLayer(Func<double> now, Func<string?, float> audibility, IReadOnlyDictionary<string, string> speakerNames)
    {
        _now = now;
        _audibility = audibility;
        _speakerNames = speakerNames;
    }

    public SubtitleLayer()
        : this(() => 0, _ => 1, new Dictionary<string, string>())
    {
    }

    /// <summary>The band is only as long as its line, for short lines beside something else at the foot of the screen.</summary>
    public bool FitsText { get; init; }

    public int VisibleLines => _entries.Count;

    /// <summary>Each line shown and its row's opacity now (the test drive logs it).</summary>
    public IEnumerable<(OverheardLine Line, float Alpha)> Rows => _entries.Select(e => (e.Line, e.Row.Modulate.A));

    /// <summary>How present overheard speech is right now, 0 to 1: the most visible line. The mix ducks under it.</summary>
    public float SpeechPresence
    {
        get
        {
            var presence = 0f;
            foreach (var entry in _entries.Where(e => e.Line.SpeakerId != Sound))
            {
                presence = Math.Max(presence, entry.Row.Modulate.A);
            }

            return presence;
        }
    }

    public override void _Ready()
    {
        Name = "Subtitles";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        _column.AddThemeConstantOverride("separation", 14);
        AddChild(_column);
        _column.AnchorLeft = 0.5f;
        _column.AnchorRight = 0.5f;
        _column.AnchorTop = _column.AnchorBottom = 1f;
        _column.OffsetLeft = -560;
        _column.OffsetRight = 560;
        _column.OffsetTop = -420;
        _column.OffsetBottom = -200;
        _column.GrowVertical = GrowDirection.Begin;
    }

    /// <summary>Captions a sound for <paramref name="seconds"/>: the same band, with no speaker's name.</summary>
    public void Caption(string key, double seconds) =>
        Overhear(new OverheardLine(null, Sound, key, key, SettingsService.Instance.CurrentLocale.Code, false, _now(), _now() + seconds, ++_sounds));

    /// <summary>A line was broken off: its row fades out now.</summary>
    public void BreakOff(OverheardLine line)
    {
        var index = _entries.FindIndex(e => e.Line == line);
        if (index >= 0)
        {
            _entries[index] = _entries[index] with { Line = line with { EndsAt = Math.Min(line.EndsAt, _now()) } };
        }
    }

    /// <summary>Takes every line down at once, for a cut to another picture.</summary>
    public void Clear()
    {
        while (_entries.Count > 0)
        {
            Remove(_entries[0]);
        }
    }

    public void Overhear(OverheardLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (_entries.Exists(e => e.Line.GroupId == line.GroupId && e.Line.SequenceNumber == line.SequenceNumber && e.Line.SpeakerId == line.SpeakerId))
        {
            return;
        }

        while (_entries.Count >= MaxLines)
        {
            Remove(_entries[0]);
        }

        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var row = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr,
            Modulate = new Color(1, 1, 1, 0),
        };
        row.AddThemeConstantOverride("separation", -6);
        if (line.SpeakerId != Sound)
        {
            var nameKey = _speakerNames.TryGetValue(line.SpeakerId, out var key) ? key : line.SpeakerId;
            row.AddChild(new BrushTag(nameKey, "Tag") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin, ZIndex = 1 });
        }

        var band = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = FitsText ? SizeFlags.ShrinkBegin : SizeFlags.Fill };
        var style = new StyleBoxFlat { BgColor = UiTheme.Palette("scrim") with { A = ScrimAlpha } };
        style.SetCornerRadiusAll(3);
        style.ContentMarginLeft = style.ContentMarginRight = 34;
        style.ContentMarginTop = 16;
        style.ContentMarginBottom = 14;
        band.AddThemeStyleboxOverride("panel", style);
        var text = new Label
        {
            // Authored lines follow the language setting; free agent speech is shown as said.
            Text = line.LineId ?? line.Text,
            AutoTranslateMode = line.LineId is null ? AutoTranslateModeEnum.Disabled : AutoTranslateModeEnum.Always,
            ThemeTypeVariation = "Subtitle",
            AutowrapMode = FitsText ? TextServer.AutowrapMode.Off : TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Left,
            TextDirection = rtl ? TextDirection.Rtl : TextDirection.Ltr,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        band.AddChild(text);
        row.AddChild(band);
        _column.AddChild(row);
        _entries.Add(new Entry(line, row));
    }

    public override void _Process(double delta)
    {
        var now = _now();
        for (var i = _entries.Count - 1; i >= 0; i--)
        {
            var entry = _entries[i];
            var life = Math.Min((now - entry.Line.StartedAt) / FadeIn, (entry.Line.EndsAt + FadeOut - now) / FadeOut);
            if (life <= 0 && now > entry.Line.StartedAt)
            {
                Remove(entry);
                continue;
            }

            var target = (float)Math.Clamp(life, 0, 1) * _audibility(entry.Line.GroupId);
            var current = entry.Row.Modulate.A;
            entry.Row.Modulate = new Color(1, 1, 1, Mathf.Lerp(current, target, 1f - Mathf.Exp(-10f * (float)delta)));
        }
    }

    private void Remove(Entry entry)
    {
        _entries.Remove(entry);
        entry.Row.QueueFree();
    }

    private sealed record Entry(OverheardLine Line, Control Row);
}
