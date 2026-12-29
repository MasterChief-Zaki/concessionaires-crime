using Concessionaire.Core.Flow;
using Xunit;

namespace Concessionaire.Core.Tests.Flow;

public sealed class VisitCourseTests
{
    private static VisitCourse InTheRoom()
    {
        var course = new VisitCourse();
        course.Advance(VisitCourse.DarkSeconds, VisitCourse.StartX, VisitCourse.StartY, doorOpen: false, said: false);
        return course;
    }

    private static VisitCourse InTheYard()
    {
        var course = InTheRoom();
        course.Advance(0.1, 6, -3, doorOpen: true, said: false);
        course.Advance(0.1, -1.4, VisitCourse.FirstCloths, doorOpen: true, said: false);
        return course;
    }

    [Fact]
    public void TheBlackEndsByItselfAndAllItSaysEndsBeforeIt()
    {
        var course = new VisitCourse();
        course.Advance(VisitCourse.DarkSeconds - 0.01, 0, 0, false, false);
        Assert.Equal(VisitPart.Dark, course.Part);
        Assert.False(course.IsFree);
        course.Advance(0.01, 0, 0, false, false);
        Assert.Equal((VisitPart.Room, 0.0), (course.Part, course.Seconds));
        Assert.True(course.IsFree);

        // A caption takes half a second to fade.
        Assert.True(VisitCourse.LineUntil + 0.5 <= VisitCourse.DarkSeconds);
        Assert.True(VisitCourse.WaterCaptionUntil + 0.5 <= VisitCourse.DarkSeconds);
        Assert.True(VisitCourse.TurnFrom + VisitCourse.TurnSeconds <= VisitCourse.DarkSeconds);
    }

    [Fact]
    public void OnlyTheDoorLeadsOutOfTheRoomAndItsKeyIsNamedLate()
    {
        var course = InTheRoom();
        course.Advance(VisitCourse.KeyAfter - 0.1, 5, -4, false, false);
        Assert.False(course.NamesKey);
        course.Advance(0.2, 5, -4, false, false);
        Assert.True(course.NamesKey);
        course.Advance(600, 5, -4, false, false);
        Assert.Equal(VisitPart.Room, course.Part);
        course.Advance(0.1, 5, -4, true, false);
        Assert.Equal(VisitPart.Walk, course.Part);
        Assert.False(course.NamesKey);
    }

    [Fact]
    public void TheHouseIsWalkedForAsLongAsHeLikes()
    {
        var course = InTheRoom();
        course.Advance(0.1, 6, -3, true, false);

        // The court, the hall beside the yard, and the yard before its first cloths.
        foreach (var (x, y) in new[] { (6.0, 5.0), (5.0, 16.5), (-1.4, 9.0), (-1.4, 11.0) })
        {
            course.Advance(1000, x, y, true, false);
            Assert.Equal(VisitPart.Walk, course.Part);
        }
    }

    [Fact]
    public void TheEndIsTheFarEndOfTheYardOnceTheLineIsSaid()
    {
        var course = InTheYard();
        Assert.Equal(VisitPart.Yard, course.Part);
        course.Advance(1, -1.4, 18.6, true, said: false);
        course.Advance(1, -1.4, 15, true, said: true);
        course.Advance(500, 6, 5, true, said: true);
        Assert.Equal(VisitPart.Yard, course.Part);
        course.Advance(0.1, -1.4, VisitCourse.FarEnd, true, said: true);
        Assert.Equal(VisitPart.Ending, course.Part);
        Assert.True(course.IsFree, "the walk is his for as long as there is a picture");
        course.Advance(VisitCourse.EndingSeconds, -1.4, 12, true, true);
        Assert.Equal(VisitPart.Over, course.Part);
        Assert.False(course.IsFree);
        Assert.InRange(VisitCourse.PictureOutSeconds, VisitCourse.WaterOutFrom, VisitCourse.EndingSeconds - 1);
    }

    [Theory]
    [InlineData(-2.6)]
    [InlineData(-1.9)]
    [InlineData(-1.42)]
    [InlineData(-1.0)]
    [InlineData(-0.5)]
    [InlineData(0.3)]
    [InlineData(1.1)]
    public void ThePairComesAheadInHisOwnLaneAndClearOfTheCloths(double x)
    {
        var (px, py) = VisitCourse.PlaceBeside(x, 13);
        Assert.InRange(py - 13, 1.4, 2);
        var (low, high) = (double.Min(x, px), double.Max(x, px));
        foreach (var line in new[] { VisitCourse.YardWest, -2.12, -0.72, 0.62, VisitCourse.YardEast })
        {
            Assert.False(line > low && line < high, "a line of cloths hangs between them");
            Assert.True(double.Abs(px - line) > 0.25);
        }

        Assert.True(VisitCourse.PlaceBeside(x, 18.6).Y < 18.6);
    }

    [Fact]
    public void ThePairDriftsOnWithHimAndNeverBack()
    {
        var place = 15.0;
        Assert.Equal(place, VisitCourse.DriftFrom(place, 13, 1));
        Assert.Equal(place, VisitCourse.DriftFrom(place, 5, 1));
        var on = VisitCourse.DriftFrom(place, 15, 0.1);
        Assert.InRange(on, place + 0.01, place + 0.2);
        for (var i = 0; i < 200; i++)
        {
            on = VisitCourse.DriftFrom(on, 18.6, 0.1);
        }

        Assert.InRange(on, VisitCourse.FarEnd, 19);
    }
}
