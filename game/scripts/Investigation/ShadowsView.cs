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
/// The Growing Shadow: from the side a lamp, a paper heron on a rail with studs, and the cloth; beside it the cloth from
/// the front, with a strip for each stud on which the player chalks a height. Both have one scale, so the ray that
/// grazes the heron's crest runs on to the top of its shadow. Each shadow stays on its strip.
/// </summary>
public partial class ShadowsView : MachineView
{
    private const float LampX = 40;
    private const float ClothX = 474;
    private const float RulerWidth = 54;
    private const float StripsLeft = ClothX + RulerWidth + 6;
    private const float PerCm = (ClothX - LampX) / ShadowsMechanic.LampToClothCm;
    private const float Tallest = 42;

    private readonly List<MachineScale> _strips = [];

    public ShadowsView(MachinePlay play)
        : base(play, "ui.shadows.slide", "ui.shadows.back")
    {
        Name = "ShadowsView";
    }

    public override Control FirstControl => Play.Settled ? Handle : _strips[0];

    protected override float Duration => 3.4f;

    private float Floor => BoardHeight - 168;

    /// <summary>The height of a centimetre, larger than its length on the rail, which leaves every ray straight and every ratio as it is.</summary>
    private float Tall => Mathf.Min(11, (Floor - 10) / Tallest);

    private float LastStud => _strips.Min(s => Cm(s));

    /// <summary>How far the heron stands from the lamp, in centimetres. The still pictures stop at the studs.</summary>
    private float FromLamp
    {
        get
        {
            if (UiTheme.ReducedMotion && Progress > 0)
            {
                return Cm(_strips[Math.Clamp(Mathf.CeilToInt(Progress * _strips.Count - 0.01f) - 1, 0, _strips.Count - 1)]);
            }

            return Mathf.Lerp(ShadowsMechanic.LampToClothCm, LastStud, Progress);
        }
    }

    protected override void Build()
    {
        foreach (var mark in Machine.Machine.Marks(Play.Hand))
        {
            var strip = new MachineScale(mark.Values, () => Play.PlaceOf(mark.Id)) { Name = "Strip_" + mark.Id };
            strip.Drawing = _ => DrawStrip(strip, mark.Id);
            strip.Chosen += height =>
            {
                Play.Put(mark.Id, height);
                Changed();
            };
            _strips.Add(strip);
            Board.AddChild(strip);
        }

        Handle.Drawing = DrawHandle;
    }

    protected override string Status(bool early) => Tr(
        !Play.CanWork ? "ui.shadows.start"
        : Progress <= 0 ? "ui.shadows.ready"
        : Progress < 1 ? "ui.shadows.slides" : "ui.shadows.end").Replace("{0}", Number(ShadowsMechanic.BirdCm), StringComparison.Ordinal);

    protected override void Update()
    {
        foreach (var strip in _strips)
        {
            strip.Locked = Play.Settled;
        }
    }

    protected override void Arrange()
    {
        var wide = (Board.Size.X - StripsLeft) / _strips.Count;
        for (var i = 0; i < _strips.Count; i++)
        {
            _strips[i].Measure = (Floor, Tall);
            Lay(_strips[i], StripsLeft + i * wide, 0, wide, Floor + 12);
            Link(_strips[i], _strips[i], _strips[i], i == 0 ? _strips[i] : _strips[i - 1], i + 1 < _strips.Count ? _strips[i + 1] : Handle);
        }

        Lay(Handle, (ClothX - 240) / 2, Floor + 58, 240, 106);
        Handle.SetRoom(new Rect2(8, 52, 224, 48), QuestionType);
        Link(Handle, Handle, null, _strips[^1], Handle);
    }

    protected override void Paint()
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var cream = UiTheme.Palette("text");
        var bird = LampX + FromLamp * PerCm;
        var shadow = (float)ShadowsMechanic.Shadow(FromLamp) * Tall;
        var crest = new Vector2(Mirror(bird), Floor - ShadowsMechanic.BirdCm * Tall);
        var lamp = new Vector2(Mirror(LampX), Floor);
        var top = new Vector2(Mirror(ClothX), Floor - shadow);

        // The light, and the dark behind the heron: both bounded by straight rays from one point.
        Board.DrawColoredPolygon([lamp, new Vector2(Mirror(ClothX), Floor - Tallest * Tall), new Vector2(Mirror(ClothX), Floor)], cream with { A = 0.75f });
        if (ClothX - bird > 2)
        {
            Board.DrawColoredPolygon([crest, top, new Vector2(Mirror(ClothX), Floor), new Vector2(Mirror(bird), Floor)], ink with { A = 0.22f });
        }

        Board.DrawLine(lamp, crest, red, 3, true);
        Board.DrawDashedLine(crest, top, red, 3, 9, true, true);

