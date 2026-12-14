using System.Numerics;
using Concessionaire.Core.Investigation;
using Xunit;

namespace Concessionaire.Core.Tests.Investigation;

public class InspectionTrackerTests
{
    private static InspectionDetail Rotate(float tolerance = 25f, float hold = 0.5f) =>
        new("thread", InspectionAction.Rotate, "line") { Facing = -Vector3.UnitZ, Tolerance = tolerance, Hold = hold };

    [Fact]
    public void A_detail_facing_away_is_found_only_once_turned_to_the_eye_and_held()
    {
        // Facing away from the eye: half a turn to go.
        var tracker = new InspectionTracker(Rotate(), -Vector3.UnitZ);
        Assert.Equal(180f, tracker.Error, 0.01f);
        Assert.False(tracker.Update(5f));

        tracker.Drag(450f, 0f);

        Assert.True(tracker.OnTarget);
        Assert.Equal(0f, tracker.Error, 0.1f);
        Assert.False(tracker.Update(0.3f));
        Assert.True(tracker.Update(0.25f));
        Assert.True(tracker.Found);
        Assert.False(tracker.Update(1f));
    }

    [Fact]
    public void A_nearly_vertical_lamp_can_reach_its_target_and_reopen_in_the_same_pose()
    {
        var detail = new InspectionDetail("seal", InspectionAction.Light, "line") { Tolerance = 1f };
        var tracker = new InspectionTracker(detail, Vector3.UnitY);
        tracker.Assist(2f);
        Assert.True(tracker.Update(1f));
        Assert.Equal(InspectionRules.LampElevationMax, tracker.Pose.Y);
        Assert.Equal(tracker.Pose, new InspectionTracker(detail, Vector3.UnitY, found: true).Pose);
    }

    [Fact]
    public void A_page_within_tolerance_opens_completely_when_found()
    {
        var page = new InspectionTracker(new InspectionDetail("page", InspectionAction.Unfold, "line"), Vector3.Zero);
        page.Move(0.96f, 0f);
        Assert.True(page.Update(1f));
        Assert.Equal(1f, page.Pose.X);
    }

    [Fact]
    public void Moving_off_target_starts_the_hold_again()
    {
        var tracker = new InspectionTracker(Rotate(), Vector3.UnitZ);
        Assert.False(tracker.Update(0.4f));

        tracker.Steer(1f, 0f, 0.5f);
        Assert.False(tracker.OnTarget);
        Assert.False(tracker.Update(0.1f));
        Assert.Equal(0f, tracker.Held);
        tracker.Steer(-1f, 0f, 0.5f);

        Assert.False(tracker.Update(0.4f));
        Assert.True(tracker.Update(0.1f));
    }

    [Fact]
    public void Dragging_right_turns_the_front_right_and_down_tips_it_down()
    {
        var right = new InspectionTracker(Rotate(), Vector3.UnitZ);
        right.Drag(10f / InspectionRules.DegreesPerPixel * 9f, 0f);
        var down = new InspectionTracker(Rotate(), Vector3.UnitZ);
        down.Drag(0f, 10f / InspectionRules.DegreesPerPixel * 9f);

        var front = Vector3.Transform(Vector3.UnitZ, right.Orientation);
        var tipped = Vector3.Transform(Vector3.UnitZ, down.Orientation);

        Assert.Equal(1f, front.X, 0.001f);
        Assert.Equal(-1f, tipped.Y, 0.001f);
    }

    [Fact]
    public void Nearness_is_one_on_target_and_fades_to_nothing_past_the_falloff()
    {
        var tracker = new InspectionTracker(Rotate(tolerance: 20f), Vector3.UnitZ);
        Assert.Equal(1f, tracker.Nearness);

        tracker.Drag(50f / InspectionRules.DegreesPerPixel, 0f);
        Assert.InRange(tracker.Nearness, 0.4f, 0.6f);

        tracker.Drag(100f / InspectionRules.DegreesPerPixel, 0f);
        Assert.Equal(0f, tracker.Nearness);
    }

