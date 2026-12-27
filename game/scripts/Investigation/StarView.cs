using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The Height of a Star: on one side the round Earth with a traveller and the traveller's horizon, on the other the sky
/// as it is seen from there. The player chooses a place, tilts the sight to where the Pole Star will stand, and sets
/// off from the equator: the horizon tilts on the Earth while the star climbs in the sky, by the same arc.
/// </summary>
public partial class StarView : MachineView
{
    private const float Pictures = 340;
    private const float Tall = 640;
    private const float Split = 486;
    private const float Radius = 184;
    private const float SkyRadius = 222;
    private const float RowHeight = 50;
    private const float Caption = 42;

    /// <summary>Small stars that turn with the sky: degrees from the Pole Star towards the zenith, and how far out they are drawn.</summary>
    private static readonly (float Off, float Out)[] Others = [(17, 0.72f), (-21, 0.86f), (34, 0.9f), (-9, 0.48f), (52, 0.6f), (-46, 0.62f), (68, 0.8f), (-66, 0.88f), (27, 0.42f)];

    private readonly List<MachinePart> _places = [];
    private readonly List<MachinePart> _heights = [];
    private readonly Label _from = MachineDraw.Caption("From");
    private readonly Label _sky = MachineDraw.Caption("Sky");
    private readonly Label _place = MachineDraw.Caption("PlaceRow");
    private readonly Label _height = MachineDraw.Caption("HeightRow");

    public StarView(MachinePlay play)
        : base(play, "ui.star.go", "ui.knight.again")
    {
        Name = "StarView";
    }

    public override Control FirstControl => Play.Settled ? Handle : _places.First(p => p.Name == $"{StarMechanic.Place}_{Play.PlaceOf(StarMechanic.Place)}");

    protected override float Duration => 3.4f;

    private float Top => Mathf.Max(0, (BoardHeight - Tall) / 2);

    private float Goal => float.Parse(Play.PlaceOf(StarMechanic.Place)!, CultureInfo.InvariantCulture);

    /// <summary>Where the traveller is now.</summary>
    private float Latitude => Goal * Progress;

    protected override void Build()
    {
        Row(_places, StarMechanic.Place, Machine.Machine.Settings(Play.Hand)[0].Values);
        Row(_heights, StarMechanic.Height, Machine.Machine.Marks(Play.Hand)[0].Values);
        foreach (var label in new[] { _from, _sky, _place, _height })
        {
            Board.AddChild(label);
        }

        Handle.Drawing = DrawHandle;

        void Row(List<MachinePart> row, string mark, IReadOnlyList<string> values)
        {
            foreach (var value in values)
            {
                var part = new MachinePart { Name = $"{mark}_{value}", Drawing = on => MachineDraw.Choice(on, Play.PlaceOf(mark) == value) };
                part.Pressed += () => Choose(mark, value);
                row.Add(part);
                Board.AddChild(part);
            }
        }
    }

    protected override string Status(bool early) => Tr(
        !Play.CanWork ? "ui.star.start"
        : Progress <= 0 ? "ui.star.ready"
        : Progress < 1 ? "ui.star.going" : "ui.star.shown");

    protected override void Update()
    {
        foreach (var part in _places.Concat(_heights))
        {
            part.SetText(Degrees(part.Name.ToString().Split('_')[^1]));
        }

        var goal = Play.PlaceOf(StarMechanic.Place)!;
        _from.Text = goal switch
        {
            "0" => Tr("ui.star.equator"),
            "90" => Tr("ui.star.pole"),
            _ => Fill("ui.star.north", Degrees(goal)) + (Goal == StarMechanic.Cairo ? $" ({Tr("ui.star.cairo")})" : string.Empty),
        };
        _sky.Text = Progress >= 1 ? Fill("ui.star.stands", Degrees(Machine.Shown[StarMechanic.Height])) : Tr("ui.star.sky");
        _place.Text = Tr("ui.star.place");
        _height.Text = Tr("ui.star.height");
    }

    protected override void Arrange()
    {
        var top = Top + Pictures;
        Row(_places, top + Caption);
        Row(_heights, top + 2 * Caption + RowHeight + 2);
        MachinePart.FitTogether([.. _places, .. _heights], QuestionType);
        MachinePart.FitTogether(
            [
                (_from, Room(0, Top + Pictures - 42, Split - 16, Caption)),
                (_sky, Room(Split, Top + Pictures - 42, Board.Size.X - Split, Caption)),
                (_place, Room(0, top, Board.Size.X, Caption)),
                (_height, Room(0, top + Caption + RowHeight + 2, Board.Size.X, Caption)),
            ],
            QuestionType);
        Lay(Handle, (Board.Size.X - 260) / 2, top + 198, 260, 96);
        Handle.SetRoom(new Rect2(92, 6, 160, 84), QuestionType);
        for (var i = 0; i < _places.Count; i++)
        {
            Link(_places[i], null, _heights[i], i > 0 ? _places[i - 1] : null, i + 1 < _places.Count ? _places[i + 1] : null);
            Link(_heights[i], _places[i], Handle, i > 0 ? _heights[i - 1] : null, i + 1 < _heights.Count ? _heights[i + 1] : null);
        }

        Link(Handle, _heights[_heights.Count / 2], null, null, null);

        void Row(List<MachinePart> row, float y)
        {
            var width = (Board.Size.X - 6 * (row.Count - 1)) / row.Count;
            for (var i = 0; i < row.Count; i++)
            {
                Lay(row[i], i * (width + 6), y, width, RowHeight);
                MachineDraw.RoomBesideRing(row[i]);
            }
        }
    }

