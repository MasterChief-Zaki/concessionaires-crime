using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Prologue.Session;
using Concessionaire.Core.Tests.Agents;
using Concessionaire.Core.Tests.Story;
using Xunit;

namespace Concessionaire.Core.Tests.Prologue;

/// <summary>
/// The shipped prologue, walked table by table, with models that do as they are told and models that do not. Whatever the
/// model does, each agent costs one call at most, and the evening is the one a player with no model has: the same lines at
/// the same moments, with at most one more from each agent when his table has said all its own.
/// </summary>
public sealed class PrologueOwnLineTests : IDisposable
{
    private const string Remark = "They dance as if the floor were hot.";

    /// <summary>How long the network takes, in seconds.</summary>
    private const double Latency = 2.5;

    private static readonly PrologueContent Content = PrologueContentParser.Parse(Read("prologue.json"));

    private readonly ManualSynchronizationContext _context = new();
    private readonly List<OverheardLine> _spoken = [];
    private readonly List<ChatRequest> _calls = [];
    private readonly List<string> _log = [];
    private double _stairOpened = double.NaN;

    public void Dispose() => _context.Dispose();

    [Fact]
    public void AModelThatDoesAsItIsToldAddsOneLineAtTheEndOfEachTalk()
    {
        var offline = Play(null);
        var played = Play(Slow(_ => Say(Remark)));

        Assert.Equal(["agent:A", "agent:B"], _calls.Select(c => c.Turn!.AgentId));
        var own = _spoken.Where(l => l.LineId is null).ToArray();
        Assert.Equal(["agent:A", "agent:B"], own.Select(l => l.SpeakerId));
        Assert.All(own, line =>
        {
            Assert.Equal(Remark, line.Text);
            var table = _spoken.Where(l => l.GroupId == line.GroupId).ToList();
            var before = table[table.IndexOf(line) - 1];
            Assert.Equal(Content.Groups.Single(g => g.Id == line.GroupId).Beats[^1].LineId, before.LineId);
            Assert.Equal(before.EndsAt + PrologueDirector.OwnLineGap, line.StartedAt, 6);
        });

        // Nothing else is moved, but for the talk that goes round again at a table that has just had the extra line.
        Assert.Equal(Told(offline), Told(played));
    }

    public static TheoryData<string> Useless() => new(
        "speeches", "many calls", "a beat", "a repeated line", "nothing", "blank", "pass", "plain text", "broken arguments",
        "an error", "late", "never", "another language", "stage directions", "a prediction");

