using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// "Still working", in ink: three blots, as a pen leaves when it rests on blotting paper, swell
/// and soak away one after another from the reading start. Each blot has its own ragged edge.
/// Crimson by default; <c>ink</c> or <c>text</c> for other grounds. With reduced motion the blots
/// stand still and only breathe.
/// </summary>
public partial class InkBlotSpinner : Control
{
    private const int Blots = 3;
    private const float Radius = 9f;
    private const float Gap = 30f;
    private const float Period = 1.5f;
    private const int Points = 28;

    private readonly Vector2[][] _shapes = new Vector2[Blots][];
    private float _time;

    /// <summary>The palette colour the blots are drawn in.</summary>
    public string Colour { get; set; } = "accent";

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(((Blots - 1) * Gap) + (Radius * 2.6f), Radius * 2.6f);
        var random = new RandomNumberGenerator { Seed = 1951 };
        for (var b = 0; b < Blots; b++)
        {
            // A circle pushed about by three low harmonics: an ink edge, not a dot.
            var (a1, a2, a3) = (random.RandfRange(0.06f, 0.12f), random.RandfRange(0.04f, 0.09f), random.RandfRange(0.02f, 0.05f));
            var (p1, p2, p3) = (random.Randf() * Mathf.Tau, random.Randf() * Mathf.Tau, random.Randf() * Mathf.Tau);
            var shape = new Vector2[Points];
            for (var i = 0; i < Points; i++)
            {
                var angle = Mathf.Tau * i / Points;
                var r = 1f + (a1 * Mathf.Sin((2 * angle) + p1)) + (a2 * Mathf.Sin((3 * angle) + p2)) + (a3 * Mathf.Sin((5 * angle) + p3));
                shape[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
            }

            _shapes[b] = shape;
        }
    }

    public override void _Process(double delta)
    {
        if (IsVisibleInTree())
        {
            _time += (float)delta;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        var colour = UiTheme.Palette(Colour);
        var rtl = IsLayoutRtl();
        var still = UiTheme.ReducedMotion;
        for (var b = 0; b < Blots; b++)
        {
            float swell;
            float alpha;
            if (still)
            {
                swell = 0.8f;
                alpha = 0.55f + (0.25f * Mathf.Sin(_time * 1.2f));
            }
            else
            {
                // Each blot's turn comes a third of a period after the last one's.
                var phase = Mathf.PosMod((_time / Period) - (b / (float)Blots), 1f);
                var wave = Mathf.Sin(phase * Mathf.Pi);
                swell = 0.45f + (0.6f * wave);
                alpha = 0.25f + (0.75f * wave);
            }

            var x = Radius * 1.3f + (b * Gap);
            var centre = new Vector2(rtl ? Size.X - x : x, Size.Y / 2);
            var shape = _shapes[b];
            var points = new Vector2[shape.Length];
            for (var i = 0; i < shape.Length; i++)
            {
                points[i] = centre + (shape[i] * Radius * swell);
            }

            DrawColoredPolygon(points, colour with { A = alpha });
        }
    }
}
