using System;
using System.Collections.Generic;
using System.Globalization;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The card Tutorial opens, beside the menu like Options: "Tutorial" on the crimson band, a line on what an offline
/// case is, then one painted button per case in the index (<see cref="OfflineCaseIndex"/>), each with its blurb and,
/// when it has a save, how far that save got. Back at the start, as on every card. Choosing a case goes on to it
/// (<see cref="CaseChosen"/>), where its own save, if any, offers Continue or New case. The list is the content's: a
/// case added to the index appears here with no code. Numbers are in the player's digits; mirrors for Arabic.
/// </summary>
public partial class OfflineCasePicker : MenuPanel
{
    private readonly List<CardButton> _cases = [];
    private CardButton _back = null!;

    /// <summary>A case was chosen, by its id.</summary>
    public event Action<string>? CaseChosen;

    /// <summary>The case buttons, in the index's order.</summary>
    public IReadOnlyList<CardButton> CaseButtons => _cases;

    /// <summary>The ids of the cases listed, in order.</summary>
    public List<string> CaseIds { get; } = [];

    protected override float CardWidth => 820;

    /// <summary>Lists the cases of <paramref name="index"/>, or says the list could not be read when it is null.</summary>
    public void Fill(OfflineCaseIndex? index)
    {
        foreach (var child in Body.GetChildren())
        {
            Body.RemoveChild(child);
            child.QueueFree();
        }

        _cases.Clear();
        CaseIds.Clear();
        AddHeader("ui.menu.tutorial");
        Body.AddChild(Indent(Line("ui.offline.choose", 0.78f, translate: true)));
        Body.AddChild(Gap(18));
        if (index is null)
        {
            var problem = Line("ui.offline.unavailable", 1f, translate: true);
            problem.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
            Body.AddChild(Indent(problem));
        }
        else
        {
            foreach (var info in index.Cases)
            {
                AddCase(info);
            }
        }

        Body.AddChild(Gap(18));
        var buttons = new HBoxContainer { Name = "Buttons" };
        Body.AddChild(buttons);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        _back = AddPanelButton(buttons, "ui.common.back", RequestClose);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        Body.AddChild(Gap(12));
        LinkFocus();
    }

    public override void FocusFirst() => (_cases.Count > 0 ? _cases[0] : _back).GrabFocus();

    private void AddCase(OfflineCaseInfo info)
    {
        var button = new CardButton(info.TitleKey) { Name = "Case_" + info.Id };
        button.Pressed += () =>
        {
            if (!button.Disabled)
            {
                CaseChosen?.Invoke(info.Id);
            }
        };
        _cases.Add(button);
        CaseIds.Add(info.Id);
        var row = new HBoxContainer();
        row.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        row.AddChild(button);
        Body.AddChild(row);
        Body.AddChild(Gap(6));
        Body.AddChild(Indent(Line(info.BlurbKey, 0.95f, translate: true)));
        if (SaveService.Instance.Peek(SaveMode.Tutorial, info.Id) is { } saved)
        {
            Body.AddChild(Gap(4));
            Body.AddChild(Indent(Line(Progress(saved), 0.7f, translate: false)));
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

    /// <summary>Up and down run through the cases to Back; the list stops at its ends.</summary>
    private void LinkFocus()
    {
        var stops = new List<Control>(_cases) { _back };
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
