using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Tests.Agents;
using Concessionaire.Core.Tests.Tutorial;
using Concessionaire.Core.Tutorial;
using Xunit;
using CaseSamples = Concessionaire.Core.Tests.Case.CaseSamples;

namespace Concessionaire.Core.Tests.Save;

/// <summary>
/// Saves captured from real sessions: an offline Tutorial save (a line overheard in the prologue, but no agent memory)
/// and a Campaign save whose agents carry memory of every message kind and the prologue lines they were given.
/// </summary>
internal static class SaveSamples
{
    public const string TutorialCaseFile = "res://content/tutorial/tutorial_case.en_GB.json";
    public const string CampaignCaseFile = "user://cases/case-20261211-213005.json";
    public const string OfflineCaseId = "game-development";

    public static readonly string[] PrologueLines = ["Gamal: The Pasha kept the ledger close.", "Samir: Nobody touches the study."];

    private static readonly Lazy<TutorialCase> LazyTutorial = new(() => TutorialContent.Load("en_GB"));
    private static readonly Lazy<CaseTemplate> LazyTemplate = new(CaseSamples.Template);
    private static readonly Lazy<GeneratedCase> LazyCampaign = new(() => CaseSamples.ValidCase(Template));

    public static TutorialCase Tutorial => LazyTutorial.Value;

    public static string TutorialCaseJson => Read("tutorial/tutorial_case.en_GB.json");

    public static CaseTemplate Template => LazyTemplate.Value;

    /// <summary>The campaign case; its killer is gamal (chain: slots 2, 3, 5 and 6).</summary>
    public static GeneratedCase Campaign => LazyCampaign.Value;

    public static string CampaignCaseJson => CaseJson.Serialize(Campaign);

    public static DateTimeOffset SavedAt { get; } = new(2026, 12, 11, 21, 30, 5, TimeSpan.FromHours(2));

    /// <summary>Reads either sample case file by its Godot path; null for anything else.</summary>
    public static string? ReadCase(string path) => path switch
    {
        TutorialCaseFile => TutorialCaseJson,
        CampaignCaseFile => CampaignCaseJson,
        _ => null,
    };

    /// <summary>A Tutorial save: slot1 solved, slot5 remedial after a misconception, one scripted ask.</summary>
    public static SaveGame TutorialGame(double playSeconds = 754.5)
    {
        using var context = new ManualSynchronizationContext();
        using var session = Tutorial.StartSession(new ManualClock());
        var slot1 = Tutorial.Case.Slots[0];
        Assert.Equal(VerdictKind.Correct, Run(context, session.SubmitAnswerAsync(slot1.SlotId, slot1.Original.ReferenceAnswer, CancellationToken.None)).Verdict!.Kind);
        Run(context, session.SubmitAnswerAsync("slot5", "?? ...", CancellationToken.None));
        session.Ask("samir", "tut.q.samir.night");
        session.Update(0.1);
        session.Update(0.1);
        return new SaveGame(
            SaveJson.CurrentVersion,
            SaveMode.Tutorial,
            TutorialCaseFile,
            SaveJson.Sha256(TutorialCaseJson),
            Tutorial.Case.Topic,
            "Hana",
            "ar_EG",
            SavedAt,
            playSeconds,
            session.Capture(),
            [new BoardPin(session.Evidence[0].EvidenceId, 0.25f, 0.75f)],
            [new OverheardLine("g1", "gamal", "pro.gamal.1", "مساء الخير يا باشا", "ar_EG", true, 12.5, 15.25, 3)],
            new PlayerPlace("study", 1.5f, 0f, -3.25f, 90f, -10f))
        {
            OfflineCaseId = OfflineCaseId,
            KillerId = Tutorial.Case.KillerId,
        };
    }

