using System;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>The parts played in the house: what hangs over the walk, the five conversations and the puzzle panel.</summary>
public sealed partial class LanguageCheck
{
    /// <summary>The killer of every run, so that both times round play the same case.</summary>
    private const string Killer = "gamal";

    /// <summary>An answer that is wrong in every language and belongs to none.</summary>
    private const string WrongAnswer = "1 2 3";

    private static InvestigationScene Scene => InvestigationScene.Current ?? throw new DriveFailure("the house is not open");

    /// <summary>A case written by a model (<c>--case=</c>) stays in the language it was written in, whichever the player's is.</summary>
    private static bool Written => CaseGenerationService.Instance is { IsDebugCase: true, Tutorial: null };

    /// <summary>Starts the case and opens the house: the offline case <paramref name="caseId"/>, or the written one of <c>--case=</c>.</summary>
    private async Task OpenHouse(string caseId = OfflineCaseIndex.DefaultId)
    {
        if (!Written)
        {
            CaseGenerationService.Instance.StartTutorial(caseId, killerId: Killer);
        }

        await EnterHouse();
    }

    private async Task EnterHouse()
    {
        await Open(InvestigationScene.ScenePath, () => InvestigationScene.Current is { Session: not null, Desk: not null });
        await Seconds(1);
    }

    /// <summary>What a player sees while walking about: name tags, the prompt, the board's hint, tags and notices, and the pause card.</summary>
    private async Task House()
    {
        await OpenHouse();
        if (Scene.Coach is { } coach)
        {
            // Its card hangs in the middle until there is someone to talk to; then it steps aside.
            await WaitFor(() => coach.Showing is not null, 5, "the coach showed no card");
            await ChangeOnThePause("the house, with a word of the coach", Scene.OpenPause, () => Scene.Pause);
            await Back();
        }

        var people = Scene.Npcs.Keys.ToList();
        await StandBefore(people[0]);

        await WaitFor(() => !Tags(), 10, "the tag of the first save stays");
        Scene.Notice.Show("ui.model.network");
        SaveService.Instance.SaveNow("evidence");
        await WaitFor(() => Scene.SavedTag is not null, 3, "the save showed no tag");
        await Before("walking");

        SaveService.DebugFailWrites = true;
        Scene.OpenPause();
        await Settle();
        await Before("pause card");
        Scene.Pause!.MenuButton.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFor(() => Scene.Pause is { ShowsSaveFailure: true }, 5, "the failed save was not reported");
        SaveService.DebugFailWrites = false;
        Scene.Pause!.OpenOptions();
        await Settle();
        await Before("options in the house");
        await Switch();
        await See("options in the house", Reach.Live);
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => Scene.Pause is { OptionsOpen: false }, 3, "Esc did not leave Options");
        await Settle();
        await See("pause card, after a save that failed", Reach.Live);
        Scene.Pause!.Resume();
        await WaitFor(() => Scene.Pause is null, 3, "the pause card did not go");
        await Settle();
        await See($"walking, before {people[0]}", Reach.Live);

        await LetPass();
        foreach (var id in people.Skip(1))
        {
            await StandBefore(id);
            await See($"walking, before {id}", Reach.Live);
        }

