using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Core;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// The drive's part about the opening film. By default the film is watched: every line said and captioned, the way
/// out shown, the evening held, and the last picture Nadia's own view to the millimetre. With <c>--skip-film</c> it is
/// left with Esc. With <c>--film-check</c> nothing else is played: it is left in every way there is, one opening of the
/// prologue each, then broken, stalled, and caught by a case that fails; each time she must have the walk (or the
/// error card must stand).
/// </summary>
public partial class PrologueTestDriver
{
    /// <summary>Every way out, each in another part of the film, from the black it opens on to her own view.</summary>
    private static readonly (string Name, InputEvent Event, double At)[] WaysOut =
    [
        ("Esc", Press(Key.Escape), 1.6),
        ("Enter", Press(Key.Enter), 0.3),
        ("Space", Press(Key.Space), 4.6),
        ("E", Press(Key.E), 7.0),
        ("a click", Click(), 10.6),
        ("the pad's A", new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = true }, 11.5),
        ("the pad's Start", new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Pressed = true }, 14.3),
    ];

    /// <summary>What a hand does without meaning to leave.</summary>
    private static readonly (string Name, InputEvent Event)[] NotWaysOut =
    [
        ("a mouse move", DriveMouseGuard.Mark(new InputEventMouseMotion { Relative = new Vector2(40, 12), ScreenRelative = new Vector2(40, 12) })),
        ("W", Press(Key.W)),
        ("Enter let go", new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = false }),
        ("Enter held", new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = true, Echo = true }),
        ("the mouse wheel", DriveMouseGuard.Mark(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true })),
        ("the pad's stick", new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = 0.8f }),
    ];

    /// <summary>The driver's own events are let through to the game; everyone else's are not.</summary>
    private bool _sending;

    private static InputEventMouseButton Click() => DriveMouseGuard.Mark(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });

    private static InputEventKey Press(Key key) => new() { Keycode = key, PhysicalKeycode = key, Pressed = true };

    private void SendInput(InputEvent @event)
    {
        _sending = true;
        GetViewport().PushInput(@event);
        _sending = false;
    }

    /// <summary>Watches the film through, or leaves it at once, before the evening is driven.</summary>
    private async Task<bool> PassFilm(PrologueScene scene)
    {
        if (!await WaitFor(() => scene.Film is { Playing: true }, 40, "the opening film did not start"))
        {
            return false;
        }

        return OS.GetCmdlineUserArgs().Contains("--skip-film")
            ? await LeaveFilm(scene, "Esc", Press(Key.Escape), 0.2)
            : await WatchFilm(scene, scene.Film!);
    }

    private async Task<bool> WatchFilm(PrologueScene scene, OpeningFilm film)
    {
        var cut = film.Cut;
        var problems = new HashSet<string>(StringComparer.Ordinal);
        var said = new HashSet<string>(StringComparer.Ordinal);
        var read = new Dictionary<string, double>(StringComparer.Ordinal);
        var pictures = new Queue<double>(cut.Moves ? [2.2, 4.6, 6.4, 8.8, 10.7, 11.1, 12.2, 13.0] : [2.2, 4.6, 8.8, 10.9]);
        double? hint = null;
        Image? last = null;
        var step = 0.0;
        while (film.Running)
        {
            if (scene.Player.InputEnabled)
            {
                problems.Add("she could walk during it");
            }

            if (scene.Now > 0 || scene.Evening.Asides.IsSpeaking)
            {
                problems.Add("the evening went on behind it");
            }

            hint ??= film.Titles.Hint is not null ? film.At : null;
            if (AudioMix.Instance?.Voices.Speaking is { } voice)
            {
                said.Add(voice);
            }

            if (film.Titles.Captions.Rows.Count() > 1)
            {
                problems.Add("two lines were captioned at once");
            }

            foreach (var (line, alpha) in film.Titles.Captions.Rows)
            {
                if (alpha > 0.8f && line.LineId is { } id)
                {
                    read[id] = read.GetValueOrDefault(id) + GetProcessDeltaTime();
                }
            }

            if (pictures.TryPeek(out var next) && film.At >= next)
            {
                pictures.Dequeue();
                await Shot($"00_film_{next:00.0}");
            }

            if (film.At > cut.RestsAt + 0.05 && GetViewport().GetCamera3D() is { } camera)
            {
                var hers = scene.Player.Camera;
                var off = camera.GlobalPosition.DistanceTo(hers.GlobalPosition);
                var turned = (-camera.GlobalBasis.Z).AngleTo(-hers.GlobalBasis.Z);
                if (off > 0.001f || turned > 0.001f || !Mathf.IsEqualApprox(camera.Fov, hers.Fov))
                {
                    problems.Add($"its last picture is not her view: {off * 1000:0.0} mm and {Mathf.RadToDeg(turned):0.00} degrees off, {camera.Fov:0} wide");
                }
            }

            if (film.At >= cut.Length - 0.25 && await Picture() is { } picture)
            {
                step = last is null ? step : Math.Max(step, Difference(last, picture));
                last = picture;
            }

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        problems.UnionWith(cut.Spoken.Where(l => !said.Contains(l.LineId)).Select(l => $"{l.LineId} was not heard"));
        problems.UnionWith(cut.Spoken.Where(l => read.GetValueOrDefault(l.LineId) < 1.4).Select(l => $"{l.LineId} was captioned for {read.GetValueOrDefault(l.LineId):0.0} s"));
        if (hint is not { } shown || shown > cut.HintFrom + 0.6)
        {
            problems.Add("the way to skip it did not show in time");
        }

        // The one cut that must not be seen: from the film's camera to hers. It may change the picture no more than her own
        // breathing did from one frame to the next just before.
        var first = await Picture();
        if (last is not null && first is not null)
        {
            var change = Difference(last, first);
            GD.Print($"[test-drive] from the film to her view the picture changed by {change:0.0000}, and by up to {step:0.0000} a frame before that");
            if (change > (2.5 * step) + 0.004)
            {
                problems.Add($"the picture jumps as it ends ({change:0.0000})");
            }
        }

        problems.UnionWith(HasTheWalk(scene));
        foreach (var problem in problems)
        {
            GD.PushError($"[test-drive] FAIL: the opening film: {problem}.");
        }

        if (problems.Count > 0 || !await WaitFor(() => scene.Film is null, 5, "the film did not go away"))
        {
            return false;
        }

        GD.Print($"[test-drive] the opening film played through ({(cut.Moves ? "moving" : "still")}, {cut.Length:0.0} s), skip shown from {hint:0.0} s, {said.Count} lines heard and captioned");
        return true;
    }

    /// <summary>Leaves the film with one event; she must have the walk within half a second.</summary>
    private async Task<bool> LeaveFilm(PrologueScene scene, string name, InputEvent @event, double at)
    {
        var film = scene.Film!;
        while (film.Running && film.At < at)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        SendInput(@event);
        var took = 0.0;
        while (film.Running && took < 1)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            took += GetProcessDeltaTime();
        }

        var problems = HasTheWalk(scene).ToList();
        if (took > 0.5)
        {
            problems.Add($"it took {took:0.00} s");
        }

        if (PauseCard.Current is not null)
        {
            problems.Add("the pause card came up");
        }

        foreach (var problem in problems)
        {
            GD.PushError($"[test-drive] FAIL: leaving the opening film with {name}: {problem}.");
        }

        if (problems.Count > 0 || !await WaitFor(() => scene.Film is null, 5, $"the film did not go away after {name}"))
        {
            return false;
        }

        GD.Print($"[test-drive] left the opening film with {name} at {at:0.0} s; she had the walk {took:0.00} s later");
        return true;
    }

    /// <summary>What is wrong with her having the walk, if anything: her view, her legs, and her glasses as they were.</summary>
    private IEnumerable<string> HasTheWalk(PrologueScene scene)
    {
        if (!scene.Player.InputEnabled)
        {
            yield return "she has no walk after it";
        }

        if (GetViewport().GetCamera3D() != scene.Player.Camera)
        {
            yield return "the view after it is not hers";
        }

        if (scene.Player.Tray.FindChildren("*", "MeshInstance3D", recursive: true, owned: false).OfType<MeshInstance3D>().Any(m => m.MaterialOverlay is not null))
        {
            yield return "her glasses are not as they were";
        }
    }

    private async Task<bool> CheckFilm()
    {
        foreach (var (name, @event, at) in WaysOut)
        {
            if (await OpenPrologue() is not { } scene)
            {
                return false;
            }

            if (@event == WaysOut[0].Event && !await StaysOn(scene))
            {
                return false;
            }

            if (!await LeaveFilm(scene, name, @event, Math.Min(at, scene.Film!.Cut.Length - 0.2)))
            {
                return false;
            }
        }

        // Broken as it is made, broken on the way, and stuck.
        foreach (var fault in new[] { "build", "3.0", "stall" })
        {
            OpeningFilm.DebugFault = fault;
            var opened = await OpenPrologue(waitForFilm: false);
            var walks = opened is { } scene && await WaitFor(() => scene.Player.InputEnabled, 60, $"she has no walk after the fault '{fault}'");
            OpeningFilm.DebugFault = null;
            if (!walks || HasTheWalk(opened!).Any() || opened!.Film is { Running: true })
            {
                GD.PushError($"[test-drive] FAIL: the fault '{fault}' in the opening film left: {(opened is null ? "no prologue" : string.Join(", ", HasTheWalk(opened)))}.");
                return false;
            }

            GD.Print($"[test-drive] the fault '{fault}' in the opening film left her with the walk");
        }

        return await FailTheCase();
    }

    /// <summary>What is not meant to leave the film does not.</summary>
    private async Task<bool> StaysOn(PrologueScene scene)
    {
        while (scene.Film is { Running: true, At: < 1 })
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        foreach (var (name, @event) in NotWaysOut)
        {
            SendInput(@event);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (scene.Film is not { Playing: true })
            {
                GD.PushError($"[test-drive] FAIL: {name} left the opening film.");
                return false;
            }
        }

        // A click on the window from outside it.
        scene.Film!.Notification((int)NotificationApplicationFocusIn);
        SendInput(Click());
        if (scene.Film is not { Playing: true })
        {
            GD.PushError("[test-drive] FAIL: the click that brought the window back left the opening film.");
            return false;
        }

        GD.Print($"[test-drive] the film stays on for {string.Join(", ", NotWaysOut.Select(n => n.Name))}, and the click that brings the window back");
        return true;
    }

    /// <summary>The case being written fails while the film runs: the film gives way to the error card.</summary>
    private async Task<bool> FailTheCase()
    {
        var cases = CaseGenerationService.Instance;
        cases.DebugHold(GenerationStage.WritingTestimony);
        if (await OpenPrologue() is not { } scene)
        {
            return false;
        }

        while (scene.Film is { Running: true, At: < 2 })
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        cases.DebugRelease();
        if (!await WaitFor(() => scene.FindChildren("*", nameof(CanvasLayer), recursive: true, owned: false).SelectMany(l => l.GetChildren()).OfType<CaseWaitCard>().Any(c => c.ShowsFailure), 10, "a case that failed during the film did not show the error card"))
        {
            return false;
        }

        if (scene.Film is { Running: true } || scene.Player.InputEnabled)
        {
            GD.PushError("[test-drive] FAIL: the film or the walk went on behind the error card.");
            return false;
        }

        await Seconds(1.4);
        await Shot("00_film_case_failed");
        GD.Print("[test-drive] a case that failed during the film ended on the error card");
        return true;
    }

    /// <summary>Opens the prologue afresh, as the menu does. Without a window nothing is drawn, and the loading card waits for a drawn frame, so there the scene is changed directly.</summary>
    private async Task<PrologueScene?> OpenPrologue(bool waitForFilm = true)
    {
        var before = PrologueScene.Current;
        if (DisplayServer.GetName() == "headless")
        {
            GetTree().ChangeSceneToFile(MainMenu.PrologueScene);
        }
        else
        {
            SceneFader.Instance.ChangeScene(MainMenu.PrologueScene);
        }

        if (!await WaitFor(() => PrologueScene.Current is { } p && p != before && p.IsNodeReady() && !SceneFader.Instance.IsBusy, 60, "the prologue did not open"))
        {
            return null;
        }

        var scene = PrologueScene.Current!;
        return !waitForFilm || await WaitFor(() => scene.Film is { Playing: true }, 10, "the opening film did not start") ? scene : null;
    }

    private async Task<Image?> Picture()
    {
        if (DisplayServer.GetName() == "headless")
        {
            return null;
        }

        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        image.Resize(160, 90, Image.Interpolation.Lanczos);
        return image;
    }

    /// <summary>How different two pictures are on average, 0 to 1, away from the edges where the hint and the order card are.</summary>
    private static double Difference(Image a, Image b)
    {
        var sum = 0.0;
        var count = 0;
        for (var y = 20; y < 78; y++)
        {
            for (var x = 24; x < 136; x++)
            {
                var (p, q) = (a.GetPixel(x, y), b.GetPixel(x, y));
                sum += (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B)) / 3;
                count++;
            }
        }

        return sum / count;
    }
}
