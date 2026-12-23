using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Concessionaire.Core.Content;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Xunit;
using CaseSamples = Concessionaire.Core.Tests.Case.CaseSamples;

namespace Concessionaire.Core.Tests.Investigation;

public class InspectableContentTests
{
    private static string Shipped => File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "inspectables.json"));

    [Fact]
    public void Shipped_objects_are_valid_against_the_template_and_every_line_has_text()
    {
        var keys = CsvTable.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "strings.csv")))
            .Skip(1).Select(row => row[0]).ToHashSet(StringComparer.Ordinal);

        var objects = InspectableContent.Parse(Shipped);

        Assert.Empty(InspectableContent.Validate(objects, CaseSamples.Template(), keys.Contains));
    }

    [Fact]
    public void The_earring_lies_in_the_office_and_must_be_turned_over_to_show_the_thread_behind_its_hook()
    {
        var earring = Assert.Single(InspectableContent.Parse(Shipped), item => item.Id == "earring");

        Assert.Equal(("earring", "earring", "marker_scene_earring"), (earring.Id, earring.Evidence, earring.Marker));
        Assert.Equal("res://art/characters/nawal/earring_single.tscn", earring.Model);
        var thread = Assert.Single(earring.Details);
        Assert.Equal(InspectionAction.Rotate, thread.Action);
        Assert.Equal(-Vector3.UnitZ, thread.Facing);
        Assert.True(thread.Provisional);
        Assert.Equal("earring.thread", earring.DetailId(thread));
        Assert.Equal("office", CaseSamples.Template().SceneEvidence.Single(p => p.Id == earring.Evidence).RoomId);
    }

    [Fact]
    public void Each_scene_piece_has_one_model_one_marker_and_translations_in_every_language()
    {
        var game = Path.Combine(RepoPaths.Root, "game");
        var scenes = File.ReadAllText(Path.Combine(game, "scenes", "investigation", "investigation.tscn"))
            + File.ReadAllText(Path.Combine(game, "levels", "villa", "story", "story_evidence.tscn"));
        var lines = CsvTable.Parse(File.ReadAllText(Path.Combine(game, "content", "strings.csv")))
            .Skip(1).ToDictionary(row => row[0], StringComparer.Ordinal);
        var objects = InspectableContent.Parse(Shipped);
        var template = CaseSamples.Template();

        Assert.Equal(template.SceneEvidence.Count, objects.Count);
        foreach (var piece in template.SceneEvidence)
        {
            var item = Assert.Single(objects, o => o.Evidence == piece.Id);
            Assert.True(File.Exists(Path.Combine(game, item.Model["res://".Length..])), item.Model);
            Assert.Single(scenes.Split('\n'), line => line.StartsWith($"[node name=\"{item.Marker}\" type=\"Marker3D\"", StringComparison.Ordinal));
            foreach (var key in item.Details.Select(d => d.LineKey).Append(item.NameKey).Append(piece.TextKey))
            {
                Assert.Equal(1 + Locales.All.Count, lines[key].Count);
                Assert.All(lines[key], text => Assert.False(string.IsNullOrWhiteSpace(text), key));
            }
        }

        Assert.Equal(["earring", "moneylender_letter", "blotter", "salver_note", "tura_report", "fumigation_register"],
            template.SceneEvidenceFor("gamal").Select(p => p.Id));
        Assert.Equal(["earring", "velvet_thread", "phone_message", "cigarette_case", "private_ledger"],
            template.SceneEvidenceFor("samir").Select(p => p.Id));
    }

    [Theory]
    [InlineData("""{"id": "x", "evidence": "nothing", "model": "res://m.tscn", "marker": "m", "nameKey": "n", "details": [{"id": "d", "action": "rotate", "facing": [0,0,1], "lineKey": "l"}]}""", "is not scene evidence")]
    [InlineData("""{"id": "x", "evidence": "earring", "model": "res://m.tscn", "marker": "m", "nameKey": "n", "details": [{"id": "d", "action": "rotate", "lineKey": "l"}]}""", "needs facing")]
    [InlineData("""{"id": "x", "evidence": "earring", "model": "res://m.tscn", "marker": "m", "nameKey": "n", "details": [{"id": "d", "action": "mirror", "angle": 120, "lineKey": "l"}]}""", "needs angle")]
    [InlineData("""{"id": "x", "evidence": "earring", "model": "res://m.tscn", "marker": "m", "nameKey": "n", "details": [{"id": "d", "action": "compare", "lineKey": "l"}]}""", "needs with")]
    [InlineData("""{"id": "x.y", "evidence": "earring", "model": "res://m.tscn", "marker": "m", "nameKey": "n", "details": [{"id": "d", "action": "unfold", "lineKey": "l"}]}""", "no dot")]
    [InlineData("""{"id": "x", "evidence": "earring", "model": "m.tscn", "marker": "m", "nameKey": "n", "details": []}""", "res:// model")]
    [InlineData("""{"id": "x", "evidence": "earring", "model": "res://m.tscn", "marker": "m", "nameKey": "n", "details": []}""", "no detail")]
    [InlineData("""{"id": "x", "evidence": "earring", "model": "res://m.tscn", "marker": "m", "nameKey": "n", "details": [{"id": "d", "action": "light", "lightFrom": [1,0,0], "tolerance": 0, "lineKey": "l"}]}""", "tolerance")]
    public void Problems_are_named(string entry, string problem)
    {
        var objects = InspectableContent.Parse($$"""{"inspectables": [{{entry}}]}""");

        Assert.Contains(InspectableContent.Validate(objects, CaseSamples.Template()), p => p.Contains(problem, StringComparison.Ordinal));
    }

    [Fact]
    public void Two_objects_may_not_reveal_the_same_evidence_and_a_missing_line_is_named()
    {
        var entry = """{"id": "ID", "evidence": "earring", "model": "res://m.tscn", "marker": "m", "nameKey": "n", "details": [{"id": "d", "action": "unfold", "lineKey": "l"}]}""";
        var objects = InspectableContent.Parse($$"""{"inspectables": [{{entry.Replace("ID", "a", StringComparison.Ordinal)}}, {{entry.Replace("ID", "b", StringComparison.Ordinal)}}]}""");

        var problems = InspectableContent.Validate(objects, CaseSamples.Template(), _ => false);

        Assert.Contains(problems, p => p.Contains("another object already reveals 'earring'", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("its line 'l' has no text", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("its name 'n' has no text", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{"inspectables": [{"id": "x"}]}""")]
    [InlineData("""{"inspectables": [{"id": "x", "evidence": "e", "model": "res://m", "marker": "m", "nameKey": "n", "details": [{"id": "d", "action": "spin", "lineKey": "l"}]}]}""")]
    [InlineData("""{"inspectables": [{"id": "x", "evidence": "e", "model": "res://m", "marker": "m", "nameKey": "n", "details": [{"id": "d", "action": "rotate", "facing": [0, 1], "lineKey": "l"}]}]}""")]
    [InlineData("""{"inspectables": [{"id": "x", "evidence": "e", "model": "res://m", "marker": "m", "nameKey": "n", "colour": "red", "details": []}]}""")]
    [InlineData("""{"objects": []}""")]
    public void Malformed_content_is_a_FormatException(string json)
    {
        Assert.Throws<FormatException>(() => InspectableContent.Parse(json));
    }
}
