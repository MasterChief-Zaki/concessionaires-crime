using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Closing;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Save;
using Concessionaire.Game.Chapter;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// Checks the chapter (scenes/dev/chapter_check.tscn). <c>--part=fit</c> sets every page of every offline case in the
/// language given with <c>--locale=</c> (all of them without it), <c>--part=walk</c> closes a case and goes through the
/// book with keys, <c>--part=hands</c> does it with a pad and with the mouse, <c>--part=pause</c> tries the pause card, leaving, a change of language and reduced motion.
/// <c>--part=measure</c> prints what the chapter takes beside the menu; no other game may run then.
/// <c>--part=shots --shots=FOLDER</c> saves pictures of the film and of every page, for the sample of <c>--chapter=</c>;
/// <c>--at=2,8.5,last:5</c> chooses them. Give it a <c>--save-dir</c> of its own: the walk writes and deletes a save.
/// </summary>
public partial class ChapterCheck : Node
{
    private const string CaseId = "game-development";

    private string? _shots;
    private bool _failed;

    private static ChapterScene Book => ChapterScene.Current!;

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        SettingsService.Instance.PersistChanges = false;
        _shots = Argument("--shots=");
        Speak(Argument("--locale=") ?? "en_GB");
        await Seconds(0.5);

        // The check outlives the scenes it leads through.
        GetTree().CurrentScene = null;
        switch (Argument("--part="))
        {
            case "fit":
                Fit();
                break;
            case "pause":
                await Pausing();
                break;
            case "hands":
                await Hands();
                break;
            case "measure":
                await Measure();
                break;
            case "shots":
                await Shots();
                break;
            default:
                await Walk();
                break;
        }

