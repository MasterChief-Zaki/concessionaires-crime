using System;
using System.Globalization;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Save;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The card Campaign (or Tutorial) opens when a save is waiting, beside the menu like Options: the entry's name on
/// the crimson band, then either Continue, with the investigator's name and topic, "n of 6 locks · saved …" and the
/// language of a case written in another one than the player's under it, or the reason the save cannot be read. A status
/// line carries the model check and its failure. Back sits at the start, New case at the end. In the Campaign, New case
/// first warns that it replaces the save and goes on when pressed again; the Tutorial's new case is only chosen after the
/// prologue, and that list warns instead.
/// Numbers and the time are in the player's digits; mirrors for Arabic.
/// </summary>
public partial class CampaignChoiceCard : MenuPanel
{
    private CardButton? _continue;
    private CardButton _newCase = null!;
    private CardButton _back = null!;
    private Label _status = null!;
    private bool _confirming;

    /// <summary>Continue was pressed.</summary>
    public event Action? ContinueRequested;

    /// <summary>New case was pressed; in the Campaign, pressed again after the warning.</summary>
    public event Action? NewCaseRequested;

    /// <summary>Which save the card is about.</summary>
    public SaveMode Mode { get; private set; }

    /// <summary>Continue, when the save can be continued.</summary>
    public CardButton? ContinueButton => _continue;

    public CardButton NewCaseButton => _newCase;

    /// <summary>The message key shown in place of Continue for a save that cannot be read, else null.</summary>
    public string? Message { get; private set; }

    /// <summary>The status line's key, when it shows.</summary>
    public string? Status => _status.Visible ? _status.Text : null;

    protected override float CardWidth => 820;

