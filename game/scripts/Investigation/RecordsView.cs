using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The Slow Record: a disc, two painted strips of the same short moment, and the length of the tune at each speed. The
/// player marks how a note will sound and how long the tune will last, and plays it too slowly. Everything that is
/// heard is also drawn: the slow strip fills with its waves, each with a dot on its crest to count them by, and the
/// slow bar grows for as long as the tune lasts. The disc can always be heard as it was recorded.
/// </summary>
public partial class RecordsView : MachineView
{
    private const float Side = 326;
    private const float Right = 372;
    private const float Tall = 640;
    private const float Caption = 42;
    private const float FullStrip = 42;
    private const float SlowStrip = 170;
    private const float StripHeight = 82;
    private const float FullBar = 280;
    private const float SlowBar = 318;
    private const float NoteRow = 380;
    private const float TimeRow = 492;
    private const float BarHeight = 18;
    private const float TurnsPerSecond = 0.55f;

    /// <summary>The tune is rendered at −20 dBFS; on the Music bus this puts it a little over the scene's own music, which gives way.</summary>
    private const float TuneDb = -2f;

    private static AudioStreamWav? _tune;

    private readonly List<MachinePart> _speeds = [];
    private readonly List<MachinePart> _pitches = [];
    private readonly List<MachinePart> _lengths = [];
    private readonly MachinePart _listen = new() { Name = "Listen" };
    private readonly Label _fullStrip = MachineDraw.Caption("FullStrip");
    private readonly Label _slowStrip = MachineDraw.Caption("SlowStrip");
    private readonly Label _fullBar = MachineDraw.Caption("FullBar");
    private readonly Label _slowBar = MachineDraw.Caption("SlowBar");
    private readonly Label _note = MachineDraw.Caption("Note");
    private readonly Label _time = MachineDraw.Caption("Time");
    private readonly AudioStreamPlayer _player = new() { Name = "Tune", Bus = AudioMix.MusicBus, VolumeDb = TuneDb };
    private Tween? _hearing;

    /// <summary>How far the disc has come at full speed, or null when nobody is listening.</summary>
    private float? _heard;

    public RecordsView(MachinePlay play)
        : base(play, "ui.records.play", "ui.knight.again")
    {
        Name = "RecordsView";
    }

    public override Control FirstControl => Play.Settled ? Handle : _pitches.Find(p => Chosen(p, RecordsMechanic.Pitch)) ?? _pitches[0];

    /// <summary>The slow tune lasts as long as it is said to.</summary>
    protected override float Duration => (float)RecordsMechanic.Lasts(Share);

    protected override Tween.TransitionType Pace => Tween.TransitionType.Linear;

    /// <summary>Whether the tune sounds.</summary>
    internal bool Sounds => _player.Playing;

    private float Share => (float)RecordsMechanic.Share(Play.Arrangement);

    private float Top => Mathf.Max(0, (BoardHeight - Tall) / 2);

    private float RightWidth => Board.Size.X - Right;

    private bool Running => Progress is > 0 and < 1 && !UiTheme.ReducedMotion;

    private int LongestLength => Machine.Machine.Marks(Play.Hand).First(m => m.Id == RecordsMechanic.Length).Values.Max(v => int.Parse(v, CultureInfo.InvariantCulture));

    public override void PlayEnding()
    {
        base.PlayEnding();
        Sing(Share);
    }

    protected override void Build()
    {
        _tune ??= Wav.From(RecordTune.Render());
        _player.Stream = _tune;
        _player.Finished += () => Hush(false);
        AddChild(_player);
        VisibilityChanged += () =>
        {
            if (!IsVisibleInTree())
            {
                PutDown();
            }
        };

        foreach (var speed in Machine.Machine.Settings(Play.Hand)[0].Values)
        {
            Choice(_speeds, RecordsMechanic.Speed, speed);
        }

        _listen.Drawing = DrawListen;
        _listen.Pressed += Listen;
        Board.AddChild(_listen);
        foreach (var mark in Machine.Machine.Marks(Play.Hand))
        {
            foreach (var value in mark.Values)
            {
                Choice(mark.Id == RecordsMechanic.Pitch ? _pitches : _lengths, mark.Id, value);
            }
        }

        foreach (var label in new[] { _fullStrip, _slowStrip, _fullBar, _slowBar, _note, _time })
        {
            Board.AddChild(label);
        }

        Handle.Drawing = DrawHandle;
    }

    protected override string Status(bool early) => Tr(
        !Play.CanWork ? "ui.records.start"
        : Progress <= 0 ? "ui.records.ready"
        : Progress < 1 ? "ui.records.playing" : "ui.records.shown");

    protected override string HandleKey() => Running ? "ui.records.stop" : base.HandleKey();

