using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Save;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// <c>--report</c>: the second and the third puzzle are answered as someone answers who has not understood them yet, the
/// second one twice, and the sixth not at all; between the third's wrong answer and its right one the case is saved, left
/// and continued. Then the killer is named, the closed case is written and read back, and its report must show each of
/// those answers word for word, the counts and the mark. The words come from scenes/dev/report_samples.json.
/// </summary>
public partial class InvestigationTestDriver
{
    private async Task ReportOfPlay(string killer)
    {
        Require(_offlineCase == "simple-machines", "--report needs --offline-case=simple-machines");
        using var file = FileAccess.Open("res://scenes/dev/report_samples.json", FileAccess.ModeFlags.Read);
        var own = JsonDocument.Parse(file.GetAsText()).RootElement.GetProperty(_locale);
        var words = own.GetProperty("answers");
        string Good(int slot) => words[slot - 1].GetProperty("answer").GetString()!;
        string Bad(int slot) => words[slot - 1].GetProperty("first").GetString()!;

        await Seconds(2.0);
        var told = new Dictionary<string, string>(StringComparer.Ordinal);
        await Answers("slot1", told, true, Good(1));
        await Answers("slot2", told, true, Bad(2), Bad(3), Good(2));
        await Answers("slot3", told, false, Bad(3));
        await LeaveAndContinue();
        await Answers("slot3", told, true, Good(3));
        await Answers("slot4", told, true, Good(4));
        await Answers("slot5", told, true, Good(5));

        var session = _scene.Session!;
        var names = session.Suspects.ToDictionary(id => id, InvestigationCast.NameKey, StringComparer.Ordinal);
        var found = session.Evidence.Select(e => e.EvidenceId).ToList();
        var facts = session.Evidence.Select(e => e.FactId).ToHashSet(StringComparer.Ordinal);
        var name = session.InvestigatorName;
        var reasons = own.GetProperty("right").GetString()!;
        Explanations[_offlineCase!][killer][_locale] = reasons;
        DebriefData? judged = null;
        _scene.AccusationPanel.Judged += d => judged = d;
        await Accuse(killer, tutorial: true);
        await WaitFor(() => InvestigationScene.Current is null && Screen() is { } d && d.IsNodeReady() && !SceneFader.Instance.IsBusy, 30, "the case did not come to its close");

        // Whatever screen the close comes to, the case it was given must live through its file.
        var debrief = GameFlow.Closing?.Debrief ?? judged ?? throw new DriveFailure("nothing was handed over at the close");
        var tutorial = CaseGenerationService.Instance.Tutorial!;
        var closed = GameFlow.Closing ?? new ClosedCase
        {
            Mode = SaveMode.Tutorial,
            OfflineCaseId = _offlineCase,
            CaseHash = "drive",
            Debrief = debrief,
            Names = names,
            FoundFacts = facts,
            Slots = tutorial.Template.Slots,
            Topic = tutorial.Case.Topic,
            InvestigatorName = name,
            CaseLocale = _locale,
            Report = debrief.Report,
        };
        Require(closed.Report is not null, "the closed case has no report");
        closed = ClosedCaseJson.Deserialize(ClosedCaseJson.Serialize(closed)) ?? throw new DriveFailure("the closed case did not come back from its file");
        closed = closed.Worded(tutorial);
        var report = closed.Report ?? throw new DriveFailure("the closed case came back without its report");
        GD.Print($"[test-drive] tries {string.Join(",", report.Slots.Select(s => s.Attempts))}; first answers of {string.Join(",", report.Slots.Where(s => s.First is not null).Select(s => s.SlotId))}; found {string.Join(",", report.Found)}");
        Require(report.Slots.Select(s => s.Attempts).SequenceEqual([1, 3, 2, 1, 1, 0]), "the report counts other tries than were made");
        Require(report.Explanation == reasons && closed.NameIsRight, "the report keeps other reasons than were given");
        Require(report.Found.Order().SequenceEqual(found.Order()), "the report holds other evidence than was found");
        for (var slot = 1; slot <= 6; slot++)
        {
            var kept = report.Slots[slot - 1];
            Require(kept.Answer == (slot == 6 ? null : Good(slot)), $"puzzle {slot} keeps the answer \"{kept.Answer}\"");
            Require(kept.First?.Answer == (slot is 2 or 3 ? Bad(slot) : null), $"puzzle {slot} keeps the first answer \"{kept.First?.Answer}\"");
            Require(kept.First?.Told == told.GetValueOrDefault(kept.SlotId), $"puzzle {slot} keeps other words than it was told: \"{kept.First?.Told}\"");
        }

        Screen()!.Visible = false;
        GetViewport().GuiReleaseFocus();
        var layer = new CanvasLayer { Layer = 5 };
        GetTree().Root.AddChild(layer);
        var pressed = 0;
        var sheet = ReportSheet.Create(closed, SheetFace.Screen, "ui.case.back_to_menu", () => pressed++);
        layer.AddChild(sheet);
        await Seconds(0.3);
        sheet.GrabFocus();
        await WaitFor(() => !sheet.Arriving, 5, "the report was not written out");
        await Seconds(0.5);
        await Shot("report");
        var shown = Words(sheet);
        foreach (var expected in new[]
        {
            Tr("ui.report.mark.very_good"),
            Tr("ui.report.of").Replace("{0}", Count(5), StringComparison.Ordinal).Replace("{1}", Count(6), StringComparison.Ordinal),
            Tr("ui.report.of").Replace("{0}", Count(3), StringComparison.Ordinal).Replace("{1}", Count(4), StringComparison.Ordinal),
            Tr("ui.report.at_answer").Replace("{0}", Count(3), StringComparison.Ordinal),
            Tr("ui.report.at_answer").Replace("{0}", Count(2), StringComparison.Ordinal),
            Tr("ui.report.not_answered"),
            Bad(2),
            Bad(3),
            closed.InvestigatorName,
            closed.Topic,
            closed.Debrief.Feedback,
        })
        {
            Require(expected.Length > 0 && shown.Contains(expected), $"the report does not show \"{expected}\"");
        }

        Require(shown.Count(w => w == Tr("ui.report.at_first")) == 4, "three ideas and one count are at the first answer");
        foreach (var slot in new[] { 2, 3 })
        {
            ((Control)sheet.FindChild($"Idea{slot}", owned: false)).GetNode<ReportHit>("Hit").GrabFocus();
            await KeyPresses.Send(this, "enter");
            await Seconds(0.4);
            await Shot($"report_idea{slot}");
            shown = Words(sheet);
            Require(shown.Contains(Bad(slot)) && shown.Contains(Good(slot)) && shown.Contains(told[$"slot{slot}"]), $"the page of puzzle {slot} does not show what was written and told");
            await KeyPresses.Send(this, "esc");
        }

        await FocusUntil(() => GetViewport().GuiGetFocusOwner() == sheet.Onward, "focus did not reach the way on", "down");
        await KeyPresses.Send(this, "enter");
        Require(pressed == 1, "the way on was not taken");
        Require(AgentModels.NetworkRequests == 0, "the report made a network request");
        layer.QueueFree();
    }

