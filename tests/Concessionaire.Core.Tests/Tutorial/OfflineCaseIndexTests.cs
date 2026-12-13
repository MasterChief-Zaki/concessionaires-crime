using System;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Tutorial;
using Concessionaire.Core.World;
using Xunit;

namespace Concessionaire.Core.Tests.Tutorial;

public class OfflineCaseIndexTests
{
    public static readonly TheoryData<string, string, string> LocalesAndKillers = TutorialCaseTests.LocalesAndKillers;

    private const string OneCase = """
        {"cases": [{"id": "simple-machines", "titleKey": "ui.offline.case.simple_machines", "blurbKey": "ui.offline.case.simple_machines.blurb",
          "case": "machines/case.{locale}.json", "judge": "machines/judge.json", "text": "machines/text.json", "npcs": "machines/npcs/{npc}.json"}]}
        """;

    [Fact]
    public void The_shipped_index_lists_the_game_development_case_with_either_suspect_as_killer()
    {
        var index = TutorialContent.Index;
        var info = index.Find(OfflineCaseIndex.DefaultId)!;

        Assert.Equal(OfflineCaseIndex.DefaultId, index.Cases[0].Id);
        Assert.Equal("ui.offline.case.game_development", info.TitleKey);
        Assert.Equal(["gamal", "samir"], info.Killers.Order(StringComparer.Ordinal));
        Assert.Equal(OfflineCaseInfo.DefaultTemplate, info.Template);
    }

    [Fact]
    public void The_shipped_index_lists_simple_machines_second_with_either_suspect_as_killer()
    {
        var index = TutorialContent.Index;
        var info = index.Find(TutorialContent.SimpleMachinesId)!;

        Assert.Equal([OfflineCaseIndex.DefaultId, TutorialContent.SimpleMachinesId], index.Cases.Select(c => c.Id));
        Assert.Equal("ui.offline.case.simple_machines", info.TitleKey);
        Assert.Equal("ui.offline.case.simple_machines.blurb", info.BlurbKey);
        Assert.Equal("simple-machines/case.ar_EG.json", info.CasePath("ar"));
        Assert.Equal("simple-machines/npcs/fouad.json", info.DialoguePath("fouad"));
        Assert.Equal(["gamal", "samir"], info.Killers.Order(StringComparer.Ordinal));
        Assert.Equal(OfflineCaseInfo.DefaultTemplate, info.Template);
    }

    [Fact]
    public void A_case_dropped_into_the_index_needs_no_code()
    {
        var info = OfflineCaseIndex.Parse(OneCase).Cases.Single();

        Assert.Equal("machines/case.ar_EG.json", info.CasePath("ar"));
        Assert.Equal("machines/npcs/yassin.json", info.DialoguePath("yassin"));
        Assert.Empty(info.Killers);
        Assert.Null(OfflineCaseIndex.Parse(OneCase).Find("game-development"));
    }

    [Theory]
    [InlineData("\"id\": \"simple-machines\"", "\"id\": \"Simple Machines\"")]
    [InlineData("\"titleKey\": \"ui.offline.case.simple_machines\"", "\"titleKey\": \"offline.title\"")]
    [InlineData("machines/case.{locale}.json", "machines/case.en_GB.json")]
    [InlineData("machines/npcs/{npc}.json", "../npcs/{npc}.json")]
    [InlineData("machines/judge.json", "res://machines/judge.json")]
    [InlineData("\"npcs\": \"machines/npcs/{npc}.json\"", "\"npcs\": \"machines/npcs/{npc}.json\", \"killers\": [\"samir\", \"samir\"]")]
    public void A_broken_entry_is_refused(string from, string to)
    {
        Assert.Throws<FormatException>(() => OfflineCaseIndex.Parse(OneCase.Replace(from, to, StringComparison.Ordinal)));
    }

    [Fact]
    public void An_id_listed_twice_or_an_empty_index_is_refused()
    {
        var entry = OneCase[(OneCase.IndexOf('[') + 1)..OneCase.LastIndexOf(']')];

        Assert.Throws<FormatException>(() => OfflineCaseIndex.Parse($$"""{"cases": [{{entry}}, {{entry}}]}"""));
        Assert.Throws<FormatException>(() => OfflineCaseIndex.Parse("""{"cases": []}"""));
    }

    [Fact]
    public void The_killer_is_drawn_among_the_cases_suspects()
    {
        var info = TutorialContent.GameDevelopment with { Killers = [] };
        var template = CaseJson.DeserializeTemplate(TutorialContent.Read(info.Template));

        var drawn = Enumerable.Range(0, 40).Select(seed => TutorialCase.ChooseKiller(info, template, new Random(seed))).ToHashSet();

        Assert.Equal(["gamal", "samir"], drawn.Order(StringComparer.Ordinal));
        Assert.Equal(TutorialCase.ChooseKiller(info, template, new Random(7)), TutorialCase.ChooseKiller(info, template, new Random(7)));
        Assert.Equal("samir", TutorialCase.ChooseKiller(info with { Killers = ["samir"] }, template, new Random(1)));
    }

    [Theory]
    [MemberData(nameof(LocalesAndKillers))]
    public void Each_killer_plays_their_own_chain(string caseId, string locale, string killer)
    {
        var tutorial = TutorialContent.LoadCase(caseId, locale, killer);

        Assert.Equal(killer, tutorial.Case.KillerId);
        var chain = tutorial.Template.Evidence[killer];
        var cleared = chain.Select(e => e.Clears).OfType<string>().ToHashSet();
        Assert.All(chain.Where(e => e.Clears is null && !cleared.Contains(e.Id)), e => Assert.Equal(killer, e.Implicates));
        Assert.Contains(tutorial.Compiled.EvidenceBySlot.Values, id => id.StartsWith(killer + "-", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("game-development")]
    [InlineData("simple-machines")]
    public void A_killer_the_case_does_not_list_is_refused(string caseId)
    {
        Assert.Throws<ArgumentException>(() => TutorialContent.LoadCase(caseId, "en_GB", "nawal"));
    }

    [Fact]
    public void A_witness_line_holding_a_reference_answer_is_refused()
    {
        var tutorial = TutorialContent.Load("en_GB");
        var reference = tutorial.Case.Slots[2].Remedial.ReferenceAnswer;
        var menu = new StaticNpcDef(new ActorId("yassin"), [new QuestionDef("tut.q.leak", null, [new AnswerRule("tut.a.leak")])]);
        var text = new Lines(("tut.q.leak", "What did you see?"), ("tut.a.leak", "I heard the doctor say: " + reference));

        var problems = TutorialCase.WitnessLeaks(tutorial.Case, [menu], text);

        Assert.Contains(problems, p => p.Contains("tut.a.leak", StringComparison.Ordinal) && p.Contains("slot3", StringComparison.Ordinal));
        Assert.DoesNotContain(problems, p => p.Contains("tut.q.leak", StringComparison.Ordinal));
    }

    private sealed class Lines(params (string Id, string Text)[] lines) : ILineText
    {
        public string Resolve(string lineId, string locale) => lines.Single(l => l.Id == lineId).Text;
    }
}
