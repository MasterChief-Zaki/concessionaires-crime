using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Voice;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// Checks what the closing steps stand on (scenes/dev/closing_check.tscn). <c>--part=voice</c>, <c>skip</c>, <c>sheet</c>
/// or <c>steps</c> runs one part, <c>--shots=FOLDER</c> saves pictures of the sheet. Give it a <c>--save-dir</c> of its
/// own: the steps write and delete a save.
/// </summary>
public partial class ClosingCheck : Control, ISkippable
{
    internal const string CaseId = "game-development";
    private const string SkipKey = "ui.closing.hold_skip";

    private string? _shots;
    private bool _failed;
    private int _skipped;

    public bool CanSkip { get; private set; }

    public bool NamedFromStart { get; private set; }

    public string HintKey => SkipKey;

    public void Skip() => _skipped++;

    public override async void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ProcessMode = ProcessModeEnum.Always;
        _shots = Argument("--shots=");
        var part = Argument("--part=");
        await Seconds(0.5);
        foreach (var (name, check) in new (string, Func<Task>)[] { ("voice", Voice), ("skip", Skipping), ("sheet", Sheet), ("steps", Steps) })
        {
            if (part is null || part == name)
            {
                await check();
            }
        }

        GD.Print($"[closing] {(_failed ? "FAILED" : "all good")}");
        GetTree().Quit(_failed ? 1 : 0);
    }

    private static string? Argument(string name) =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];

    private async Task Voice()
    {
        var voices = AudioMix.Instance!.Voices;
        var glasses = GD.Load<PackedScene>("res://art/props/ghost_glasses/ghost_glasses.tscn").Instantiate<GhostGlasses>();
        AddChild(glasses);
        var voice = new GlassesVoice { ProcessMode = ProcessModeEnum.Pausable };
        AddChild(voice);
        var captions = voice.GetChild<SubtitleLayer>(0);
        foreach (var locale in new[] { "ar_EG", "es" })
        {
            Speak(locale);
            foreach (var line in GlassesLines.All)
            {
                var seconds = voice.Say(glasses, line);
                await Seconds(0.15);
                Report(
                    voices.Speaking == line && voice.Line == line && seconds > voices.SecondsFor(line, locale) - 0.01 && glasses.IsSpeaking && captions.VisibleLines == 1,
                    $"{locale} {line}: heard {voices.Speaking == line}, caption '{Tr(line)}', {seconds:0.00} s");
            }

            voice.Hush();
            await Seconds(0.4);
            Report(voices.Speaking is null && voice.Line is null && !glasses.IsSpeaking && captions.VisibleLines == 0, $"{locale}: hushed, all of it");
        }

        var length = voice.Say(null, GlassesLines.Lost);
        await Seconds(0.1);
        GetTree().Paused = true;
        await Seconds(length + 0.3);
        Report(voice.Line == GlassesLines.Lost && !voice.Visible, "with the game on pause the line holds, out of sight");
        GetTree().Paused = false;
        await Seconds(length + 1.5);
        Report(voice.Line is null && voices.Speaking is null && captions.VisibleLines == 0, "without glasses the line runs out by itself");
        voice.QueueFree();
        glasses.QueueFree();
    }

    private async Task Skipping()
    {
        Speak("en_GB");
        var line = SceneFader.Instance.SkipLine;
        CanSkip = NamedFromStart = true;
        AddToGroup(ISkippable.Group);
        await Seconds(1);
        Report(line.Shown > 0.9f, "a way named from the start is shown");
        await Hold(PrologueSkip.HoldSeconds + 0.3);
        Report(_skipped == 1, $"held to the end it is taken once ({_skipped})");

        RemoveFromGroup(ISkippable.Group);
        await Seconds(2);
        NamedFromStart = false;
        AddToGroup(ISkippable.Group);
        await Seconds(1.5);
        Report(line.Shown <= 0, "an unnamed way is not shown");
        await Hold(0.3);
        await Seconds(0.3);
        Report(line.Shown > 0.5f && _skipped == 1, "a press shows it, and takes nothing");

        var button = new CardButton("ui.closing.go_on");
        AddChild(button);
        button.GrabFocus();
        await Hold(PrologueSkip.HoldSeconds + 0.3);
        Report(_skipped == 1, "with a button in focus the hold counts for nothing");
        button.QueueFree();
        await Seconds(0.1);
        CanSkip = false;
        await Hold(PrologueSkip.HoldSeconds + 0.3);
        Report(_skipped == 1, "nothing to skip, nothing is skipped");
        CanSkip = true;
        await Seconds(0.1);
        await Hold(PrologueSkip.HoldSeconds + 0.3);
        Report(_skipped == 2, "unnamed, it is taken all the same");
        RemoveFromGroup(ISkippable.Group);

        var left = 0;
        var pause = new PauseCard { Leaving = () => left++ };
        AddChild(pause);
        GetTree().Paused = true;
        await Seconds(0.8);
        pause.MenuButton.GrabFocus();
        await KeyPresses.Send(this, "enter,enter");
        Report(left == 1 && !GetTree().Paused && !SceneFader.Instance.IsBusy, $"the pause card leaves the scene's own way ({left})");
        pause.QueueFree();

        SceneFilePath = GameFlow.ChapterScene;
        await Seconds(0.5);
        Report(AudioMix.Instance!.Music.Cue == MusicCue.Closing, $"the chapter's scene has the last screen's music ({AudioMix.Instance.Music.Cue})");
        SceneFilePath = string.Empty;
    }

    private async Task Sheet()
    {
        foreach (var locale in new[] { "en_GB", "ar_EG" })
        {
            Speak(locale);
            var (closed, _) = Closed(right: true, locale);
            foreach (var face in Enum.GetValues<SheetFace>())
            {
                var pressed = 0;
                var ground = new ColorRect { Color = UiTheme.Palette("card"), Position = new Vector2(140, 70), Size = new Vector2(1640, 940) };
                ground.AnchorLeft = ground.AnchorTop = 0;
                if (face != SheetFace.Book)
                {
                    ground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                }

                AddChild(ground);
                var sheet = ReportSheet.Create(closed, face, "ui.closing.go_on", () => pressed++);
                ground.AddChild(sheet);
                await Seconds(0.4);
                sheet.GrabFocus();
                await Seconds(0.2);
                await KeyPresses.Send(this, "enter");
                var focused = pressed == 0 && sheet.Onward.HasFocus();
                await KeyPresses.Send(this, "wait,enter,down,enter");
                var column = (KeyScroll)sheet.FindChild("Reading", owned: false);
                var reads = column.ScrollVertical > 0 || !column.CanScroll;
                Report(focused && pressed == 2 && reads, $"{locale} {face}: the first press only completes it {focused}, pressed {pressed}, down reads on in the ideas {reads}");
                if (_shots is not null)
                {
                    sheet.GrabFocus();
                    await Seconds(0.6);
                    GetViewport().GetTexture().GetImage().SaveJpg($"{_shots}/{locale}_{face}.jpg", 0.9f);
                }

                ground.QueueFree();
                await Seconds(0.1);
            }
        }
    }

    private async Task Steps()
    {
        // The check outlives the scenes it leads through.
        GetTree().CurrentScene = null;
        var saves = SaveService.Instance;
        Speak("en_GB");

        var (wrong, game) = Closed(right: false, "en_GB");
        Keep(game);
        GameFlow.CaseClosed(wrong);
        Report(!GameFlow.NextClosing() && GameFlow.Closing?.Step == ClosingStep.Verdict, "while the screen changes there is no next step");
        await Arrive(DebriefScreen.ScenePath);
        Report(Kept() == ClosingStep.Verdict, "a wrong name comes to the verdict, and is kept");
        var scene = GetTree().CurrentScene;
        Report(GameFlow.NextClosing() && !SceneFader.Instance.IsBusy && GetTree().CurrentScene == scene && Kept() == ClosingStep.Report, "the report comes in the same scene");

        GameFlow.LeaveClosing();
        await Arrive(PauseCard.MenuScene);
        Report(GameFlow.Closing is null && Kept() == ClosingStep.Report && saves.Peek(SaveMode.Tutorial, CaseId) is not null, "left from the report, the case waits");
        Speak("ar_EG");
        Report(GameFlow.ResumeClosing(SaveMode.Tutorial, CaseId), "it is taken up again");
        var arabic = Closed(right: false, "ar_EG").Closed;
        Report(GameFlow.Closing!.Topic == arabic.Topic && GameFlow.Closing.Debrief.IdeasInFoundOrder[0].Title == arabic.Debrief.IdeasInFoundOrder[0].Title, $"in Arabic now: {GameFlow.Closing.Topic}");
        await Arrive(DebriefScreen.ScenePath);
        Speak("en_GB");
        Report(GameFlow.Closing!.Topic == wrong.Topic, "a change of language on the way changes its words");
        Report(GameFlow.NextClosing(), "after the report comes the annex");
        await Arrive(GameFlow.AnnexScenePath);
        Report(Kept() == ClosingStep.Annex, "the annex is kept as well");
        GameFlow.LeaveClosing();
        Report(Gone(), "left from the annex, the case is over");
        await Arrive(PauseCard.MenuScene);

        var (right, again) = Closed(right: true, "en_GB");
        Keep(again);
        GameFlow.CaseClosed(right);
        await Arrive(ResourceLoader.Exists(GameFlow.ChapterScene) ? GameFlow.ChapterScene : DebriefScreen.ScenePath);
        Report(Kept() == ClosingStep.Chapter, "a right name comes to the chapter, and is kept");
        Report(GameFlow.NextClosing() && !SceneFader.Instance.IsBusy && Gone() && GameFlow.Closing?.Step == ClosingStep.Report, "with the report's page the case is over");
        Report(GameFlow.NextClosing(), "after it comes the menu");
        await Arrive(PauseCard.MenuScene);
        Report(GameFlow.Closing is null && !GameFlow.NextClosing() && !GameFlow.ResumeClosing(SaveMode.Tutorial, CaseId), "and nothing is left to go on with");

        ClosingStep? Kept() => saves.ReadClosed(SaveMode.Tutorial, CaseId)?.Step;
        bool Gone() => Kept() is null && saves.Peek(SaveMode.Tutorial, CaseId) is null;
    }

    internal static void Keep(SaveGame game) =>
        new SaveStore(Path.GetDirectoryName(SaveService.Instance.FilePath(SaveMode.Tutorial, CaseId))!, SaveMode.Tutorial, CaseId).Write(game);

    /// <summary>An offline case with three ideas found, closed on the right or the wrong name, and its save.</summary>
    internal static (ClosedCase Closed, SaveGame Game) Closed(bool right, string locale)
    {
        var offline = TutorialCaseLoader.Load(CaseId, "samir", locale);
        var path = TutorialCaseLoader.CaseFile(offline);
        var hash = SaveJson.Sha256(SaveService.ReadText(path)!);
        var c = offline.Case;
        var accused = right ? "samir" : "gamal";
        using var session = offline.StartSession(new ManualClock());
        IReadOnlyList<EvidenceEntry> chain =
        [
            .. offline.Template.Evidence["samir"].Where(p => p.Implicates == "samir").Zip(offline.Template.Slots, (p, slot) =>
                new EvidenceEntry(p.Id, TranslationServer.Translate("case.evidence." + p.Id), "samir", null, slot.Id)),
        ];
        var debrief = new DebriefData(
            right, "samir", accused, offline.Judge.AccusationFeedback("samir", right, right, locale), chain, [.. c.Ideas.Take(3)], [.. c.Ideas.Skip(3).Select(i => i.Id)])
        {
            Confession = TranslationServer.Translate("case.secret.samir"),
            UnsolvedIdeas = [.. c.Ideas.Skip(3)],
        };
        var closed = new ClosedCase
        {
            Mode = SaveMode.Tutorial,
            OfflineCaseId = CaseId,
            CaseHash = hash,
            Debrief = debrief,
            Names = offline.Template.Agents.ToDictionary(id => id, InvestigationCast.NameKey),
            FoundFacts = [chain[0].FactId],
            Slots = offline.Template.Slots,
            Topic = c.Topic,
            InvestigatorName = c.InvestigatorName,
            CaseLocale = locale,
        };
        var game = new SaveGame(
            SaveJson.CurrentVersion, SaveMode.Tutorial, path, hash, c.Topic, c.InvestigatorName, locale, DateTimeOffset.UtcNow, 60,
            session.Capture(), [], [], new PlayerPlace("hall", 0, 0, 0, 0, 0))
        {
            OfflineCaseId = CaseId,
            KillerId = "samir",
        };
        return (closed, game);
    }

    private static void Speak(string locale) => SettingsService.Instance.Update(s => s.WithLocale(locale));

    private async Task Arrive(string scene)
    {
        var until = Time.GetTicksMsec() + 60_000;
        while ((SceneFader.Instance.IsBusy || GetTree().CurrentScene?.SceneFilePath != scene) && Time.GetTicksMsec() < until)
        {
            await Seconds(0.1);
        }

        Report(GetTree().CurrentScene?.SceneFilePath == scene, $"came to {GetTree().CurrentScene?.SceneFilePath}");
        await Seconds(0.5);
    }

    private async Task Hold(double seconds)
    {
        Input.ActionPress(SkipLine.Action);
        await Seconds(seconds);
        Input.ActionRelease(SkipLine.Action);
        await Seconds(0.05);
    }

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private void Report(bool good, string what)
    {
        _failed |= !good;
        GD.Print($"[closing] {(good ? "ok" : "FAIL")} {what}");
    }
}
