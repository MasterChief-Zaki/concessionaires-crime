using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Save;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay (debug builds only): when the player changes language, does everything on the screen follow?
/// <para>
/// <c>--language-check=PART --from=en_GB --to=ar_EG</c> plays one part of the game twice, by the same steps. The first
/// time it starts in the one language and changes to the other on the way, through <see cref="SettingsService.Update"/>
/// as the Options row does; the second time it is in the other language all along. All that a player can then read
/// (<see cref="LanguageSnapshot"/>) must be the same both times: its words, the way it runs, its type and its place, and
/// whether a card lies over it. Every difference is a fault, and so are any text left in the first language and a right
/// answer that is refused after the change.
/// </para>
/// <para>
/// Each look says how a player gets there: <c>live</c> was on the screen while the language changed, <c>again</c> was
/// opened again after it, and <c>forced</c> cannot be up while Options is open, so nobody sees it today.
/// </para>
/// <para>
/// Parts: menu, cards, hall, door, arrival, house, talk, puzzles, machines, panels, saves, closing. <c>--only=a,b</c> keeps a part
/// to some of its steps: cards to topic, loading, film, end, debrief; hall to own, earring, table, stair, agent; talk to
/// some of the people; puzzles to slot1 to slot6; machines to some of them by name. With <c>--case=FILE</c> the parts in
/// the house play a case written by a model instead of an offline one. <c>--shots=DIR</c> (with a window) keeps a picture
/// of every look, before the change too, for the words that are painted by hand. It needs a <c>--save-dir=</c> of its own, and deletes the cases
/// saved there: both rounds begin without any.
/// </para>
/// <para>
/// Runs headless, a part at a time. The exit code is 0 with no fault, 1 with faults, 2 when the check could not go on.
/// </para>
/// </summary>
public sealed partial class LanguageCheck : Node
{
    private const string Tag = "[language]";

    /// <summary>
    /// The line that names the skip key, the captions and the word that the case was saved come and go by the clock: they are
    /// compared when they are up both times. A tag has only its type for a name while the one before it is still going.
    /// </summary>
    private static readonly string[] ByTheClock = ["/Fader/SkipLine", "/Subtitles/", "/Hud/SavedTag", "/Hud/BrushTag"];

    /// <summary>How far a box may stand from its place, in pixels, before it is out of place.</summary>
    private const float Slack = 4f;

    private readonly string _part;
    private readonly Locale _from;
    private readonly Locale _to;
    private readonly string? _shots;
    private readonly HashSet<string> _only;
    private readonly List<Look>[] _looks = [[], []];
    private readonly List<string> _refused = [];
    private readonly HashSet<string> _saidBefore = new(StringComparer.Ordinal);
    private readonly Dictionary<ulong, ulong> _paintedAt = [];
    private readonly Dictionary<string, string> _keysOfFrom = new(StringComparer.Ordinal);
    private readonly HashSet<string> _wordsOfTo = new(StringComparer.Ordinal);
    private readonly HashSet<string> _asSaid = new(StringComparer.Ordinal);
    private Locale? _caseLocale;
    private string _caseTopic = string.Empty;
    private ulong _switchedAt;
    private int _pass;

