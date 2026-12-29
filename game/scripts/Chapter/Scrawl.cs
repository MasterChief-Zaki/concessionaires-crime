using System;
using System.Collections.Generic;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Chapter;

/// <summary>
/// A page closely written in a quick hand, for the leaves that pass. It is no text: loops, stems and gaps, line after line,
/// to be seen for a moment and not read.
/// </summary>
public partial class Scrawl : Control
{
    private const float LineHeight = 31f;

    private readonly ulong _seed;
    private readonly bool _fromRight;

    public Scrawl(Rect2 area, ulong seed, bool fromRight)
    {
        LayoutDirection = LayoutDirectionEnum.Ltr;
        Size = area.Size;
        Position = area.Position;
        MouseFilter = MouseFilterEnum.Ignore;
        _seed = seed;
        _fromRight = fromRight;
    }

    public Scrawl()
    {
    }

    public override void _Draw()
    {
        var dice = new RandomNumberGenerator { Seed = _seed };
        var ink = UiTheme.Palette("ink");
        var y = LineHeight;
        var paragraph = dice.RandiRange(5, 9);
        while (y < Size.Y)
        {
            var last = --paragraph == 0;
            var x = 0f;
            var end = Size.X * (last ? dice.RandfRange(0.3f, 0.8f) : dice.RandfRange(0.95f, 1f));
            while (x < end)
            {
                x = Word(dice, x, y, Mathf.Min(end, x + dice.RandfRange(18, 98)), ink with { A = dice.RandfRange(0.72f, 0.94f) }) + dice.RandfRange(9, 15);
            }

            y += last ? LineHeight * 1.7f : LineHeight;
            if (last)
            {
                paragraph = dice.RandiRange(4, 10);
            }
        }
    }

    /// <summary>One stroke of the pen from <paramref name="x"/> to <paramref name="end"/>, and the dots over it.</summary>
    private float Word(RandomNumberGenerator dice, float x, float y, float end, Color ink)
    {
        var points = new List<Vector2>();
        var phase = 0f;
        var tall = 1f;
        while (x < end)
        {
            if (phase >= Mathf.Tau)
            {
                phase -= Mathf.Tau;
                tall = dice.Randf() < 0.2f ? dice.RandfRange(2.1f, 2.8f) : dice.Randf() < 0.12f ? -dice.RandfRange(1.2f, 2f) : dice.RandfRange(0.7f, 1.15f);
            }

            var up = 4.4f * tall * (1 - Mathf.Cos(phase));
            points.Add(At(x + (3.1f * Mathf.Sin(phase)) + (up * 0.22f), y - up));
            phase += 0.62f;
            x += 0.86f;
        }

        if (points.Count > 1)
        {
            DrawPolyline([.. points], ink, 1.7f, antialiased: true);
        }

        for (var dots = dice.RandiRange(0, 2); dots > 0; dots--)
        {
            DrawCircle(At(end - dice.RandfRange(4, Math.Max(5, points.Count * 0.6f)), y - dice.RandfRange(14, 19)), 1.5f, ink);
        }

        return end;
    }

    private Vector2 At(float x, float y) => new(_fromRight ? Size.X - x : x, y);
}
