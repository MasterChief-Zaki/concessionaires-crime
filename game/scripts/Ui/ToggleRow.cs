using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A two-word toggle (no switch widget): the chosen word has a small crimson brush behind
/// it, always on. Changing the value wipes the new one in. Words are translation keys.
/// </summary>
public partial class ToggleRow : OptionRow
{
    private readonly string[] _keys;
    private readonly Func<int> _get;
    private readonly Action<int> _set;
    private readonly ToggleChoice[] _choices = new ToggleChoice[2];
    private int _shown = -1;

    public ToggleRow(string labelKey, string firstKey, string secondKey, Func<int> get, Action<int> set)
        : base(labelKey)
    {
        _keys = [firstKey, secondKey];
        _get = get;
        _set = set;
    }

    public ToggleRow()
        : this(string.Empty, string.Empty, string.Empty, () => 0, _ => { })
    {
    }

    public override void Refresh()
    {
        if (_choices[0] is null)
        {
            return;
        }

        var index = _get();
        var animate = _shown >= 0 && index != _shown;
        for (var i = 0; i < _choices.Length; i++)
        {
            _choices[i].Select(i == index, animate);
        }

        _shown = index;
    }

    protected override void BuildControl(HBoxContainer row)
    {
        var words = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
        words.AddThemeConstantOverride("separation", 6);
        row.AddChild(words);
        for (var i = 0; i < _choices.Length; i++)
        {
            var index = i;
            _choices[i] = new ToggleChoice(_keys[i], () =>
            {
                GrabFocus();
                _set(index);
            });
            words.AddChild(_choices[i]);
        }
    }

    protected override void Step(int direction, bool fine) => _set(direction < 0 ? 0 : 1);

    protected override void Accept() => _set(1 - _get());
}