    /// <summary>
    /// Fills the card for the save of <paramref name="mode"/>: Continue for a good one, its problem otherwise. The band
    /// reads <paramref name="titleKey"/> when given (an offline case's title), else the menu entry's name.
    /// </summary>
    public void Fill(SaveMode mode, SaveLoad load, string? titleKey = null)
    {
        ArgumentNullException.ThrowIfNull(load);
        Mode = mode;
        _confirming = false;
        foreach (var child in Body.GetChildren())
        {
            Body.RemoveChild(child);
            child.QueueFree();
        }

        AddHeader(titleKey ?? (mode == SaveMode.Tutorial ? "ui.menu.tutorial" : "ui.menu.campaign"));
        _continue = null;
        Message = null;
        if (load is { Status: SaveLoadStatus.Ok, Game: { } game })
        {
            _continue = new CardButton("ui.campaign.continue") { Name = "ContinueButton" };
            _continue.Pressed += () =>
            {
                if (!_continue.Disabled)
                {
                    ContinueRequested?.Invoke();
                }
            };
            var row = new HBoxContainer();
            row.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
            row.AddChild(_continue);
            Body.AddChild(row);
            Body.AddChild(Gap(8));
            // An offline case goes on in the player's language, a written one in its own.
            var (topic, investigator) = game.OfflineCaseId is { } offline
                ? TutorialCaseLoader.TitleOf(offline, SettingsService.Instance.CurrentLocale.Code)
                : (game.Topic, game.InvestigatorName);
            Body.AddChild(Indent(Detail($"{investigator}  ·  {topic}", 0.95f, auto: true)));
            Body.AddChild(Gap(4));
            Body.AddChild(Indent(Detail(Progress(game), 0.7f, auto: false)));
            var writtenIn = OptionsPanel.WrittenInLine("ui.case.written_in", WrittenIn(load));
            if (writtenIn.Length > 0)
            {
                var line = Detail(writtenIn, 0.7f, auto: false);
                line.Name = "WrittenIn";
                Body.AddChild(Gap(4));
                Body.AddChild(Indent(line));
            }
        }
        else
        {
            Message = SaveService.MessageKey(load.Status);
            var message = new Label
            {
                Name = "Message",
                Text = Message,
                ThemeTypeVariation = "OptionLabel",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            message.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
            Body.AddChild(Indent(message));
        }

        _status = new Label
        {
            Name = "Status",
            ThemeTypeVariation = "OptionLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false,
        };
        Body.AddChild(Gap(18));
        Body.AddChild(Indent(_status));
        Body.AddChild(Gap(18));

        // The default button sits at the end edge, the secondary one at the start.
        var buttons = new HBoxContainer { Name = "Buttons" };
        Body.AddChild(buttons);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        _back = AddPanelButton(buttons, "ui.common.back", RequestClose);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _newCase = AddPanelButton(buttons, "ui.campaign.new_case", OnNewCase);
        _newCase.Name = "NewCaseButton";
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        Body.AddChild(Gap(12));
        LinkFocus();
    }

    public override void FocusFirst() => (_continue ?? _newCase).GrabFocus();

    /// <summary>While the model is checked, Continue and New case are off and focus rests on Back, which cancels it.</summary>
    public void SetBusy(bool busy)
    {
        foreach (var button in new[] { _continue, _newCase })
        {
            if (button is null)
            {
                continue;
            }

            button.Disabled = busy;
            button.FocusMode = busy ? FocusModeEnum.None : FocusModeEnum.All;
        }

        if (busy)
        {
            _back.GrabFocus();
        }
    }

    /// <summary>Shows <paramref name="key"/> on the status line, crimson for an error; an empty key hides it.</summary>
    public void ShowStatus(string key, bool error)
    {
        _status.Text = key;
        _status.Visible = key.Length > 0;
        _status.AddThemeColorOverride("font_color", error ? UiTheme.Palette("accent") : UiTheme.Palette("ink") with { A = 0.78f });
    }

    /// <summary>In the Campaign the first press warns; the second, with the warning up, goes on.</summary>
    private void OnNewCase()
    {
        if (_newCase.Disabled)
        {
            return;
        }

        if (!_confirming && Mode == SaveMode.Campaign)
        {
            _confirming = true;
            ShowStatus("ui.campaign.replace_warning", error: true);
            _newCase.GrabFocus();
            return;
        }

        NewCaseRequested?.Invoke();
    }

    /// <summary>"2 of 6 locks · saved 11/12/2026 21:40", in the player's digits.</summary>
    private string Progress(SaveGame game)
    {
        var locale = SettingsService.Instance.CurrentLocale;
        var solved = game.Progress.SolvedOrder.Count;
        var time = game.SavedAt.ToLocalTime().ToString("d/M/yyyy HH:mm", CultureInfo.InvariantCulture);
        if (NumberFormat.UsesEasternArabicDigits(locale))
        {
            time = NumberFormat.ToEasternArabic(time);
        }

        return string.Format(
            CultureInfo.InvariantCulture,
            Tr("ui.campaign.continue_detail"),
            NumberFormat.Integer(solved, locale),
            NumberFormat.Integer(game.Progress.Slots.Count, locale),
            time);
    }

    /// <summary>The one language of a case written by a model; null for an offline case, which has them all.</summary>
    private static Locale? WrittenIn(SaveLoad load) =>
        load is { Game.OfflineCaseId: null, CaseJson: { } json } ? Locales.Resolve(CaseJson.DeserializeCase(json).Locale) : null;

    private static Label Detail(string text, float alpha, bool auto)
    {
        var label = new Label
        {
            Text = text,
            ThemeTypeVariation = "OptionLabel",
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TextDirection = auto ? TextDirection.Auto : TextDirection.Inherited,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = alpha });
        return label;
    }

    /// <summary>Continue, then down to the buttons; the list stops at its ends. Left and right follow the layout.</summary>
    private void LinkFocus()
    {
        if (_continue is { } next)
        {
            next.FocusNeighborTop = next.GetPathTo(next);
            next.FocusNeighborBottom = next.GetPathTo(_newCase);
            _newCase.FocusNeighborTop = _newCase.GetPathTo(next);
            _back.FocusNeighborTop = _back.GetPathTo(next);
        }
        else
        {
            _newCase.FocusNeighborTop = _newCase.GetPathTo(_newCase);
            _back.FocusNeighborTop = _back.GetPathTo(_back);
        }

        _newCase.FocusNeighborBottom = _newCase.GetPathTo(_newCase);
        _back.FocusNeighborBottom = _back.GetPathTo(_back);
    }

    private static Control Gap(float height) => new() { CustomMinimumSize = new Vector2(0, height), MouseFilter = MouseFilterEnum.Ignore };

    private static MarginContainer Indent(Control child)
    {
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 22);
        margin.AddThemeConstantOverride("margin_right", 22);
        margin.AddChild(child);
        return margin;
    }
}
