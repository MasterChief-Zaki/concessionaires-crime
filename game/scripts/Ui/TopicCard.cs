using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The topic screen's card: the title on the crimson band, the two lines to fill in, a status
/// line for the model check and its errors, then Back at the start and Begin at the end.
/// </summary>
public partial class TopicCard : MenuPanel
{
    private FieldRow _topic = null!;
    private FieldRow _name = null!;
    private Label _status = null!;
    private CardButton _back = null!;
    private CardButton _begin = null!;
    private StatusKind _statusKind;

    public enum StatusKind
    {
        None,
        Working,
        Error,
    }

    /// <summary>Begin was pressed with both lines filled in: the topic and the investigator's name.</summary>
    public event Action<string, string>? BeginRequested;

    protected override float CardWidth => 860;

    public override void _Ready()
    {
        base._Ready();
        AddHeader("ui.topic.title");

        _topic = new FieldRow("ui.topic.prompt", TopicScreen.TopicLimit);
        _name = new FieldRow("ui.topic.name", TopicScreen.NameLimit);
        Body.AddChild(Indent(_topic));
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 26), MouseFilter = MouseFilterEnum.Ignore });
        Body.AddChild(Indent(_name));

        _status = new Label
        {
            Name = "Status",
            ThemeTypeVariation = "OptionLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false,
        };
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18), MouseFilter = MouseFilterEnum.Ignore });
        Body.AddChild(Indent(_status));
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18), MouseFilter = MouseFilterEnum.Ignore });

        // The default button sits at the end edge, the secondary one at the start.
        var buttons = new HBoxContainer();
        Body.AddChild(buttons);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        _back = AddPanelButton(buttons, "ui.common.back", RequestClose);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _begin = AddPanelButton(buttons, "ui.topic.begin", OnBegin);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12) });

        _topic.Field.TextSubmitted += _ => _name.Field.GrabFocus();
        _name.Field.TextSubmitted += _ => OnBegin();
        _topic.Field.TextChanged += _ => ClearRequiredNote();
        _name.Field.TextChanged += _ => ClearRequiredNote();
        UiTheme.Changed += RecolourStatus;
        WireFocus();
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        UiTheme.Changed -= RecolourStatus;
    }

    /// <summary>The first line still empty, or Begin when both are filled in.</summary>
    public override void FocusFirst()
    {
        Control target = _topic.Value.Length == 0 ? _topic.Field : _name.Value.Length == 0 ? _name.Field : _begin;
        target.GrabFocus();
    }

    public void FocusBegin() => _begin.GrabFocus();

    /// <summary>The topic's line, to change what it says.</summary>
    public void FocusTopic() => _topic.Field.GrabFocus();

    /// <summary>TEST TOOL: presses Begin.</summary>
    public void DebugBegin() => OnBegin();

    /// <summary>What is written on the two lines.</summary>
    public (string Topic, string Name) Lines => (_topic.Value, _name.Value);

    /// <summary>The status line's text or key, when it shows.</summary>
    public string? Status => _status.Visible ? _status.Text : null;

    /// <summary>Debug captures: fills both lines and focuses Begin.</summary>
    public void Fill(string topic, string name)
    {
        _topic.Field.Text = topic;
        _name.Field.Text = name;
        _begin.GrabFocus();
    }

    /// <summary>
    /// While the model is checked: the lines are read-only, Begin is off and focus rests on
    /// Back, which cancels the check.
    /// </summary>
    public void SetBusy(bool busy)
    {
        _topic.Field.Editable = !busy;
        _name.Field.Editable = !busy;
        _begin.Disabled = busy;
        _begin.FocusMode = busy ? FocusModeEnum.None : FocusModeEnum.All;
        if (busy)
        {
            _back.GrabFocus();
        }
    }

    /// <summary>Shows a line: a translation key, or text already translated and filled in (a wait, a count of requests).</summary>
    public void ShowStatus(string key, StatusKind kind)
    {
        _statusKind = kind;
        _status.Text = key;
        _status.Visible = kind != StatusKind.None;
        RecolourStatus();
    }

    private void OnBegin()
    {
        if (_begin.Disabled)
        {
            return;
        }

        if (_topic.Value.Length == 0 || _name.Value.Length == 0)
        {
            ShowStatus("ui.topic.required", StatusKind.Error);
            FocusFirst();
            return;
        }

        BeginRequested?.Invoke(_topic.Value, _name.Value);
    }

    private void ClearRequiredNote()
    {
        if (_status.Text == "ui.topic.required" && _topic.Value.Length > 0 && _name.Value.Length > 0)
        {
            ShowStatus(string.Empty, StatusKind.None);
        }
    }

    private void RecolourStatus()
    {
        var ink = UiTheme.Palette("ink");
        _status.AddThemeColorOverride("font_color", _statusKind == StatusKind.Error ? UiTheme.Palette("accent") : ink with { A = 0.78f });
    }

    /// <summary>
    /// Down the card: topic, name, then the buttons; the list stops at its ends. Left and right
    /// between Back and Begin are left to Godot's search by position, so they follow RTL.
    /// </summary>
    private void WireFocus()
    {
        static void Link(Control from, Control up, Control down)
        {
            from.FocusNeighborTop = from.GetPathTo(up);
            from.FocusNeighborBottom = from.GetPathTo(down);
        }

        Link(_topic.Field, _topic.Field, _name.Field);
        Link(_name.Field, _topic.Field, _begin);
        Link(_back, _name.Field, _back);
        Link(_begin, _name.Field, _begin);
        _topic.Field.FocusNext = _topic.Field.GetPathTo(_name.Field);
        _name.Field.FocusNext = _name.Field.GetPathTo(_begin);
        _begin.FocusNext = _begin.GetPathTo(_back);
        _back.FocusNext = _back.GetPathTo(_topic.Field);
        _topic.Field.FocusPrevious = _topic.Field.GetPathTo(_back);
        _name.Field.FocusPrevious = _name.Field.GetPathTo(_topic.Field);
        _begin.FocusPrevious = _begin.GetPathTo(_name.Field);
        _back.FocusPrevious = _back.GetPathTo(_begin);
    }

    private static MarginContainer Indent(Control child)
    {
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 22);
        margin.AddThemeConstantOverride("margin_right", 22);
        margin.AddChild(child);
        return margin;
    }
}