    protected override void Paint()
    {
        PaintEarth();
        PaintSky();
    }

    private Rect2 Room(float x, float y, float width, float height) => new(Mirror(x, width), y, width, height);

    private string Fill(string key, string value) => Tr(key).Replace("{0}", value, StringComparison.Ordinal);

    private string Degrees(string degrees) => Fill("ui.star.degrees", Number(int.Parse(degrees, CultureInfo.InvariantCulture)));

    private void Choose(string mark, string value)
    {
        if (!Play.Settled)
        {
            Play.Put(mark, value);
            Changed();
        }
    }

    /// <summary>A direction on the paper: degrees up from the reading direction, the other way round in Arabic.</summary>
    private Vector2 Toward(float degrees)
    {
        var (sin, cos) = Mathf.SinCos(Mathf.DegToRad(degrees));
        return new Vector2(Rtl ? -cos : cos, -sin);
    }

    /// <summary>An arc from one height to another, as <see cref="Toward"/> counts them.</summary>
    private void Arc(Vector2 centre, float radius, float from, float to, Color colour, float width)
    {
        if (to - from < 0.5f)
        {
            return;
        }

        var points = Enumerable.Range(0, 33).Select(i => centre + Toward(Mathf.Lerp(from, to, i / 32f)) * radius).ToArray();
        Board.DrawPolyline(points, colour, width, true);
    }

    /// <summary>The northern half of the Earth. The star is far above the pole: every ray to it runs beside the axis.</summary>
    private void PaintEarth()
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var card = UiTheme.Palette("card");
        var centre = new Vector2(Mirror(226), Top + Pictures - 50);
        var half = Enumerable.Range(0, 49).Select(i => centre + Toward(i * 180f / 48) * Radius).ToArray();
        Board.DrawColoredPolygon(half, card.Darkened(0.14f));
        foreach (var value in Machine.Machine.Settings(Play.Hand)[0].Values)
        {
            var at = float.Parse(value, CultureInfo.InvariantCulture);
            var side = Toward(at) * Radius;
            Board.DrawLine(centre + side, centre + new Vector2(-side.X, side.Y), ink with { A = 0.22f }, 2, true);
            Board.DrawLine(centre + side, centre + Toward(at) * (Radius + 9), ink, 4, true);
        }

        Board.DrawPolyline([.. half, half[0]], ink, 5, true);
        var star = new Vector2(centre.X, Top + 14);
        Board.DrawDashedLine(centre, star + new Vector2(0, 18), ink, 3, 9);

        // The flag at the place the journey is set for, until the traveller stands there.
        if (Goal - Latitude > 1)
        {
            var up = Toward(Goal);
            var goal = centre + up * Radius;
            Board.DrawLine(goal, goal + up * 36, ink, 4, true);
            Board.DrawColoredPolygon([goal + up * 36, goal + up * 27 + Toward(Goal + 90) * 22, goal + up * 17], red);
        }

        // The traveller, upright on the Earth, with the horizon as a flat board underfoot.
        var zenith = Toward(Latitude);
        var north = Toward(Latitude + 90);
        var feet = centre + zenith * (Radius + 3);
        Board.DrawLine(feet - north * 34, feet + north * 92, ink, 7, true);
        Board.DrawColoredPolygon([feet + north * 106, feet + north * 90 + zenith * 9, feet + north * 90 - zenith * 9], ink);
        if (Progress > 0)
        {
            var ray = feet + new Vector2(0, -60);
            Board.DrawLine(feet, ray, red, 5, true);
            Board.DrawColoredPolygon([ray + new Vector2(0, -16), ray + new Vector2(9, 0), ray + new Vector2(-9, 0)], red);

            // The same arc twice: between the equator and the traveller, and between the horizon and the star.
            Board.DrawLine(centre, centre + zenith * Radius, ink, 3, true);
            Arc(centre, 58, 0, Latitude, ink, 6);
            Arc(feet, 52, 90, 90 + Latitude, red, 6);
        }

