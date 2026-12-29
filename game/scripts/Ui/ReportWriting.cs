using System;
using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The lines of the report coming one after another, as if written: words letter by letter, rules and signs at once.
/// Lines come in the order they were added and share <see cref="Seconds"/>, the long ones more of it.
/// </summary>
public sealed class ReportWriting
{
    /// <summary>How long all the lines take.</summary>
    public const double Seconds = 2.4;

    private const int ShortLine = 6;
    private const int LongLine = 45;

    private readonly List<(double From, double Weight, Action<float> Show)> _lines = [];
    private double _weight;
    private int _next;
    private double _time;

    public bool IsDone => _next >= _lines.Count;

    /// <summary>Adds words, not yet written.</summary>
    public T Words<T>(T words)
        where T : Control
    {
        var (length, show) = words switch
        {
            Label label => (label.Text.Length, new Action<float>(ratio => label.VisibleRatio = ratio)),
            RichTextLabel paragraph => (paragraph.GetTotalCharacterCount(), ratio => paragraph.VisibleRatio = ratio),
            _ => throw new ArgumentException("Only words are written.", nameof(words)),
        };
        Add(Math.Clamp(length, ShortLine, LongLine), show);
        return words;
    }

    /// <summary>Adds a rule, a box or a sign, not yet drawn. What lies in it comes with its own line.</summary>
    public T Rule<T>(T drawn)
        where T : CanvasItem
    {
        Add(2, ratio => drawn.Modulate = drawn.Modulate with { A = ratio });
        return drawn;
    }

    public void Add(double weight, Action<float> show)
    {
        ArgumentNullException.ThrowIfNull(show);
        _lines.Add((_weight, weight, show));
        _weight += weight;
        show(0f);
    }

    public void Advance(double seconds)
    {
        _time += seconds;
        var reached = _time / Seconds * _weight;
        while (!IsDone && _lines[_next] is var line)
        {
            var ratio = (float)Math.Clamp((reached - line.From) / line.Weight, 0, 1);
            line.Show(ratio);
            if (ratio < 1)
            {
                return;
            }

            _next++;
        }
    }

    public void Finish()
    {
        for (; !IsDone; _next++)
        {
            _lines[_next].Show(1f);
        }
    }
}