        GD.Print($"[chapter] {(_failed ? "FAILED" : "all good")}");
        GetTree().Quit(_failed ? 1 : 0);
    }

    private static string? Argument(string name) =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];

    /// <summary>Every page of every offline case, with thin reasons, nothing found and a long name: the most a page can hold.</summary>
    private void Fit()
    {
        var only = Argument("--locale=");
        foreach (var locale in Locales.All.Where(l => only is null || l.Code == only))
        {
            Speak(locale.Code);
            var (tightest, smallest, pages) = (float.MaxValue, float.MaxValue, 0);
            foreach (var info in TutorialCaseLoader.Index.Cases)
            {
                foreach (var killer in new[] { "gamal", "samir" })
                {
                    // An Arabic case read in this language, and one written in it.
                    foreach (var written in new[] { locale.Code, "ar_EG", "ru" }.Distinct())
                    {
                        var closed = new ChapterSample(killer) { CaseId = info.Id, Weak = true, Missed = true, LongName = true, CaseLocale = written }.Closed(locale.Code);
                        var all = closed with { Debrief = closed.Debrief with { IdeasInFoundOrder = [.. closed.Debrief.IdeasInFoundOrder, .. closed.Debrief.UnsolvedIdeas] } };
                        foreach (var spread in ChapterPages.Of(all))
                        {
                            var canvas = new ChapterCanvas("Fit", 1);
                            AddChild(canvas);
                            foreach (var (pieces, first) in new[] { (spread.First, true), (spread.Second, false) })
                            {
                                var page = new WrittenPage(canvas, pieces, first, Words);
                                (tightest, smallest, pages) = (Mathf.Min(tightest, page.Room), Mathf.Min(smallest, page.Smallest), pages + 1);
                                if (page.Room < 0 || page.Smallest < ChapterType.Smallest)
                                {
                                    Report(false, $"{locale.Code} {info.Id} {killer} case in {written}, {pieces[0].Key}: room {page.Room:0}, smallest {page.Smallest}");
                                }
                            }

                            canvas.Free();
                        }
                    }
                }
            }

            Report(pages > 0 && tightest >= 0, $"{locale.Code}: {pages} pages, the fullest has {tightest:0} px left, the smallest type is {smallest} px");
        }

        string Words(ChapterPiece piece) => piece.Key is not { } key ? piece.Text!
            : piece.Name is not { } name ? Tr(key)
            : string.Format(CultureInfo.InvariantCulture, Tr(key), piece.NameIsKey ? Tr(name) : name);
    }

    /// <summary>A right name with thin reasons opens the chapter, and keys alone lead through it to the menu.</summary>
    private async Task Walk()
    {
        await Close();
        Report(Kept() && Book.Stage == ChapterScene.ChapterStage.Film, "the film runs, and the case is kept");
        await Hold(PrologueSkip.HoldSeconds + 0.4);
        Report(Book.Stage == ChapterScene.ChapterStage.First && Book.Clock >= ChapterFilm.Seconds, "held, the key ends the film on the written pages");

        await Press("enter");
        await Turned();
        Report(Book.Stage == ChapterScene.ChapterStage.Second && Kept(), "a press turns to the second double page");
        await Press("enter");
        Report(Book.Stage == ChapterScene.ChapterStage.Report && !Kept(), "the next one to the report, and the case is over");
        await Press("enter");
        await Turned();
        Report(Book.Stage == ChapterScene.ChapterStage.Report && Book.Report is not null, "a press while the leaf turns does nothing");

        // Its last button is reached however many lines the sheet has, and a first press may only complete it.
        for (var i = 0; i < 12 && Book.Stage == ChapterScene.ChapterStage.Report; i++)
        {
            await Press(i % 2 == 0 ? "down" : "enter");
            await Seconds(0.2);
        }

        Report(Book.Stage == ChapterScene.ChapterStage.Last, "from the report on to the empty page");
        var glasses = Book.Glasses;
        await Until(() => Book.Clock > ChapterScene.LastSeconds - 0.2, ChapterScene.LastSeconds + 5);
        Report(glasses.IsPresent, "the glasses are still there as the picture goes");
        await Arrive(PauseCard.MenuScene);
        Report(GameFlow.Closing is null, "and then the menu");
    }

    /// <summary>The pause card in the film and on the report, the way back to the step, another language, reduced motion.</summary>
    private async Task Pausing()
    {
        await Close();
        await Seconds(1);
        await Press("esc");
        Report(Book.Pause is not null && GetTree().Paused, "Esc stops the film");
        var clock = Book.Clock;
        Speak("ar_EG");
        await Seconds(0.7);
        Report(Book.Clock == clock && Book.Written.Count == 4, "in another language the film stands where it was");
        await Press("esc");
        await Seconds(0.3);
        Report(Book.Pause is null && !GetTree().Paused && Book.Clock > clock, "Esc again and it goes on");
        await Press("esc");
        Book.Pause!.MenuButton.GrabFocus();
        await Press("enter");
        await Arrive(PauseCard.MenuScene);
        Report(Kept(), "left in the film, the case waits");

        UiTheme.ReducedMotion = true;
        Report(GameFlow.ResumeClosing(SaveMode.Tutorial, CaseId), "it is taken up again");
        await Arrive(GameFlow.ChapterScene);
        await Seconds(0.3);
        Report(Book.Stage == ChapterScene.ChapterStage.First, "with reduced motion the book lies open and written");
        await Press("left");
        Report(Book.Stage == ChapterScene.ChapterStage.Second && !Book.IsTurning, "in Arabic the left arrow goes on, and no leaf turns");
        await Press("right");
        Report(Book.Stage == ChapterScene.ChapterStage.Second, "the right one does not");
        await Press("enter");
        await Seconds(0.4);
        Speak("fr");
        await Seconds(0.7);
        Report(Book.Stage == ChapterScene.ChapterStage.Report && Book.Report is { } sheet && sheet.IsInsideTree(), "the report's page is written again in French");
        await Press("esc");
        Report(Book.Pause is not null, "Esc on the report opens the pause card");
        await Press("esc");
        await Seconds(0.3);
        Report(Book.Pause is null && Book.Stage == ChapterScene.ChapterStage.Report, "and puts it away");
        await Press("esc");
        Book.Pause!.MenuButton.GrabFocus();
        await Press("enter");
        await Arrive(PauseCard.MenuScene);
        Report(!Kept(), "left from the report, the case is over");
        UiTheme.ReducedMotion = false;
    }

    /// <summary>The way through with a pad, and with nothing but the mouse, whose pointer has to find its place on the paper.</summary>
    private async Task Hands()
    {
        await Close();
        Pad(JoyButton.Y, true);
        await Seconds(PrologueSkip.HoldSeconds + 0.4);
        Pad(JoyButton.Y, false);
        await Seconds(0.2);
        Report(Book.Stage == ChapterScene.ChapterStage.First, "Y held on the pad ends the film");
        await Tap(JoyButton.A);
        await Turned();
        Report(Book.Stage == ChapterScene.ChapterStage.Second, "A turns the page");
        await Tap(JoyButton.Start);
        Report(Book.Pause is not null, "Start opens the pause card");
        await Tap(JoyButton.B);
        await Seconds(0.3);
        Report(Book.Pause is null, "B puts it away");

        var middle = ChapterCanvas.PageHeight / 2f;
        await Click(new Vector2(200, middle));
        Report(Book.Stage == ChapterScene.ChapterStage.Second, "a click on the page before does nothing");
        await Click(new Vector2((ChapterCanvas.PageWidth * 2) - 200, middle));
        Report(Book.Stage == ChapterScene.ChapterStage.Report, "a click on the page after turns it");
        await Turned();
        await Seconds(1);
        for (var i = 0; i < 8 && Book.Stage == ChapterScene.ChapterStage.Report; i++)
        {
            await Click(Book.Report!.Onward.GetGlobalRect().GetCenter());
            await Seconds(0.3);
        }

        Report(Book.Stage == ChapterScene.ChapterStage.Last, "the report's own button is found by the pointer");
        await Turned();
        await Seconds(0.3);
        await Click(new Vector2(ChapterCanvas.PageWidth + 100, middle));
        await Arrive(PauseCard.MenuScene);
        Report(!Kept(), "a click on the last picture goes to the menu at once");
    }

    /// <summary>Clicks a place on the paper, by its pixel on the double page.</summary>
    private async Task Click(Vector2 onPaper)
    {
        // What the mouse tells is in pixels of the window; the scene hears it in those of the 1080 line screen.
        var screen = GetViewport().GetFinalTransform() * Book.ScreenAt(onPaper);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = screen, GlobalPosition = screen });
        await Seconds(0.1);
        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = screen, GlobalPosition = screen, Pressed = pressed });
            await Seconds(0.05);
        }

        await Seconds(0.2);
    }

    private async Task Tap(JoyButton button)
    {
        Pad(button, true);
        await Seconds(0.05);
        Pad(button, false);
        await Seconds(0.3);
    }

    private static void Pad(JoyButton button, bool pressed) =>
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = pressed });

    /// <summary>Memory and drawing time in the menu, all through the chapter, and in the menu again.</summary>
    private async Task Measure()
    {
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        await Go(PauseCard.MenuScene);
        await Tell("menu");
        await Go(GameFlow.ChapterScene);
        await Tell("shut book");
        Book.Clock = ChapterFilm.Open + 0.4;
        await Tell("passing leaves");
        await To(ChapterScene.ChapterStage.First);
        await Tell("written pages");
        await To(ChapterScene.ChapterStage.Report);
        await Tell("report");
        await To(ChapterScene.ChapterStage.Last);
        await Until(() => Book.Clock > 5, 10);
        await Tell("glasses");
        await Arrive(PauseCard.MenuScene);
        await Seconds(3);
        await Tell("menu again");

        async Task Go(string scene)
        {
            SceneFader.Instance.ChangeScene(scene);
            await Arrive(scene);
        }

        async Task Tell(string where)
        {
            var (worst, sum, frames) = (0.0, 0.0, 0);
            var until = Time.GetTicksMsec() + 800;
            while (Time.GetTicksMsec() < until)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid());
                (worst, sum, frames) = (Math.Max(worst, gpu), sum + gpu, frames + 1);
            }

            using var process = System.Diagnostics.Process.GetCurrentProcess();
            GD.Print($"[chapter] {where}: {Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576:0} MiB video, "
                + $"{process.PrivateMemorySize64 / 1048576.0:0} MiB private, GPU {sum / frames:0.0} ms, at worst {worst:0.0}, {Engine.GetFramesPerSecond()} frames a second");
        }
    }

    private async Task Shots()
    {
        foreach (var (name, width, height) in new[] { (Argument("--size=") ?? "1920x1080", 1920, 1080) })
        {
            var size = name.Split('x').Select(n => int.TryParse(n, out var number) ? number : 0).ToArray();
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, true);
            DisplayServer.WindowSetSize(size.Length == 2 ? new Vector2I(size[0], size[1]) : new Vector2I(width, height));
            DisplayServer.WindowSetPosition(Vector2I.Zero);
        }

        GetTree().ChangeSceneToFile(GameFlow.ChapterScene);
        await Until(() => ChapterScene.Current is not null, 60);
        await Seconds(1.2);
        var moments = (Argument("--at=") ?? "1,3.9,5.2,7.5,8.9,14,21,first,turn,second,report,last:0.5,last:2.7,last:3.6,last:6,last:9.7").Split(',');
        foreach (var moment in moments)
        {
            if (moment.StartsWith("last:", StringComparison.Ordinal))
            {
                await To(ChapterScene.ChapterStage.Last);
                await Until(() => Book.Clock >= Number(moment[5..]), 20);
            }
            else if (moment == "turn")
            {
                await To(ChapterScene.ChapterStage.First);
                await Press("enter", 0.02);
                await Seconds(0.52);
            }
            else if (!char.IsDigit(moment[0]) && Enum.TryParse<ChapterScene.ChapterStage>(moment, ignoreCase: true, out var stage))
            {
                await To(stage);
                await Seconds(stage == ChapterScene.ChapterStage.Report ? 3.6 : 0.8);
            }
            else
            {
                Book.Clock = Number(moment);
                await Seconds(0.05);
            }

            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SaveJpg($"{_shots}/{TranslationServer.GetLocale()}_{moment.Replace(':', '_')}.jpg", 0.93f);
        }

        Report(moments.Length > 0, $"{moments.Length} pictures in {_shots}");

        static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    }

    /// <summary>Goes through the book until <paramref name="stage"/> lies open.</summary>
    private async Task To(ChapterScene.ChapterStage stage)
    {
        if (Book.Stage == ChapterScene.ChapterStage.Film && stage != ChapterScene.ChapterStage.Film)
        {
            Book.Skip();
            await Seconds(0.3);
        }

        for (var i = 0; i < 40 && Book.Stage < stage; i++)
        {
            if (Book.Stage == ChapterScene.ChapterStage.Report)
            {
                Book.Report!.Onward.GrabFocus();
                await Seconds(0.1);
            }

            await Press("enter", 0.1);
            if (Book.Stage != ChapterScene.ChapterStage.Last)
            {
                await Turned();
            }
        }
    }

    /// <summary>Closes a case on the right name, with thin reasons, as the accusation does.</summary>
    private async Task Close()
    {
        var (closed, game) = ClosingCheck.Closed(right: true, SettingsService.Instance.CurrentLocale.Code);
        ClosingCheck.Keep(game);
        GameFlow.CaseClosed(closed with { Debrief = closed.Debrief with { Solved = false } });
        await Arrive(GameFlow.ChapterScene);
    }

    private static bool Kept() => SaveService.Instance.ReadClosed(SaveMode.Tutorial, CaseId) is not null;

    private static void Speak(string locale) => SettingsService.Instance.Update(s => s.WithLocale(locale));

    private async Task Arrive(string scene)
    {
        await Until(() => !SceneFader.Instance.IsBusy && GetTree().CurrentScene?.SceneFilePath == scene, 60);
        Report(GetTree().CurrentScene?.SceneFilePath == scene, $"came to {GetTree().CurrentScene?.SceneFilePath}");
        if (GetTree().CurrentScene?.SceneFilePath != scene)
        {
            GD.Print("[chapter] FAILED");
            GetTree().Quit(1);
            await Seconds(60);
        }

        await Seconds(0.3);
    }

    private Task Turned() => Until(() => !Book.IsTurning, 5);

    private async Task Until(Func<bool> reached, double most)
    {
        var until = Time.GetTicksMsec() + (most * 1000);
        while (!reached() && Time.GetTicksMsec() < until)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task Press(string key, double wait = 0.3)
    {
        var code = key switch
        {
            "esc" => Key.Escape,
            "down" => Key.Down,
            "left" => Key.Left,
            "right" => Key.Right,
            _ => Key.Enter,
        };
        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = code, PhysicalKeycode = code, Pressed = pressed });
        }

        await Seconds(wait);
    }

    private async Task Hold(double seconds)
    {
        Input.ActionPress(SkipLine.Action);
        await Seconds(seconds);
        Input.ActionRelease(SkipLine.Action);
        await Seconds(0.1);
    }

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private void Report(bool good, string what)
    {
        _failed |= !good;
        GD.Print($"[chapter] {(good ? "ok" : "FAIL")} {what}");
    }
}