    /// <summary>Types each answer in turn at one puzzle; only the last may be accepted, and is if it <paramref name="solves"/>. What the first one not accepted was told is kept in <paramref name="told"/>.</summary>
    private async Task Answers(string slotId, Dictionary<string, string> told, bool solves, params string[] answers)
    {
        var session = _scene.Session!;
        await Stand(_scene.Props[slotId], $"the prop of {slotId}");
        await KeyPresses.Send(this, "e");
        await WaitFor(() => _scene.PuzzlePanel.OpenSlot == slotId, 12, $"the cards of {slotId} did not come up");
        await Seconds(0.8);
        foreach (var answer in answers)
        {
            var tries = session.Progress(slotId).Attempts;
            var box = GetViewport().GuiGetFocusOwner() as TextEdit ?? throw new DriveFailure($"{slotId}: the answer box does not have focus");
            box.SelectAll();
            await KeyPresses.Type(this, answer);
            Require(box.Text == answer, $"{slotId}: the box holds \"{box.Text}\"");
            await KeyPresses.Send(this, "ctrl+enter");
            await WaitFor(() => session.Progress(slotId).Attempts == tries + 1 && box.Editable || session.Progress(slotId).Solved, Patience, $"the answer to {slotId} was not judged");
            await Seconds(0.6);
            if (session.Progress(slotId).First is { } first && told.TryAdd(slotId, first.Told))
            {
                Require(Words(_scene.PuzzlePanel).Contains(first.Told), $"{slotId}: what is kept is not what the panel says: \"{first.Told}\"");
            }

            GD.Print($"[test-drive] {slotId}: \"{answer}\" is {(session.Progress(slotId).Solved ? "accepted" : "not accepted")}");
            Require(session.Progress(slotId).Solved == (solves && answer == answers[^1]), $"{slotId}: \"{answer}\" was judged otherwise than expected");
        }

        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, $"Esc did not put {slotId} down");
    }

    private async Task LeaveAndContinue()
    {
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => _scene.Pause is not null && GetTree().Paused, 5, "Esc did not put the pause card up");
        await FocusUntil(() => FocusName() == "SaveQuitButton", "focus did not reach Save and return to menu", "down");
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => MainMenu.Current is not null, 20, "Save and return did not reach the menu");
        await Seconds(2.5);
        await OpenChoice(tutorial: true);
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } s && s != _scene && s.IsNodeReady(), 30, "Continue did not open the investigation");
        _scene = InvestigationScene.Current!;
        Require(_scene.ResumedFrom is not null, "the investigation did not resume the save");
        await Seconds(1.5);
        GD.Print("[test-drive] left and continued");
    }

    private static string Count(int n) => NumberFormat.Integer(n, UiTheme.Locale);

    /// <summary>All the words that stand under <paramref name="under"/>, a label or a paragraph at a time.</summary>
    private static List<string> Words(Node under) =>
    [
        .. under.FindChildren("*", "Label", owned: false).OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text),
        .. under.FindChildren("*", "RichTextLabel", owned: false).OfType<RichTextLabel>().Where(l => l.IsVisibleInTree()).Select(l => l.GetParsedText()),
    ];
}
