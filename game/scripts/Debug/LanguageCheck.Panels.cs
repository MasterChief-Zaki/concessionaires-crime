using System;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Core;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>The parts with the machines, the other panels of the house, and a case taken up again from its save.</summary>
public sealed partial class LanguageCheck
{
    /// <summary>Two cases that hold every machine and the sheets between them, one to a slot.</summary>
    private static readonly string[][] MachineCases =
    [
        ["rods:slot1", "knight:slot2", "arm:slot3", "taps:slot4", "valves:slot5", "sheets:slot6"],
        ["shadows:slot1", "records:slot2", "drum:slot3", "star:slot4"],
    ];

    /// <summary>The machines and the sheets, laid into the Game Development case, and the lever of the other offline case.</summary>
    private async Task Machines()
    {
        foreach (var all in MachineCases)
        {
            var laid = all.Where(m => Wanted(m.Split(':')[0])).ToList();
            if (laid.Count == 0)
            {
                continue;
            }

            TutorialCaseLoader.Sample = string.Join(',', laid);
            await OpenHouse();
            await LetPass();
            foreach (var machine in laid.Select(m => m.Split(':')))
            {
                Require(Scene.Desk!.Hand(machine[1])?.Hand.Mechanic == machine[0], $"{machine[0]} does not lie in {machine[1]}");
                await TryPuzzle(machine[1], machine[0], written: false);
                await Back();
            }
        }

        if (Wanted("lever"))
        {
            // Not before the house above is left: its case holds the samples in every language.
            TutorialCaseLoader.Sample = null;
            await OpenHouse("simple-machines");
            await LetPass();
            await OpenPuzzle("slot1");
            await TurnPaper();
            await KeyPresses.Send(this, "left,enter");
            await Before("lever");
            await PutDown();
            await Switch();
            await OpenPuzzle("slot1");
            await TurnPaper();
            await KeyPresses.Send(this, "left,enter");
            await See("lever", Reach.Again);
            await PutDown();
        }
    }

    /// <summary>The close look at an object, the evidence board, the accusation and the debrief it ends in.</summary>
    private async Task Panels()
    {
        HearThePrologue();
        await OpenHouse();
        await LetPass();
        await SolveUntil(() => Scene.Session!.CanAccuse);
        var thing = Scene.Inspectables.Keys.Order(StringComparer.Ordinal).First();
        await LookClosely(thing);
        await Before("a close look");
        await StopLooking();
        await OpenBoard();
        await Before("board");
        await Accuse(Killer);
        await Before("accusation, to confirm");
        Scene.AccusationPanel.Close();
        await Settle();
        await CloseBoard();
        Scene.OpenPause();
        await Settle();
        await Switch();
        Scene.Pause!.Resume();
        await Settle();

        await LookClosely(thing);
        await See("a close look", Reach.Again);
        await StopLooking();
        await OpenBoard();
        await See("board", Reach.Again);
        await Press(Key.P);
        await See("board, what can be added", Reach.Again);
        await Press(Key.Escape);
        Scene.Board.EmitAccuse();
        await Settle();
        await See("accusation, as it was left", Reach.Again);
        Scene.AccusationPanel.DebugConfirm(make: false);
        await Settle();
        await See("accusation, to confirm", Reach.Again);
        await ToDebrief();
        await See("debrief", Reach.Again);
    }

    /// <summary>Makes the accusation that waits to be confirmed.</summary>
    private async Task ToDebrief()
    {
        Scene.AccusationPanel.DebugConfirm(make: true);
        await DebriefUp();
    }

    private async Task DebriefUp()
    {
        await WaitFor(() => GetTree().CurrentScene is { SceneFilePath: DebriefScreen.ScenePath } && !SceneFader.Instance.IsBusy, 40, "the debrief did not come");
        await WaitFor(() => GetTree().CurrentScene.FindChildren("*", owned: false).OfType<DebriefScreen>()
            .Any(d => d.GetNodeOrNull<Control>("Step") is { Modulate.A: > 0.99f }), 20, "the debrief did not fade in");
        await Settle();
    }

    /// <summary>
    /// After a wrong name: the verdict, where the language can be changed again, and the report; then the closing left for
    /// the menu and taken up again in the second language.
    /// </summary>
    private async Task Closing()
    {
        await OpenHouse();
        await LetPass();
        await SolveUntil(() => Scene.Session!.CanAccuse);
        await OpenBoard();
        await Accuse(Scene.Session!.Suspects.First(s => s != Cases.ActiveCase!.KillerId));
        await ToDebrief();
        await ChangeOnThePause("the verdict", () => _ = KeyPresses.Send(this, "esc"), () => PauseCard.Current);
        await Back();
        Require(GameFlow.NextClosing(), "the report did not follow the verdict");
        GameFlow.LeaveClosing();
        await TakeUp();
        await Before("the report");
        await ChangeOnThePause("the report", () => _ = KeyPresses.Send(this, "esc"), () => PauseCard.Current);
        GameFlow.LeaveClosing();
        await TakeUp();
        await See("the report, taken up again", Reach.Again);

        async Task TakeUp()
        {
            await WaitFor(() => MainMenu.Current is not null && !SceneFader.Instance.IsBusy, 40, "the closing did not lead to the menu");
            var written = _caseLocale is not null;
            Require(GameFlow.ResumeClosing(written ? SaveMode.Campaign : SaveMode.Tutorial, written ? null : OfflineCaseIndex.DefaultId), "the closing was not kept");
            await DebriefUp();
        }
    }

