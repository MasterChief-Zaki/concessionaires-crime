using System;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Arrival;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Player;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>The parts before the house: the menu, the cards between the scenes, the prologue and the street.</summary>
public sealed partial class LanguageCheck
{
    private static CaseGenerationService Cases => CaseGenerationService.Instance;

    /// <summary>
    /// The menu with Options over it, and every other panel opened before and after the change. The saves the cards speak
    /// of are made once, in the first language: an offline case, and with <c>--case=</c> a written one.
    /// </summary>
    private async Task Menu()
    {
        if (!Fresh)
        {
            if (Written)
            {
                await OpenHouse();
            }

            Cases.StartTutorial(killerId: Killer);
            await EnterHouse();
        }

        var campaign = SaveService.Instance.Load(SaveMode.Campaign).Status != SaveLoadStatus.Missing;
        await Open(PauseCard.MenuScene, () => MainMenu.Current is not null);
        await Seconds(2.5);
        await Before("menu");
        await OpenEach(Before);
        MainMenu.Current!.OpenPanelByName("options");
        await Settle();
        await Before("options in the menu");
        await Switch();
        await See("options in the menu", Reach.Live);
        await KeyPresses.Send(this, "esc");
        await See("menu", Reach.Live);
        await OpenEach(step => See(step, Reach.Again));

        async Task OpenEach(Func<string, Task> look)
        {
            var menu = MainMenu.Current!;
            menu.OpenPanelByName("credits");
            await Settle();
            await look("credits");
            await KeyPresses.Send(this, "esc");
            menu.OpenPanelByName("tutorial");
            await Settle();
            Require(menu.PickerOpen, "the saved offline cases are not listed");
            await look("saved offline cases");
            menu.OpenOfflineCase(OfflineCaseIndex.DefaultId);
            await Settle();
            Require(menu.ChoiceOpen, "the offline save has no card");
            await look("continue or new, offline");
            await KeyPresses.Send(this, "esc,esc");

            CampaignGate.DebugUnreachable = true;
            menu.FocusItem(0);
            await KeyPresses.Send(this, "enter");
            await WaitFor(() => campaign ? menu.ChoiceOpen : menu.CheckCardOpen, 10, "Campaign opened no card");
            if (campaign)
            {
                await Settle();
                await look("continue or new, campaign");
                menu.Choice.NewCaseButton.EmitSignal(BaseButton.SignalName.Pressed);
                await WaitFor(() => menu.Choice is { NewCaseButton.Disabled: false, Status: not null }, 10, "the model's silence was not reported");
            }

            await Settle();
            await look("the model does not answer");
            CampaignGate.DebugUnreachable = false;
            await KeyPresses.Send(this, "esc");
        }
    }