        // The rail with its studs, each with its distance from the lamp.
        var font = UiTheme.Shared.GetFont("font", "OptionLabel");
        Board.DrawLine(new Vector2(Mirror(LampX - 26), Floor + 4), new Vector2(Mirror(ClothX + 4), Floor + 4), ink, 8);
        foreach (var strip in _strips)
        {
            var x = Mirror(LampX + Cm(strip) * PerCm);
            Board.DrawCircle(new Vector2(x, Floor + 4), 8, UiTheme.Palette("card").Darkened(0.28f), true, -1, true);
            Board.DrawArc(new Vector2(x, Floor + 4), 8, 0, Mathf.Tau, 24, ink, 3, true);
            Write(x, Floor + 40, Number((int)Cm(strip)), 80);
        }

        Write(Mirror(ClothX - 14), Floor + 40, Number(ShadowsMechanic.LampToClothCm), 80);

        DrawLamp(lamp);
        DrawHeron(Board, new Vector2(Mirror(bird), Floor), ShadowsMechanic.BirdCm * Tall, Rtl ? -1 : 1, ink);
        Board.DrawLine(new Vector2(Mirror(ClothX), Floor - Tallest * Tall), new Vector2(Mirror(ClothX), Floor + 8), ink, 7);

        // The ruler between the two pictures belongs to both.
        var ruler = new Rect2(Mirror(ClothX + 4, RulerWidth), Floor - Tallest * Tall, RulerWidth, Tallest * Tall);
        foreach (var value in _strips[0].Values)
        {
            Write(ruler.Position.X + ruler.Size.X / 2, _strips[0].YOf(value) + 9, Number(int.Parse(value, CultureInfo.InvariantCulture)), RulerWidth);
        }

        // Under every strip its stud, what was chalked and what the cloth showed.
        foreach (var strip in _strips)
        {
            var x = strip.Position.X + strip.Size.X / 2;
            Write(x, Floor + 40, Centimetres(strip.Name.ToString()["Strip_".Length..]), strip.Size.X);
            var outward = Rtl ? 1 : -1;
            MachineScale.DrawPointer(Board, x + outward * 44, Floor + 74, -outward);
            Write(x - outward * 16, Floor + 83, Play.PlaceOf(strip.Name.ToString()["Strip_".Length..]) is { } mark ? Number(int.Parse(mark, CultureInfo.InvariantCulture)) : "—", 60);
            DrawHeron(Board, new Vector2(x + outward * 32, Floor + 132), 36, Rtl ? -1 : 1, ink);
            Write(x - outward * 16, Floor + 125, Reached(strip) ? Number(int.Parse(Machine.Shown[strip.Name.ToString()["Strip_".Length..]], CultureInfo.InvariantCulture)) : "—", 60);
        }

