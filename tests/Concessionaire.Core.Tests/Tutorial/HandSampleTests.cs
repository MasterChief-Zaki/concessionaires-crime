using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Tutorial;

public class HandSampleTests
{
    public static TheoryData<string, string> Samples
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var locale in Locales.All)
            {
                data.Add("sheets", locale.Code);
                data.Add("trays:slot1", locale.Code);
            }

            data.Add("run", "en_GB");
            data.Add("remove:slot3", "en_GB");
            data.Add("own", "en_GB");
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Any_puzzle_can_be_laid_into_a_case_that_still_holds_together(string wanted, string locale)
    {
        var info = TutorialContent.Load("en_GB").Info;
        var c = CaseJson.DeserializeCase(TutorialContent.Read(info.CasePath(locale)));
        var (hands, judge) = HandSample.Lay(
            c, TutorialContent.Read(info.Hands!), TutorialContent.Read(info.Judge), TutorialContent.Read(HandSample.Path), wanted);
        var laid = AuthoredHands.Attach(c, hands);
        Assert.Empty(StaticJudgeContent.Parse(judge).Validate([laid], ["gamal", "samir"]));

        var name = wanted.Split(':');
        var slot = Assert.Single(laid.Slots, s => s.Original.Hand?.Mechanic == name[0]);
        Assert.Equal(name[0], slot.Remedial.Hand!.Mechanic);
        Assert.True(name.Length == 1 || slot.SlotId == name[1]);
        Assert.InRange(laid.Slots.Count(s => HandMechanics.Find(s.Original.Hand?.Mechanic) is MarksMechanic), 0, 1);
    }

    [Fact]
    public void Several_puzzles_can_be_laid_into_one_case()
    {
        var (info, read) = HandSample.Lay(TutorialContent.Load("en_GB").Info, TutorialContent.Read, "rods:slot1,knight:slot2,sheets:slot6");
        var laid = AuthoredHands.Attach(CaseJson.DeserializeCase(read(info.CasePath("ar_EG"))), read(info.Hands!));
        Assert.Empty(StaticJudgeContent.Parse(read(info.Judge)).Validate([laid], ["gamal", "samir"]));
        Assert.Equal("rods", laid.Slots.Single(s => s.SlotId == "slot1").Original.Hand?.Mechanic);
        Assert.Equal("knight", laid.Slots.Single(s => s.SlotId == "slot2").Original.Hand?.Mechanic);
        Assert.Equal("sheets", laid.Slots.Single(s => s.SlotId == "slot6").Original.Hand?.Mechanic);
    }
}