    /// <summary>
    /// The cards that stand between the scenes. Options cannot be opened over any of them, so the change is forced: what
    /// it leaves wrong shows only that a card would have to follow if a player could ever change the language there.
    /// </summary>
    private async Task Cards()
    {
        if (Wanted("topic"))
        {
            Cases.BeginRun(SaveMode.Campaign);
            await Open(MainMenu.TopicScene, () => TopicScreen.Current is { Topic: not null });
            TopicScreen.Current!.DebugFill(WrongAnswer, WrongAnswer);
            TopicScreen.Current.Topic!.ShowStatus("ui.topic.checking", TopicCard.StatusKind.Working);
            await ChangeUnder("topic");

            Cases.DebugHold(GenerationStage.WritingPuzzles);
            TopicScreen.Current.ShowCase();
            await Seconds(1.2);
            Engine.TimeScale = 0;
            await ChangeUnder("waiting for the case");
            Engine.TimeScale = 1;
            Cases.Cancel();

            // The list says how far a saved case has come, so there must be one.
            await OpenHouse();
            Cases.BeginRun(SaveMode.Tutorial);
            await Open(MainMenu.TopicScene, () => TopicScreen.Current is { Picker: not null });
            await ChangeUnder("offline cases to choose from");
        }

        await OpenBlank();
        if (Wanted("loading"))
        {
            var loading = new LoadingCard(LoadingCard.TitleFor(MainMenu.InvestigationScene)!, firstTime: true);
            var layer = PutUp(loading);
            loading.HoldAt(0.5f);
            await Seconds(1.2);
            await ChangeUnder("loading");
            loading.ShowFailure(menuFailed: false, () => { });
            await Settle();
            await ChangeUnder("loading failed");
            layer.QueueFree();

            layer = PutUp(new CaseWaitCard { OpenFailed = true });
            await Seconds(1.2);
            await ChangeUnder("the case cannot be opened");
            layer.QueueFree();
        }

        if (Wanted("film"))
        {
            var now = 0d;
            var cut = FilmCut.For(reducedMotion: true);
            var titles = new FilmTitles(() => now);
            GetTree().CurrentScene.AddChild(titles);
            var line = cut.Spoken[0];
            now = line.At;
            titles.Say(line, 1);
            now += 0.5;
            titles.Show(cut, now);
            await Settle();
            await ChangeUnder("film, a caption");
            now = (cut.TitleFrom + cut.TitleUntil) / 2;
            titles.Show(cut, now);
            await Settle();
            await ChangeUnder("film, its title");
            titles.QueueFree();
        }

        if (Wanted("end"))
        {
            foreach (var (step, card) in new[]
            {
                ("the prologue's end card", new PrologueEndCard("ui.prologue.end_title", "prologue.discovery.three_dead", null)),
                ("the sealed house", new PrologueEndCard(null, "ui.case.sealed_title", "ui.case.sealed_body", brushHeadline: true)),
            })
            {
                var layer = PutUp(card);
                await Seconds(3);
                await ChangeUnder(step);
                layer.QueueFree();
            }
        }

        if (Wanted("debrief"))
        {
            await OpenHouse();
            await LetPass();
            await SolveUntil(() => Scene.Session!.CanAccuse);
            await OpenBoard();
            await Accuse(Killer);
            await ToDebrief();
            await ChangeUnder("debrief, the change under it");
        }

        CanvasLayer PutUp(Control card)
        {
            var layer = new CanvasLayer { Name = "Stage" };
            GetTree().CurrentScene.AddChild(layer);
            layer.AddChild(card);
            return layer;
        }

        async Task ChangeUnder(string step)
        {
            await Before(step);
            await Switch();
            await See(step, Reach.Forced);
            await Back();
        }
    }

    /// <summary>
    /// The prologue's hall: the change comes in the middle of Nadia's own line, in the middle of a line at a table and of
    /// an agent's remark, and while the word that the stair is open is up.
    /// </summary>
    private async Task Hall()
    {
        SceneFader.Instance.SkipLine.Restart();
        Cases.BeginRun(SaveMode.Tutorial);
        await Open(MainMenu.PrologueScene, () => PrologueScene.Current is { Film: not null });
        var hall = PrologueScene.Current!;
        await Seconds(1);
        hall.Film!.Skip();
        await WaitFor(() => hall.Player.InputEnabled && !SceneFader.Instance.IsBusy, 20, "the film did not end");

        if (Wanted("own"))
        {
            await Hears(NadiaEvening.StartLine);
            await ChangeOnThePause("the hall, in the middle of her own line", hall.OpenPause, () => hall.Pause);
            await Back();
        }

        if (Wanted("earring"))
        {
            var at = hall.Earring?.GlobalPosition ?? throw new DriveFailure("the earring is not on the floor");
            await LookFromNear(hall.Player, at, () => hall.Prompt is not null);
            await Quiet();
            await ChangeOnThePause("the hall, at the earring", hall.OpenPause, () => hall.Pause);
            await Back();
        }

        if (Wanted("table"))
        {
            var table = hall.Director.Content.Groups[0];
            Join(table.Id);
            await Hears(table.Beats[0].LineId);
            await ChangeOnThePause("the hall, in the middle of a line", hall.OpenPause, () => hall.Pause);
            await Hears(table.Beats[1].LineId);
            await See("the hall, the next line", Reach.Live);
            await Back();
        }

        if (Wanted("stair"))
        {
            Engine.TimeScale = 8;
            foreach (var group in hall.Director.Content.Groups)
            {
                Join(group.Id);
                await WaitFor(() => !hall.Director.HasUnheard(group.Id), 60, $"{group.Id} was not heard to the end");
            }

            await WaitFor(StairTold, 5, "the open stair was not told");
            Engine.TimeScale = 1;
            await Seconds(0.8);

            // What she says to it herself comes by the clock.
            Lines()!.Clear();
            await ChangeOnThePause("the hall, the stair is open", hall.OpenPause, () => hall.Pause);
            await Back();
        }

        if (Wanted("agent"))
        {
            // Offline the agents only say their written lines. A remark of a model's own has no line ID: it goes to the
            // captions as the director would hand it over, here with a line of the table for its words. It stays as it
            // was said, so both times round it is said in the first language.
            var table = hall.Director.Content.Groups.First(g => g.IsAgentic);
            Join(table.Id);
            Engine.TimeScale = 8;
            await WaitFor(() => !StairTold(), 10, "the word that the stair is open stays");
            Engine.TimeScale = 1;
            await Quiet();
            var said = new GodotLineText().Resolve(table.Beats[^1].LineId, _from.Code);
            _asSaid.Add(said);
            Lines()!.Overhear(new OverheardLine(table.Id, table.AgentSpeakers[0], null, said, _from.Code, true, hall.Now, hall.Now + 8, long.MaxValue));
            await WaitFor(() => Lines()!.Rows.Any(r => r.Line.LineId is null && r.Alpha > 0.8f), 10, "the remark was not shown");
            await ChangeOnThePause("the hall, in the middle of an agent's remark", hall.OpenPause, () => hall.Pause);
        }

        bool StairTold() => hall.GetNode("Hud").FindChildren("*StairToast", owned: false).Count > 0;

        // Within a table's zone, on the side away from the other tables.
        void Join(string group)
        {
            var (centre, radius) = hall.Zone(group);
            var others = hall.Director.Content.Groups.Where(g => g.Id != group).Select(g => hall.Zone(g.Id).Centre).ToList();
            var spot = Enumerable.Range(0, 16).Select(i => centre + (new Vector3(Mathf.Cos(Mathf.Tau * i / 16), 0, Mathf.Sin(Mathf.Tau * i / 16)) * radius * 0.7f))
                .MaxBy(at => others.Min(o => o.DistanceTo(at)));
            hall.Player.PlaceAt(spot, 0);
        }
    }