        await StandAt(Scene.Props.Values.First());
        await See("walking, at a puzzle", Reach.Live);
        Scene.OpenPause();
        await Settle();
        await See("pause card, opened again", Reach.Again);
        Scene.Pause!.Resume();
    }

    /// <summary>
    /// Lets the coach, the notice and the tag of a save run out at ten times the speed, and waits for one that is still to
    /// come: how far they have run would differ between the two times.
    /// </summary>
    private async Task LetPass()
    {
        Engine.TimeScale = 10;
        var quiet = 0;
        await WaitFor(
            () => (quiet = Scene is { Notice.CurrentKey: null, Coach: null or { Showing: null } } && !Tags() ? quiet + 1 : 0) > 20,
            30, "the passing cards did not go");
        Engine.TimeScale = 1;
        await Frames(2);
    }

    /// <summary>Whether a tag about a save is up.</summary>
    private static bool Tags() => Scene.GetNode("Hud").GetChildren().OfType<BrushTag>().Any();

    /// <summary>The five conversations: opened and used, then opened again after the change and used once more.</summary>
    private async Task Talk()
    {
        await OpenHouse();
        await LetPass();
        var people = Scene.Npcs.Keys.Where(Wanted).ToList();
        foreach (var id in people)
        {
            await OpenTalk(id);
            await Before($"talk to {id}");
            await SaySomething(id);
            await Before($"talk to {id}, answered");
            await Leave();
        }

        await Switch();
        foreach (var id in people)
        {
            await OpenTalk(id);
            await See($"talk to {id}", Reach.Again);
            await SaySomething(id);
            await See($"talk to {id}, answered again", Reach.Again);
            await Leave();
        }
    }

    private async Task OpenTalk(string id)
    {
        Scene.OpenConversation(id);
        Require(Scene.ConversationPanel.OpenNpc == id, $"{id} would not talk");
        await Settle();
    }

    private async Task Leave()
    {
        Scene.ConversationPanel.Close();
        await WaitFor(() => !Scene.PanelOpen, 5, "the conversation did not close");
        await LetPass();
    }

    private async Task SaySomething(string id)
    {
        var talk = Scene.ConversationPanel;
        if (Scene.Session!.Agents.ContainsKey(id))
        {
            talk.DebugSay(WrongAnswer);
            await WaitFor(() => !talk.DebugAwaiting, 15, $"{id} did not reply");
        }
        else
        {
            talk.DebugAsk(0);
        }

        await Seconds(1);
    }

    /// <summary>Every slot's puzzle, one after another. The language goes back before the next.</summary>
    private async Task Puzzles()
    {
        await OpenHouse();
        await LetPass();
        foreach (var slot in Scene.Props.Keys.Order(StringComparer.Ordinal).Where(Wanted).ToList())
        {
            await TryPuzzle(slot, slot, written: !Written);
            await Back();
        }
    }

    /// <summary>
    /// Opens a puzzle, works its object and, with <paramref name="written"/>, writes a wrong answer; after the change opens
    /// it again, does the same once more, and answers rightly. (The debug model that judges a case of <c>--case=</c> calls
    /// every answer right.)
    /// </summary>
    private async Task TryPuzzle(string slot, string called, bool written)
    {
        PuzzlePanel.DebugHoldSolved = true;
        await OpenPuzzle(slot);
        await Before(called);
        if (Scene.Desk!.Hand(slot) is not null)
        {
            await TurnPaper();
            await Before($"{called}, the object");
            await WorkObject(slot);
            await Before($"{called}, the object worked");
            await TurnPaper();
        }

        if (written)
        {
            await AnswerWrongly(slot);
            await Before($"{called}, judged");
        }

        if (Scene.Desk!.Hand(slot) is not null)
        {
            // Put down with the object up and, where there are cards, one of them in hand.
            await TurnPaper();
            Scene.PuzzlePanel.FindChildren("*", owned: false).OfType<HandSlip>()
                .FirstOrDefault(s => s is { Passive: false, Part: not null } && s.IsVisibleInTree())?.EmitSignal(BaseButton.SignalName.Pressed);
            await Before($"{called}, as it was put down");
        }

        await PutDown();
        await Switch();

        await OpenPuzzle(slot);
        if (Scene.Desk!.Hand(slot) is not null)
        {
            await See($"{called}, as it was put down", Reach.Again);
            await TurnPaper();
        }

        await See(written ? $"{called}, the last verdict" : called, Reach.Again);
        if (Scene.Desk!.Hand(slot) is not null)
        {
            await TurnPaper();
            await See($"{called}, the object", Reach.Again);
            await WorkObject(slot);
            await See($"{called}, the object worked again", Reach.Again);
            await TurnPaper();
        }

        if (written)
        {
            await AnswerWrongly(slot);
            await See($"{called}, judged again", Reach.Again);
        }

        // An answer may be refused in a language it was not written for. The case goes on: the player answers again.
        var right = RightAnswer(slot);
        for (var tries = Scene.Session!.Progress(slot).Attempts; !Scene.Session.Progress(slot).Solved; tries++)
        {
            Scene.PuzzlePanel.DebugAnswer(right);
            await WaitFor(() => Scene.Session!.Progress(slot).Attempts > tries && !Scene.Desk!.IsJudging(slot), 15, $"{slot}: the right answer was not judged");
            if (!Scene.Session.Progress(slot).Solved)
            {
                _refused.Add($"{called} | {slot} | {Short(right)} | accepted | the right answer in {Cases.ActiveCase!.Locale} was refused"
                    + $" while the player's language is {SettingsService.Instance.CurrentLocale.Code}");
                await PutDown();
                return;
            }
        }

        await Seconds(1);
        await See($"{called}, solved", Reach.Again);
        await PutDown();
    }

    private static string RightAnswer(string slot) =>
        Scene.Session!.CurrentHand(slot)?.TurnAnswer ?? Scene.Session.CurrentPuzzle(slot).ReferenceAnswer;

    private async Task OpenPuzzle(string slot)
    {
        Scene.OpenPuzzle(slot, propAlone: false);
        Require(Scene.PuzzlePanel.OpenSlot == slot, $"{slot} did not open");
        await Settle();
    }

    private async Task PutDown()
    {
        Scene.PuzzlePanel.Close();
        await WaitFor(() => !Scene.PanelOpen, 10, "the puzzle was not put down");
        await LetPass();
    }

    /// <summary>To the back of the paper, or to its front again, as the pad's X does.</summary>
    private async Task TurnPaper()
    {
        await KeyPresses.Send(this, "padx");
        await Settle();
    }

    private async Task AnswerWrongly(string slot)
    {
        var before = Scene.Session!.Progress(slot).Attempts;
        Scene.PuzzlePanel.DebugAnswer(WrongAnswer + new string(' ', before) + before);
        await WaitFor(() => Scene.Session!.Progress(slot).Attempts > before && !Scene.Desk!.IsJudging(slot), 15, $"{slot}: the answer was not judged");
        await Settle();
    }

    /// <summary>
    /// Lays the cards out in full but wrongly, or sets the machine, and works the object by its own handle: it answers
    /// with a clue, or shows what happens.
    /// </summary>
    private async Task WorkObject(string slot)
    {
        var play = Scene.Desk!.Hand(slot)!;
        var whole = play.Mechanic.Arrangements(play.Hand).Where(a => play.Mechanic.IsComplete(play.Hand, a)).ToList();
        var lies = whole.FirstOrDefault(a => !play.Mechanic.Accepts(play.Hand, a)) ?? whole.FirstOrDefault();
        foreach (var (part, place) in lies?.Places ?? play.Arrangement.Places)
        {
            play.Put(part, place);
        }

        if (play.Mechanic.UsesPeg)
        {
            play.PutPeg(play.Cards[0].Id);
        }

        if (play is KnightPlay knight)
        {
            knight.Restart();
            while (knight.Legal.Count > 0)
            {
                knight.Jump(knight.Legal[0]);
            }
        }

        // With reduced motion a machine goes a third of the way at each press.
        var handle = Scene.PuzzlePanel.FindChildren("*", owned: false).OfType<BaseButton>()
            .LastOrDefault(b => b.Name.ToString() is "Crank" or "Lid" or "Release" or "Handle" && b.IsVisibleInTree());
        for (var press = 0; handle is not null && press < (play is MachinePlay and not KnightPlay ? 3 : 1); press++)
        {
            handle.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
        }

        await Settle();
    }

    /// <summary>Stands the investigator before someone, near enough for their name and for Talk.</summary>
    private async Task StandBefore(string id)
    {
        var npc = Scene.Npcs[id];
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        foreach (var (feet, _) in new TalkCheck(this, Scene).Spots(npc, [1.5f, 1.2f, 1.8f, 1.0f]).ToList())
        {
            TalkCheck.Aim(Scene.Player, feet, npc.FacePoint);
            await PhysicsFrames(4);
            if (ReferenceEquals(Scene.Player.Focus, npc))
            {
                await WaitFor(() => npc.Tag.Visible && npc.Tag.Modulate.A > 0.99f && Scene.Prompt.Verb is not null, 5, $"no name or prompt shows before {id}");
                return;
            }
        }

        throw new DriveFailure($"there is nowhere to stand before {id}");
    }

    /// <summary>Stands the investigator where the prompt offers <paramref name="target"/>.</summary>
    private async Task StandAt(Interactable target)
    {
        var aim = InputWalker.ReachCentre(target);
        foreach (var (distance, side) in from d in new[] { 1.1f, 1.4f, 0.8f, 1.7f } from s in Enumerable.Range(0, 16) select (d, s))
        {
            var angle = Mathf.Tau * side / 16;
            var over = aim + (new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance);
            await PhysicsFrames(1);
            var down = PhysicsRayQueryParameters3D.Create(over + (Vector3.Up * 0.5f), over + (Vector3.Down * 3f), Interactable.WorldLayer, [Scene.Player.GetRid()]);
            var hit = Scene.Player.GetWorld3D().DirectSpaceState.IntersectRay(down);
            if (hit.Count == 0)
            {
                continue;
            }

            TalkCheck.Aim(Scene.Player, hit["position"].AsVector3() + (Vector3.Up * 0.02f), aim);
            await PhysicsFrames(4);
            if (ReferenceEquals(Scene.Player.Focus, target))
            {
                await Settle();
                return;
            }
        }

        throw new DriveFailure($"there is nowhere to stand at {target.Name}");
    }

    private async Task PhysicsFrames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }
}