    protected override void Update()
    {
        foreach (var part in _speeds)
        {
            part.SetText(Tr(Value(part) == "50" ? "ui.records.half" : "ui.records.three_quarters"));
        }

        foreach (var part in _pitches)
        {
            part.SetText(Tr("ui.records." + Value(part)));
        }

        foreach (var part in _lengths)
        {
            part.SetText(Seconds(int.Parse(Value(part), CultureInfo.InvariantCulture)));
        }

        _listen.SetText(Tr("ui.records.listen"));
        _fullStrip.Text = Fill("ui.records.strip_full", Number(RecordsMechanic.WavesAtFull));
        _slowStrip.Text = Fill("ui.records.strip_slow", Progress >= 1 ? Number((int)RecordsMechanic.Waves(Share)) : "—");
        _fullBar.Text = Tr("ui.records.full");
        _slowBar.Text = Tr("ui.records.slow");
        _note.Text = Tr("ui.records.note");
        _time.Text = Tr("ui.records.time");
    }

    protected override void Press()
    {
        // While it plays, the handle stops it.
        if (Running && !Play.Settled)
        {
            Silence();
            Rest();
            return;
        }

        if (Play is { Settled: false, CanWork: true })
        {
            if (Progress <= 0)
            {
                Sing(Share);
            }
            else if (Progress >= 1)
            {
                Silence();
                Rest();
                return;
            }
        }

        base.Press();
    }

    protected override void Arrange()
    {
        var top = Top;
        for (var i = 0; i < _speeds.Count; i++)
        {
            Lay(_speeds[i], 0, top + 338 + i * 56, Side, 52);
            MachineDraw.RoomBesideRing(_speeds[i]);
        }

        Lay(_listen, 0, top + 450, Side, 54);
        _listen.SetRoom(new Rect2(54, 4, Side - 62, 46), QuestionType);
        Lay(Handle, (Side - 250) / 2, top + 510, 250, 130);
        Handle.SetRoom(new Rect2(6, 80, 238, 46), QuestionType);

        Row(_pitches, top + NoteRow + Caption);
        Row(_lengths, top + TimeRow + Caption);
        MachinePart.FitTogether([.. _speeds, _listen, Handle], QuestionType);
        MachinePart.FitTogether([.. _pitches, .. _lengths], QuestionType);
        MachinePart.FitTogether(
            [
                (_fullStrip, Room(Right, top, RightWidth, Caption)),
                (_slowStrip, Room(Right, top + SlowStrip - Caption, RightWidth, Caption)),
                (_note, Room(Right, top + NoteRow, RightWidth, Caption)),
                (_time, Room(Right, top + TimeRow, RightWidth, Caption)),
            ],
            QuestionType);
        MachinePart.FitTogether([(_fullBar, Room(Right, top + FullBar - 20, 150, 40)), (_slowBar, Room(Right, top + SlowBar - 20, 150, 40))], QuestionType);
        LinkParts();
    }

    protected override void Paint()
    {
        PaintDisc();
        PaintStrip(Top + FullStrip, RecordsMechanic.WavesAtFull, 1);
        PaintStrip(Top + SlowStrip, (float)RecordsMechanic.Waves(Share), Progress);
        PaintLengths();
    }

    /// <summary>The board closes: the tune stops, and a run left in the middle goes back to its beginning.</summary>
    private void PutDown()
    {
        Silence();
        if (Progress is > 0 and < 1)
        {
            Rest();
        }
    }

    private static string Value(MachinePart part) => part.Name.ToString().Split('_')[^1];

    private bool Chosen(MachinePart part, string mark) => Play.PlaceOf(mark) == Value(part);

    private string Fill(string key, string value) => Tr(key).Replace("{0}", value, StringComparison.Ordinal);

    private string Seconds(int seconds) => Fill("ui.records.seconds", Number(seconds));

    private Rect2 Room(float x, float y, float width, float height) => new(Mirror(x, width), y, width, height);

    private void Choice(List<MachinePart> row, string mark, string value)
    {
        var part = new MachinePart { Name = $"{mark}_{value}" };
        part.Drawing = on => MachineDraw.Choice(on, Chosen(on, mark));
        part.Pressed += () =>
        {
            if (!Play.Settled)
            {
                Silence();
                Play.Put(mark, value);
                Changed();
            }
        };
        row.Add(part);
        Board.AddChild(part);
    }

    private void Row(List<MachinePart> row, float y)
    {
        var width = (RightWidth - 6 * (row.Count - 1)) / row.Count;
        for (var i = 0; i < row.Count; i++)
        {
            Lay(row[i], Right + i * (width + 6), y, width, 60);
            MachineDraw.RoomBesideRing(row[i]);
        }
    }