        Board.DrawLine(feet, feet + zenith * 27, UiTheme.Palette("text"), 15, true);
        Board.DrawLine(feet, feet + zenith * 27, ink, 9, true);
        Board.DrawCircle(feet + zenith * 36, 9, UiTheme.Palette("text"), true, -1, true);
        Board.DrawCircle(feet + zenith * 36, 7, ink, true, -1, true);
        PaintStar(Board, star, 15, red);
    }

    /// <summary>The sky towards the north, from the horizon to overhead, with the sight at the forecast.</summary>
    private void PaintSky()
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var light = UiTheme.Palette("text");
        var eye = new Vector2(Mirror(Split + 92), Top + Pictures - 62);
        Vector2[] dome = [eye, .. Enumerable.Range(0, 33).Select(i => eye + Toward(i * 90f / 32) * SkyRadius)];
        Board.DrawColoredPolygon(dome, ink);
        var font = UiTheme.Shared.GetFont("font", "OptionLabel");
        foreach (var value in Machine.Machine.Marks(Play.Hand)[0].Values)
        {
            var at = float.Parse(value, CultureInfo.InvariantCulture);
            var outward = Toward(at);
            Board.DrawLine(eye + outward * (SkyRadius - 3), eye + outward * (SkyRadius + 11), ink, 4, true);
            var name = Play.Hand.Easier && value == "30" ? $" {Tr("ui.star.cairo")}" : Play.Hand.Easier && value == "90" ? $" {Tr("ui.star.pole")}" : string.Empty;
            var wide = font.GetStringSize(Degrees(value) + name, HorizontalAlignment.Left, -1, 22).X;
            var foot = eye + outward * (SkyRadius + 18) + new Vector2(0, value == "0" ? -8 : 8 + outward.Y * 4);
            var over = value == "90";
            Board.DrawString(font, foot + new Vector2((Rtl ? -wide : 0) + (over ? (Rtl ? wide / 2 : -wide / 2) : 0), over ? 4 : 0), Degrees(value) + name, HorizontalAlignment.Left, -1, 22, ink);
            if (name.Length > 0)
            {
                PaintStar(Board, eye + outward * (SkyRadius - 20), 9, light);
            }
        }

        // The whole sky turns with the horizon; what is under it cannot be seen.
        if (Progress > 0)
        {
            var seen = Mathf.Min(Progress * 6, 1);
            var height = (float)StarMechanic.HeightAt(Latitude);
            foreach (var (off, away) in Others.Where(o => height + o.Off is > 2 and < 88))
            {
                Board.DrawCircle(eye + Toward(height + off) * SkyRadius * away, 2.6f, light with { A = 0.75f * seen }, true, -1, true);
            }

            Board.DrawLine(eye, eye + Toward(height) * (SkyRadius - 48), light with { A = seen }, 3, true);
            Arc(eye, 84, 0, height, red, 7);
            PaintStar(Board, eye + Toward(height) * (SkyRadius - 28), 17, light with { A = seen });
        }

        Board.DrawLine(new Vector2(Mirror(Split + 26), eye.Y + 3), new Vector2(Mirror(Board.Size.X - 24), eye.Y + 3), ink, 7);
        if (Play.PlaceOf(StarMechanic.Height) is { } mark)
        {
            // The sight: a tube with its pointer on the scale.
            var along = Toward(float.Parse(mark, CultureInfo.InvariantCulture));
            Board.DrawLine(eye + along * 18, eye + along * 132, light, 19, true);
            Board.DrawLine(eye + along * 21, eye + along * 129, red, 13, true);
            Board.DrawDashedLine(eye + along * 136, eye + along * (SkyRadius - 4), red.Lightened(0.35f), 4, 8);
            MachineDraw.Pointer(Board, eye + along * (SkyRadius + 1), along);
        }

        Board.DrawCircle(eye, 17, ink, true, -1, true);
        Board.DrawCircle(eye, 11, light, true, -1, true);
        Board.DrawCircle(eye, 5, ink, true, -1, true);
    }

    private static void PaintStar(CanvasItem on, Vector2 at, float size, Color colour)
    {
        for (var point = 0; point < 4; point++)
        {
            var tip = Vector2.FromAngle(point * Mathf.Pi / 2);
            var side = tip.Orthogonal() * size * 0.24f;
            on.DrawColoredPolygon([at + tip * size, at + side, at - side], colour);
        }

        on.DrawCircle(at, size * 0.34f, colour, true, -1, true);
    }

    /// <summary>A felucca with its slanting sail.</summary>
    private void DrawHandle(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var box = new Rect2(Vector2.Zero, on.Size).Grow(-3);
        on.DrawRect(box, UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), on.IsHovered() ? 0.9f : 0.5f));
        on.DrawRect(box, ink, false, 2);
        var ahead = Rtl ? -1 : 1;
        var hull = new Vector2(on.IsLayoutRtl() ? on.Size.X - 52 : 52, 70);
        on.DrawColoredPolygon([hull + new Vector2(-32 * ahead, -7), hull + new Vector2(34 * ahead, -10), hull + new Vector2(20 * ahead, 8), hull + new Vector2(-22 * ahead, 8)], ink);
        on.DrawLine(hull + new Vector2(-2 * ahead, -8), hull + new Vector2(-2 * ahead, -46), ink, 4, true);
        on.DrawColoredPolygon(
            [hull + new Vector2(-26 * ahead, -13), hull + new Vector2(14 * ahead, -58), hull + new Vector2(22 * ahead, -15)],
            UiTheme.Palette(Play.CanWork || Play.Settled ? "accent" : "ink"));
        DrawLatch(on, hull + new Vector2(0, -26));
    }
}
