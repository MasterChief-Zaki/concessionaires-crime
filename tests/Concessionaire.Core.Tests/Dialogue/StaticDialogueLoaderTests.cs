using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.World;
using Xunit;

namespace Concessionaire.Core.Tests.Dialogue;

public class StaticDialogueLoaderTests
{
    private const string _briefExample = """
        { "npc": "static:S1", "questions": [ { "id": "q3", "showIf": { "flag": "f.example" },
          "answers": [ { "when": { "all": [ { "clue": "c.example" }, { "askerIs": "player" } ] },
                         "answer": "a3.full", "effects": [ { "revealClue": "c.next" } ] },
                       { "answer": "a3.default" } ] } ] }
        """;

    private const string _everyShape = """
        {
          "placeholder": true,
          "npc": "static:test",
          "questions": [
            { "id": "q1", "answers": [
              { "when": { "any": [
                  { "flag": "f.test", "is": false },
                  { "clue": "c.test", "by": "player" },
                  { "item": "i.test", "heldBy": "player" },
                  { "actor": "player", "in": "l.test" },
                  { "asked": "q1", "by": "player", "of": "static:test" },
                  { "not": { "askerIs": "player" } }
                ] },
                "answer": "a1.test",
                "effects": [
                  { "setFlag": "f.test", "value": false },
                  { "revealClue": "c.test", "to": "player" },
                  { "revealClue": "c.test.global", "global": true },
                  { "moveItem": "i.test", "to": null },
                  { "moveActor": "player", "to": "l.test" },
                  { "unlockCodexEntry": "x.test" },
                  { "advanceClock": 10 },
                ] },
              // The unconditional default.
              { "answer": "a1.default" }
            ] }
          ]
        }
        """;

    private static readonly ActorId _player = new("player");

    [Fact]
    public void ParsesTheBriefExample()
    {
        var npc = StaticDialogueLoader.Parse(_briefExample);

        Assert.Equal(new ActorId("static:S1"), npc.Npc);
        var question = Assert.Single(npc.Questions);
        Assert.Equal("q3", question.Id);
        Assert.Equal(new FlagIs(new FlagId("f.example")), question.ShowIf);
        Assert.Equal(2, question.Answers.Count);
        var full = question.Answers[0];
        Assert.Equal("a3.full", full.AnswerId);
        var all = Assert.IsType<All>(full.When);
        Assert.Equal(
            new ICondition[] { new ClueKnown(new ClueId("c.example")), new AskerIs(_player) },
            all.Conditions);
        Assert.Equal(new IEffect[] { new RevealClue(new ClueId("c.next")) }, full.Effects);
        Assert.Null(question.Answers[1].When);
        Assert.Empty(question.Answers[1].Effects);
        Assert.Empty(StaticDialogueLoader.Validate(npc));
    }