    public LanguageCheck(string part, string from, string to, string? only, string? shots)
    {
        _part = part;
        _from = Locales.Resolve(from);
        _to = Locales.Resolve(to);
        _only = only?.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal) ?? [];
        _shots = shots;
    }

    public LanguageCheck()
        : this("menu", "en_GB", "ar_EG", null, null)
    {
    }

    /// <summary>How a player comes to see a screen after the language has changed.</summary>
    private enum Reach
    {
        /// <summary>It was up while the language changed.</summary>
        Live,

        /// <summary>It was opened again afterwards.</summary>
        Again,

        /// <summary>It cannot be up while Options is open: only this check changes the language under it.</summary>
        Forced,
    }

    /// <summary>In the second time round, which knows only the second language.</summary>
    private bool Fresh => _pass == 1;

    public override void _Ready()
    {
        Name = "LanguageCheck";
        ProcessMode = ProcessModeEnum.Always;
        Callable.From(Start).CallDeferred();
    }

    private async void Start()
    {
        try
        {
            Require(_from != _to, "--from and --to are the same language");
            Require(SaveService.Instance.Directory != SaveService.SaveDirectory, "it deletes saved cases: give it a folder of its own with --save-dir=user://saves-language/");
            ReadTables();
            ReadCase();
            if (DisplayServer.GetName() == "headless")
            {
                // A headless canvas is square: give it the shape of the window the game is made for.
                GetTree().Root.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
            }

            for (_pass = 0; _pass < _looks.Length; _pass++)
            {
                GD.Print($"{Tag} PASS {_part}: {(Fresh ? $"{_to.Code} all along" : $"{_from.Code}, then {_to.Code}")}");
                DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(OfflineCoach.SeenPath));
                SaveService.Instance.MarkPrologueFinished();
                SettingsService.Instance.Update(s => s.WithReducedMotion(true));
                await Back();
                if (!Fresh || _part != "menu")
                {
                    ForgetSaves();
                }

                await Play();
            }

            var faults = Report();
            Require(AgentModels.NetworkRequests == 0, "the check made a network request");
            GD.Print($"{Tag} DONE {_part}, {_from.Code} to {_to.Code}: {faults} faults");
            GetTree().Quit(faults > 0 ? 1 : 0);
        }
        catch (Exception exception)
        {
            GD.PushError($"{Tag} the check could not go on: {(exception is DriveFailure ? exception.Message : exception)}");
            GetTree().Quit(2);
        }
    }

    private Task Play() => _part switch
    {
        "menu" => Menu(),
        "cards" => Cards(),
        "hall" => Hall(),
        "door" => Door(),
        "arrival" => Arrival(),
        "house" => House(),
        "talk" => Talk(),
        "puzzles" => Puzzles(),
        "machines" => Machines(),
        "panels" => Panels(),
        "saves" => Saves(),
        "closing" => Closing(),
        _ => throw new DriveFailure($"there is no part '{_part}'"),
    };

    /// <summary>What one round leaves behind would show in the other, on the cards that list the saved cases.</summary>
    private static void ForgetSaves()
    {
        SaveService.Instance.Delete(SaveMode.Campaign);
        foreach (var offline in TutorialCaseLoader.Index.Cases)
        {
            SaveService.Instance.Delete(SaveMode.Tutorial, offline.Id);
        }
    }

    private bool Wanted(string name) => _only.Count == 0 || _only.Contains(name);

    /// <summary>To the second language, as the Options row goes there; nothing to do the second time round.</summary>
    private Task Switch() => ChangeInPlay(_to);

    /// <summary>Back to the language this time round began in, for the part's next screen.</summary>
    private Task Back() => ChangeInPlay(Fresh ? _to : _from);

    /// <summary>
    /// In the house Options is only to be had over the pause card, and the case follows once that is put down: so it goes up
    /// for the change if it is not up already.
    /// </summary>
    private async Task ChangeInPlay(Locale wanted)
    {
        if (InvestigationScene.Current is not { Session: not null, PanelOpen: false, Pause: null } house)
        {
            await Change(wanted);
            return;
        }

        house.OpenPause();
        await Change(wanted);
        house.Pause!.Resume();
        await Settle();
        await WaitFor(() => !Tags(), 10, "the tag of the save stays");
    }

    /// <summary>Steps through the languages the shorter way round, as a player would press.</summary>
    private async Task Change(Locale wanted)
    {
        var settings = SettingsService.Instance;
        WatchHandLettering();
        _switchedAt = Engine.GetProcessFrames();
        var ahead = 0;
        for (var locale = settings.CurrentLocale; locale != wanted; locale = Locales.Cycle(locale, 1))
        {
            ahead++;
        }

        while (settings.CurrentLocale != wanted)
        {
            settings.Update(s => s.WithLocale(Locales.Cycle(settings.CurrentLocale, ahead * 2 <= Locales.All.Count ? 1 : -1).Code));
            await Frames(2);
        }

        await Settle();
    }

    /// <summary>Remembers what is on the screen before the language changes, to know it again afterwards.</summary>
    private async Task Before(string step)
    {
        await Frames(3);
        if (Fresh)
        {
            return;
        }

        var seen = LanguageSnapshot.Take(GetTree().Root, this);
        Require(seen.Texts.Count > 0, $"{step}: there is nothing to read");
        foreach (var text in seen.Texts.Values)
        {
            _saidBefore.Add(text.Words);
        }

        await Keep(step, "before");
    }

    /// <summary>A picture of the screen as it is, with <c>--shots=</c> and a window.</summary>
    private async Task Keep(string step, string round)
    {
        if (_shots is null || DisplayServer.GetName() == "headless")
        {
            return;
        }

        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var picture = GetViewport().GetTexture().GetImage();
        DirAccess.MakeDirRecursiveAbsolute(_shots);
        picture.SaveJpg($"{_shots}/{_part} {_from.Code} {_to.Code}, {step}, {round}.jpg", 0.85f);
    }

    /// <summary>Looks at the screen after the language has changed.</summary>
    private async Task See(string step, Reach reach)
    {
        // An open puzzle takes up to sixty frames to shrink its type until all of the paper shows.
        await Frames(InvestigationScene.Current?.PuzzlePanel?.OpenSlot is null ? 3 : 62);
        var seen = LanguageSnapshot.Take(GetTree().Root, this);
        Require(seen.Texts.Count > 0, $"{step}: there is nothing to read");
        Require(_looks[_pass].All(l => l.Step != step), $"two looks are called '{step}'");
        var unpainted = seen.HandLettered.Where(i => _paintedAt.TryGetValue(i.Value.GetInstanceId(), out var at) && at < _switchedAt).Select(i => i.Key).ToList();
        _looks[_pass].Add(new Look(step, reach, seen, unpainted));
        await Keep(step, Fresh ? "fresh" : "switched");
    }

    /// <summary>Notes from now on when each control that paints its own words is painted.</summary>
    private void WatchHandLettering()
    {
        foreach (var item in LanguageSnapshot.HandLetteredUnder(GetTree().Root))
        {
            var id = item.GetInstanceId();
            if (_paintedAt.TryAdd(id, 0))
            {
                item.Draw += () => _paintedAt[id] = Engine.GetProcessFrames();
            }
        }
    }

    /// <summary>Prints every fault once, with the first look that shows it, and gives their number.</summary>
    private int Report()
    {
        var faults = new Dictionary<Fault, List<Look>>();
        var texts = 0;
        foreach (var look in _looks[0])
        {
            var fresh = _looks[1].FirstOrDefault(l => l.Step == look.Step)
                ?? throw new DriveFailure($"the second time round never came to '{look.Step}'");
            texts += look.Seen.Texts.Count;
            foreach (var fault in Compare(look, fresh))
            {
                if (!faults.TryGetValue(fault, out var where))
                {
                    faults.Add(fault, where = []);
                }

                where.Add(look);
            }
        }

        foreach (var refused in _refused)
        {
            GD.Print($"{Tag} FAULT answer | again | {refused}");
        }

        foreach (var (fault, looks) in faults.OrderBy(f => f.Key.Kind == "place"))
        {
            var more = looks.Count > 1 ? $" (+{looks.Count - 1})" : string.Empty;
            GD.Print($"{Tag} FAULT {fault.Kind} | {Called(looks.Min(l => l.Reach))} | {looks[0].Step}{more} | {fault.Where}"
                + $" | {Short(fault.Switched)} | {Short(fault.Fresh)} | {fault.Note}");
        }

        foreach (var look in _looks[0])
        {
            GD.Print($"{Tag} LOOK {Called(look.Reach)} | {look.Step} | {look.Seen.Texts.Count} texts, {look.Seen.HandLettered.Count} painted by hand"
                + $" | {faults.Count(f => f.Value.Contains(look))} faults");
        }

        GD.Print($"{Tag} {_looks[0].Count} looks, {texts} texts");
        return faults.Count + _refused.Count;
    }

    private IEnumerable<Fault> Compare(Look switched, Look fresh)
    {
        var (parted, turned) = (new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
        foreach (var where in switched.Seen.Texts.Keys.Union(fresh.Seen.Texts.Keys))
        {
            var (a, b) = (switched.Seen.Texts.GetValueOrDefault(where), fresh.Seen.Texts.GetValueOrDefault(where));
            if (a is null || b is null)
            {
                parted.Add(Panel(where));
                if (ByTheClock.Any(c => where.Contains(c, StringComparison.Ordinal)))
                {
                    continue;
                }

                yield return new Fault(a is null ? "missing" : "extra", where, a?.Words ?? string.Empty, b?.Words ?? string.Empty, a is null ? string.Empty : Origin(a.Words));
                continue;
            }

            var (kinds, notes) = (new List<string>(), new List<string>());
            var origin = Origin(a.Words);
            if (Timeless(a.Words) != Timeless(b.Words))
            {
                kinds.Add("words");
                notes.Add(origin.Length > 0 ? origin : "neither the old text nor the new one");
            }
            else if (origin.Length > 0 && origin != SameBefore && !_asSaid.Contains(a.Words))
            {
                kinds.Add("words");
                notes.Add(origin + " both times");
            }

            if (a.Runs != b.Runs)
            {
                turned.Add(Panel(where));
                kinds.Add("direction");
                notes.Add($"{a.Runs} for {b.Runs}");
            }

            if (a.Type != b.Type)
            {
                kinds.Add("type");
                notes.Add($"{a.Type} for {b.Type}");
            }

            if (!a.InItsFont)
            {
                kinds.Add("letters");
                notes.Add($"{a.Type} has not every letter{(b.InItsFont ? string.Empty : " both times")}");
            }

            if (kinds.Count > 0)
            {
                parted.Add(Panel(where));
                yield return new Fault(string.Join('+', kinds), where, a.Words, b.Words, string.Join("; ", notes));
            }
        }

        foreach (var fault in Silent(switched))
        {
            yield return fault;
        }

        foreach (var (where, a) in switched.Seen.Sides)
        {
            if (fresh.Seen.Sides.TryGetValue(where, out var b) && a != b && !turned.Contains(Panel(where)))
            {
                yield return new Fault("mirror", where, a, b, string.Empty);
            }
        }

        foreach (var (where, a) in switched.Seen.Arrows)
        {
            if (fresh.Seen.Arrows.TryGetValue(where, out var b) && a != b)
            {
                yield return new Fault("arrows", where, a, b, string.Empty);
            }
        }

        // Options lies over the scene as it should, but nothing may lie over Options, where the language is changed, nor
        // the coach's card over anything else that has a word to say.
        const string options = "/OptionsPanel";
        foreach (var (where, card) in switched.Seen.Covered.Where(c => !c.Value.EndsWith(options, StringComparison.Ordinal)))
        {
            var both = fresh.Seen.Covered.ContainsKey(where);
            if (fresh.Seen.Texts.TryGetValue(where, out var b) && (!both || where.Contains(options, StringComparison.Ordinal) || card.Contains("/OfflineCoach/", StringComparison.Ordinal)))
            {
                yield return new Fault("covered", where, switched.Seen.Texts[where].Words, b.Words, $"under {card}{(both ? " both times" : string.Empty)}");
            }
        }

        foreach (var where in switched.Unpainted)
        {
            yield return new Fault("painted", where, "not painted again since the change", string.Empty, string.Empty);
        }

        // Words of another length move all that stands beside them, so a box counts only in a panel whose texts are as they should be.
        var moved = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (where, a) in switched.Seen.Boxes)
        {
            // A name hangs over somebody who breathes: where it stands says nothing, only how large it is.
            var overSomebody = where.Contains("/NameTags/", StringComparison.Ordinal);
            if (fresh.Seen.Boxes.TryGetValue(where, out var b) && Apart(a, overSomebody ? new Rect2(a.Position, b.Size) : b) && !parted.Contains(Panel(where))
                && !moved.Any(m => where.StartsWith(m + "/", StringComparison.Ordinal)))
            {
                moved.Add(where);
                yield return new Fault("place", where, Box(a), Box(b), string.Empty);
            }
        }
    }

    /// <summary>
    /// A case written by a model keeps its own words in every language, so they are no fault. But where the player changes
    /// the language, and where they take the case up again, a line must say so, and only then.
    /// </summary>
    private IEnumerable<Fault> Silent(Look look)
    {
        const string line = "/WrittenIn";
        var texts = look.Seen.Texts.Values;
        var keeps = _caseLocale is not null && _caseLocale != _to;
        foreach (var said in texts.Where(t => t.Where.EndsWith(line, StringComparison.Ordinal)))
        {
            if (!keeps || !said.Words.Contains(_caseLocale!.Endonym, StringComparison.Ordinal))
            {
                yield return new Fault("case", said.Where, said.Words, string.Empty, keeps ? "it does not name the language of the case" : "the case follows the player's language");
            }
        }

        foreach (var screen in keeps ? ["/PauseCard/OptionsPanel/", "/CampaignChoice/"] : Array.Empty<string>())
        {
            var here = texts.Where(t => t.Where.Contains(screen, StringComparison.Ordinal)).ToList();
            var about = screen.Contains("Options", StringComparison.Ordinal) ? here.Count > 0 : here.Any(t => t.Words.Contains(_caseTopic, StringComparison.Ordinal));
            if (about && !here.Any(t => t.Where.EndsWith(line, StringComparison.Ordinal)))
            {
                yield return new Fault("case", screen, string.Empty, string.Empty, $"it does not say that the case stays in {_caseLocale!.Code}");
            }
        }
    }

    /// <summary>The part of the screen a control belongs to: the third step down, as <c>/Investigation/Hud/PuzzlePanel</c>.</summary>
    private static string Panel(string where) => string.Join('/', where.Split('/').Take(4));

    /// <summary>The words with every time (0:12) put to nought: the two times round do not wait equally long.</summary>
    private static string Timeless(string words) => ClockTime().Replace(words, m => new string([.. m.Value.Select(c => c is >= '٠' and <= '٩' ? '٠' : c is ':' ? c : '0')]));

    [GeneratedRegex(@"\d+:\d\d")]
    private static partial Regex ClockTime();

    private const string SameBefore = "as before the change";

    /// <summary>What shows that <paramref name="words"/> are the first language's: its script, its table, or that they stood there before.</summary>
    private string Origin(string words)
    {
        if (InScriptOf(_from, words) && UiTheme.ScriptOf(_from) != UiTheme.ScriptOf(_to))
        {
            return $"{_from.Code} script";
        }

        if (_keysOfFrom.TryGetValue(words, out var key) && !_wordsOfTo.Contains(words))
        {
            return $"{_from.Code} for {key}";
        }

        return _saidBefore.Contains(words) ? SameBefore : string.Empty;
    }

    /// <summary>Whether a letter or a digit belongs to the locale's own script. Latin letters stand in every language: key names, the game's title.</summary>
    private static bool InScriptOf(Locale locale, string words) => UiTheme.ScriptOf(locale) switch
    {
        UiScript.Arabic => words.Any(c => c is (>= '\u0600' and <= '\u06FF') or (>= '\uFB50' and <= '\uFDFF') or (>= '\uFE70' and <= '\uFEFC')),
        UiScript.Cyrillic => words.Any(c => c is >= '\u0400' and <= '\u04FF'),
        UiScript.Han => words.Any(c => c is (>= '\u3000' and <= '\u303F') or (>= '\u3400' and <= '\u9FFF') or (>= '\uFF00' and <= '\uFFEF')),
        _ => false,
    };

    /// <summary>The string table, to know a text of the first language when it is met.</summary>
    private void ReadTables()
    {
        using var file = FileAccess.Open("res://content/strings.csv", FileAccess.ModeFlags.Read) ?? throw new DriveFailure("the string table cannot be read");
        var head = file.GetCsvLine();
        var (from, to) = (Array.IndexOf(head, _from.Code), Array.IndexOf(head, _to.Code));
        Require(from > 0 && to > 0, "the string table lacks one of the languages");
        while (!file.EofReached())
        {
            var row = file.GetCsvLine();
            if (row.Length == head.Length && row[from] != row[to])
            {
                _keysOfFrom.TryAdd(row[from], row[0]);
                _wordsOfTo.Add(row[to]);
            }
        }
    }

    /// <summary>What there is to know of the written case (<c>--case=</c>): it stays in its own language in both times round.</summary>
    private void ReadCase()
    {
        if (Written && CaseGenerationService.Instance.ActiveCase is { } written)
        {
            _caseLocale = Locales.Resolve(written.Locale);
            _caseTopic = written.Topic;
        }
    }

    private static bool Apart(Rect2 a, Rect2 b) =>
        Mathf.Abs(a.Position.X - b.Position.X) > Slack || Mathf.Abs(a.Position.Y - b.Position.Y) > Slack
        || Mathf.Abs(a.Size.X - b.Size.X) > Slack || Mathf.Abs(a.Size.Y - b.Size.Y) > Slack;

    private static string Called(Reach reach) => reach.ToString().ToLowerInvariant();

    private static string Box(Rect2 box) => $"{box.Position.X:0},{box.Position.Y:0} {box.Size.X:0}x{box.Size.Y:0}";

    private static string Short(string words)
    {
        var line = words.ReplaceLineEndings(" / ").Replace('|', '/');
        return line.Length > 110 ? line[..109] + "…" : line;
    }

    private static void Require(bool condition, string failure)
    {
        if (!condition)
        {
            throw new DriveFailure(failure);
        }
    }

    private async Task WaitFor(Func<bool> condition, double seconds, string failure)
    {
        var started = Time.GetTicksMsec();
        while (!condition())
        {
            Require(Time.GetTicksMsec() - started <= seconds * 1000, failure);
            await Frames(1);
        }
    }

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task Seconds(double seconds) =>
        await ToSignal(GetTree().CreateTimer(seconds, processAlways: true, ignoreTimeScale: true), SceneTreeTimer.SignalName.Timeout);

    /// <summary>Long enough for a card to fade in and for the layout to come to rest.</summary>
    private async Task Settle()
    {
        await Seconds(0.45);
        await Frames(3);
    }

    /// <summary>Opens a scene and waits until <paramref name="ready"/> says it can be used.</summary>
    private async Task Open(string path, Func<bool> ready)
    {
        var old = GetTree().CurrentScene;
        Require(GetTree().ChangeSceneToFile(path) == Error.Ok, $"could not open {path}");
        await WaitFor(() => GetTree().CurrentScene is { } now && now != old && now.IsNodeReady() && ready(), 60, $"{path} did not open");
        await Settle();
    }

    private sealed record Look(string Step, Reach Reach, LanguageSnapshot Seen, IReadOnlyList<string> Unpainted);

    /// <summary>One thing that is not as it would be had the game been in the second language all along.</summary>
    private sealed record Fault(string Kind, string Where, string Switched, string Fresh, string Note);

    private sealed class DriveFailure(string message) : Exception(message);
}