    /// <summary>
    /// A case begun in the first language, saved, and continued from the menu in the second: walking, a conversation, a
    /// puzzle answered wrongly, one solved, and the board.
    /// </summary>
    private async Task Saves()
    {
        HearThePrologue();
        await OpenHouse();
        await LetPass();
        var witness = Scene.Npcs.Keys.Last(id => !Scene.Session!.Agents.ContainsKey(id));
        var slots = Scene.Props.Keys.Order(StringComparer.Ordinal).ToList();
        await OpenTalk(witness);
        await SaySomething(witness);
        await Leave();
        await OpenPuzzle(slots[0]);
        if (!Written)
        {
            await AnswerWrongly(slots[0]);
        }

        await PutDown();
        await SolveUntil(() => Scene.Session!.Progress(slots[1]).Solved, skip: slots[0]);
        await Before("the case as it was saved");
        Require(SaveService.Instance.SaveNow("menu"), "the case was not saved");

        var written = Written;
        await Open(PauseCard.MenuScene, () => MainMenu.Current is not null);
        MainMenu.Current!.OpenPanelByName("options");
        await Settle();
        await Switch();
        await KeyPresses.Send(this, "esc");
        var load = SaveService.Instance.Load(written ? SaveMode.Campaign : SaveMode.Tutorial);
        var problem = SaveService.Instance.Continue(load);
        Require(problem is null, $"the save could not be continued: {problem}");
        await EnterHouse();
        await LetPass();

        await StandBefore(witness);
        await See("continued, walking", Reach.Again);
        await OpenTalk(witness);
        await See("continued, talking", Reach.Again);
        await Leave();
        await OpenPuzzle(slots[0]);
        await See("continued, a puzzle", Reach.Again);
        await PutDown();
        await OpenPuzzle(slots[1]);
        await See("continued, a solved puzzle", Reach.Again);
        await PutDown();
        await OpenBoard();
        await See("continued, the board", Reach.Again);
        await Press(Key.P);
        await See("continued, what can be added to the board", Reach.Again);
        await Press(Key.Escape);
        await CloseBoard();
    }

    /// <summary>The first beat of every group of the prologue, as if it had been overheard: the board keeps them.</summary>
    private static void HearThePrologue()
    {
        var content = PrologueScene.LoadContent(PrologueScene.ContentPath);
        CaseGenerationService.Instance.Memory.Clear();
        foreach (var group in content.Groups)
        {
            CaseGenerationService.Instance.Memory.Record(OverheardBeat.Of(content, group.Id, group.Beats[0]));
        }
    }

    private async Task SolveUntil(Func<bool> enough, string? skip = null)
    {
        foreach (var slot in Scene.Props.Keys.Order(StringComparer.Ordinal).Where(s => s != skip).TakeWhile(_ => !enough()))
        {
            await Scene.Desk!.SubmitAsync(slot, RightAnswer(slot));
            await WaitFor(() => Scene.Session!.Progress(slot).Solved, 15, $"{slot} was not solved by its own answer");
        }

        Require(enough(), "the case did not come far enough");
        await LetPass();
    }

    /// <summary>Takes an object up and holds Q until what there is to find on it is found.</summary>
    private async Task LookClosely(string thing)
    {
        Scene.OpenInspection(thing);
        await WaitFor(() => Scene.Inspection.Started, 10, $"{thing} was not taken up");
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Q, PhysicalKeycode = Key.Q, Pressed = true });
        await WaitFor(() => Scene.Inspection.Pinned || Scene.Inspection.Tracker is null or { Found: true }, 25, $"nothing was found on {thing}");
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Q, PhysicalKeycode = Key.Q, Pressed = false });
        await Settle();
    }

    private async Task StopLooking()
    {
        Scene.Inspection.Close();
        await WaitFor(() => !Scene.PanelOpen, 10, "the object was not put back");
        await LetPass();
    }

    private async Task OpenBoard()
    {
        Scene.OpenBoard();
        Require(Scene.Board.IsOpen, "the board did not open");
        await Settle();
    }

    private async Task CloseBoard()
    {
        Scene.Board.Close();
        await WaitFor(() => !Scene.PanelOpen, 5, "the board did not close");
        await LetPass();
    }

    /// <summary>From the board to the last step before the accusation is made.</summary>
    private async Task Accuse(string suspect)
    {
        Scene.Board.EmitAccuse();
        Require(Scene.AccusationPanel.IsOpen, "the board did not lead to the accusation");
        await Settle();
        await Before("accusation");
        Scene.AccusationPanel.DebugChoose(suspect, WrongAnswer);
        Scene.AccusationPanel.DebugConfirm(make: false);
        await Settle();
    }

    private async Task Press(Key key)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
        await Settle();
    }
}
