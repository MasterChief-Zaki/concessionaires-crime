using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Chapter;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay (debug builds only). Plays the way from the accusation to the menu. Started with
/// <c>--closing-drive=PLAY,PLAY... --shots=DIR</c> and, for a clean start, <c>--save-dir=user://...</c>. A play is
/// <c>KILLER:right|wrong:sound|weak:HOW</c>, on a new offline case (<c>--offline=ID</c> for another), or on the
/// <c>--case=FILE</c> with the offline debug model; then KILLER has to be the file's. Five of the puzzles are answered
/// for it, and one piece is found in the house in place of its puzzle, so that some pieces stay unfound. HOW is:
/// <list type="bullet">
/// <item><c>mash</c>: Enter every tenth of a second from the moment of the verdict. It has to come to the menu.
/// <c>mash-pad</c> is the same with the pad's A.</item>
/// <item><c>read</c>: a step at a time, each looked at to its end, in another language half way.</item>
/// <item><c>leave</c>: from every step back to the menu by the pause card, and on again by Continue, with a model that
/// does not answer. <c>leave-pad</c> uses the pad.</item>
/// <item><c>stop-STEP</c>: the game ends at that step, as if its window were closed. A second run with the same save
/// folder and only <c>resume-STEP</c> as its play goes on from there.</item>
/// <item><c>broken</c>: the scenes after the last screen cannot be read. <c>unwritten</c>: the disk refuses the record.</item>
/// </list>
/// The annex is walked to its far end, except where the pause card is tried. What the game holds of the memory is printed
/// at the menu and at every step. <c>--reduced-motion</c> plays them so. Exit 0 only if every play went through. Settings are never written to disk.
/// </summary>
public partial class ClosingDrive : Node
{
    /// <summary>What says nothing of the evidence, in any language: the offline judge calls it weak.</summary>
    private const string WeakReasons = "?!?! ?!?!";

    private readonly string[] _plays;
    private readonly string _shots;
    private string _play = string.Empty;
    private string? _offlineCase;
    private string _locale = "en_GB";

    public ClosingDrive(string plays, string shots)
    {
        _plays = plays.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        _shots = shots.TrimEnd('/', '\\');
    }

    public ClosingDrive()
        : this(string.Empty, string.Empty)
    {
    }

    private sealed class DriveFailure(string message) : Exception(message);

    private static CaseGenerationService Cases => CaseGenerationService.Instance;

    private static SaveService Saves => SaveService.Instance;

    private SaveMode Mode => _offlineCase is null ? SaveMode.Campaign : SaveMode.Tutorial;

    private ClosingStep? Kept => Saves.ReadClosed(Mode, _offlineCase)?.Step;

    private bool Gone => Kept is null && Saves.Peek(Mode, _offlineCase) is null;