    [Theory]
    [MemberData(nameof(Useless))]
    public void AnythingElseIsPaidForOnceAtMostAndNeverHeard(string kind)
    {
        var beats = Content.Groups.SelectMany(g => g.Beats).ToArray();
        var offline = Play(null);
        var played = Play(kind switch
        {
            "speeches" => Slow(_ => Say("The rain again. It never stops. It has rained all evening. I like it.")),
            "many calls" => Slow(_ => FakeChatModel.Result([.. Enumerable.Range(0, 9).Select(i => Tool("What a speech this is going to be, " + new string('o', 90 + i)))])),
            "a beat" => Slow(_ => FakeChatModel.Result(FakeChatModel.Tool(AgentTools.SayBeat, new { beat_id = beats[2].LineId }))),
            "a repeated line" => Slow(r => Say(r.Messages[1].Content!.Split('"').First(t => t.EndsWith('.')))),
            "nothing" => Slow(_ => FakeChatModel.Result()),
            "blank" => Slow(_ => Say(" ")),
            "pass" => Slow(_ => FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Pass, new { }))),
            "plain text" => Slow(_ => new ChatResult(new ChatMessage(ChatRole.Assistant, Remark), ChatUsage.None, StopReason.Stop)),
            "broken arguments" => Slow(_ => FakeChatModel.Result(new ToolCall("c", AgentTools.Say, "{"))),
            "an error" => Slow(_ => throw new ChatModelException("The service is down.")),
            "late" => Slow(_ => Say(Remark), 25),
            "never" => Slow(_ => Say(Remark), double.PositiveInfinity),
            "another language" => Slow(_ => Say("Этот дождь никак не уймётся.")),
            "stage directions" => Slow(_ => Say("*laughs* What rain.")),
            "a prediction" => Slow(_ => Say("Something is going to happen tonight, I can feel it.")),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        });

        Assert.Equal(["agent:A", "agent:B"], _calls.Select(c => c.Turn!.AgentId));
        Assert.Equal(offline, played);
    }

    /// <summary>What he is asked for is small talk, so a line about anything the evening turns on is not said.</summary>
    [Theory]
    [InlineData("en_GB")]
    [InlineData("ar_EG")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("ru")]
    [InlineData("zh_CN")]
    public void ASecretTheModelMakesUpOrGuessesIsNeverSaid(string locale)
    {
        using var template = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(RepoPaths.Root, "game", "content", "investigation", "case_template.json"), Encoding.UTF8));
        var secrets = template.RootElement.GetProperty("killerSecretPhrases").EnumerateObject()
            .SelectMany(k => k.Value.GetProperty(locale).EnumerateArray().Select(p => p.GetString()!))
            .Concat(Content.Groups.SelectMany(g => g.Beats).Select(b => ShippedText.Line(ShippedText.Strings, b.LineId, locale)))
            .ToArray();
        var offline = Play(null, locale);

        for (var i = 0; i < secrets.Length; i += 2)
        {
            var pair = new Queue<string>([secrets[i], secrets[Math.Min(i + 1, secrets.Length - 1)]]);
            Assert.Equal(offline, Play(Slow(_ => Say(pair.Dequeue())), locale));
            Assert.Equal(2, _calls.Count);
        }
    }

    /// <summary>She comes and goes, and stands about for minutes: the agents are still asked once each.</summary>
    [Fact]
    public void ComingAndGoingCostsNothingMore()
    {
        Play(Slow(_ => Say(Remark)), walk: [("g1", 3, 9), ("g2", 12, 20), ("g4", 60, 75), ("g1", 80, 130), ("g2", 135, 190), ("g1", 200, 400), ("g2", 410, 600)]);

        Assert.Equal(["agent:A", "agent:B"], _calls.Select(c => c.Turn!.AgentId).Order());
        Assert.True(_spoken.Count(l => l.LineId is null) <= 2);
    }

    /// <summary>She has the line in English when she changes the language: it is not said in the wrong one.</summary>
    [Fact]
    public void ALineInTheLanguageSheHasLeftIsNotSaid()
    {
        Play(Slow(_ => Say(Remark)), walk: [("g1", 8, 60)], during: (session, now) =>
        {
            if (now > 20)
            {
                session.Locale = "fr";
            }
        });

        Assert.Single(_calls);
        Assert.DoesNotContain(_spoken, l => l.LineId is null);
        Assert.Contains(_spoken, l => l.LineId == Content.Groups[0].Beats[^1].LineId);
    }

    /// <summary>She changes it while he is still thinking in English: French letters are no different, so only the asking tells.</summary>
    [Fact]
    public void ALineThoughtOfInOneLanguageIsNotSaidInAnother()
    {
        Play(Slow(_ => Say(Remark)), walk: [("g1", 8, 60)], during: (session, _) =>
        {
            if (session.Runner.IsBusy("agent:A"))
            {
                session.Locale = "fr";
            }
        });

        Assert.Single(_calls);
        Assert.DoesNotContain(_spoken, l => l.LineId is null);
        Assert.Contains(_spoken, l => l.LineId == Content.Groups[0].Beats[^1].LineId && l.Locale == "fr");
    }

    private static ChatResult Say(string text) => FakeChatModel.Result(Tool(text));

    private static ToolCall Tool(string text) => FakeChatModel.Tool(AgentTools.Say, new { text });

    private static Func<ManualClock, SlowModel> Slow(Func<ChatRequest, ChatResult> answer, double latency = Latency) =>
        clock => new SlowModel(clock, answer, latency);

    /// <summary>The lines told to her, in order and with their times, and when the stair opened.</summary>
    private static string[] Told(string[] played) => played.Where(l => l.Contains(".beat", StringComparison.Ordinal) || l.StartsWith("stair", StringComparison.Ordinal)).ToArray();

    /// <summary>Plays the prologue and returns every line said, with its times. With no model the agents are the game's offline ones.</summary>
    private string[] Play(
        Func<ManualClock, SlowModel>? model,
        string locale = "en_GB",
        (string Group, double From, double To)[]? walk = null,
        Action<PrologueSession, double>? during = null)
    {
        walk ??= [("g1", 8, 45), ("g2", 50, 90), ("g3", 95, 125), ("g4", 130, 165)];
        _spoken.Clear();
        _calls.Clear();
        _stairOpened = double.NaN;
        var clock = new ManualClock();
        var network = model?.Invoke(clock);
        var agents = PrologueAgents.Load(
            Content.Groups.SelectMany(g => g.AgentSpeakers), "setting.json", "unsaid.json", ["agents/gamal.json", "agents/samir.json"], Read, Assert.Fail);
        using var session = new PrologueSession(
            Content, clock, new Text(), new Gate(() => _stairOpened = clock.Now), (IChatModel?)network ?? new ScriptedChatModel(), agents, log: _log.Add)
        {
            Locale = locale,
        };
        session.Director.LineSpoken += _spoken.Add;
        var here = -1;
        while (clock.Now < walk[^1].To + 20)
        {
            var now = clock.Now;
            var there = Array.FindIndex(walk, w => now >= w.From && now < w.To);
            if (there != here)
            {
                if (here >= 0)
                {
                    session.PlayerExitedZone(Zone(walk[here].Group));
                }

                if (there >= 0)
                {
                    session.PlayerEnteredZone(Zone(walk[there].Group));
                }

                here = there;
            }

            during?.Invoke(session, now);
            session.Update(0.05);
            network?.Deliver();
            _context.RunPending();
        }

        _calls.AddRange(network?.Requests ?? []);
        Assert.Empty(_log);
        Assert.Equal(walk.Select(w => w.Group).Distinct().Count() == Content.Groups.Count, session.Director.IsAllComplete);
        return [.. _spoken.Select(l => $"{l.StartedAt:0.000}-{l.EndsAt:0.000} {l.GroupId} {l.SpeakerId} {l.LineId} {l.Text}"), $"stair {_stairOpened:0.000}"];
    }

    private static string Zone(string group) => Content.Groups.Single(g => g.Id == group).ZoneId;

    private static string Read(string file) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "prologue", file), Encoding.UTF8);

    /// <summary>A network model on the game's clock: it answers so many seconds after it is asked.</summary>
    private sealed class SlowModel(ManualClock clock, Func<ChatRequest, ChatResult> answer, double latency) : IChatModel
    {
        private readonly List<(double Due, Action Answer)> _due = [];

        public List<ChatRequest> Requests { get; } = [];

        public Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var source = new TaskCompletionSource<ChatResult>();
            cancellationToken.Register(() => source.TrySetCanceled(cancellationToken));
            _due.Add((clock.Now + latency, () =>
            {
                try
                {
                    source.TrySetResult(answer(request));
                }
                catch (ChatModelException exception)
                {
                    source.TrySetException(exception);
                }
            }
            ));
            return source.Task;
        }

        public void Deliver()
        {
            foreach (var item in _due.Where(d => clock.Now >= d.Due).ToArray())
            {
                _due.Remove(item);
                item.Answer();
            }
        }
    }

    private sealed class Text : ILineText
    {
        public string Resolve(string lineId, string locale) => ShippedText.Line(ShippedText.Strings, lineId, locale);
    }

    private sealed class Gate(Action opened) : IStairGate
    {
        public void Open() => opened();
    }
}
