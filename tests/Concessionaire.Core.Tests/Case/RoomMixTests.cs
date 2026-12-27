using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class RoomMixTests
{
    private static readonly RoomMix Mix = RoomMix.Parse(Content("room_mix.json"));
    private static readonly CaseTemplate Template = CaseJson.DeserializeTemplate(Content("case_template.json"));
    private static readonly string Scene = File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "scenes", "investigation", "investigation.tscn"));

    public static TheoryData<string> Fields => new(TopicField.All);

    private static string Content(string file) => File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "investigation", file));

    private static bool InHouse(string marker) => Scene.Contains($"name=\"{marker}\"", StringComparison.Ordinal);

    private static string[] RoomsOf(CaseTemplate t) => t.Slots.Select(s => s.RoomId).ToArray();

    private static GeneratedCase Case(string topic, string? field = null) =>
        new(1, topic, "en_GB", "gamal", "Nour", [], [], [], DateTimeOffset.UnixEpoch) { Field = field };

    [Fact]
    public void Every_field_has_rooms_and_every_marker_is_in_the_scene()
    {
        Assert.Equal(TopicField.All, Mix.Fields.Select(f => f.Field));
        Assert.All(Mix.Rooms.SelectMany(r => r.Spots), s => Assert.True(InHouse(s.Marker), s.Marker));
    }

    [Theory]
    [MemberData(nameof(Fields))]
    public void Every_field_spreads_its_puzzles_by_the_rules_whatever_the_case(string field)
    {
        for (var seed = 0L; seed < 60; seed++)
        {
            var placed = Mix.Place(Template, field, seed, InHouse);
            var rooms = placed.Slots.GroupBy(s => s.RoomId).ToDictionary(g => g.Key, g => g.Count());

            Assert.NotSame(Template, placed);
            Assert.Equal(Template.Slots.Select(s => s.Id), placed.Slots.Select(s => s.Id));
            Assert.Contains("grand_hall", rooms.Keys);
            Assert.Contains("office", rooms.Keys);
            var others = rooms.Where(r => !Mix.Always.Contains(r.Key)).ToList();
            Assert.True(others.Count >= 2);
            var main = Mix.Fields.Single(f => f.Field == field).Rooms;
            Assert.All(others, r => Assert.Equal(main is [var only] ? (r.Key == only ? RoomMix.MostInMainRoom : 1) : Math.Min(r.Value, RoomMix.MostInRoom), r.Value));
            Assert.All(Mix.Rooms, r => Assert.Distinct(
                r.Spots.Where(s => s.Part is not null && placed.Slots.Any(p => p.Marker == s.Marker)).Select(s => s.Part)));
            if (main is ["library"])
            {
                Assert.Contains(placed.Slots, s => s.Marker == "PuzzleRest_library_gallery");
            }

            Assert.Equal(placed.Slots.Count, placed.Slots.Select(s => s.Marker).Distinct().Count());
            Assert.Equal(placed.Slots, Mix.Place(Template, field, seed, InHouse).Slots);
        }
    }

    [Theory]
    [InlineData("history", "grand_hall library office archive library library")]
    [InlineData("chemistry", "grand_hall kitchen office pantry pantry kitchen")]
    [InlineData("music", "grand_hall salon office games salon salon")]
    [InlineData("law", "grand_hall archive office library library archive")]
    [InlineData("computing", "grand_hall games office workshop workshop games")]
    [InlineData("physics", "grand_hall workshop office library workshop workshop")]
    [InlineData("biology", "grand_hall winter_garden office library winter_garden winter_garden")]
    [InlineData("geography", "grand_hall map_room office library map_room map_room")]
    public void The_mix_follows_the_field(string field, string rooms) =>
        Assert.Equal(rooms.Split(' '), RoomsOf(Mix.Place(Template, field, 7, InHouse)));

    [Fact]
    public void Every_named_prop_is_in_the_kit()
    {
        var named = Mix.Rooms.SelectMany(r => r.Spots).Where(s => s.Prop is not null).ToList();

        Assert.NotEmpty(named);
        Assert.All(named, s => Assert.True(File.Exists(
            Path.Combine(RepoPaths.Root, "game", PuzzleProps.Named(Mix.PropAt(s.Marker)!)["res://".Length..]))));
    }

    [Fact]
    public void A_topic_of_no_field_keeps_the_usual_places() => Assert.Same(Template, Mix.Place(Template, null, 7, InHouse));

    [Fact]
    public void A_room_built_later_joins_by_its_entry()
    {
        var cellar = new PuzzleRoom("cellar", [new RoomSpot("PuzzleRest_cellar_arch"), new RoomSpot("PuzzleRest_cellar_rack")]);
        var mix = Mix with
        {
            Rooms = [.. Mix.Rooms, cellar],
            Fields = [.. Mix.Fields.Select(f => f.Field == "food" ? f with { Rooms = ["kitchen", "cellar"] } : f)],
        };

        Assert.Equal(2, RoomsOf(mix.Place(Template, "food", 7, _ => true)).Count(r => r == "cellar"));
        Assert.DoesNotContain("cellar", RoomsOf(mix.Place(Template, "food", 7, InHouse)));
    }

    [Theory]
    [InlineData("The French Revolution", "history")]
    [InlineData("Organic chemistry", "chemistry")]
    [InlineData("Game Development", "computing")]
    [InlineData("L'informatique", "computing")]
    [InlineData("Простые механизмы", "physics")]
    [InlineData("الكيمياء العضوية", "chemistry")]
    [InlineData("تاريخ مصر", "history")]
    [InlineData("光合作用", "biology")]
    [InlineData("La música barroca", "music")]
    [InlineData("Artificial intelligence", "computing")]
    [InlineData("Knitting", null)]
    [InlineData("Party planning", null)]
    public void Words_of_the_topic_tell_its_field(string topic, string? field) => Assert.Equal(field, Mix.FieldOf(Case(topic)));

    [Fact]
    public void The_field_the_case_names_comes_first_and_a_wrong_one_is_passed_over()
    {
        Assert.Equal("law", Mix.FieldOf(Case("The French Revolution", "law")));
        Assert.Equal("history", Mix.FieldOf(Case("The French Revolution", "cellar")));
    }

    [Fact]
    public void A_save_keeps_its_places_and_an_old_or_unknown_one_gets_the_usual()
    {
        var placed = Mix.Place(Template, "chemistry", 3, InHouse);
        var places = RoomMix.PlacesOf(placed);

        Assert.Equal(placed.Slots, RoomMix.Restore(Template, places, InHouse).Slots);
        Assert.Same(Template, RoomMix.Restore(Template, null, InHouse));
        Assert.Same(Template, RoomMix.Restore(Template, places, m => InHouse(m) && !m.Contains("kitchen")));
        Assert.Same(Template, RoomMix.Restore(Template, [.. places.Skip(1), places[1]], InHouse));
    }

    [Fact]
    public void A_broken_mix_names_its_problems()
    {
        Assert.Throws<FormatException>(() => RoomMix.Parse("{}"));
        var error = Assert.Throws<FormatException>(() => RoomMix.Parse(Content("room_mix.json").Replace("\"field\": \"law\"", "\"field\": \"cellar\"", StringComparison.Ordinal)));
        Assert.Contains("cellar", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"Chemistry\"", "chemistry")]
    [InlineData("\"cellar\"", null)]
    [InlineData("7", null)]
    [InlineData(null, null)]
    public async Task The_model_may_name_the_field_and_a_wrong_one_costs_no_second_call(string? json, string? field)
    {
        var ideas = JsonSerializer.Serialize(new { ideas = new[] { new TopicIdea("a", "A", "B", "C", ["D"], 1) } }).Replace("Id\"", "id\"", StringComparison.Ordinal);
        var model = new FakeChatModel().EnqueueToolCall("submit_ideas", json is null ? ideas : ideas[..^1] + $",\"field\":{json}}}");

        var analysis = await new TopicAnalyzer(model).AnalyzeAsync("Tides", "en_GB", 1, CancellationToken.None);

        Assert.Equal(field, analysis.Field);
        Assert.Single(model.Requests);
    }
}