        void Write(float x, float y, string text, float room) =>
            Board.DrawString(font, new Vector2(x - room / 2, y), text, HorizontalAlignment.Center, room, 26, ink);
    }

    private static float Cm(MachineScale strip) => float.Parse(strip.Name.ToString()["Strip_".Length..], CultureInfo.InvariantCulture);

    /// <summary>Whether the heron has come as near as this strip's stud: its shadow is then left on the cloth.</summary>
    private bool Reached(MachineScale strip) => Progress > 0 && FromLamp <= Cm(strip) + 0.01f;

    private string Centimetres(string cm) => Tr("ui.lever.cm").Replace("{0}", Number(int.Parse(cm, CultureInfo.InvariantCulture)), StringComparison.Ordinal);

    private void DrawLamp(Vector2 flame)
    {
        var ink = UiTheme.Palette("ink");
        var away = Rtl ? 1 : -1;
        foreach (var ray in Enumerable.Range(0, 7))
        {
            var along = Vector2.FromAngle(Mathf.Pi + ray * Mathf.Pi / 6);
            Board.DrawLine(flame + along * 17, flame + along * 26, UiTheme.Palette("accent"), 3, true);
        }

        Board.DrawColoredPolygon([flame + new Vector2(0, -18), flame + new Vector2(9, -2), flame + new Vector2(5, 7), flame + new Vector2(-5, 7), flame + new Vector2(-9, -2)], UiTheme.Palette("accent"));
        Board.DrawColoredPolygon([flame + new Vector2(-18, 8), flame + new Vector2(18, 8), flame + new Vector2(11, 26), flame + new Vector2(-11, 26)], ink);
        Board.DrawLine(flame + new Vector2(away * 16, 12), flame + new Vector2(away * 27, 6), ink, 4, true);
    }

    /// <summary>A heron cut from card, as tall as told from its feet to the tip of its crest.</summary>
    private static void DrawHeron(CanvasItem on, Vector2 feet, float height, int facing, Color colour)
    {
        // It looks towards the lamp.
        Vector2 At(float x, float y) => feet + new Vector2(x * facing, -y) * height;
        on.DrawColoredPolygon([At(-0.07f, 0.55f), At(-0.03f, 0.63f), At(0.05f, 0.62f), At(0.12f, 0.53f), At(0.2f, 0.33f), At(0.1f, 0.37f), At(0.01f, 0.38f), At(-0.05f, 0.45f)], colour);
        on.DrawPolyline([At(0.02f, 0.4f), At(0.015f, 0.2f), At(0.02f, 0)], colour, Mathf.Max(1.5f, height * 0.016f), true);
        on.DrawPolyline([At(0.07f, 0.4f), At(0.08f, 0.2f), At(0.075f, 0)], colour, Mathf.Max(1.5f, height * 0.016f), true);
        on.DrawPolyline([At(-0.05f, 0.005f), At(0.1f, 0.005f)], colour, Mathf.Max(1.5f, height * 0.014f), true);
        on.DrawPolyline([At(-0.02f, 0.58f), At(-0.075f, 0.66f), At(-0.06f, 0.73f), At(-0.015f, 0.79f), At(-0.02f, 0.87f), At(-0.055f, 0.91f)], colour, height * 0.045f, true);
        on.DrawCircle(At(-0.06f, 0.915f), height * 0.036f, colour, true, -1, true);
        on.DrawColoredPolygon([At(-0.075f, 0.945f), At(-0.215f, 0.885f), At(-0.08f, 0.89f)], colour);
        on.DrawPolyline([At(-0.05f, 0.94f), At(0.02f, 0.965f), At(0.085f, 0.998f)], colour, Mathf.Max(1.5f, height * 0.014f), true);
        on.DrawPolyline([At(-0.05f, 0.925f), At(0.03f, 0.925f), At(0.1f, 0.945f)], colour, Mathf.Max(1.5f, height * 0.014f), true);
    }

    /// <summary>A strip of the cloth from the front: the shadow left at its stud, and the player's chalk line with its pointer.</summary>
    private void DrawStrip(MachineScale on, string stud)
    {
        var ink = UiTheme.Palette("ink");
        var cloth = new Rect2(1, Floor - Tallest * Tall, on.Size.X - 2, Tallest * Tall);
        on.DrawRect(cloth, UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), on.IsHovered() ? 1 : 0.75f));
        foreach (var value in on.Values)
        {
            on.DrawLine(new Vector2(1, on.YOf(value)), new Vector2(on.Size.X - 1, on.YOf(value)), ink with { A = 0.22f }, 2);
        }

        if (Reached(on))
        {
            var height = float.Parse(Machine.Shown[stud], CultureInfo.InvariantCulture) * Tall;
            DrawHeron(on, new Vector2(on.Size.X / 2, Floor), height, Rtl ? -1 : 1, ink.Lerp(UiTheme.Palette("card"), 0.14f));
        }

        on.DrawRect(cloth, ink, false, 3);
        on.DrawLine(new Vector2(0, Floor + 4), new Vector2(on.Size.X, Floor + 4), ink, 8);
        if (Play.PlaceOf(stud) is { } mark)
        {
            var outer = Rtl ? on.Size.X - 3 : 3f;
            var inward = Rtl ? -1 : 1;
            on.DrawDashedLine(new Vector2(outer + inward * 20, on.YOf(mark)), new Vector2(on.Size.X - outer, on.YOf(mark)), UiTheme.Palette("accent"), 4, 9);
            MachineScale.DrawPointer(on, outer, on.YOf(mark), inward);
        }
    }

    /// <summary>The heron's block on its rail, with the way it will go.</summary>
    private void DrawHandle(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var toLamp = Rtl ? 1 : -1;
        var middle = new Vector2(on.Size.X / 2, 30);
        on.DrawLine(middle + new Vector2(-84, 12), middle + new Vector2(84, 12), ink, 6);
        var block = middle + new Vector2(toLamp * Mathf.Lerp(-52, 52, Progress), 0);
        on.DrawRect(new Rect2(block.X - 20, block.Y - 13, 40, 24), UiTheme.Palette(Play.CanWork || Play.Settled ? "accent" : "ink"));
        if (Progress <= 0)
        {
            var tip = middle + new Vector2(toLamp * 66, -4);
            on.DrawLine(middle + new Vector2(toLamp * -18, -4), tip, ink, 4);
            on.DrawColoredPolygon([tip + new Vector2(toLamp * 14, 0), tip + new Vector2(0, -10), tip + new Vector2(0, 10)], ink);
        }

        DrawLatch(on, block);
    }
}