    private void LinkParts()
    {
        Along(_speeds, null, _listen, _pitches[0]);
        Link(_listen, _speeds[0], Handle, null, _pitches[0]);
        Link(Handle, _listen, null, null, _lengths[0]);
        Along(_pitches, null, _lengths[0], null, _speeds[^1]);
        Along(_lengths, _pitches[0], Handle, null, Handle);

        void Along(List<MachinePart> row, Control? up, Control? down, Control? after, Control? before = null)
        {
            for (var i = 0; i < row.Count; i++)
            {
                Link(row[i], up, down, i > 0 ? row[i - 1] : before, i + 1 < row.Count ? row[i + 1] : after);
            }
        }
    }

    /// <summary>Plays the disc at a share of its speed: the same samples, sent past more slowly.</summary>
    private void Sing(float share)
    {
        _player.PitchScale = share;
        _player.Play();
        Hush(true);
    }

    private void Silence()
    {
        _hearing?.Kill();
        _heard = null;
        _player.Stop();
        Hush(false);
    }

    private static void Hush(bool on)
    {
        if (AudioMix.Instance is { } mix)
        {
            mix.Music.Hushed = on;
        }
    }

    /// <summary>The tune as it was recorded, as often as the player likes. It is no run and needs no forecast.</summary>
    private void Listen()
    {
        var again = _heard is not null;
        Silence();
        if (!Play.Settled)
        {
            Rest();
        }

        if (again)
        {
            Repaint();
            return;
        }

        Sing(1);
        _heard = 0;
        _hearing = CreateTween();
        _hearing.TweenMethod(Callable.From<float>(h =>
        {
            _heard = h;
            Repaint();
        }), 0f, 1f, RecordTune.Seconds);
        _hearing.TweenCallback(Callable.From(() =>
        {
            _heard = null;
            Repaint();
        }));
    }

    private void PaintDisc()
    {
        var ink = UiTheme.Palette("ink");
        var card = UiTheme.Palette("card");
        var red = UiTheme.Palette("accent");
        var box = new Rect2(Mirror(0, Side), Top, Side, Side);
        Board.DrawRect(box.Grow(-3), card.Darkened(0.12f));
        Board.DrawRect(box.Grow(-3), ink, false, 6);

        // The object stays as it is built in either direction; only its side of the paper changes.
        var centre = box.Position + new Vector2(148, 174);
        var played = _heard ?? Progress;
        var turned = UiTheme.ReducedMotion ? 0 : played * RecordTune.Seconds * TurnsPerSecond * Mathf.Tau;
        Board.DrawCircle(centre, 138, ink, true, -1, true);
        for (var groove = 0; groove < 7; groove++)
        {
            Board.DrawArc(centre, 62 + groove * 11, 0, Mathf.Tau, 72, card with { A = 0.32f }, 1.5f, true);
        }

        // Two bright bands turn with the disc, so that its speed can be seen.
        foreach (var side in new[] { 0f, Mathf.Pi })
        {
            Board.DrawArc(centre, 95, turned + side - 0.16f, turned + side + 0.16f, 8, card with { A = 0.34f }, 74);
        }

        Board.DrawCircle(centre, 46, red, true, -1, true);
        Board.DrawArc(centre, 36, turned + 0.5f, turned + Mathf.Pi - 0.5f, 18, UiTheme.Palette("text"), 4, true);
        Board.DrawCircle(centre + Vector2.FromAngle(turned - Mathf.Pi / 2) * 28, 5, UiTheme.Palette("text"), true, -1, true);
        Board.DrawCircle(centre, 6, ink, true, -1, true);

        // The arm swings in as the tune is played.
        var hinge = box.Position + new Vector2(284, 44);
        var needle = centre + Vector2.FromAngle(-0.62f + 0.22f * played) * Mathf.Lerp(126, 66, played);
        Board.DrawLine(hinge, needle, UiTheme.Palette("text"), 15, true);
        Board.DrawLine(hinge, needle, ink, 8, true);
        Board.DrawCircle(hinge, 21, ink, true, -1, true);
        Board.DrawCircle(hinge, 11, red, true, -1, true);
        Board.DrawCircle(needle, 11, ink, true, -1, true);
        Board.DrawArc(needle, 11, 0, Mathf.Tau, 24, UiTheme.Palette("text"), 3, true);
    }

