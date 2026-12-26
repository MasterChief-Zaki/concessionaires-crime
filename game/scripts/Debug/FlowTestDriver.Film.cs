using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Core;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>The drive's parts about leaving the opening film, alone or with the whole prologue.</summary>
public partial class FlowTestDriver
{
    private const string AClick = "a click";

    /// <summary>Every way out of the film, and when it is tried: from its first picture to her own view.</summary>
    private static readonly (string Name, Func<bool, InputEvent> Event, double At)[] WaysOut =
    [
        ("Esc", Of(Key.Escape), 2.6),
        ("Enter", Of(Key.Enter), 0.3),
        ("the keypad's Enter", Of(Key.KpEnter), 9.0),
        ("Space", Of(Key.Space), 4.6),
        ("E", Of(Key.E), 7.0),
        (AClick, Click, 10.6),
        ("the pad's A", Of(JoyButton.A), 11.0),
        ("the pad's B", Of(JoyButton.B), 0.1),
        ("the pad's X", Of(JoyButton.X), 6.0),
        ("the pad's Y", Of(JoyButton.Y), 13.4),
        ("the pad's Start", Of(JoyButton.Start), 14.2),
    ];

    /// <summary>What the lamps of the hall threw back after the first way out: every other must leave them the same.</summary>
    private Dictionary<string, float>? _lamps;

