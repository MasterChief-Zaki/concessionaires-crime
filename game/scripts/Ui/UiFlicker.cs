using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// Act III's failing tubes: every 4 to 9 seconds (at random) the parent UI drops to 82%
/// for two frames, then 95% for one. Does nothing in other acts or with Steady interface on.
/// </summary>
public partial class UiFlicker : Node
{
    private readonly RandomNumberGenerator _rng = new();
    private double _wait;
    private int _frame = -1;

    public override void _Ready() => _wait = _rng.RandfRange(4f, 9f);

    public override void _Process(double delta)
    {
        if (GetParent() is not CanvasItem target)
        {
            return;
        }

        if (UiTheme.Constant("flicker", "Palette") == 0 || UiTheme.SteadyInterface)
        {
            target.Modulate = Colors.White;
            _frame = -1;
            return;
        }

        if (_frame >= 0)
        {
            _frame++;
            target.Modulate = new Color(1, 1, 1, _frame < 2 ? 0.82f : _frame < 3 ? 0.95f : 1f);
            if (_frame >= 3)
            {
                _frame = -1;
                _wait = _rng.RandfRange(4f, 9f);
            }

            return;
        }

        _wait -= delta;
        if (_wait <= 0)
        {
            _frame = 0;
            target.Modulate = new Color(1, 1, 1, 0.82f);
        }
    }
}