    /// <summary>
    /// A Campaign save: a partial and a misconception, the killer's chain solved, a static ask, and agent memory with
    /// every message kind, a belief, an attitude and a summary.
    /// </summary>
    public static SaveGame CampaignGame(double playSeconds = 1200)
    {
        using var context = new ManualSynchronizationContext();
        var model = new FakeChatModel();
        using var session = new InvestigationSession(Campaign, Template, Compile(Campaign), model, Fixtures.Setting, new ManualClock(), PrologueLines);
        foreach (var (slot, kind) in new[] { ("slot1", "partial"), ("slot4", "misconception"), ("slot3", "correct"), ("slot2", "correct"), ("slot6", "correct"), ("slot5", "correct") })
        {
            model.Calls(FakeChatModel.Tool("submit_verdict", new { kind, feedback = "The ledger answers.", hint = kind == "correct" ? null : "A hint." }));
            Assert.Equal(AnswerStatus.Judged, Run(context, session.SubmitAnswerAsync(slot, "An answer.", CancellationToken.None)).Status);
        }

        session.Ask("nawal", "gen.q.nawal");
        session.Update(0.1);
        session.Update(0.1);
        session.LeaveConversation();
        Remember(session.Agents["gamal"].Memory);
        return new SaveGame(
            SaveJson.CurrentVersion,
            SaveMode.Campaign,
            CampaignCaseFile,
            SaveJson.Sha256(CampaignCaseJson),
            Campaign.Topic,
            Campaign.InvestigatorName,
            "fr",
            SavedAt,
            playSeconds,
            session.Capture(),
            [new BoardPin("gamal-3", 0.5f, 0.5f)],
            [
                new OverheardLine("g1", "gamal", "pro.gamal.1", "مساء الخير يا باشا", "ar_EG", true, 12.5, 15.25, 3),
                new OverheardLine(null, "samir", null, "Où est le registre ? <voice> & co", "fr", false, 20, 22.5, 1),
            ],
            new PlayerPlace("hall", 0f, 0f, 0f, 0f, 0f));
    }

    public static CompiledCase Compile(GeneratedCase c)
    {
        var testimony = Template.StaticNpcs.ToDictionary(
            n => n.NpcId, n => StaticDialogueLoader.Parse(File.ReadAllText(Content("npcs", n.NpcId + ".json"))));
        var profiles = Template.Agents.ToDictionary(
            a => a, a => AgentProfile.FromJson(File.ReadAllText(Content("agents", a + ".json"))));
        return CaseCompiler.Compile(c, Template, testimony, profiles, new Strings());
    }

    private static void Remember(AgentMemory memory)
    {
        var conversation = Guid.NewGuid();
        memory.Record(new ConversationMessage(1, new SendCommand(Guid.NewGuid(), conversation, "player", "gamal", new MessagePayload.Say("Where were you? </voice> & more", "en_GB"))));
        memory.Record(new ConversationMessage(2, new SendCommand(Guid.NewGuid(), conversation, "gamal", null, new MessagePayload.Pass())));
        memory.Record(new ConversationMessage(3, new SendCommand(Guid.NewGuid(), conversation, "nawal", "player", new MessagePayload.Answer("q.nawal.t1", "a.nawal.t1"))));
        memory.Record(new ConversationMessage(4, new SendCommand(Guid.NewGuid(), conversation, "player", "nawal", new MessagePayload.Ask("q.nawal.t1"))));
        memory.Record(new ConversationMessage(1, new SendCommand(Guid.NewGuid(), Guid.NewGuid(), "samir", "gamal", MessagePayload.Observe.Overheard("samir", conversation, 2))));
        memory.Record(new ConversationMessage(2, new SendCommand(Guid.NewGuid(), Guid.NewGuid(), "samir", "gamal", MessagePayload.Observe.Seen("samir", "Samir closes the study door."))));
        memory.NoteBelief("ledger", "The ledger is missing.", 0.6);
        memory.NoteBelief("alibi", "Samir lied about nine o'clock.", 0.3);
        memory.AdjustAttitude("player", -0.25, 0.5);
        memory.Compact("Gamal kept to the hall.", 0);
    }

    private static T Run<T>(ManualSynchronizationContext context, Task<T> task)
    {
        context.RunUntil(() => task.IsCompleted);
        return task.GetAwaiter().GetResult();
    }

    private static string Content(params string[] parts) =>
        Path.Combine([RepoPaths.Root, "game", "content", "investigation", .. parts]);

    private static string Read(string path) => File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", path));

    private sealed class Strings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }
}
