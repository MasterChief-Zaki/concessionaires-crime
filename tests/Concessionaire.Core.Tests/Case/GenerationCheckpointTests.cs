using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class GenerationCheckpointTests
{
    private static readonly CaseRequest Request = new("Tides", "en_GB", "Hana");

    private static FakeChatModel FailingTestimony(CaseTemplate template)
    {
        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(template.Slots.Count))
            .EnqueueToolCall("submit_puzzles", CaseSamples.PuzzlesJson(template));
        for (var i = 0; i < 3; i++)
        {
            model.EnqueueToolCall("submit_npc_lines", """{"lines":[]}""");
        }

        return model;
    }

    private static FakeChatModel FailingPuzzles(CaseTemplate template)
    {
        var model = new FakeChatModel().EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(template.Slots.Count));
        for (var i = 0; i < 3; i++)
        {
            model.EnqueueToolCall("submit_puzzles", """{"slots":[]}""");
        }

        return model;
    }

    private static async Task<GenerationCheckpoint?> LastCheckpointOfFailedRun(FakeChatModel model, CaseTemplate template, int seed = 1)
    {
        var reached = new List<GenerationCheckpoint>();
        await Assert.ThrowsAsync<CaseGenerationException>(() => new MysteryGenerator(model, new Random(seed))
            .GenerateAsync(Request, template, null, null, reached.Add, CancellationToken.None));
        return reached.LastOrDefault();
    }

    [Fact]
    public async Task A_testimony_failure_leaves_a_checkpoint_with_the_killer_ideas_and_checked_puzzles()
    {
        var template = CaseSamples.Template();

        var checkpoint = await LastCheckpointOfFailedRun(FailingTestimony(template), template);

        Assert.NotNull(checkpoint);
        Assert.Equal(Request, checkpoint.Request);
        Assert.Contains(checkpoint.KillerId, template.Agents);
        Assert.Equal(template.Slots.Count, checkpoint.Ideas.Count);
        Assert.NotNull(checkpoint.Slots);
        Assert.Equal(template.Slots.Select(s => s.Id), checkpoint.Slots.Select(s => s.SlotId));
        Assert.Equal(GenerationStage.WritingTestimony, checkpoint.ResumesAt);
    }

    [Fact]
    public async Task A_puzzle_failure_leaves_a_checkpoint_without_puzzles()
    {
        var template = CaseSamples.Template();

        var checkpoint = await LastCheckpointOfFailedRun(FailingPuzzles(template), template);

        Assert.NotNull(checkpoint);
        Assert.Null(checkpoint.Slots);
        Assert.Equal(template.Slots.Count, checkpoint.Ideas.Count);
        Assert.Equal(GenerationStage.WritingPuzzles, checkpoint.ResumesAt);
    }

    [Fact]
    public async Task Resuming_after_testimony_failed_asks_only_for_testimony_and_keeps_the_killer_and_puzzles()
    {
        var template = CaseSamples.Template();
        var checkpoint = (await LastCheckpointOfFailedRun(FailingTestimony(template), template))!;
        var retry = new FakeChatModel().EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(template));
        var progress = new RecordingProgress<GenerationStage>();

        // A different seed would pick a different killer on some runs: the checkpoint's must win.
        var c = await new MysteryGenerator(retry, new Random(99))
            .GenerateAsync(Request, template, progress, checkpoint, null, CancellationToken.None);

        Assert.Single(retry.Requests);
        Assert.Equal(checkpoint.KillerId, c.KillerId);
        Assert.Equal(checkpoint.Ideas, c.Ideas);
        Assert.Equal(checkpoint.Slots, c.Slots);
        Assert.Equal(template.StaticNpcs.Count, c.NpcLines.Count);
        Assert.Empty(CaseValidator.Validate(c, template));
        Assert.Equal(
            new[] { GenerationStage.WritingTestimony, GenerationStage.Validating, GenerationStage.Done },
            progress.Reports);
    }

    [Fact]
    public async Task Resuming_after_puzzles_failed_skips_only_the_topic_analysis()
    {
        var template = CaseSamples.Template();
        var checkpoint = (await LastCheckpointOfFailedRun(FailingPuzzles(template), template))!;
        var retry = new FakeChatModel()
            .EnqueueToolCall("submit_puzzles", CaseSamples.PuzzlesJson(template))
            .EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(template));

        var c = await new MysteryGenerator(retry, new Random(7))
            .GenerateAsync(Request, template, null, checkpoint, null, CancellationToken.None);

        Assert.Equal(2, retry.Requests.Count);
        Assert.Equal(checkpoint.KillerId, c.KillerId);
        Assert.Equal(checkpoint.Ideas, c.Ideas);
        Assert.Empty(CaseValidator.Validate(c, template));
    }

    [Fact]
    public async Task A_resumed_run_that_fails_again_still_reports_its_checkpoint()
    {
        var template = CaseSamples.Template();
        var checkpoint = (await LastCheckpointOfFailedRun(FailingTestimony(template), template))!;
        var retry = new FakeChatModel();
        for (var i = 0; i < 3; i++)
        {
            retry.EnqueueToolCall("submit_npc_lines", """{"lines":[]}""");
        }

        var reached = new List<GenerationCheckpoint>();
        await Assert.ThrowsAsync<CaseGenerationException>(() => new MysteryGenerator(retry, new Random(1))
            .GenerateAsync(Request, template, null, checkpoint, reached.Add, CancellationToken.None));

        Assert.Equal(checkpoint, reached.Last());
    }

    [Fact]
    public async Task A_checkpoint_from_another_request_is_refused()
    {
        var template = CaseSamples.Template();
        var checkpoint = (await LastCheckpointOfFailedRun(FailingTestimony(template), template))!;
        var other = Request with { Topic = "Volcanoes" };

        await Assert.ThrowsAsync<ArgumentException>(() => new MysteryGenerator(new FakeChatModel(), new Random(1))
            .GenerateAsync(other, template, null, checkpoint, null, CancellationToken.None));
    }

    [Fact]
    public async Task A_checkpoint_that_does_not_fit_the_template_is_refused()
    {
        var template = CaseSamples.Template();
        var checkpoint = (await LastCheckpointOfFailedRun(FailingTestimony(template), template))!;

        await Assert.ThrowsAsync<ArgumentException>(() => new MysteryGenerator(new FakeChatModel(), new Random(1))
            .GenerateAsync(Request, template, null, checkpoint with { KillerId = "nobody" }, null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => new MysteryGenerator(new FakeChatModel(), new Random(1))
            .GenerateAsync(Request, template, null, checkpoint with { Ideas = checkpoint.Ideas.Take(1).ToArray() }, null, CancellationToken.None));
    }
}
