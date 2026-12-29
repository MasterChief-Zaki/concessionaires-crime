using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Save;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// Shows the report sheet from sample cases (scenes/dev/report_check.tscn, which no export holds) and checks it:
/// <list type="bullet">
/// <item><c>--part=keys</c>: the arrival, the keys, the mouse and a pad;</item>
/// <item><c>--part=taps</c>: a player who goes on pressing while it arrives;</item>
/// <item><c>--part=pause</c>: the pause card and another language, with an idea open;</item>
/// <item><c>--part=fits</c>: every sample and face, that nothing is too small, cut or outside the sheet;</item>
/// <item><c>--shots=FOLDER</c>: pictures; <c>--part=show</c>: one sheet, left up to be used by hand.</item>
/// </list>
/// <c>--sample=</c> (<see cref="Samples"/>), <c>--language=</c>, <c>--face=</c> and <c>--open=2</c> or <c>--open=proof</c>
/// narrow each of them; several are given with commas. <c>--canvas=1920x1200</c> checks another shape of window, and
/// <c>--book=1560x960</c> another size of double page.
/// </summary>
public partial class ReportCheck : Control
{
    private const string CaseId = "simple-machines";
    private const string Killer = "samir";
    private const string Innocent = "gamal";

    /// <summary>
    /// right, wrong: some mistakes, under each name; thin: the right name with weak reasons; none, all, long, open: as the
    /// answers were; old: from before first answers were kept; mixed: answers in another language than the sheet;
    /// three: one correction more than the sheet has room for; written: a case a model wrote; bare: closed without a report.
    /// </summary>
    private static readonly string[] Samples = ["right", "wrong", "thin", "none", "all", "long", "open", "old", "mixed", "three", "written", "bare"];

    private readonly List<Key> _unused = [];
    private bool _failed;
    private int _onward;
    private ReportSheet? _paused;

    public override async void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var languages = List("--language=") ?? ["en_GB", "ar_EG", "fr", "es", "ru", "zh_CN"];
        var samples = List("--sample=") ?? Samples;
        var faces = List("--face=")?.Select(f => Enum.Parse<SheetFace>(f, ignoreCase: true)).ToArray() ?? Enum.GetValues<SheetFace>();
        var part = Argument("--part=");
        if (Argument("--canvas=") is { } canvas || DisplayServer.GetName() == "headless" && (canvas = "1920x1080") is not null)
        {
            var sides = canvas.Split('x').Select(int.Parse).ToArray();
            GetTree().Root.ContentScaleSize = new Vector2I(sides[0], sides[1]);
            GetTree().Root.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        }

        await Seconds(0.5);
        GD.Print($"[report] on a canvas of {Size}");
        if (part == "show")
        {
            Speak(languages[0]);
            Mount(Sample(samples[0], languages[0]), faces[^1]).Sheet.GrabFocus();
            return;
        }

        if (part == "keys")
        {
            foreach (var language in languages)
            {
                await Keys(language);
            }
        }
        else if (part == "taps")
        {
            foreach (var language in languages)
            {
                await Taps(language);
            }
        }
        else if (part == "pause")
        {
            foreach (var language in languages)
            {
                await Paused(language);
            }
        }
        else if (part == "fits")
        {
            await Fits(languages, samples, faces);
        }

        if (Argument("--shots=") is { } folder)
        {
            await Shoot(folder, languages, samples, faces, List("--open="));
        }