    private static Func<bool, InputEvent> Of(Key key) => down => new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down };

    private static Func<bool, InputEvent> Of(JoyButton button) => down => new InputEventJoypadButton { ButtonIndex = button, Pressed = down };

    private static InputEvent Click(bool down) => DriveMouseGuard.Mark(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down });

    /// <summary>A press leaves the film; for a returning player the key that can be held leaves it as it comes up.</summary>
    private async Task FilmPressed(bool returning)
    {
        if (returning)
        {
            SaveService.Instance.MarkPrologueFinished();
        }

        Require(SaveService.Instance.PrologueFinished == returning, "this player has finished the prologue already");
        foreach (var (name, @event, at) in WaysOut)
        {
            var film = await OpenFilm();
            var hall = PrologueScene.Current!;
            Watch();
            var when = Math.Min(at, film.Cut.Length - 0.25);
            await Until(film, when);
            var waits = returning && @event(true).IsAction(SkipLine.Action);
            Send(@event(true));
            if (waits)
            {
                await Seconds(0.2);
                Require(film.Playing, $"{name} left the film before it came up");
                Send(@event(false));
                await Frames(3);
                Require(!film.Playing, $"{name} did not leave the film as it came up");
            }
            else
            {
                await Frames(3);
                Require(!film.Playing, $"{name} did not leave the film at once");
                await Seconds(0.08);
                Send(@event(false));
            }

            await WaitFor(() => hall.Player.InputEnabled, 0.6, $"she did not have the walk after {name}");
            await Seconds(0.6);
            RequireTheHall(hall, name);
            if (!returning)
            {
                Require(_mostShown == 0 && _mostPaint == 0, $"a new player saw the skip of the prologue ({_mostShown}, stroke {_mostPaint}) with {name}");
            }

            var lamps = Lamps(hall);
            _lamps ??= lamps;
            Require(lamps.Count > 0 && lamps.All(l => Mathf.IsEqualApprox(l.Value, _lamps.GetValueOrDefault(l.Key))), $"a lamp of the hall is not as it was after {name}");
            GD.Print($"[flow-drive] {name} left the film {(waits ? "as it came up" : "at once")}, {when:0.0} s into it");
        }

        if (returning)
        {
            await HalfHeldOverTheFilm();
        }

        await LeaveByPauseCard();
    }

    /// <summary>Held for less than it takes and let go over the film: neither skip is taken.</summary>
    private async Task HalfHeldOverTheFilm()
    {
        var film = await OpenFilm();
        await Until(film, 4.0);
        Watch();
        Hold(Key.Enter, down: true);
        await Seconds(0.65);
        await Shot("half_held");
        Hold(Key.Enter, down: false);
        await Seconds(0.8);
        Require(_mostPaint is > 0.4 and < 1 && Line.Paint == 0, $"half a hold laid {_mostPaint:0.00} and left {Line.Paint:0.00}");
        Require(film.Playing && !SceneFader.Instance.IsBusy, "half a hold ended the film");
        await Tap(Key.Escape);
        await WaitFor(() => PrologueScene.Current is { Player.InputEnabled: true, Film: null }, 1, "Esc did not leave the film after half a hold");
        GD.Print("[flow-drive] half a hold over the film changed nothing");
    }

    /// <summary>Held over the film, at its start, through its shots, and across its end into the hall.</summary>
    private async Task FilmHeld()
    {
        SaveService.Instance.MarkPrologueFinished();
        foreach (var (at, pad) in new[] { (0.02, false), (3.6, true), (6.5, false), (10.7, false), (12.8, true), (99, false) })
        {
            var film = await OpenFilm(menu: true);
            var wine = Wine(PrologueScene.Current!);
            var from = Math.Min(at, film.Cut.Length - 0.3);
            await Until(film, from);
            Watch();
            Press(pad, down: true);
            await Seconds(0.75);
            if (at is 6.5 or 12.8)
            {
                await Shot($"held_{at:0.0}");
            }

            await SkippedFrom($"{from:0.0} s of the film{(pad ? ", with the pad" : string.Empty)}", wine);
            Press(pad, down: false);
            await Back();
        }
    }

    /// <summary>
    /// Held from the loading card as it goes, and completed over the film. Only the first loading of the prologue in a
    /// session is long enough for the card.
    /// </summary>
    private async Task HeldFromTheCard(bool pad)
    {
        SaveService.Instance.MarkPrologueFinished();
        await NewTutorial();
        await WaitFor(() => PrologueScene.Current is { } p && p.IsNodeReady() && !SceneFader.Instance.IsSwapping, 90, "the prologue did not open");
        var card = SceneFader.Instance.GetChildren().OfType<LoadingCard>().LastOrDefault();
        Require(card is not null, "there was no loading card: play this part first");
        await WaitFor(() => !IsInstanceValid(card) || card!.Modulate.A < 1, 10, "the loading card did not go");
        Require(SceneFader.Instance.IsBusy, "the loading was over before the key went down");
        var wine = Wine(PrologueScene.Current!);
        Watch();
        Press(pad, down: true);
        await WaitFor(() => PrologueScene.Current?.Film is { Playing: true }, 5, "the film did not start under the held key");
        Require(Line.IsHeld && Line.Paint > 0, $"the hold did not go on into the film (stroke {Line.Paint:0.00})");
        GD.Print($"[flow-drive] the film came up with {Line.Paint:0.00} of the hold done");
        await SkippedFrom("the loading card into the film", wine);
        Press(pad, down: false);
        await Back();
    }

    /// <summary>The hold under way is one hold: the topic follows within its second, and nothing of the evening with it.</summary>
    private async Task SkippedFrom(string where, ShaderMaterial? wine)
    {
        await WaitFor(() => SceneFader.Instance.IsBusy && Line.Paint >= 1, 20, $"held from {where}: it did not skip");
        var took = Watched;

        // On a slow machine the hold counts no more than its share of each long frame.
        Require(_counted is > 0.9 and < 1.25, $"held from {where}: it took {_counted:0.00} s, by the clock {took:0.00} s");
        await WaitFor(() => SceneFader.Instance.IsDark, 3, "the screen did not go dark after the skip");
        await Frames(3);
        Require(AudioMix.Instance?.Voices.Speaking is null, "a voice was still heard as the screen was dark");
        await AtTheQuestion();
        Require(PrologueScene.Current is null, "the hall is still there");
        Require(TopicScreen.Current is { WaitCard: null }, "the key held to skip chose a case");
        Require(PauseCard.Current is null && !GetTree().Paused, "the game is paused after the skip");
        RequireWholePrologue();
        var heard = Heard();
        Require(heard.Count == 0, $"still heard at the question: {string.Join(", ", heard)}");
        Require(wine is null || wine.GetShaderParameter("glow").AsSingle() == 0, "her glass still glows");
        Require(Line.FilmKey is null, "the way out of the film is still named");
        GD.Print($"[flow-drive] held from {where}: skipped after {took:0.00} s, and the topic asked in silence");
    }

    /// <summary>Tapped again and again from the film's first moment on, or twice in a hurry: it goes, and nothing else does.</summary>
    private async Task ManyTaps()
    {
        foreach (var name in new[] { "Enter", "Space", "E", AClick, "the pad's Y", "the pad's A" })
        {
            var @event = WaysOut.Single(w => w.Name == name).Event;
            await OpenFilm();
            var hall = PrologueScene.Current!;
            for (var i = 0; i < 16; i++)
            {
                Send(@event(true));
                await Seconds(0.05);
                Send(@event(false));
                await Seconds(0.05);
            }

            await WaitFor(() => hall.Player.InputEnabled, 0.6, $"she did not have the walk after many taps of {name}");
            RequireTheHall(hall, $"many taps of {name}");
            GD.Print($"[flow-drive] sixteen taps of {name} left the film and nothing else");
        }

        await TwiceInAHurry();
        await PausedUnderItsLastWords();
        await LeaveByPauseCard();
    }

    /// <summary>The keys that pause as well: the second of two quick presses is still the film's, and one later on pauses.</summary>
    private async Task TwiceInAHurry()
    {
        foreach (var (name, gap) in new[] { ("Esc", 0.12), ("Esc", 0.3), ("Esc", 0.5), ("the pad's Start", 0.3) })
        {
            var @event = WaysOut.Single(w => w.Name == name).Event;
            var film = await OpenFilm();
            var hall = PrologueScene.Current!;
            await Until(film, 2.0);
            for (var i = 0; i < 2; i++)
            {
                Send(@event(true));
                await Seconds(0.04);
                Send(@event(false));
                await Seconds(gap - 0.04);
            }

            await Seconds(0.6);
            RequireTheHall(hall, $"{name} twice in {gap:0.00} s");
            Require(Input.MouseMode == Input.MouseModeEnum.Captured, $"she cannot look round after {name} twice in {gap:0.00} s");
            Send(@event(true));
            Send(@event(false));
            await WaitFor(() => PauseCard.Current is not null, 1, $"{name} did not pause once the film had gone");
            await Seconds(0.5);
            await Tap(Key.Escape);
            GD.Print($"[flow-drive] {name} twice in {gap:0.00} s left the film and nothing else; a third press paused");
        }
    }

    /// <summary>Paused as she has the walk: with reduced motion the film's words are up still, and go.</summary>
    private async Task PausedUnderItsLastWords()
    {
        var film = await OpenFilm();
        var hall = PrologueScene.Current!;
        await WaitFor(() => hall.Player.InputEnabled, 30, "she did not have the walk after the film");
        var words = film.ShowsTitle;
        await Tap(Key.Escape);
        await Seconds(0.4);
        Require(PauseCard.Current is not null, "Esc did not pause as the film ended");
        Require(hall.Film is null, "the film's words stand over the pause card");
        await Shot("paused_at_its_end");
        await Tap(Key.Escape);
        await Seconds(0.4);
        RequireTheHall(hall, "a pause as the film ended");
        GD.Print($"[flow-drive] paused as the film ended, its words {(words ? "up still" : "gone already")}: nothing of it lies over the card");
    }

    /// <summary>The row of hints over the film in every language: at its corner, whole, apart from the captions, and captured.</summary>
    private async Task Row()
    {
        var returning = SaveService.Instance.PrologueFinished;
        var spoken = SettingsService.Instance.Current;
        foreach (var locale in Locales.All)
        {
            SettingsService.Instance.Update(s => s.WithLocale(locale.Code));
            var film = await OpenFilm();
            var shots = new Queue<double>(film.Cut.Spoken.Select(l => l.At + 0.9).Append(film.Cut.TitleFrom + 1.2));
            var closest = float.MaxValue;
            var (named, captioned) = (0, 0);
            var pad = false;
            while (film.Playing)
            {
                var screen = GetViewport().GetVisibleRect();
                if (Line.FilmKey is { } key)
                {
                    named++;
                    var row = returning ? Line.FilmBand.Merge(Line.Band) : Line.FilmBand;
                    var fromEnd = locale.IsRightToLeft ? row.Position.X : screen.End.X - row.End.X;
                    Require(screen.Encloses(row) && Mathf.IsEqualApprox(fromEnd, 68), $"the row is not in its corner in {locale.Code}: {row}");
                    Require(!returning || !Line.FilmBand.Grow(-0.5f).Intersects(Line.Band), $"the two hints lie on each other in {locale.Code}");
                    Require(!returning || (Line.FilmBand.Position.Y == Line.Band.Position.Y && Line.FilmBand.Size.Y == Line.Band.Size.Y), $"the two hints are not one row in {locale.Code}");
                    Require(returning ? Line.Shown >= 0.99f : Line.Shown == 0, $"the skip of the prologue is shown {Line.Shown:0.00} in {locale.Code}");
                    Require(key == (pad ? "B" : Tr("ui.key.esc").ToUpperInvariant()), $"the key named is {key}");
                    foreach (var band in film.Titles.Captions.FindChildren("*", nameof(PanelContainer), recursive: true, owned: false).OfType<Control>())
                    {
                        captioned++;
                        var caption = band.GetGlobalRect();
                        closest = Mathf.Min(closest, locale.IsRightToLeft ? caption.Position.X - row.End.X : row.Position.X - caption.End.X);
                    }
                }

                if (shots.TryPeek(out var next) && film.At >= next)
                {
                    await Shot($"{(returning ? "both" : "new")}_{shots.Count}");
                    shots.Dequeue();
                    if (shots.Count == 1)
                    {
                        // A press of the pad's stick names the pad's keys from here on.
                        pad = true;
                        await TapPad(JoyButton.LeftStick);
                    }
                }

                await Frame();
            }

            Require(named > 100 && captioned > 100, $"the row was seen for {named} frames and {captioned} with a caption in {locale.Code}");
            GD.Print($"[flow-drive] the row in {locale.Code}: film {Line.FilmBand}, prologue {(returning ? Line.Band.ToString() : "not shown")}; the nearest caption is {closest:0} px away");
            Require(closest >= 12, $"a caption comes within {closest:0} px of the row in {locale.Code}");
            await WaitFor(() => PrologueScene.Current!.Player.InputEnabled, 1, "she did not have the walk after the film");
            await Tap(Key.Shift);
        }

        SettingsService.Instance.Update(_ => spoken);
        await LeaveByPauseCard();
    }

    // ---------------------------------------------------------------- steps

    /// <summary>A new run up to its film, from the menu or straight from the prologue before.</summary>
    private async Task<OpeningFilm> OpenFilm(bool menu = false)
    {
        if (menu || MainMenu.Current is not null)
        {
            await NewTutorial();
        }
        else
        {
            Cases.BeginRun(Concessionaire.Core.Save.SaveMode.Tutorial);
            Line.Restart();
            var before = PrologueScene.Current;
            SceneFader.Instance.ChangeScene(MainMenu.PrologueScene);
            await WaitFor(() => PrologueScene.Current != before, 90, "the prologue did not open again");
        }

        return await AtTheFilm();
    }

    private async Task<OpeningFilm> AtTheFilm()
    {
        await WaitFor(() => PrologueScene.Current is { Film: { Playing: true } } p && p.IsNodeReady() && !SceneFader.Instance.IsBusy, 90, "the prologue did not open with its film");
        var film = PrologueScene.Current!.Film!;
        Require(!PrologueScene.Current.Player.InputEnabled, "she can walk during the film");
        return film;
    }

    private async Task Until(OpeningFilm film, double at)
    {
        await WaitFor(() => !film.Playing || film.At >= at, 60, $"the film did not come to {at:0.0} s");
        Require(film.Playing, $"the film was over before {at:0.0} s");
    }

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await Frame();
        }
    }

    /// <summary>She is in the hall with the walk, and nothing else came of the press.</summary>
    private static void RequireTheHall(PrologueScene hall, string after)
    {
        Require(PrologueScene.Current == hall && !hall.IsOver && !SceneFader.Instance.IsBusy, $"the prologue ended after {after}");
        Require(hall.Film is not { Running: true } && hall.Player.InputEnabled, $"she does not have the walk after {after}");
        Require(PauseCard.Current is null && !hall.GetTree().Paused, $"the pause card came up after {after}");
        Require(Line.Paint == 0, $"paint stayed after {after}");
    }

    private static Dictionary<string, float> Lamps(PrologueScene hall) =>
        hall.FindChildren("*", nameof(OmniLight3D), recursive: true, owned: false).OfType<Light3D>()
            .Where(l => !l.IsQueuedForDeletion())
            .GroupBy(l => hall.GetPathTo(l).ToString(), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().LightSpecular, StringComparer.Ordinal);

    /// <summary>The wine in her own glass, which the film lights from within for its way out of it.</summary>
    private static ShaderMaterial? Wine(PrologueScene hall) =>
        hall.Player.FindChildren("Wine", nameof(MeshInstance3D), recursive: true, owned: false).OfType<MeshInstance3D>()
            .Select(m => m.Mesh?.SurfaceGetMaterial(0)).OfType<ShaderMaterial>().FirstOrDefault();

    /// <summary>What plays loud enough to be heard now, by file, but for the question's own music.</summary>
    private List<string> Heard()
    {
        var heard = new List<string>();
        foreach (var node in GetTree().Root.FindChildren("*", string.Empty, recursive: true, owned: false))
        {
            if (GetTree().CurrentScene?.IsAncestorOf(node) == true)
            {
                continue;
            }

            var (playing, db, stream) = node switch
            {
                AudioStreamPlayer p => (p.Playing, p.VolumeDb, p.Stream),
                AudioStreamPlayer3D p => (p.Playing, p.VolumeDb, p.Stream),
                _ => (false, 0f, null),
            };
            if (playing && db > -60 && stream?.ResourcePath is { Length: > 0 } path)
            {
                heard.Add($"{path} ({db:0} dB)");
            }
        }

        return heard;
    }
}