    /// <summary>One moment of the held note, <paramref name="shown"/> of it painted, with a dot on every crest.</summary>
    private void PaintStrip(float y, float waves, float shown)
    {
        var ink = UiTheme.Palette("ink");
        var box = new Rect2(Mirror(Right, RightWidth), y, RightWidth, StripHeight);
        Board.DrawRect(box, UiTheme.Palette("text").Lerp(UiTheme.Palette("card"), 0.3f));
        var middle = y + StripHeight / 2;
        Board.DrawLine(new Vector2(box.Position.X, middle), new Vector2(box.End.X, middle), ink with { A = 0.3f }, 1.5f);
        const int fine = 240;
        var points = new List<Vector2>();
        for (var i = 0; i <= fine * shown; i++)
        {
            points.Add(At(i / (float)fine));
        }

        if (points.Count > 1)
        {
            Board.DrawPolyline([.. points], ink, 4, true);
        }

        for (var crest = 0.25f; crest < waves; crest++)
        {
            if (crest / waves <= shown)
            {
                Board.DrawCircle(At(crest / waves), 6, UiTheme.Palette("accent"), true, -1, true);
            }
        }

        Board.DrawRect(box, ink, false, 3);

        Vector2 At(float along) => new(Mirror(Right + along * RightWidth), middle - Mathf.Sin(along * waves * Mathf.Tau) * StripHeight * 0.33f);
    }

    /// <summary>How long the tune lasts at each speed, on one scale of seconds, with the forecast's mark over it.</summary>
    private void PaintLengths()
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        const float start = Right + 160;
        var second = (Board.Size.X - 22 - start) / LongestLength;
        var foot = Top + 342;
        float X(float seconds) => Mirror(start + seconds * second);
        Board.DrawLine(new Vector2(X(0), foot), new Vector2(X(LongestLength), foot), ink, 3);
        var font = UiTheme.Shared.GetFont("font", "OptionLabel");
        for (var s = 0; s <= LongestLength; s++)
        {
            Board.DrawLine(new Vector2(X(s), foot - 8), new Vector2(X(s), foot + 4), ink, 3);
            Board.DrawString(font, new Vector2(X(s) - 30, foot + 28), Number(s), HorizontalAlignment.Center, 60, 22, ink);
        }

        Bar(Top + FullBar - BarHeight / 2, RecordTune.Seconds, ink);
        if (_heard is { } heard)
        {
            Board.DrawCircle(new Vector2(X(heard * RecordTune.Seconds), Top + FullBar), 13, red, true, -1, true);
        }

        var lasts = Duration * Progress;
        if (lasts > 0)
        {
            var above = Top + SlowBar - BarHeight / 2;
            Bar(above, lasts, red);
            for (var at = 0.25f; at < lasts; at += 0.25f)
            {
                // Hatched, so that the two bars differ without their colours.
                Board.DrawLine(new Vector2(X(at), above), new Vector2(X(at), above + BarHeight), UiTheme.Palette("text"), 3);
            }
        }

        if (Play.PlaceOf(RecordsMechanic.Length) is { } mark)
        {
            var x = X(int.Parse(mark, CultureInfo.InvariantCulture));
            Board.DrawDashedLine(new Vector2(x, Top + 264), new Vector2(x, foot), red, 4, 7);
            MachineDraw.Pointer(Board, new Vector2(x, Top + 270), Vector2.Down);
        }

        void Bar(float y, float seconds, Color colour)
        {
            var width = seconds * second;
            Board.DrawRect(new Rect2(Mirror(start, width), y, width, BarHeight), colour);
        }
    }

    /// <summary>A small disc with a triangle on it.</summary>
    private void DrawListen(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var box = new Rect2(Vector2.Zero, on.Size).Grow(-3);
        on.DrawRect(box, UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), on.IsHovered() ? 0.9f : 0.5f));
        on.DrawRect(box, ink, false, 2);
        var at = new Vector2(on.IsLayoutRtl() ? on.Size.X - 32 : 32, on.Size.Y / 2);
        on.DrawCircle(at, 17, ink, true, -1, true);
        if (_heard is null)
        {
            on.DrawColoredPolygon([at + new Vector2(-5, -9), at + new Vector2(10, 0), at + new Vector2(-5, 9)], UiTheme.Palette("text"));
        }
        else
        {
            on.DrawRect(new Rect2(at - new Vector2(7, 7), new Vector2(14, 14)), UiTheme.Palette("text"));
        }
    }

    /// <summary>The crank that winds it.</summary>
    private void DrawHandle(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var hub = new Vector2(on.Size.X / 2 - 18, 42);
        var angle = -0.7f + (UiTheme.ReducedMotion ? 0 : Progress * Duration * 2.4f);
        var grip = hub + Vector2.FromAngle(angle) * new Vector2(44, 24);
        on.DrawCircle(hub, 17, ink, true, -1, true);
        on.DrawLine(hub, grip, ink, 9, true);
        on.DrawLine(grip, grip + new Vector2(26, 0), UiTheme.Palette(Play.CanWork || Play.Settled ? "accent" : "ink"), 17, true);
        on.DrawCircle(hub, 6, UiTheme.Palette("card"), true, -1, true);
        DrawLatch(on, hub);
    }
}