    /// <summary>The office door: the change comes in the middle of her line; then the talk behind the door and the two end cards.</summary>
    private async Task Door()
    {
        SceneFader.Instance.SkipLine.Restart();
        Cases.BeginRun(SaveMode.Tutorial);
        await Open(DiscoveryScene.ScenePath, () => DiscoveryScene.Current is not null);
        var door = DiscoveryScene.Current!;
        await Hears(NadiaEvening.TwoGlassesLine);
        await ChangeOnThePause("the office door, in the middle of her own line", door.OpenPause, () => door.Pause);
        var talk = door.Director.Content.Groups[0];
        door.Player.PlaceAt(door.Zone.Centre, 0);
        await Hears(talk.Beats[0].LineId);
        await See("the office door, a line behind it", Reach.Live);

        Engine.TimeScale = 6;
        for (var card = 1; card <= 2; card++)
        {
            await WaitFor(() => door.Card is { } now && IsInstanceValid(now) && now.IsVisibleInTree(), 90, $"end card {card} did not come");
            Engine.TimeScale = 1;
            await Seconds(3);
            await See($"end card {card}", Reach.Again);
            var up = door.Card!;
            up.Button.EmitSignal(BaseButton.SignalName.Pressed);
            Engine.TimeScale = 6;
            await WaitFor(() => !IsInstanceValid(up) || up.IsQueuedForDeletion(), 20, $"end card {card} did not go");
        }

        Engine.TimeScale = 1;
        await WaitFor(() => TopicScreen.Current is not null && !SceneFader.Instance.IsBusy, 60, "the topic did not follow the prologue");
        await Seconds(1);
        await See("what to learn, after the prologue", Reach.Again);
    }

    /// <summary>
    /// The street while the case is being made: the door's answer with the time waited, the prompt and the pause card;
    /// then a house entered after a change on the way there.
    /// </summary>
    private async Task Arrival()
    {
        SceneFader.Instance.SkipLine.Restart();
        if (Written)
        {
            await ToTheHouse();
            return;
        }

        Cases.BeginRun(SaveMode.Campaign);
        Cases.DebugHold(GenerationStage.WritingPuzzles);
        await Open(ArrivalScene.ScenePath, () => ArrivalScene.Current is { Player: not null });
        var street = ArrivalScene.Current!;
        await LookFromNear(street.Player, InputWalker.ReachCentre(street.Door), () => street.Player.Focus == street.Door);
        await WaitFor(() => SceneFader.Instance.SkipLine.Shown <= 0, 20, "the skip line does not go");
        street.Door.Activate();
        await Settle();
        Require(street.Line.Said is not null, "the door did not answer");
        await ChangeOnThePause("the street, the door's answer", () => _ = KeyPresses.Send(this, "esc"), () => street.Pause);
        await WaitFor(() => street.Line.Said is null, 20, "the door's answer stays");
        street.Door.Activate();
        await Settle();
        await See("the street, the door's next answer", Reach.Again);
        Cases.Cancel();
        await Back();

        Cases.StartTutorial(killerId: Killer);
        await ToTheHouse();
    }