    private static string? Argument(string name) =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];

    public override void _Ready()
    {
        Name = "ClosingDrive";
        ProcessMode = ProcessModeEnum.Always;
        DirAccess.MakeDirRecursiveAbsolute(_shots);
        Callable.From(Start).CallDeferred();
    }

    private async void Start()
    {
        try
        {
            await WaitFor(() => MainMenu.Current is { } m && m.IsNodeReady(), 60, "the menu did not open");
            await Seconds(1.0);
            if (OS.GetCmdlineUserArgs().Contains("--reduced-motion"))
            {
                SettingsService.Instance.Update(s => s.WithReducedMotion(true));
            }

            await Seconds(2);
            Memory("the menu at the start");
            _locale = SettingsService.Instance.CurrentLocale.Code;
            _offlineCase = Cases.IsDebugCase ? null : Argument("--offline=") ?? OfflineCaseIndex.DefaultId;
            foreach (var play in _plays)
            {
                _play = play.Replace(':', '_');
                GD.Print($"[closing-drive] PLAY {play} ({Mode}, {_locale})");
                await Play(play.Split(':'));
                GD.Print($"[closing-drive] PASS {play}");
            }

            Require(AgentModels.NetworkModelsCreated == 0, $"{AgentModels.NetworkModelsCreated} HTTP model(s) were created");
            GD.Print("[closing-drive] DONE");
            GetTree().Quit(0);
        }
        catch (Exception exception)
        {
            GD.PushError($"[closing-drive] FAIL {_play}: {exception}");
            await Shot("FAILED");
            GetTree().Quit(1);
        }
    }

    private async Task Play(string[] play)
    {
        SettingsService.Instance.Update(s => s.WithLocale(_locale));
        if (play is [var resume] && resume.StartsWith("resume-", StringComparison.Ordinal))
        {
            var step = Enum.Parse<ClosingStep>(resume["resume-".Length..], ignoreCase: true);
            Require(Kept == step, $"the record on disk is at {Kept}, not {step}");
            await Continue(step);
            await ToTheEnd();
            return;
        }

        Require(play.Length == 4, $"'{string.Join(':', play)}' is not KILLER:right|wrong:sound|weak:HOW");
        var (killer, right, sound, how) = (play[0], play[1] == "right", play[2] == "sound", play[3]);
        DebugChatModel.WeakReasons = !sound;
        var accused = right ? killer : killer == "samir" ? "gamal" : "samir";
        await OpenHouse(killer);
        await Gather();
        SaveService.DebugFailWrites = how == "unwritten";
        SceneFader.DebugUnreadable = how == "broken" ? [GameFlow.ChapterScene, GameFlow.AnnexScenePath] : [];
        try
        {
            await Accuse(accused, sound ? InvestigationTestDriver.SoundReasons(_offlineCase, killer, _locale) : WeakReasons);
            if (how != "unwritten")
            {
                // The window closed while the house still fades away: the save it asks for must not wipe the record.
                CloseWindow();
                Require(Kept == ClosingOrder.First(right), $"closing the window behind the verdict left the record at {Kept}");
            }

            await (how switch
            {
                "mash" => Mash(pad: false),
                "mash-pad" => Mash(pad: true),
                "read" => Read(right, accused, killer),
                "leave" => LeaveEachStep(right, pad: false),
                "leave-pad" => LeaveEachStep(right, pad: true),
                "broken" => Read(right, accused, killer, broken: true),
                "unwritten" => Unwritten(right),
                _ when how.StartsWith("stop-", StringComparison.Ordinal) => StopAt(Enum.Parse<ClosingStep>(how["stop-".Length..], ignoreCase: true)),
                _ => throw new DriveFailure($"there is no way called {how}"),
            });
        }
        finally
        {
            SaveService.DebugFailWrites = false;
            SceneFader.DebugUnreadable = [];
        }
    }

    // ---------------------------------------------------------------- the house

    /// <summary>A new case, opened as the topic would open it. The offline one is no debug case: it can be called off.</summary>
    private async Task OpenHouse(string killer)
    {
        await WaitFor(() => !SceneFader.Instance.IsBusy, 60, "the screen is still changing");
        if (_offlineCase is not null)
        {
            Cases.BeginRun(SaveMode.Tutorial);
            Cases.StartTutorial(_offlineCase, killerId: killer);
        }

        Require(Cases.ActiveCase?.KillerId == killer, $"the case's killer is {Cases.ActiveCase?.KillerId}, not {killer}");
        GameFlow.OpenCase();
        await WaitFor(() => House is not null && !SceneFader.Instance.IsBusy, 120, "the investigation did not open");
        await WaitFor(() => Saves.Peek(Mode, _offlineCase) is not null, 5, "the case was not saved when it opened");
        Memory("the house");
        Require(Kept is null, "the first save of a new case left an old record beside it");
    }

    private static InvestigationScene? House =>
        InvestigationScene.Current is { Session: not null, Desk: not null } s && s.IsNodeReady() ? s : null;

    /// <summary>All puzzles but the last and one whose fact is found in the house instead.</summary>
    private async Task Gather()
    {
        var house = House!;
        var session = house.Session!;
        var twin = session.SceneEvidence.FirstOrDefault(p => p.Corroborates is not null && p.Implicates == Cases.ActiveCase!.KillerId);
        var last = house.Props.Keys.Max(StringComparer.Ordinal);
        foreach (var slotId in house.Props.Keys.Order(StringComparer.Ordinal).Where(k => k != last))
        {
            if (twin is not null && twin.Corroborates!.EndsWith(slotId["slot".Length..], StringComparison.Ordinal))
            {
                continue;
            }

            var answer = session.CurrentHand(slotId)?.TurnAnswer ?? session.CurrentPuzzle(slotId).ReferenceAnswer;
            await house.Desk!.SubmitAsync(slotId, answer);
        }

        if (twin is not null)
        {
            Require(session.DiscoverSceneEvidence(twin.Id), $"{twin.Id} was not found");
        }

        await Seconds(0.3);
        Require(session.CanAccuse, "too little was found to accuse anyone");
        GD.Print($"[closing-drive] found {string.Join(", ", session.Evidence.Select(e => e.EvidenceId))}");
    }

    private async Task Accuse(string accused, string reasons)
    {
        var house = House!;
        house.OpenBoard();
        await Seconds(0.4);
        house.Board.EmitAccuse();
        await Seconds(0.4);
        house.AccusationPanel.DebugChoose(accused, reasons);
        house.AccusationPanel.DebugConfirm(make: true);
        await WaitFor(() => house.Session!.AccusationMade, 20, "the accusation was not judged");
        GD.Print($"[closing-drive] {accused} is accused");
    }

    // ---------------------------------------------------------------- the ways

    private async Task Mash(bool pad)
    {
        var until = Time.GetTicksMsec() + 90_000;
        while (MainMenu.Current is null || SceneFader.Instance.IsBusy)
        {
            if (AtFree(ClosingStep.Annex) && GetTree().CurrentScene?.SceneFilePath == GameFlow.AnnexScenePath)
            {
                // Walked, not clicked through.
                await Leave(pad);
                break;
            }

            Require(Time.GetTicksMsec() < until, $"pressing on for 90 s did not come to the menu (at {GameFlow.Closing?.Step.ToString() ?? "no step"}, focus {FocusName()})");
            await (pad ? Tap(JoyButton.A) : Tap(Key.Enter));
        }

        await AtMenu();
        Require(Gone, $"the case is still there after its last step ({Kept})");
    }

    private async Task Read(bool right, string accused, string killer, bool broken = false)
    {
        var first = ClosingOrder.First(right);
        await At(first);
        Require(Kept == first && Saves.Peek(Mode, _offlineCase) is not null, $"the record is at {Kept}, and has to lie at {first} beside its save");
        if (Screen() is { } screen)
        {
            await ReadVerdict(screen, right, accused);
            var other = _locale == "ar_EG" ? "en_GB" : "ar_EG";
            SettingsService.Instance.Update(s => s.WithLocale(other));
            await Seconds(0.5);
            await ReadVerdict(Screen()!, right, accused);
            SettingsService.Instance.Update(s => s.WithLocale(_locale));
            await Seconds(0.5);
        }

        if (Book is { } book)
        {
            await ReadPages(book);
        }

        await GoOn(ClosingStep.Report);
        Require(right ? Gone : Kept == ClosingStep.Report, right ? "with its report shown the case is still kept" : $"the report is not kept ({Kept})");
        if (Screen() is not null)
        {
            Require(Screen()!.FindChild("ReportSheet", recursive: true, owned: false) is ReportSheet sheet && sheet.IsVisibleInTree(), "the report is not on the screen");
            await Seconds(0.6);
            await Shot("report");
        }

        if (Book is { } still)
        {
            await WaitFor(() => still.Report is not null && !still.IsTurning, 5, "the report's page does not lie open");
            await Seconds(0.6);
            await Shot("report");
            await WaitFor(() => still.Stage == ChapterScene.ChapterStage.Last, 20, "nothing leads from the report to the last page", Key.Enter);
            await WaitFor(() => still.Glasses.HasArrived, 10, "nobody comes over the last page");
            await Shot("last");
            await WaitFor(() => SceneFader.Instance.IsBusy, 15, "the last picture does not end by itself");
            Require(still.Glasses.IsPresent, "they are gone before the picture is");
        }

        if (!right)
        {
            await GoOn(ClosingStep.Annex);
            Require(Kept == ClosingStep.Annex, $"the annex is not kept ({Kept})");
            if (broken)
            {
                await ReadVerdict(Screen() ?? throw new DriveFailure("the last screen does not stand in for a scene that cannot be read"), right, accused);
            }
        }

        GD.Print($"[closing-drive] read to the last step; the killer was {killer}");
        await ToTheEnd();
    }

    private async Task LeaveEachStep(bool right, bool pad)
    {
        for (var step = ClosingOrder.First(right); step != ClosingStep.Menu; step = ClosingOrder.Next(step, right))
        {
            await At(step);
            var over = ClosingOrder.IsReached(step, right);
            var last = ClosingOrder.Next(step, right) == ClosingStep.Menu;
            await Leave(pad);
            if (over || last)
            {
                Require(Gone, $"left from the {step}, its last step, the case is still kept");
                return;
            }

            Require(Kept == step && Saves.Peek(Mode, _offlineCase) is not null, $"left from the {step}, the record is at {Kept}");
            await Continue(step);
            GD.Print($"[closing-drive] left from the {step}, and back to it");
            await GoOn(ClosingOrder.Next(step, right));
        }
    }

    private async Task StopAt(ClosingStep step)
    {
        var right = GameFlow.Closing!.NameIsRight;
        await At(ClosingOrder.First(right));
        while (GameFlow.Closing!.Step != step)
        {
            await GoOn(ClosingOrder.Next(GameFlow.Closing.Step, right));
        }

        CloseWindow();
        Require(Kept == step, $"the record on disk is at {Kept}, not {step}");
    }

    /// <summary>What closing the window does, but for the end of the game.</summary>
    private void CloseWindow() => GetTree().Root.PropagateNotification((int)NotificationWMCloseRequest);

    private async Task Unwritten(bool right)
    {
        await At(ClosingOrder.First(right));
        Require(Kept is null, "the refused record was written");
        await ToTheEnd();
    }

    // ---------------------------------------------------------------- the steps

    /// <summary>Whether <paramref name="step"/> is on the screen, with nothing lying over it.</summary>
    private bool AtFree(ClosingStep step) =>
        GameFlow.Closing?.Step == step && !SceneFader.Instance.IsBusy && InvestigationScene.Current is null && MainMenu.Current is null;

    private async Task At(ClosingStep step)
    {
        await WaitFor(() => AtFree(step), 90, $"the {step} did not come (at {GameFlow.Closing?.Step.ToString() ?? "no step"}, focus {FocusName()})");
        GD.Print($"[closing-drive] at the {step}: {GetTree().CurrentScene?.SceneFilePath}");
        Memory($"the {step}");
    }

    /// <summary>Enter now and then until the next step, as a reader presses it: once the words are up it has to work.</summary>
    private async Task GoOn(ClosingStep to)
    {
        var until = Time.GetTicksMsec() + 75_000;
        while (GameFlow.Closing is { } closed && closed.Step != to)
        {
            Require(Time.GetTicksMsec() < until, $"nothing leads from the {closed.Step} to the {to} (focus {FocusName()})");
            await Tap(Key.Enter);
            await Seconds(0.3);
        }

        if (to != ClosingStep.Menu)
        {
            await At(to);
        }
    }

    /// <summary>From any step to the menu, as the player gets there, and then nothing of the case is left.</summary>
    private async Task ToTheEnd()
    {
        while (GameFlow.Closing is { } closed)
        {
            if (GetTree().CurrentScene?.SceneFilePath == GameFlow.AnnexScenePath)
            {
                await new AnnexWalk(this, Shot).ToTheEnd();
                await WaitFor(() => GameFlow.Closing is null, 30, "the end of the annex leads nowhere");
                break;
            }

            await GoOn(ClosingOrder.Next(closed.Step, closed.NameIsRight));
        }

        await AtMenu();
        Require(Gone, $"the case is still there after its last step ({Kept})");
        Require(!GameFlow.ResumeClosing(Mode, _offlineCase), "a closing that was seen through is taken up again");
    }

    /// <summary>Back to the menu by the pause card, which every step has.</summary>
    private async Task Leave(bool pad)
    {
        await Seconds(0.5);
        await (pad ? Tap(JoyButton.Start) : Tap(Key.Escape));
        await Seconds(0.5);
        var card = PauseCard.Current ?? throw new DriveFailure($"the {GameFlow.Closing?.Step} has no pause card");
        for (var i = 0; i < 6 && GetViewport().GuiGetFocusOwner() != card.MenuButton; i++)
        {
            await (pad ? Tap(JoyButton.DpadDown) : Tap(Key.Down));
        }

        Require(GetViewport().GuiGetFocusOwner() == card.MenuButton, $"focus did not reach Back to menu ({FocusName()})");
        await Shot($"pause_{GameFlow.Closing?.Step}");
        await (pad ? Tap(JoyButton.A) : Tap(Key.Enter));
        await AtMenu();
    }

    private async Task AtMenu()
    {
        await WaitFor(() => MainMenu.Current is { } m && m.IsNodeReady() && !SceneFader.Instance.IsBusy, 90, "the menu did not come back");
        await Seconds(0.8);
        Require(GameFlow.Closing is null, "a case is still being closed at the menu");
        Require(Mode == SaveMode.Campaign || Cases.ActiveCase is null, "the case still runs at the menu");
        Require(!GetTree().Paused, "the game is paused at the menu");
        await Seconds(2);
        Memory("the menu after it");
    }

    /// <summary>Continue on the menu's card, by the keys. No model answers, and none is needed.</summary>
    private async Task Continue(ClosingStep step)
    {
        var menu = MainMenu.Current!;
        CampaignGate.DebugUnreachable = true;
        try
        {
            if (Mode == SaveMode.Tutorial)
            {
                menu.OpenOfflineCase(_offlineCase!);
            }
            else
            {
                for (var i = 0; i < 6 && FocusName() != "ui_menu_campaign"; i++)
                {
                    await Tap(Key.Up);
                }

                await Tap(Key.Enter);
            }

            await WaitFor(() => menu.ChoiceOpen, 5, "the card with Continue did not open");
            await Seconds(0.6);
            Require(FocusName() == "ContinueButton", $"Continue does not have the focus ({FocusName()})");
            await Tap(Key.Enter);
            await WaitFor(() => SceneFader.Instance.IsBusy, 5, $"Continue went nowhere; the card says {menu.Choice.Status}");
            await WaitFor(() => !SceneFader.Instance.IsBusy, 90, "Continue opened nothing");
            Require(InvestigationScene.Current is null, "Continue led back into the house");
            await At(step);
        }
        finally
        {
            CampaignGate.DebugUnreachable = false;
        }
    }

    private async Task ReadVerdict(DebriefScreen screen, bool right, string accused)
    {
        var closed = GameFlow.Closing!;
        await Seconds(2.6);
        var locale = SettingsService.Instance.CurrentLocale.Code;
        await Shot($"{closed.Step}_{locale}");
        var headline = Text(screen, "Headline");
        Require(headline == (right ? "ui.debrief.solved" : "ui.debrief.wrong"), $"the headline is {headline}");
        var name = Tr(closed.Names[accused]);
        Require(Text(screen, "Accused").Contains(name, StringComparison.Ordinal), $"it does not say that {name} was accused");
        Require(Text(screen, "Feedback") == closed.Debrief.Feedback, $"the judge's sentence is '{Text(screen, "Feedback")}'");
        Require(Text(screen, "Killer").Contains(Tr(closed.Names[closed.Debrief.KillerId]), StringComparison.Ordinal), "it does not say who it was");
        var let = screen.FindChild("After_other", recursive: true, owned: false) as Label;
        Require(right ? let is null : let?.Text.Contains(name, StringComparison.Ordinal) == true, $"what became of the accused is '{let?.Text}'");
        foreach (var piece in closed.Debrief.KillerChain)
        {
            var marked = screen.FindChild("Missed_" + piece.EvidenceId, recursive: true, owned: false) is not null;
            Require(marked != closed.HasFound(piece), $"{piece.EvidenceId} is {(marked ? string.Empty : "not ")}marked as missed");
            Require(Text(screen, "Piece_" + piece.EvidenceId) == piece.Text && piece.Text.Length > 0, $"{piece.EvidenceId} reads '{Text(screen, "Piece_" + piece.EvidenceId)}'");
        }

        Require(closed.Debrief.KillerChain.Any(closed.HasFound) && !closed.Debrief.KillerChain.All(closed.HasFound), "the play was to leave some pieces unfound");
        GD.Print($"[closing-drive] the {closed.Step} reads right in {locale}: {Tr(headline)}; missed {string.Join(", ", closed.Debrief.KillerChain.Where(p => !closed.HasFound(p)).Select(p => p.EvidenceId))}");
    }

    /// <summary>
    /// The film to its end, in another language half way; then what stands on the four pages is what this case says.
    /// </summary>
    private async Task ReadPages(ChapterScene book)
    {
        await WaitFor(() => book.Clock > 10, 30, "the film does not run");
        await Shot("film");
        SettingsService.Instance.Update(s => s.WithLocale(_locale == "ar_EG" ? "en_GB" : "ar_EG"));
        await Seconds(1);
        PagesFit(book);
        SettingsService.Instance.Update(s => s.WithLocale(_locale));
        await WaitFor(() => book.Stage == ChapterScene.ChapterStage.First, 40, "the film does not come to its end");
        PagesFit(book);
        await Seconds(0.6);
        await Shot("pages_first");
        await Tap(Key.Enter);
        await WaitFor(() => book.Stage == ChapterScene.ChapterStage.Second && !book.IsTurning, 5, "Enter does not turn the page");
        await Seconds(0.6);
        await Shot("pages_second");
        Require(Kept == ClosingStep.Chapter, $"with the book still being read the record is at {Kept}");
    }

    private void PagesFit(ChapterScene book)
    {
        var closed = GameFlow.Closing!;
        var words = string.Join('\n', book.FindChildren("*", nameof(Label), recursive: true, owned: false).Cast<Label>().Where(l => !l.IsQueuedForDeletion()).Select(l => l.Text));
        var wanted = closed.Debrief.KillerChain.Select(p => Tr("chapter.proof." + p.EvidenceId)).Append(Tr(closed.Names[closed.Debrief.KillerId])).Append(closed.InvestigatorName).ToList();
        var missing = wanted.Where(w => !words.Contains(w, StringComparison.Ordinal)).ToList();
        Require(missing.Count == 0, $"the pages do not hold '{string.Join("', '", missing)}'");
        Require(book.Written.Count == 4 && book.Written.All(p => p.Room >= 0), $"a page runs over ({string.Join(", ", book.Written.Select(p => p.Room.ToString("0", CultureInfo.InvariantCulture)))})");
        GD.Print($"[closing-drive] the four pages hold the case in {SettingsService.Instance.CurrentLocale.Code}");
    }

    private static ChapterScene? Book => ChapterScene.Current;

    private static void Memory(string where)
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"[closing-drive] MEM {where}: {process.PrivateMemorySize64 / 1048576} MiB private, {process.WorkingSet64 / 1048576} in use, {Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576:0} video, {Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount):0} orphans"));
    }

    private static string Text(Node screen, string name) =>
        (screen.FindChild(name, recursive: true, owned: false) as Label)?.Text ?? throw new DriveFailure($"the screen has no {name}");

    private DebriefScreen? Screen() =>
        GetTree().CurrentScene?.FindChildren("*", "Control", recursive: true, owned: false).OfType<DebriefScreen>().FirstOrDefault();

    private string FocusName() => GetViewport().GuiGetFocusOwner()?.Name.ToString() ?? "none";

    // ---------------------------------------------------------------- input and waiting

    /// <summary>A press of a tenth of a second.</summary>
    private Task Tap(Key key) => Tap(down => new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });

    private Task Tap(JoyButton button) => Tap(down => new InputEventJoypadButton { ButtonIndex = button, Pressed = down });

    private async Task Tap(Func<bool, InputEvent> press)
    {
        Input.ParseInputEvent(press(true));
        await Seconds(0.05);
        Input.ParseInputEvent(press(false));
        await Seconds(0.05);
    }

    private static void Require(bool condition, string failure)
    {
        if (!condition)
        {
            throw new DriveFailure(failure);
        }
    }

    /// <summary>Waits, pressing <paramref name="key"/> twice a second meanwhile if there is one.</summary>
    private async Task WaitFor(Func<bool> condition, double seconds, string failure, Key key = Key.None)
    {
        var started = Time.GetTicksMsec();
        while (!condition())
        {
            Require(Time.GetTicksMsec() - started < seconds * 1000, failure);
            if (key != Key.None)
            {
                await Tap(key);
                await Seconds(0.4);
                continue;
            }

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds, processAlways: true), SceneTreeTimer.SignalName.Timeout);

    private async Task Shot(string name)
    {
        if (DisplayServer.GetName() == "headless")
        {
            return;
        }

        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SaveJpg($"{_shots}/{_play}_{name}.jpg", 0.9f);
    }
}
