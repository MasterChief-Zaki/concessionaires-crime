using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Save;
using Concessionaire.Core.Voice;
using Concessionaire.Game.Core;
using Concessionaire.Game.Levels.Annex;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// Checks the visit to the annex (scenes/dev/annex_visit_check.tscn) from a sample case that is being closed there.
/// <c>--part=start</c>, <c>walk</c>, <c>hurry</c>, <c>leave</c>, <c>key</c>, <c>again</c> or <c>alone</c> runs one part, <c>--play</c> only leads in and
/// leaves the rest to the player, <c>--locale=ar_EG</c> sets the language, <c>--calm</c> asks for reduced motion, and <c>--shots=FOLDER</c> saves pictures. Give it
/// a <c>--save-dir</c> of its own: the sample writes and deletes a save.
/// </summary>
public partial class AnnexVisitCheck : Node
{
    private string? _shots;
    private string _locale = "en_GB";
    private bool _failed;

    private AnnexScene Annex => (AnnexScene)GetTree().CurrentScene;

    private AnnexVisit? Visit => (GetTree().CurrentScene as AnnexScene)?.GetNodeOrNull<AnnexVisit>("Visit");

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _shots = Argument("--shots=");
        _locale = Argument("--locale=") ?? _locale;
        var part = Argument("--part=");
        await Seconds(0.5);

        // The check outlives the scenes it leads through.
        GetTree().CurrentScene = null;
        SettingsService.Instance.Update(s => s.WithLocale(_locale));
        if (OS.GetCmdlineUserArgs().Contains("--calm"))
        {
            SettingsService.Instance.Update(s => s.WithReducedMotion(true));
        }

        if (OS.GetCmdlineUserArgs().Contains("--play"))
        {
            await Come();
            return;
        }

        foreach (var (name, check) in new (string, Func<Task>)[] { ("start", Start), ("walk", Walk), ("hurry", Hurry), ("leave", Leave), ("key", Key), ("again", Again), ("alone", Alone) })
        {
            if (part is null || part == name)
            {
                await check();
            }
        }