    [Fact]
    public void ParsesEveryConditionAndEffect()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(_everyShape));
        var npc = StaticDialogueLoader.Load(stream);
        var rule = npc.Questions[0].Answers[0];
        var npcId = new ActorId("static:test");

        Assert.Equal(
            new ICondition[]
            {
                new FlagIs(new FlagId("f.test"), false),
                new ClueKnown(new ClueId("c.test"), _player),
                new ItemHeldBy(new ItemId("i.test"), _player),
                new ActorIn(_player, new LocationId("l.test")),
                new Asked("q1", _player, npcId),
            },
            Assert.IsType<Any>(rule.When).Conditions.Take(5));
        Assert.Equal(new Not(new AskerIs(_player)), Assert.IsType<Any>(rule.When).Conditions[5]);
        Assert.Equal(
            new IEffect[]
            {
                new SetFlag(new FlagId("f.test"), false),
                new RevealClue(new ClueId("c.test"), _player),
                new RevealClue(new ClueId("c.test.global"), Global: true),
                new MoveItem(new ItemId("i.test"), null),
                new MoveActor(_player, new LocationId("l.test")),
                new UnlockCodexEntry(new CodexEntryId("x.test")),
                new AdvanceClock(10),
            },
            rule.Effects);
        Assert.Empty(StaticDialogueLoader.Validate(npc));
    }

    [Theory]
    [InlineData("not json", "$")]
    [InlineData("""{ "questions": [] }""", "$.npc")]
    [InlineData("""{ "npc": " ", "questions": [] }""", "$.npc")]
    [InlineData("""{ "npc": "n", "questions": {} }""", "$.questions")]
    [InlineData("""{ "npc": "n", "questions": [], "extra": 1 }""", "$.extra")]
    [InlineData("""{ "npc": "n", "placeholder": "yes", "questions": [] }""", "$.placeholder")]
    [InlineData("""{ "npc": "n", "questions": [ { "id": "q", "answers": [ { } ] } ] }""",
        "$.questions[0].answers[0].answer")]
    [InlineData("""{ "npc": "n", "questions": [ { "id": "q", "showIf": { "mood": "x" }, "answers": [] } ] }""",
        "$.questions[0].showIf")]
    [InlineData("""{ "npc": "n", "questions": [ { "id": "q", "showIf": { "flag": "f", "by": "x" }, "answers": [] } ] }""",
        "$.questions[0].showIf.by")]
    [InlineData("""{ "npc": "n", "questions": [ { "id": "q", "showIf": { "flag": "f", "is": 1 }, "answers": [] } ] }""",
        "$.questions[0].showIf.is")]
    [InlineData("""{ "npc": "n", "questions": [ { "id": "q", "answers": [ { "answer": "a", "effects": [ { "explode": 1 } ] } ] } ] }""",
        "$.questions[0].answers[0].effects[0]")]
    [InlineData("""{ "npc": "n", "questions": [ { "id": "q", "answers": [ { "answer": "a", "effects": [ { "moveItem": "i" } ] } ] } ] }""",
        "$.questions[0].answers[0].effects[0].to")]
    [InlineData("""{ "npc": "n", "questions": [ { "id": "q", "answers": [ { "answer": "a", "effects": [ { "advanceClock": -1 } ] } ] } ] }""",
        "$.questions[0].answers[0].effects[0].advanceClock")]
    [InlineData("""{ "npc": "n", "questions": [ { "id": "q", "answers": [ { "answer": "a", "effects": [ { "revealClue": "c", "to": "p", "global": true } ] } ] } ] }""",
        "$.questions[0].answers[0].effects[0]")]
    public void MalformedJsonThrowsWithAPath(string json, string path)
    {
        var exception = Assert.Throws<DialogueFormatException>(() => StaticDialogueLoader.Parse(json));
        Assert.Equal(path, exception.Path);
    }

    [Fact]
    public void ValidateReportsMissingDefaultsDuplicatesAndUnreachableAnswers()
    {
        const string json = """
            { "npc": "n", "questions": [
              { "id": "q1", "answers": [ { "when": { "flag": "f" }, "answer": "a1" } ] },
              { "id": "q1", "answers": [ { "answer": "a1" }, { "answer": "a2" } ] },
              { "id": "q3", "answers": [] }
            ] }
            """;

        var problems = StaticDialogueLoader.Validate(StaticDialogueLoader.Parse(json));

        Assert.Equal(
            new[]
            {
                (DialogueProblemCode.DuplicateId, "$.questions[1].id"),
                (DialogueProblemCode.MissingDefaultAnswer, "$.questions[0].answers"),
                (DialogueProblemCode.DuplicateId, "$.questions[1].answers[0].answer"),
                (DialogueProblemCode.UnreachableAnswer, "$.questions[1].answers[1]"),
                (DialogueProblemCode.MissingDefaultAnswer, "$.questions[2].answers"),
            },
            problems.Select(problem => (problem.Code, problem.Path)));
        Assert.All(problems, problem => Assert.False(string.IsNullOrWhiteSpace(problem.Message)));
    }

    [Fact]
    public void ValidateReportsUnknownReferencesAgainstTheCatalog()
    {
        var npc = StaticDialogueLoader.Parse(_everyShape);
        var catalog = new WorldCatalog(
            Actors: new HashSet<ActorId> { _player },
            Locations: new HashSet<LocationId>(),
            Items: new HashSet<ItemId> { new("i.test") },
            Clues: new HashSet<ClueId> { new("c.test") },
            Flags: new HashSet<FlagId> { new("f.test") },
            CodexEntries: new HashSet<CodexEntryId>(),
            QuestionIds: new HashSet<string>());

        var problems = StaticDialogueLoader.Validate(npc, catalog);

        Assert.All(problems, problem => Assert.Equal(DialogueProblemCode.UnknownReference, problem.Code));
        Assert.Equal(
            new[]
            {
                "$.npc",
                "$.questions[0].answers[0].when.any[3]",
                "$.questions[0].answers[0].when.any[4]",
                "$.questions[0].answers[0].effects[2]",
                "$.questions[0].answers[0].effects[4]",
                "$.questions[0].answers[0].effects[5]",
            },
            problems.Select(problem => problem.Path));
    }

    [Fact]
    public void ValidateChecksAskedReferencesToTheSameNpc()
    {
        const string json = """
            { "npc": "n", "questions": [
              { "id": "q1", "answers": [ { "when": { "asked": "q9", "of": "n" }, "answer": "a1" }, { "answer": "a2" } ] }
            ] }
            """;

        var problem = Assert.Single(StaticDialogueLoader.Validate(StaticDialogueLoader.Parse(json)));

        Assert.Equal(DialogueProblemCode.UnknownReference, problem.Code);
        Assert.Equal("$.questions[0].answers[0].when", problem.Path);
    }

    [Fact]
    public void LoadedDialogueAnswersDeterministically()
    {
        var npc = StaticDialogueLoader.Parse(_briefExample);
        var question = npc.Questions[0];
        var world = new WorldState();
        var context = new WorldContext(_player, npc.Npc);

        Assert.Empty(QuestionMenu.For(npc, _player, world));
        world.Apply(new SetFlag(new FlagId("f.example")));
        Assert.Same(question, Assert.Single(QuestionMenu.For(npc, _player, world)));
        Assert.Equal("a3.default", question.Resolve(world, context).AnswerId);
        world.Apply(new RevealClue(new ClueId("c.example"), _player));
        Assert.Equal("a3.full", question.Resolve(world, context).AnswerId);
        Assert.Equal("a3.full", question.Resolve(world, context).AnswerId);
    }
}
