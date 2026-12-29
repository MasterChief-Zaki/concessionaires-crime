using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Concessionaire.Core.Investigation;
using Xunit;

namespace Concessionaire.Core.Tests.Investigation;

public class GlassesSpotTests
{
    private static readonly Vector3 Eye = new(2, 1.58f, 5);

    public static TheoryData<float, int> Distances()
    {
        var data = new TheoryData<float, int>();
        foreach (var distance in new[] { 0.9f, 1.2f, 1.7f, 2.4f, 3.0f })
        {
            for (var turn = 0; turn < 6; turn++)
            {
                data.Add(distance, turn);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Distances))]
    public void A_place_beside_a_thing_leaves_the_way_and_the_view_free(float distance, int turn)
    {
        var thing = Eye + new Vector3(0, -0.8f, -distance);
        var places = GlassesSpot.Beside(Eye, thing, 0, 0, turn).ToList();

        Assert.NotEmpty(places);
        Assert.All(places, p =>
        {
            Assert.Equal(GlassesTuning.SideMetres, System.MathF.Abs(p.X - Eye.X), 3);
            Assert.InRange(p.Y, GlassesTuning.LowestMetres, GlassesTuning.HighestMetres);
            Assert.InRange(Vector3.Distance(p, Eye), GlassesTuning.NearestToEye, GlassesTuning.FarthestFromEye + 0.001f);
            Assert.InRange(p.Z, thing.Z + GlassesTuning.ShortOfThing - 0.001f, Eye.Z);
        });
    }

    [Fact]
    public void On_the_way_to_a_thing_they_hang_where_he_will_soon_be_near_them()
    {
        var thing = Eye + new Vector3(0, -0.8f, -3);
        var place = GlassesSpot.Beside(Eye, thing, 2.2f, 0, 0).First();
        var there = Eye + new Vector3(0, 0, -2.2f * GlassesTuning.LeadSeconds);

        Assert.InRange(Vector3.Distance(place, there), 0, GlassesTuning.FarthestFromEye);
        Assert.InRange(place.Z, thing.Z + GlassesTuning.ShortOfThing - 0.001f, there.Z);
    }

    [Fact]
    public void Both_sides_are_tried_before_a_nearer_place()
    {
        var places = GlassesSpot.Beside(Eye, Eye + new Vector3(0, -0.8f, -3), 0, 0, 0).ToList();

        Assert.Equal(places[0].Z, places[1].Z, 3);
        Assert.True((places[0].X - Eye.X) * (places[1].X - Eye.X) < 0);
        Assert.Equal(GlassesTuning.StepNearer, places[2].Z - places[0].Z, 3);
    }

    [Fact]
    public void Two_visits_running_do_not_hang_in_the_same_way()
    {
        var thing = Eye + new Vector3(0, -0.8f, -3);
        var first = Enumerable.Range(0, 12).Select(turn => GlassesSpot.Beside(Eye, thing, 0, 0, turn).First()).ToList();

        Assert.All(first.Zip(first.Skip(1)), pair =>
        {
            Assert.True((pair.First.X - Eye.X) * (pair.Second.X - Eye.X) < 0);
            Assert.True(System.MathF.Abs(pair.First.Y - pair.Second.Y) > 0.05f);
        });
    }

    [Fact]
    public void Nothing_fits_between_him_and_a_thing_at_his_chest() =>
        Assert.Empty(GlassesSpot.Beside(Eye, Eye + new Vector3(0, -0.8f, -0.25f), 0, 0, 0));

    [Fact]
    public void Ahead_is_a_little_to_the_right_and_farther_on_at_a_walk()
    {
        var forward = -Vector3.UnitZ;
        var standing = GlassesSpot.Ahead(Eye, forward, 0, 0, 0).First();
        var walking = GlassesSpot.Ahead(Eye, forward, 2, 0, 0).First();

        Assert.Equal(GlassesTuning.AheadMetres, Eye.Z - standing.Z, 3);
        Assert.Equal(GlassesTuning.AheadSideMetres, standing.X - Eye.X, 3);
        Assert.True(walking.Z < standing.Z - 1);
        Assert.All(GlassesSpot.Ahead(Eye, forward, 2, 0, 0), p => Assert.True(Vector3.Distance(p, Eye) >= GlassesTuning.NearestToEye));
    }

    [Fact]
    public void At_a_shoulder_they_are_clear_of_the_face_and_no_nearer_than_it()
    {
        var face = Eye + new Vector3(0, 0.1f, -1.4f);

        Assert.All(GlassesSpot.AtShoulder(Eye, face, 1), p =>
        {
            Assert.True(System.MathF.Abs(p.X - face.X) > 0.6f);
            Assert.True(p.Y < face.Y);
            Assert.True(p.Z <= face.Z);
        });
    }

    [Fact]
    public void A_low_place_is_the_same_place_at_the_foot_of_the_band() =>
        Assert.Equal(new Vector3(1, 5.4f + GlassesTuning.LowestMetres, 3), GlassesSpot.Low(new Vector3(1, 7, 3), 5.4f));

    [Fact]
    public void The_first_free_place_is_taken_and_none_means_they_stay_away()
    {
        List<Vector3> places = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ];

        Assert.Equal(Vector3.UnitY, GlassesSpot.FirstFree(places, p => p.X == 0));
        Assert.Null(GlassesSpot.FirstFree(places, _ => false));
    }
}
