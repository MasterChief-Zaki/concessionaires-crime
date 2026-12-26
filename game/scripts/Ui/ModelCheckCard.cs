using System;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The menu's card for a new Campaign when the model check has something to say: that it is still under way, or why the
/// prologue has not begun (no key, no credit, a model that does not answer...). Try again is at the end, Back at the
/// start, and between them the options, where a key goes. A check that passes at once never shows it.
/// </summary>
public partial class ModelCheckCard : MenuPanel
{
    private Label _status = null!;
    private CardButton _back = null!;
    private CardButton _options = null!;
    private CardButton _retry = null!;
    private bool _optionsFirst;

    /// <summary>Try again was pressed, or Begin under a mere warning.</summary>
    public event Action? RetryRequested;

    /// <summary>Options was pressed.</summary>
    public event Action? OptionsRequested;

    public CardButton RetryButton => _retry;

    /// <summary>What the card says: a translation key, or text already in the player's language.</summary>
    public string Status => _status.Text;

    protected override float CardWidth => 820;

    public override void _Ready()
    {
        base._Ready();
        AddHeader("ui.menu.campaign");
        _status = new Label
        {
            Name = "Status",
            ThemeTypeVariation = "OptionLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 22);
        margin.AddThemeConstantOverride("margin_right", 22);
        margin.AddChild(_status);
        Body.AddChild(margin);
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 26), MouseFilter = MouseFilterEnum.Ignore });

        // The default button sits at the end edge, the secondary ones at the start.
        var buttons = new HBoxContainer { Name = "Buttons" };
        Body.AddChild(buttons);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        _back = AddPanelButton(buttons, "ui.common.back", RequestClose);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(26, 0) });
        _options = AddPanelButton(buttons, "ui.menu.options", () => OptionsRequested?.Invoke());
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _retry = AddPanelButton(buttons, "ui.case.retry", () => RetryRequested?.Invoke());
        _retry.Name = "RetryButton";
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12), MouseFilter = MouseFilterEnum.Ignore });
        ShowChecking();
    }

    public override void FocusFirst() => (_retry.Disabled ? _back : _optionsFirst ? _options : _retry).GrabFocus();

    /// <summary>The check is under way: only Back, which stops it.</summary>
    public void ShowChecking()
    {
        _retry.Text = "ui.case.retry";
        Show("ui.topic.checking", failed: false, optionsFirst: false);
    }

    /// <summary>
    /// The check stopped the start: says why, with the focus on what helps. Under a warning the last button goes on, so it
    /// says Begin.
    /// </summary>
    public void ShowProblem(CampaignGate.Verdict verdict)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        _retry.Text = verdict.OnlyWarns ? "ui.topic.begin" : "ui.case.retry";
        Show(verdict.Message, failed: true, optionsFirst: verdict.NoKey);
    }

    private void Show(string message, bool failed, bool optionsFirst)
    {
        _status.Text = message;
        _status.AddThemeColorOverride("font_color", failed ? UiTheme.Palette("accent") : UiTheme.Palette("ink") with { A = 0.78f });
        foreach (var button in new[] { _options, _retry })
        {
            button.Disabled = !failed;
            button.FocusMode = failed ? FocusModeEnum.All : FocusModeEnum.None;
        }

        _optionsFirst = optionsFirst;
        if (Visible)
        {
            FocusFirst();
        }
    }
}
