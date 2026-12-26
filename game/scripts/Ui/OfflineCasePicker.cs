using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The Tutorial's list of cases, "Tutorial" on the crimson band, then one painted button per case in the index
/// (<see cref="OfflineCaseIndex"/>), each with its blurb and, when it has a save, how far that save got. Back at the
/// start, as on every card. The list is the content's: a case added to the index appears here with no code. Numbers
/// are in the player's digits; mirrors for Arabic.
/// <list type="bullet">
/// <item><see cref="Fill"/>, after the prologue: what do you want to learn, and every case. Choosing one goes on to it
/// (<see cref="CaseChosen"/>); a case with a save first warns that a new start replaces it, and goes on when chosen
/// again.</item>
/// <item><see cref="FillSaved"/>, on the menu: the cases with a save, and New case at the end.</item>
/// </list>
/// </summary>
public partial class OfflineCasePicker : MenuPanel
{
    private readonly List<CardButton> _cases = [];
    private CardButton _back = null!;
    private CardButton? _newCase;
    private Label _status = null!;
    private string? _confirming;

    /// <summary>A case was chosen, by its id.</summary>
    public event Action<string>? CaseChosen;

    /// <summary>New case was pressed, on the menu's list of saved cases.</summary>
    public event Action? NewCaseRequested;

    /// <summary>New case, on the menu's list of saved cases; otherwise null.</summary>
    public CardButton? NewCaseButton => _newCase;

    /// <summary>The status line's text or key, when it shows.</summary>
    public string? Status => _status.Visible ? _status.Text : null;

    /// <summary>The case buttons, in the index's order.</summary>
    public IReadOnlyList<CardButton> CaseButtons => _cases;

    /// <summary>The ids of the cases listed, in order.</summary>
    public List<string> CaseIds { get; } = [];

    protected override float CardWidth => 820;

    /// <summary>Whether any case of <paramref name="index"/> has a save, readable or not.</summary>
    public static bool AnySaved(OfflineCaseIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        return index.Cases.Any(c => SaveService.Instance.Load(SaveMode.Tutorial, c.Id).Status != SaveLoadStatus.Missing);
    }