    /// <summary>The change comes on the street, with the case ready; then the house is entered.</summary>
    private async Task ToTheHouse()
    {
        await Open(ArrivalScene.ScenePath, () => ArrivalScene.Current is { Player: not null });
        var street = ArrivalScene.Current!;
        await WaitFor(() => street.LampLit && SceneFader.Instance.SkipLine.Shown <= 0, 40, "the house is not ready");
        await ChangeOnThePause("the street, the house is ready", () => _ = KeyPresses.Send(this, "esc"), () => street.Pause);
        await EnterHouse();
        await LetPass();
        foreach (var id in Scene.Npcs.Keys.ToList())
        {
            await StandBefore(id);
            await See($"the house, before {id}", Reach.Again);
        }

        await OpenPuzzle("slot1");
        await See("the house, a puzzle", Reach.Again);
        await PutDown();
    }

    /// <summary>Changes the language in Options over the pause card, looks there, and again at the scene once it goes on.</summary>
    private async Task ChangeOnThePause(string step, Action open, Func<PauseCard?> pause)
    {
        await Before(step);
        open();
        await WaitFor(() => pause() is not null, 5, $"{step}: the pause card did not come up");
        await Settle();
        await Before(step);
        var captions = Captions();
        pause()!.OpenOptions();
        await Settle();
        await Switch();
        Require(Captions() == captions, $"{step}: a caption came or went with the language, while the clock stood still");
        await See(step + "; options", Reach.Live);
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => pause() is { OptionsOpen: false }, 3, "Esc did not leave Options");
        await Settle();
        await See(step + "; pause card", Reach.Live);
        pause()!.Resume();
        await WaitFor(() => pause() is null, 3, "the pause card did not go");
        await Frames(4);
        await See(step, Reach.Live);
    }

    private SubtitleLayer? Lines() => GetTree().CurrentScene?.FindChild("Subtitles", recursive: true, owned: false) as SubtitleLayer;

    /// <summary>How many lines can be read: the rows of tables out of hearing are there, but not seen.</summary>
    private int Captions() => Lines()?.Rows.Count(r => r.Alpha > 0.01f) ?? 0;

    /// <summary>Waits until a line is fully up, and alone.</summary>
    private Task Hears(string line) => WaitFor(
        () => Captions() == 1 && Lines()!.Rows.Any(r => r.Alpha > 0.8f && r.Line.LineId == line), 40, $"{line} was not said");

    private Task Quiet() => WaitFor(() => Captions() == 0, 40, "somebody goes on talking");

    /// <summary>A scene with nothing in it, for the cards to stand on.</summary>
    private async Task OpenBlank()
    {
        var node = new Node { Name = "Blank" };
        var scene = new PackedScene();
        scene.Pack(node);
        node.Free();
        Require(GetTree().ChangeSceneToPacked(scene) == Error.Ok, "could not open an empty scene");
        await WaitFor(() => GetTree().CurrentScene is { } now && now.Name == "Blank", 10, "the empty scene did not open");
        await Settle();
    }

    /// <summary>Stands her at one of the places around <paramref name="at"/> from which <paramref name="offered"/> holds.</summary>
    private async Task LookFromNear(FirstPersonWalker player, Vector3 at, Func<bool> offered)
    {
        foreach (var (distance, side) in from d in new[] { 1.1f, 1.4f, 0.8f, 1.7f } from s in Enumerable.Range(0, 12) select (d, s))
        {
            var angle = Mathf.Tau * side / 12;
            var over = at + new Vector3(Mathf.Cos(angle) * distance, 0.4f, Mathf.Sin(angle) * distance);
            await PhysicsFrames(1);
            var down = PhysicsRayQueryParameters3D.Create(over, over + (Vector3.Down * 3f), Interactable.WorldLayer, [player.GetRid()]);
            var hit = player.GetWorld3D().DirectSpaceState.IntersectRay(down);
            if (hit.Count == 0)
            {
                continue;
            }

            var feet = hit["position"].AsVector3() + (Vector3.Up * 0.02f);
            player.PlaceAt(feet, 0);
            var forward = (at - player.Camera.GlobalPosition).Normalized();
            player.PlaceAt(feet, Mathf.Atan2(-forward.X, -forward.Z), Mathf.Asin(Mathf.Clamp(forward.Y, -1f, 1f)));
            await PhysicsFrames(4);
            await Frames(2);
            if (offered())
            {
                await Settle();
                return;
            }
        }

        throw new DriveFailure("there is nowhere to stand for it");
    }
}