        GD.Print($"[report] {(_failed ? "FAILED" : "all good")}");
        GetTree().Quit(_failed ? 1 : 0);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true } key)
        {
            _unused.Add(key.Keycode);
        }

        // As the scenes that show the report do.
        if (_paused is { } sheet && PauseCard.IsRequest(@event))
        {
            GetViewport().SetInputAsHandled();
            var card = new PauseCard { Leaving = () => { } };
            card.Resumed += () => sheet.GrabFocus();
            AddChild(card);
        }
    }

    private static string? Argument(string name) =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];

    private static string[]? List(string name) => Argument(name)?.Split(',');

    private static void Speak(string locale) => SettingsService.Instance.Update(s => s.WithLocale(locale));

    private static void Still(bool still) => SettingsService.Instance.Update(s => s.WithReducedMotion(still));

    private async Task Keys(string language)
    {
        Speak(language);
        Still(false);
        var toSecond = language == "ar_EG" ? "left" : "right";
        var toFirst = language == "ar_EG" ? "right" : "left";
        var closed = Sample("right", language);

        // The arrival, left alone.
        var (ground, sheet) = Mount(closed, SheetFace.Screen);
        await Seconds(0.3);
        Report(sheet.Arriving && Written(sheet) == 0, "nothing is written before the sheet has the keys");
        var mark = (Label)sheet.FindChild("Mark", owned: false);
        var from = Time.GetTicksMsec();
        sheet.GrabFocus();
        await Seconds(1.2);
        var half = Written(sheet);
        Report(sheet.Arriving && half is > 0.2f and < 0.9f && mark.Modulate.A == 0, $"half way {half:P0} is written and the mark is still to come");
        while (sheet.Arriving && Time.GetTicksMsec() - from < 6000)
        {
            await Frame();
        }

        var took = (Time.GetTicksMsec() - from) / 1000.0;
        Report(took is > 2 and <= 3.1 && Written(sheet) >= 1 && mark.Modulate.A == 1 && sheet.Onward.HasFocus(), $"written in {took:0.00} s, the mark on it, the keys on the way on");

        // Up through the second page, across, open, back.
        await Press("up");
        Report(At("Again2"), $"up from the way on is the last line of the second page ({Where()})");
        await Press($"up,up,up,up,up,up");
        Report(At("Correction2"), $"and on up to its first ({Where()})");
        await Press(toFirst);
        Report(At("Idea1") || At("Idea2"), $"across is the line beside it ({Where()})");
        await Press("up,up,down");
        Report(At("Idea2"), $"down goes on to the next idea ({Where()})");
        await Press("enter");
        Report(sheet.IsOpen && Title(sheet) == closed.Debrief.IdeasInFoundOrder[1].Title && GetViewport().GuiGetFocusOwner().Name == "Close", $"enter opens it: {Title(sheet)}");
        Report(Shows(sheet, closed.Report!.Slots[1].First!.Answer) && Shows(sheet, closed.Report.Slots[1].First!.Told) && Shows(sheet, closed.Report.Slots[1].Answer!), "with both answers and what was said of the first");
        _unused.Clear();
        await Press("esc");
        Report(!sheet.IsOpen && At("Idea2") && _unused.Count == 0, $"Esc closes it and goes back to the line ({Where()})");
        await Press("esc");
        Report(!sheet.IsOpen && _unused.SequenceEqual([Key.Escape]), "with nothing open Esc is left to the pause card");
        await Press($"enter,{toFirst},down,enter");
        Report(sheet.IsOpen && Title(sheet) == closed.Debrief.IdeasInFoundOrder[2].Title, $"from an open idea across and on to the next: {Title(sheet)}");
        await Press("enter");
        Report(!sheet.IsOpen && At("Idea3"), $"enter on Close closes it ({Where()})");
        await Press("down,down,down,down");
        Report(sheet.Onward.HasFocus() && _onward == 0, $"down past the last idea is the way on ({Where()})");
        await Press($"{toSecond},up,up,enter");
        Report(sheet.IsOpen && closed.Report.Explanation.Length > 0 && Shows(sheet, closed.Report.Explanation), $"the pieces open with his own case ({Title(sheet)})");
        await Press("esc,down,down,down,enter,enter");
        Report(_onward == 2, $"the way on is taken each time it is pressed ({_onward})");

        // A change of language, as on the pause card.
        Speak(language == "fr" ? "en_GB" : "fr");
        await Seconds(0.4);
        var other = SettingsService.Instance.CurrentLocale.Code;
        Report(!sheet.Arriving && Shows(sheet, TutorialCaseLoader.Load(CaseId, Killer, other).Case.Ideas[0].Title) && sheet.Onward.HasFocus(), $"the same report in {other} at once");
        Speak(language);
        await Unmount(ground);

        // Any press completes it, and does nothing more.
        foreach (var (name, press) in new (string, Action)[]
        {
            ("enter", () => Hold(Key.Enter)),
            ("esc", () => Hold(Key.Escape)),
            ("down", () => Hold(Key.Down)),
            ("a letter", () => Hold(Key.K)),
            ("the pad's A", () => Button(JoyButton.A)),
            ("a push of the stick", () => Stick(1f)),
            ("a click", () => Click((Control)sheet.FindChild("Idea2", owned: false))),
        })
        {
            (ground, sheet) = Mount(closed, SheetFace.Screen);
            await Seconds(0.2);
            sheet.GrabFocus();
            await Seconds(0.6);
            _onward = 0;
            _unused.Clear();
            var early = sheet.Arriving;
            press();
            await Seconds(0.3);
            Report(
                early && !sheet.Arriving && Written(sheet) >= 1 && !sheet.IsOpen && _onward == 0 && _unused.Count == 0 && (sheet.Onward.HasFocus() || (name == "a click" && At("Idea2"))),
                $"{name} completes it and does no more ({Where()}, pressed {_onward}, left over {_unused.Count})");
            Stick(0f);
            await Unmount(ground);
        }

        // The mouse and the pad.
        (ground, sheet) = Mount(closed, SheetFace.Screen);
        Still(true);
        await Done(sheet);
        Report(!sheet.Arriving && Written(sheet) >= 1, "with reduced motion it is complete from the start");
        sheet.GrabFocus();
        await Seconds(0.1);
        Click((Control)sheet.FindChild("Correction2", owned: false));
        await Seconds(0.3);
        Report(sheet.IsOpen, $"a click opens a correction: {Title(sheet)}");
        Click((Control)sheet.FindChild("Close", owned: false));
        await Seconds(0.3);
        Report(!sheet.IsOpen && At("Correction2"), $"a click on Close closes it ({Where()})");
        foreach (var button in new[] { JoyButton.DpadDown, JoyButton.A })
        {
            Button(button);
            await Seconds(0.3);
        }

        Report(sheet.IsOpen, $"the pad goes down and opens: {Title(sheet)}");
        Button(JoyButton.B);
        await Seconds(0.3);
        Report(!sheet.IsOpen && At("Correction3"), $"its B goes back ({Where()})");
        await Unmount(ground);

        // A long page scrolls under the keys.
        (ground, sheet) = Mount(Sample("long", language), SheetFace.Screen);
        await Done(sheet);
        sheet.GrabFocus();
        await Press($"{toFirst},enter,down,down,down");
        var column = (ScrollContainer)sheet.FindChild("Reading", owned: false);
        var bar = column.GetVScrollBar();
        Report(sheet.IsOpen && column.ScrollVertical > 150, $"down reads on ({column.ScrollVertical} of {bar.MaxValue - bar.Page:0})");
        for (var i = 0; i < 80 && bar.Value < bar.MaxValue - bar.Page - 1; i++)
        {
            await Tap("ui_down");
        }

        await Press("down");
        Report(sheet.Onward.HasFocus(), $"and past its end is the way on ({Where()})");
        await Unmount(ground);
        Still(false);
    }

    /// <summary>Whoever taps through the pages before the report must still get to see it.</summary>
    private async Task Taps(string language)
    {
        Speak(language);
        foreach (var (name, apart, still, press) in new (string, double, bool, Action<ReportSheet>)[]
        {
            ("enter", 0.1, false, _ => Hold(Key.Enter)),
            ("enter", 0.35, false, _ => Hold(Key.Enter)),
            ("space", 0.2, false, _ => Hold(Key.Space)),
            ("the pad's A", 0.1, false, _ => Button(JoyButton.A)),
            ("a click on the way on", 0.2, false, s => Click(s.Onward)),
            ("enter, with reduced motion,", 0.2, true, _ => Hold(Key.Enter)),
        })
        {
            Still(still);
            var (ground, sheet) = Mount(Sample("right", language), SheetFace.Screen);
            await Seconds(0.3);
            sheet.GrabFocus();
            var taps = 0;
            for (var from = Time.GetTicksMsec(); Time.GetTicksMsec() - from < 3500; taps++)
            {
                await Seconds(apart);
                press(sheet);
            }

            await Seconds(0.1);
            var early = _onward;
            var whole = !sheet.Arriving && Written(sheet) >= 1 && sheet.Onward.HasFocus();
            await Seconds(0.8);
            press(sheet);
            await Seconds(0.2);
            Report(early == 0 && whole && _onward == 1, $"{name} {taps} times, {apart} s apart, leaves the report up ({early}); after a pause it goes on ({_onward})");
            await Unmount(ground);
        }

        // Left alone it is there at about three seconds: a press meant to hurry it can come just after.
        Still(false);
        var (late, own) = Mount(Sample("right", language), SheetFace.Screen);
        await Seconds(0.3);
        own.GrabFocus();
        for (var i = 0; i < 600 && own.Arriving; i++)
        {
            await Frame();
        }

        Hold(Key.Enter);
        await Seconds(0.2);
        Report(!own.Arriving && _onward == 0, $"nor does a press as it ends go on ({_onward})");
        await Unmount(late);
    }

    /// <summary>The pause card is asked for with an idea open, and the language changed on it.</summary>
    private async Task Paused(string language)
    {
        Speak(language);
        Still(true);
        var (ground, sheet) = Mount(Sample("right", language), SheetFace.Screen);
        await Done(sheet);
        _paused = sheet;
        sheet.GrabFocus();
        await Seconds(0.8);
        await Press($"up,{(IsRtl ? "right" : "left")},enter");
        var row = OpenLine(sheet);
        Report(sheet.IsOpen && PauseCard.Current is null, $"an idea is open: {Title(sheet)}");
        await Press("padstart");
        Report(!sheet.IsOpen && PauseCard.Current is null && At(row), $"Start closes it first ({Where()})");
        await Press("padstart");
        Report(PauseCard.Current is not null, "and then asks for the pause card");
        await Press($"down,enter,{(IsRtl ? "left" : "right")},esc,esc");
        await Seconds(0.3);
        Report(PauseCard.Current is null && SettingsService.Instance.CurrentLocale.Code != language, $"the language is now {SettingsService.Instance.CurrentLocale.Code}");
        await Walk(sheet);

        // However the language comes to change, an open idea does not keep the keys from the lines.
        await Press("enter");
        Report(sheet.IsOpen, $"an idea is open again: {Title(sheet)}");
        Speak(language);
        await Seconds(0.4);
        Report(!sheet.IsOpen && sheet.Onward.HasFocus(), $"another language closes it ({Where()})");
        await Walk(sheet);
        _paused = null;
        Still(false);
        await Unmount(ground);

        string OpenLine(ReportSheet of) => $"Idea{Array.FindIndex([.. Enumerable.Range(1, 6)], i => ((Control)of.FindChild($"Idea{i}", owned: false)).GetNode<ReportHit>("Hit").Opened) + 1}";
    }

    private static bool IsRtl => SettingsService.Instance.CurrentLocale.IsRightToLeft;

    /// <summary>From the way on up to the first line of the second page, and across to the first.</summary>
    private async Task Walk(ReportSheet sheet)
    {
        var from = sheet.Onward.HasFocus();
        await Press("up");
        var last = Where();
        await Press("up,up,up,up");
        var top = Where();
        await Press(IsRtl ? "right" : "left");
        Report(from && last == "Again2" && top == "Correction2" && Where().StartsWith("Idea", StringComparison.Ordinal), $"the keys walk its lines: {last}, {top}, {Where()}");
    }

    private async Task Fits(string[] languages, string[] samples, SheetFace[] faces)
    {
        Still(true);
        foreach (var language in languages)
        {
            Speak(language);
            foreach (var face in faces)
            {
                foreach (var sample in samples)
                {
                    var closed = Sample(sample, language);
                    var (ground, sheet) = Mount(closed, face);
                    await Done(sheet);
                    sheet.GrabFocus();
                    var trouble = Trouble(sheet, face);
                    trouble.AddRange(Missing(sheet, closed));
                    if (sample != "bare")
                    {
                        foreach (var name in new[] { "Idea2", "Idea6", "Proof" })
                        {
                            ((Control)sheet.FindChild(name, owned: false)).GetNode<ReportHit>("Hit").EmitSignal(BaseButton.SignalName.Pressed);
                            await Seconds(0.1);
                            trouble.AddRange(Trouble(sheet, face).Select(t => $"{name}: {t}"));
                        }
                    }

                    Report(trouble.Count == 0, $"{language} {face} {sample} fits{string.Concat(trouble.Distinct().Take(4).Select(t => "; " + t))}");
                    await Unmount(ground);
                }
            }
        }

        Still(false);
    }

    /// <summary>What cannot be read as it stands: words too small, or outside the page they belong to.</summary>
    private static List<string> Trouble(ReportSheet sheet, SheetFace face)
    {
        var trouble = new List<string>();
        var spread = ((Control)sheet.FindChild("Spread", owned: false)).GetGlobalRect();
        if (face != SheetFace.Book && !sheet.GetGlobalRect().Encloses(spread))
        {
            trouble.Add($"the sheet {spread} is larger than its place");
        }

        foreach (var node in sheet.FindChildren("*", "Control", owned: false).OfType<Control>().Where(c => c is Label or RichTextLabel && c.IsVisibleInTree()))
        {
            var words = node is Label label ? label.Text : ((RichTextLabel)node).GetParsedText();
            var size = node.GetThemeFontSize(node is Label ? "font_size" : "normal_font_size");
            var hint = node.ThemeTypeVariation == "HintKey";
            var least = ReportType.ScriptOf(words) == UiScript.Arabic ? 21 : 19;
            if (size < least && !hint)
            {
                trouble.Add($"'{Short(words)}' is {size} px");
            }

            if (node is RichTextLabel paragraph)
            {
                for (var i = 1; i < paragraph.GetLineCount(); i++)
                {
                    var line = words[paragraph.GetLineRange(i - 1).X..paragraph.GetLineRange(i).X].TrimEnd();
                    if (line.EndsWith('·'))
                    {
                        trouble.Add($"the line '{line}' ends in a dot");
                    }
                }
            }

            var rect = node.GetGlobalRect();
            var scrolled = sheet.FindChild("Reading", owned: false) is Control text && text.IsAncestorOf(node);
            var foot = ((Control)sheet.FindChild("Foot", owned: false)).GetGlobalRect();
            if (!scrolled && sheet.FindChild("Spread", owned: false).IsAncestorOf(node) && rect.End.Y > foot.Position.Y + 1)
            {
                trouble.Add($"'{Short(words)}' ends at {rect.End.Y}, in the foot");
            }

            var place = scrolled || !sheet.FindChild("Spread", owned: false).IsAncestorOf(node) ? sheet.GetGlobalRect() : spread;
            if (rect.Position.X < place.Position.X - 1 || rect.End.X > place.End.X + 1 || (!scrolled && rect.End.Y > place.End.Y + 1))
            {
                trouble.Add($"'{Short(words)}' stands at {rect}, outside {place}");
            }
        }

        return trouble;
    }

    /// <summary>What the corrections have to say beside the two of them: which was partly right, and which idea was left over.</summary>
    private static List<string> Missing(ReportSheet sheet, ClosedCase closed)
    {
        var missing = new List<string>();
        var partial = closed.Report?.Slots.Count(s => s.First?.Kind == VerdictKind.Partial) ?? 0;
        var shown = sheet.FindChildren("*", "Label", owned: false).OfType<Label>().Count(l => l.Text == sheet.Tr("ui.report.partly"));
        if ((partial > 0 && shown == 0) || shown > partial)
        {
            missing.Add($"{partial} answers were partly right, and {shown} are said to be");
        }

        if (closed.CaseHash == "three" && !Shows(sheet, sheet.Tr("ui.report.more").Replace("{0}", closed.Debrief.IdeasInFoundOrder[3].Title, StringComparison.Ordinal)))
        {
            missing.Add("the idea left over is not named");
        }

        return missing;
    }

    private static string Short(string words) => words.Length > 24 ? words[..24] + "…" : words;

    private async Task Shoot(string folder, string[] languages, string[] samples, SheetFace[] faces, string[]? opened)
    {
        foreach (var language in languages)
        {
            Speak(language);
            foreach (var face in faces)
            {
                foreach (var sample in samples)
                {
                    Still(true);
                    var (ground, sheet) = Mount(Sample(sample, language), face);
                    await Seconds(1.0);
                    Still(false);
                    sheet.GrabFocus();
                    await Seconds(0.5);
                    foreach (var page in opened ?? ["first"])
                    {
                        if (page != "first")
                        {
                            var line = (Control)sheet.FindChild(page == "proof" ? "Proof" : "Idea" + page, owned: false);
                            line.GetNode<ReportHit>("Hit").EmitSignal(BaseButton.SignalName.Pressed);
                            await Seconds(0.5);
                        }

                        Save($"{folder}/{language}_{face}_{sample}_{page}.jpg");
                    }

                    await Unmount(ground);
                }
            }
        }

        if (Argument("--arrival=") is { } moments)
        {
            var (ground, sheet) = Mount(Sample(samples[0], languages[0]), faces[0]);
            await Seconds(0.3);
            sheet.GrabFocus();
            var from = Time.GetTicksMsec();
            foreach (var moment in moments.Split(',').Select(m => double.Parse(m, System.Globalization.CultureInfo.InvariantCulture)))
            {
                while (Time.GetTicksMsec() - from < moment * 1000)
                {
                    await Frame();
                }

                Save($"{folder}/arrival_{moment * 1000:0000}.jpg");
            }

            await Unmount(ground);
        }
    }

    private void Save(string path) => GetViewport().GetTexture().GetImage().SaveJpg(path, 0.93f);

    /// <summary>Lays a sheet on its face. The book's own pages are the chapter's, so a plain double page stands in for them.</summary>
    private (Control Ground, ReportSheet Sheet) Mount(ClosedCase closed, SheetFace face)
    {
        var ground = new Control { MouseFilter = MouseFilterEnum.Ignore };
        ground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(ground);
        Control place = ground;
        if (face == SheetFace.Book)
        {
            var size = (Argument("--book=") ?? "1640x940").Split('x').Select(int.Parse).ToArray();
            place = new StandInPages { Size = new Vector2(size[0], size[1]) };
            ground.AddChild(place);
            place.Position = ((Size - place.Size) / 2).Round();
        }

        _onward = 0;
        var sheet = ReportSheet.Create(closed, face, closed.NameIsRight ? "ui.closing.turn_page" : "ui.closing.go_on", () => _onward++);
        place.AddChild(sheet);
        return (ground, sheet);
    }

    private async Task Unmount(Control ground)
    {
        ground.QueueFree();
        await Seconds(0.05);
    }

    private static ClosedCase Sample(string sample, string language)
    {
        var offline = TutorialCaseLoader.Load(CaseId, Killer, language);
        var c = offline.Case;
        var own = Words(sample == "mixed" ? language == "ar_EG" ? "en_GB" : "ar_EG" : language);
        var told = sample == "mixed" ? language == "ar_EG" ? "en_GB" : "ar_EG" : language;
        var right = sample != "wrong";
        var slots = new List<LearningSlot>();
        for (var i = 0; i < c.Slots.Count; i++)
        {
            var words = own.GetProperty("answers")[i];
            var answer = words.GetProperty("answer").GetString();
            var miss = words.GetProperty("first").GetString();
            var tries = words.GetProperty("tries").GetInt32();
            var easier = words.GetProperty("easier").GetBoolean();
            var kind = words.GetProperty("kind").GetString() == "misconception" ? VerdictKind.Misconception : VerdictKind.Partial;
            switch (sample)
            {
                case "none":
                    (answer, miss, tries, easier) = (null, null, 0, false);
                    break;
                case "all":
                    (answer, miss, tries, easier) = (answer ?? own.GetProperty("answers")[0].GetProperty("answer").GetString(), null, 1, false);
                    break;
                case "long":
                    var much = string.Concat(Enumerable.Repeat(own.GetProperty("right").GetString() + " ", 8)).Trim();
                    (answer, miss, tries, easier, kind) = (much, much, 7, true, VerdictKind.Partial);
                    break;
                case "open" when i == 1:
                    answer = null;
                    break;
                case "three" when i == 3:
                    (miss, tries, kind) = (own.GetProperty("answers")[2].GetProperty("first").GetString(), 2, VerdictKind.Partial);
                    break;
                case "old":
                    miss = null;
                    answer = i == 0 ? null : answer;
                    break;
            }

            var judged = offline.JudgeContent.Slots.First(s => s.IdeaId == c.Slots[i].IdeaId).Feedback;
            var solved = tries > 0 && !(sample == "open" && i == 1);
            slots.Add(new LearningSlot(c.Slots[i].SlotId, c.Slots[i].IdeaId, easier ? PuzzleVersion.Remedial : PuzzleVersion.Original, solved, tries)
            {
                Answer = answer,
                First = miss is null ? null : new FirstAnswer(miss, kind, (kind == VerdictKind.Misconception ? judged.Misconception : judged.Partial)[told], PuzzleVersion.Original),
                HandTries = sample == "long" ? 4 : 0,
                Questions = sample == "written" ? SlotQuestions.Of(c.Slots[i]) : null,
            });
        }

        var chain = offline.Template.Evidence[Killer];
        var found = sample == "none" ? [] : chain.Select(p => p.Id).Where(id => sample == "all" || !id.EndsWith("-6", StringComparison.Ordinal)).ToList();
        var feedback = offline.JudgeContent.Accusations.First(a => a.KillerId == Killer).Feedback;
        var said = sample == "wrong" ? feedback.WrongSuspect : sample is "thin" or "none" ? feedback.WeakReasoning : feedback.Solved;
        var ideas = c.Slots.Select(s => c.Ideas.First(i => i.Id == s.IdeaId)).ToList();
        var solvedIds = slots.Where(s => s.Solved).Select(s => s.IdeaId).ToHashSet(StringComparer.Ordinal);
        var debrief = new DebriefData(
            right && sample is not ("thin" or "none"), Killer, right ? Killer : Innocent, said[told], [],
            [.. ideas.Where(i => solvedIds.Contains(i.Id))], [.. ideas.Where(i => !solvedIds.Contains(i.Id)).Select(i => i.Id)])
        {
            UnsolvedIdeas = [.. ideas.Where(i => !solvedIds.Contains(i.Id))],
        };
        return new ClosedCase
        {
            Mode = sample == "written" ? SaveMode.Campaign : SaveMode.Tutorial,
            OfflineCaseId = sample == "written" ? null : CaseId,
            CaseHash = sample,
            Debrief = debrief,
            Names = offline.Template.Agents.ToDictionary(id => id, InvestigationCast.NameKey),
            FoundFacts = [],
            Slots = offline.Template.Slots,
            Topic = c.Topic,
            InvestigatorName = c.InvestigatorName,
            CaseLocale = language,
            Report = sample == "bare" ? null : new LearningReport(own.GetProperty(right ? "right" : "wrong").GetString()!, slots, found),
        };
    }

    private static JsonElement Words(string language)
    {
        using var file = FileAccess.Open("res://scenes/dev/report_samples.json", FileAccess.ModeFlags.Read);
        return JsonDocument.Parse(file.GetAsText()).RootElement.GetProperty(language);
    }

    /// <summary>How many of the sheet's lines are written to their end, 0 to 1. The mark comes in its own way.</summary>
    private static float Written(ReportSheet sheet)
    {
        var spread = sheet.FindChild("Spread", owned: false);
        var lines = spread.FindChildren("*", "Label", owned: false).OfType<Label>().Where(l => l.Name != "Mark").Select(l => l.VisibleRatio)
            .Concat(spread.FindChildren("*", "RichTextLabel", owned: false).OfType<RichTextLabel>().Select(l => l.VisibleRatio)).ToList();
        return (float)lines.Count(r => r >= 1) / lines.Count;
    }

    private static bool Shows(ReportSheet sheet, string words) =>
        sheet.FindChildren("*", "Label", owned: false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text == words);

    private static string? Title(ReportSheet sheet) => (sheet.FindChild("PageTitle", owned: false) as Label)?.Text;

    private bool At(string line) => GetViewport().GuiGetFocusOwner() is ReportHit hit && hit.GetParent().Name == line;

    private string Where() => GetViewport().GuiGetFocusOwner() is not { } owner ? "nothing" : owner is ReportHit ? owner.GetParent().Name : owner.Name;

    private Task Press(string keys) => KeyPresses.Send(this, keys);

    /// <summary>A key pressed and held, so that it repeats, then let go.</summary>
    private static void Hold(Key key)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        for (var i = 0; i < 4; i++)
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true, Echo = true });
        }

        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
    }

    private static void Button(JoyButton button)
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
    }

    private static void Stick(float down) =>
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = down });

    private void Click(Control on)
    {
        var at = GetViewport().GetFinalTransform() * on.GetGlobalRect().GetCenter();
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = at, GlobalPosition = at, Pressed = pressed });
        }
    }

    private async Task Tap(string action)
    {
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = true });
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = false });
        await Frame();
        await Frame();
    }

    /// <summary>With reduced motion a sheet is complete as soon as its lines have found their places.</summary>
    private async Task Done(ReportSheet sheet)
    {
        for (var i = 0; i < 60 && sheet.Arriving; i++)
        {
            await Frame();
        }

        await Frame();
        await Frame();
    }

    private async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private void Report(bool good, string what)
    {
        _failed |= !good;
        GD.Print($"[report] {(good ? "ok" : "FAIL")} {what}");
    }

    /// <summary>Two cream pages in a crimson cover.</summary>
    private sealed partial class StandInPages : Control
    {
        public override void _Draw()
        {
            var pages = new Rect2(Vector2.Zero, Size);
            DrawRect(pages.Grow(16), UiTheme.Palette("accent").Darkened(0.4f));
            DrawRect(pages, UiTheme.Palette("text"));
            DrawTextureRect(GD.Load<Texture2D>("res://ui/textures/paper_doc_tile.png"), pages, tile: true);
            for (var i = 0; i < 60; i++)
            {
                var shade = UiTheme.Palette("ink") with { A = 0.32f * Mathf.Pow(1 - (i / 60f), 2.4f) };
                DrawRect(new Rect2((Size.X / 2) - i - 1, 0, 1, Size.Y), shade);
                DrawRect(new Rect2((Size.X / 2) + i, 0, 1, Size.Y), shade);
            }
        }
    }
}