        GD.Print($"[visit check] {(_failed ? "FAILED" : "all good")}");
        GetTree().Quit(_failed ? 1 : 0);
    }

    private static string? Argument(string name) =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];

    /// <summary>A sample case waits at this step beside its save, and is taken up as Continue does it.</summary>
    private async Task Come()
    {
        var (closed, game) = ClosingCheck.Closed(right: false, _locale);
        ClosingCheck.Keep(game);
        SaveService.Instance.WriteClosed(closed with { Step = ClosingStep.Annex });
        Memory("before");
        Report(GameFlow.ResumeClosing(SaveMode.Tutorial, ClosingCheck.CaseId), "the sample case is taken up");
        await Arrive(GameFlow.AnnexScenePath);
    }

    private async Task Start()
    {
        await Come();
        if (Visit is not { } visit)
        {
            Report(false, "there is a visit");
            return;
        }

        var him = Annex.Investigator;
        Report(visit.Course.Part == VisitPart.Dark && visit.Darkness >= 1 && !him.InputEnabled && visit.Water.Rains, "it begins in the black, with rain");
        await Until(() => visit.Course.Seconds > 1.5);
        Report(visit.FindChildren("Text", nameof(Label), true, false).OfType<Label>().Any(l => l.Text == "ui.closing.later") && visit.Darkness >= 1, $"one line stands in it: '{Tr("ui.closing.later")}'");
        Shoot("1_black");
        await Until(() => visit.Course.Seconds > 3.6);
        Report(visit.Water.LevelDb > -30 && visit.Water.Dull >= 1, $"the water runs behind the door ({visit.Water.LevelDb:0.0} dB)");
        Shoot("2_water");
        await Until(() => visit.Course.Part == VisitPart.Room);
        var place = him.GlobalPosition;
        Report(him.InputEnabled && !visit.Water.Rains, "he is free with the first picture, and the rain is over");
        Report(Near(place, AnnexScene.FromPlan(VisitCourse.StartX, VisitCourse.StartY), 0.05f) && Math.Abs(Mathf.RadToDeg(him.Yaw) - VisitCourse.StartHeading) < 0.1, $"he stands at ({place.X:0.00}, {-place.Z:0.00}), {Mathf.RadToDeg(him.Yaw):0.0} degrees west of north");
        await Until(() => visit.Darkness <= 0.02f);
        Lenses("in the first picture", visit);
        Shoot("3_first");
        await Until(() => visit.Course.Seconds >= VisitCourse.GoAt - 0.05);
        Lenses("as they go", visit);
        await Until(() => visit.First is not { } pair || pair.Pose.UpperLid > 0.4f || !pair.IsPresent);
        await Seconds(0.75);
        Shoot("4_going");
        await Until(() => visit.First is not { } pair || pair.Pose.UpperLid > 0.9f);
        Lenses("at the last of them", visit);
        await Until(() => visit.First is null);
        Report(!Annex.Prompt.Visible, "no dot lies on that picture");
        await Seconds(0.2);
        Report(visit.Course.Seconds < 6, $"they are gone after {visit.Course.Seconds:0.0} s");
        Shoot("5_lights_stay");
        await Seconds(2);
        Report(Annex.Sun.Hour == VisitCourse.StartHour && visit.Course.Part == VisitPart.Room, "the lights stay where they were, for as long as the door is shut");
        await Out();
    }

    private async Task Walk()
    {
        await Come();
        if (Visit is not { } visit)
        {
            Report(false, "there is a visit");
            return;
        }

        var him = Annex.Investigator;
        var walker = new InputWalker(this, () => (him, him.Camera), "visit check");
        await Until(() => visit.First is null && visit.Course.Part == VisitPart.Room);
        var clock = Stopwatch.StartNew();
        await walker.WalkVia([new(6.0f, -4.1f)], pace: 1f);
        await Open(walker, "small_room", new Vector3(6.0f, 1.3f, 2.76f));
        Report(visit.Course.Part == VisitPart.Walk && !Annex.Sun.Held, "his own hand opens the door, and the day goes on");
        await Seconds(1.2);
        Shoot("6_door");
        var dull = visit.Water.Dull;
        await walker.WalkVia([new(6.0f, -1.4f), new(-1.35f, -1.35f), new(-1.35f, 8.6f)], pace: 1f);
        Report(visit.Water.Dull < 0.01f && dull < 0.6f, "outside the water is clear");
        await Open(walker, "yard", new Vector3(-1.35f, 1.3f, -10.05f));
        Report(visit.Second is null, "nobody is in the yard yet");
        await walker.WalkVia([new(-1.32f, 11.4f), new(-1.42f, 13.4f)], pace: 1f);
        Report(visit.Course.Part == VisitPart.Yard && visit.Second is { IsPresent: true }, "past the first cloths they come");
        if (visit.Second is not { } pair)
        {
            await Out();
            return;
        }

        var camera = him.Camera;
        Report(camera.IsPositionInFrustum(pair.GlobalPosition), $"in his view, {pair.GlobalPosition.DistanceTo(camera.GlobalPosition):0.0} m off, at ({pair.GlobalPosition.X:0.00}, {-pair.GlobalPosition.Z:0.00})");
        await Until(() => visit.Voice.Line == GlassesLines.Wait);
        Report(visit.Voice.Line == GlassesLines.Wait, "they say their line");
        await walker.LookAt(pair.GlobalPosition);
        Shoot("7_yard");
        Report(visit.Course.Part == VisitPart.Yard, "and nothing ends while he stays");
        await Until(() => visit.Voice.Line is null);
        await walker.WalkVia([new(-1.42f, 16f)], pace: 1f);
        await Seconds(0.5);
        Shoot("8_along");
        Report(pair.IsPresent && -pair.GlobalPosition.Z > 16.5f, $"they go along beside him, now at {-pair.GlobalPosition.Z:0.0}");
        await walker.WalkVia([new(-1.42f, 18.3f)], pace: 1f);
        Report(visit.Course.Part == VisitPart.Ending, "the far end is the end");
        var walked = clock.Elapsed.TotalSeconds;
        await Until(() => visit.Darkness >= 1);
        Report(visit.Water.LevelDb > -55 && pair.IsPresent, $"the picture goes first, the water after it ({visit.Water.LevelDb:0} dB)");
        GD.Print($"[visit check] walked in {walked:0} s from the door on");
        await Arrive(PauseCard.MenuScene);
        Gone("walked to the end");
    }

    /// <summary>A visitor who never stops, down the other lane; before that he has been in and out of the yard.</summary>
    private async Task Hurry()
    {
        await Come();
        if (Visit is not { } visit)
        {
            Report(false, "there is a visit");
            return;
        }

        var him = Annex.Investigator;
        var walker = new InputWalker(this, () => (him, him.Camera), "visit check");
        await Until(() => visit.Course.Part == VisitPart.Room);
        Annex.Doors["small_room"].SetOpen(true, atOnce: true);
        Annex.Doors["yard"].SetOpen(true, atOnce: true);
        him.PlaceAt(AnnexScene.FromPlan(-1.35, 9.0, 0.02), 0);
        await Seconds(0.5);
        await walker.WalkVia([new(-1.32f, 12.0f), new(-1.35f, 9.0f)], pace: 1f);
        Report(visit.Second is null && visit.Course.Part == VisitPart.Walk, "a step into the yard and out again brings nobody");
        await walker.WalkVia([new(-1.3f, 11.2f), new(-0.05f, 12.2f), new(-0.05f, 18.3f)], pace: 1f);
        Report(visit.Course.Part == VisitPart.Yard && visit.Second is { IsPresent: true }, "he is at the end before they have spoken, and nothing ends yet");
        var pair = visit.Second!;
        var apart = him.Camera.GlobalPosition - pair.GlobalPosition;
        Report(pair.GlobalPosition.X is > -0.6f and < 0.5f && -pair.GlobalPosition.Z < 18.6f, string.Create(CultureInfo.InvariantCulture, $"they are in his lane at ({pair.GlobalPosition.X:0.00}, {-pair.GlobalPosition.Z:0.00}), {apart.Length():0.0} m from him"));
        await Until(() => visit.Voice.Line == GlassesLines.Wait);
        await Until(() => visit.Course.Part == VisitPart.Ending);
        Report(visit.Voice.Line is null, "the line is heard out before the picture goes");
        await Arrive(PauseCard.MenuScene);
        Gone("hurried through");
    }

    private async Task Leave()
    {
        // From the black, by the pause card.
        await Come();
        if (Visit is null)
        {
            Report(false, "there is a visit");
            return;
        }

        await KeyPresses.Send(this, "esc,wait");
        Report(PauseCard.Current is not null && GetTree().Paused && Visit.Course.Part == VisitPart.Dark, "the pause card comes over the black");
        PauseCard.Current!.Resume();
        await Seconds(0.3);
        Report(!Annex.Investigator.InputEnabled && Visit.Course.Part == VisitPart.Dark, "put down, the black goes on");
        await Until(() => Visit!.Course.Part == VisitPart.Room);
        await KeyPresses.Send(this, "padstart,wait");
        Report(PauseCard.Current is not null && !Annex.Investigator.InputEnabled, "the pad opens it too");
        PauseCard.Current!.MenuButton.GrabFocus();
        var water = Visit!.Water;
        await KeyPresses.Send(this, "enter");
        await Seconds(0.25);
        Report(!IsInstanceValid(water) || water.LevelDb < -30, "the water goes with the screen");
        await Arrive(PauseCard.MenuScene);
        Gone("left by the card");

        // From the room, by holding the key.
        await Come();
        await Until(() => Visit!.Course.Part == VisitPart.Room);
        var line = SceneFader.Instance.SkipLine;
        await Seconds(1.5);
        Report(line.Shown <= 0, "no words lie on the first picture");
        Input.ActionPress(SkipLine.Action);
        await Seconds(0.4);
        Input.ActionRelease(SkipLine.Action);
        await Seconds(0.2);
        Report(line.Shown > 0.5f && Visit!.CanSkip, "a press names the way out");
        Shoot("9_hold");
        Input.ActionPress(SkipLine.Action);
        await Seconds(PrologueSkip.HoldSeconds + 0.5);
        Input.ActionRelease(SkipLine.Action);
        await Arrive(PauseCard.MenuScene);
        Gone("left by the held key");
    }

    private async Task Key()
    {
        await Come();
        if (Visit is not { } visit)
        {
            Report(false, "there is a visit");
            return;
        }

        var him = Annex.Investigator;
        var walker = new InputWalker(this, () => (him, him.Camera), "visit check");
        await Until(() => visit.Course.Part == VisitPart.Room);
        Engine.TimeScale = 4;
        await Until(() => visit.Course.Seconds > VisitCourse.KeyAfter - 1);
        Report(Annex.Prompt.Verb is null, "the door is not named before its time");
        await Until(() => visit.Course.Seconds > VisitCourse.KeyAfter + 1);
        Engine.TimeScale = 1;
        Report(Annex.Prompt is { Verb: "", Dimmed: true }, "after a while its key is, out of reach only dimly");
        await walker.WalkVia([new(6.0f, -4.1f)], pace: 1f);
        await walker.LookAt(new Vector3(6.0f, 1.3f, 2.76f));
        await Seconds(0.4);
        Report(Annex.Prompt is { Verb: "", Dimmed: false }, "and bright at the door");
        Shoot("10_key");
        await Open(walker, "small_room", new Vector3(6.0f, 1.3f, 2.76f));
        await Seconds(0.3);
        Report(Annex.Prompt.Verb is null, "with the door open it is gone");
        await Out();
    }

    /// <summary>
    /// The two lights stand whole on the wall, also for a player who comes from another scene. Measured in the picture, so
    /// it needs a window.
    /// </summary>
    private async Task Again()
    {
        for (var time = 1; time <= 3; time++)
        {
            await Come();
            await Until(() => Visit is { First: null, Course.Part: VisitPart.Room });
            await Seconds(0.3);
            Shoot($"11_again_{time}");
            Whole($"visit {time}, door shut");
            Annex.Doors["small_room"].SetOpen(true);
            await Seconds(2.5);
            Shoot($"11_open_{time}");
            Whole($"visit {time}, door open");
            await Out();
        }
    }

    /// <summary>Whether the picture is as bright as the lights' middles at eight places well inside the rim of each.</summary>
    private void Whole(string when)
    {
        if (DisplayServer.GetName() == "headless")
        {
            return;
        }

        var picture = GetViewport().GetTexture().GetImage();
        var camera = Annex.Investigator.Camera;
        var scale = picture.GetWidth() / GetViewport().GetVisibleRect().Size.X;
        float At(Vector3 point)
        {
            var on = camera.UnprojectPosition(point) * scale;
            return picture.GetPixel((int)on.X, (int)on.Y).Luminance;
        }

        for (var i = 0; i < 2; i++)
        {
            var middle = Annex.Sun.LightOnWall(i);
            var least = Enumerable.Range(0, 8).Min(k => At(middle + (new Vector3(Mathf.Cos(k * Mathf.Pi / 4), Mathf.Sin(k * Mathf.Pi / 4), 0) * 0.095f)));
            Report(At(middle) > 0.6f && least > At(middle) * 0.93f, string.Create(CultureInfo.InvariantCulture, $"{when}: light {i} is whole ({At(middle):0.00}, at its rim no less than {least:0.00})"));
        }
    }

    private async Task Alone()
    {
        GetTree().ChangeSceneToFile(GameFlow.AnnexScenePath);
        await Until(() => GetTree().CurrentScene is AnnexScene);
        await Seconds(1);
        var at = Annex.Investigator.GlobalPosition;
        Report(Visit is null && !Annex.Sun.Held && Annex.Sun.Hour is > 10.83 and < 10.85 && Near(at, AnnexScene.FromPlan(6.55, -5.10), 0.05f) && Annex.Investigator.InputEnabled, string.Create(CultureInfo.InvariantCulture, $"started alone it is as it was: ({at.X:0.00}, {-at.Z:0.00}) at {Annex.Sun.Hour:0.000}"));
    }

    private async Task Open(InputWalker walker, string name, Vector3 at)
    {
        await walker.LookAt(at);
        await KeyPresses.Send(this, "e");
        await Seconds(1.6);
        Report(Annex.Doors[name].IsOpen, $"the door {name} opens by hand");
    }

    private async Task Out()
    {
        GameFlow.LeaveClosing();
        await Arrive(PauseCard.MenuScene);
    }

    /// <summary>Whether the middle of each light lies in a lens, on the screen, and how far from the glint in that lens.</summary>
    private void Lenses(string when, AnnexVisit visit)
    {
        if (visit.First is not { } pair)
        {
            Report(false, $"{when} the pair is there");
            return;
        }

        var camera = Annex.Investigator.Camera;
        for (var i = 0; i < 2; i++)
        {
            var light = camera.UnprojectPosition(Annex.Sun.LightOnWall(i));
            var lens = pair.FindChildren("Lens_?", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>()
                .MinBy(l => camera.UnprojectPosition(l.GlobalPosition).DistanceTo(light))!;
            var box = lens.GetAabb();
            var middle = camera.UnprojectPosition(lens.GlobalTransform * new Vector3(0, -0.0078f, 0));
            var half = new Vector2(
                camera.UnprojectPosition(lens.GlobalTransform * new Vector3(box.Size.X / 2, -0.0078f, 0)).DistanceTo(middle),
                camera.UnprojectPosition(lens.GlobalTransform * new Vector3(0, -0.0078f + (box.Size.Y / 2), 0)).DistanceTo(middle));
            var off = light - middle;
            Report(
                (off / half).Length() < 0.5f,
                string.Create(CultureInfo.InvariantCulture, $"{when}: light {i} at ({light.X:0}, {light.Y:0}), the glint of {lens.Name} at ({middle.X:0}, {middle.Y:0}), half {half.X:0} by {half.Y:0}, off by ({off.X:0}, {off.Y:0})"));
        }
    }

    private void Gone(string how) => Report(
        GameFlow.Closing is null && SaveService.Instance.ReadClosed(SaveMode.Tutorial, ClosingCheck.CaseId) is null && SaveService.Instance.Peek(SaveMode.Tutorial, ClosingCheck.CaseId) is null,
        $"{how}, the case is over and nothing is kept");

    private static void Memory(string when)
    {
        using var process = Process.GetCurrentProcess();
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"[visit check] memory {when}: {process.PrivateMemorySize64 / 1048576} MiB private, {process.WorkingSet64 / 1048576} MiB working set, {Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576:0} MiB video, {Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed) / 1048576:0} MiB textures"));
    }

    private async Task Arrive(string scene)
    {
        await Until(() => !SceneFader.Instance.IsBusy && GetTree().CurrentScene?.SceneFilePath == scene);
        Report(GetTree().CurrentScene?.SceneFilePath == scene, $"came to {GetTree().CurrentScene?.SceneFilePath}");
        Memory("there");
    }

    private static bool Near(Vector3 a, Vector3 b, float within) => new Vector2(a.X - b.X, a.Z - b.Z).Length() < within;

    private void Shoot(string name)
    {
        if (_shots is not null)
        {
            GetViewport().GetTexture().GetImage().SaveJpg($"{_shots}/{name}.jpg", 0.93f);
        }
    }

    /// <summary>Waits for something, for a minute at most.</summary>
    private async Task Until(Func<bool> met)
    {
        var until = Time.GetTicksMsec() + 60_000;
        while (!met() && Time.GetTicksMsec() < until)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (!met())
        {
            Report(false, "waited a minute in vain");
        }
    }

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private void Report(bool good, string what)
    {
        _failed |= !good;
        GD.Print($"[visit check] {(good ? "ok" : "FAIL")} {what}");
    }
}