    /// <summary>
    /// After the prologue: lists every case of <paramref name="index"/>, or says the list could not be read when it is
    /// null.
    /// </summary>
    public void Fill(OfflineCaseIndex? index)
    {
        Begin();
        var prompt = new Label
        {
            Text = "ui.topic.prompt",
            ThemeTypeVariation = "SectionLabel",
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        Body.AddChild(Indent(prompt));
        Body.AddChild(Gap(6));
        Body.AddChild(Indent(Line("ui.offline.choose", 0.78f, translate: true)));
        Body.AddChild(Gap(18));
        List(index?.Cases, saved: false);
        End(withNewCase: false);
    }

    /// <summary>On the menu: lists the cases of <paramref name="index"/> that have a save, with New case beside Back.</summary>
    public void FillSaved(OfflineCaseIndex? index)
    {
        Begin();
        if (index is not null)
        {
            Body.AddChild(Indent(Line("ui.offline.saved_list", 0.78f, translate: true)));
            Body.AddChild(Gap(18));
        }

        List(index?.Cases, saved: true);
        End(withNewCase: index is not null);
    }

    public override void FocusFirst() => (_cases.Count > 0 ? _cases[0] : _back).GrabFocus();

    /// <summary>Shows <paramref name="key"/> on the status line, as an error.</summary>
    public void ShowStatus(string key)
    {
        _status.Text = key;
        _status.Visible = key.Length > 0;
    }

    private void Begin()
    {
        foreach (var child in Body.GetChildren())
        {
            Body.RemoveChild(child);
            child.QueueFree();
        }

        _cases.Clear();
        CaseIds.Clear();
        _confirming = null;
        AddHeader("ui.menu.tutorial");
    }

    private void List(IReadOnlyList<OfflineCaseInfo>? cases, bool saved)
    {
        if (cases is null)
        {
            Body.AddChild(Indent(Problem("ui.offline.unavailable")));
            return;
        }

        foreach (var info in cases)
        {
            var save = SaveService.Instance.Load(SaveMode.Tutorial, info.Id);
            if (!saved || save.Status != SaveLoadStatus.Missing)
            {
                AddCase(info, save, confirms: !saved);
            }
        }
    }

    private void End(bool withNewCase)
    {
        _status = Problem(string.Empty);
        _status.Name = "Status";
        _status.Visible = false;
        Body.AddChild(Indent(_status));
        Body.AddChild(Gap(18));
        var buttons = new HBoxContainer { Name = "Buttons" };
        Body.AddChild(buttons);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        _back = AddPanelButton(buttons, "ui.common.back", RequestClose);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _newCase = null;
        if (withNewCase)
        {
            _newCase = AddPanelButton(buttons, "ui.campaign.new_case", () => NewCaseRequested?.Invoke());
            _newCase.Name = "NewCaseButton";
            buttons.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        }

        Body.AddChild(Gap(12));
        LinkFocus();
    }

    private void AddCase(OfflineCaseInfo info, SaveLoad save, bool confirms)
    {
        var button = new CardButton(info.TitleKey) { Name = "Case_" + info.Id };
        button.Pressed += () =>
        {
            if (button.Disabled)
            {
                return;
            }

            if (confirms && save.Status != SaveLoadStatus.Missing && _confirming != info.Id)
            {
                // The save goes only when the new case begins, but this is the last question before it does.
                _confirming = info.Id;
                ShowStatus("ui.offline.replace_warning");
                return;
            }

            CaseChosen?.Invoke(info.Id);
        };
        _cases.Add(button);
        CaseIds.Add(info.Id);
        var row = new HBoxContainer();
        row.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        row.AddChild(button);
        Body.AddChild(row);
        Body.AddChild(Gap(6));
        Body.AddChild(Indent(Line(info.BlurbKey, 0.95f, translate: true)));
        if (save.Status == SaveLoadStatus.Ok && SaveService.Instance.Peek(SaveMode.Tutorial, info.Id) is { } saved)
        {
            Body.AddChild(Gap(4));
            Body.AddChild(Indent(Line(Progress(saved), 0.7f, translate: false)));
        }
        else if (save.Status != SaveLoadStatus.Missing)
        {
            Body.AddChild(Gap(4));
            Body.AddChild(Indent(Problem(SaveService.MessageKey(save.Status))));
        }

        Body.AddChild(Gap(16));
    }

    /// <summary>"Saved: 2 of 6 puzzles solved", in the player's digits.</summary>
    private string Progress(SaveSummary saved)
    {
        var locale = SettingsService.Instance.CurrentLocale;
        return string.Format(
            CultureInfo.InvariantCulture,
            Tr("ui.offline.saved"),
            NumberFormat.Integer(saved.SlotsSolved, locale),
            NumberFormat.Integer(saved.SlotCount, locale));
    }

    private static Label Problem(string key)
    {
        var label = Line(key, 1f, translate: true);
        label.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
        return label;
    }

    private static Label Line(string text, float alpha, bool translate)
    {
        var label = new Label
        {
            Text = text,
            ThemeTypeVariation = "OptionLabel",
            AutoTranslateMode = translate ? AutoTranslateModeEnum.Always : AutoTranslateModeEnum.Disabled,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = alpha });
        return label;
    }

    /// <summary>Up and down run through the cases to the buttons; the list stops at its ends.</summary>
    private void LinkFocus()
    {
        var stops = new List<Control>(_cases) { _newCase ?? _back };
        for (var i = 0; i < stops.Count; i++)
        {
            var stop = stops[i];
            stop.FocusNeighborTop = stop.GetPathTo(stops[Math.Max(i - 1, 0)]);
            stop.FocusNeighborBottom = stop.GetPathTo(stops[Math.Min(i + 1, stops.Count - 1)]);
            stop.FocusPrevious = stop.FocusNeighborTop;
            stop.FocusNext = stop.FocusNeighborBottom;
            stop.FocusNeighborLeft = stop.GetPathTo(stop);
            stop.FocusNeighborRight = stop.GetPathTo(stop);
        }

        if (_newCase is not { } newCase)
        {
            return;
        }

        // Back and New case stand side by side: left and right between them follow the layout.
        newCase.FocusNeighborLeft = newCase.FocusNeighborRight = new NodePath();
        newCase.FocusNext = newCase.GetPathTo(_back);
        _back.FocusNeighborTop = _back.GetPathTo(stops[Math.Max(stops.Count - 2, 0)]);
        _back.FocusNeighborBottom = _back.GetPathTo(_back);
        _back.FocusPrevious = _back.GetPathTo(newCase);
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