    public static TheoryData<InspectionDetail, Vector3> EveryAction => new()
    {
        { Rotate(), new Vector3(0.3f, -0.8f, -0.5f) },
        { new InspectionDetail("emboss", InspectionAction.Light, "line") { LightFrom = new Vector3(-1f, 0.15f, 0f) }, new Vector3(-1f, 0.15f, 0f) },
        { new InspectionDetail("note", InspectionAction.Mirror, "line") { Angle = 62f }, Vector3.Zero },
        { new InspectionDetail("inside", InspectionAction.Unfold, "line") { Progress = 1f }, Vector3.Zero },
        { new InspectionDetail("match", InspectionAction.Compare, "line") { With = "res://x.tscn", Offset = new Vector2(-0.2f, 0.1f) }, Vector3.Zero },
    };

    [Theory]
    [MemberData(nameof(EveryAction))]
    public void Holding_the_reveal_assist_finds_every_kind_of_detail_with_no_fine_movement(InspectionDetail detail, Vector3 target)
    {
        var tracker = new InspectionTracker(detail, target);
        Assert.False(tracker.OnTarget);

        var found = false;
        for (var frame = 0; frame < 60 * 8 && !found; frame++)
        {
            tracker.Assist(1f / 60f);
            found = tracker.Update(1f / 60f);
        }

        Assert.True(found, $"{detail.Action} was not found with the assist held (error {tracker.Error})");
    }

    [Theory]
    [MemberData(nameof(EveryAction))]
    public void A_detail_found_before_starts_found_and_on_target(InspectionDetail detail, Vector3 target)
    {
        var tracker = new InspectionTracker(detail, target, found: true);

        Assert.True(tracker.Found);
        Assert.True(tracker.OnTarget, $"{detail.Action} starts {tracker.Error} off target");
        Assert.Equal(1f, tracker.Nearness);
    }

    [Fact]
    public void The_lamp_moves_round_and_down_and_never_goes_under()
    {
        var tracker = new InspectionTracker(new InspectionDetail("emboss", InspectionAction.Light, "line") { LightFrom = Vector3.UnitX }, Vector3.UnitX);
        Assert.Equal(new Vector2(0, InspectionRules.LampStartElevation), tracker.Pose);

        tracker.Move(90f, 40f);
        Assert.Equal(new Vector2(90f, 0f), tracker.Pose);
        Assert.True(tracker.OnTarget);

        tracker.Move(200f, 500f);
        Assert.Equal(new Vector2(-70f, InspectionRules.LampElevationMin), tracker.Pose);
    }

    [Fact]
    public void One_way_actions_take_right_or_up_as_more_and_stay_in_range()
    {
        var paper = new InspectionTracker(new InspectionDetail("inside", InspectionAction.Unfold, "line"), Vector3.Zero);

        paper.Drag(0f, -100f);
        Assert.Equal(0.4f, paper.Pose.X, 0.001f);
        paper.Steer(1f, 0f, 10f);
        Assert.Equal(1f, paper.Pose.X);
        Assert.True(paper.OnTarget);

        var mirror = new InspectionTracker(new InspectionDetail("note", InspectionAction.Mirror, "line") { Angle = 30f }, Vector3.Zero);
        mirror.Move(-50f, 0f);
        Assert.Equal(0f, mirror.Pose.X);
        mirror.Move(31f, 0f);
        Assert.True(mirror.OnTarget);
    }

    [Fact]
    public void The_lamp_direction_is_the_eyes_side_at_zero_and_overhead_at_ninety()
    {
        AssertClose(Vector3.UnitZ, InspectionTracker.LampDirection(0, 0));
        AssertClose(Vector3.UnitY, InspectionTracker.LampDirection(0, 90));
        AssertClose(Vector3.UnitX, InspectionTracker.LampDirection(90, 0));
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-4f, $"{actual} is not {expected}");
    }
}
