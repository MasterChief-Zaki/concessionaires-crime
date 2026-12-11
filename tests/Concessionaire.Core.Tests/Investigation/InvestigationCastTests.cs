using System;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Case;
using Concessionaire.Core.Content;
using Concessionaire.Core.Investigation;
using Xunit;

namespace Concessionaire.Core.Tests.Investigation;

public class InvestigationCastTests
{
    private static readonly CaseTemplate Template = CaseJson.DeserializeTemplate(
        File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "case_template.json")));

    [Fact]
    public void Every_suspect_and_witness_has_a_translated_name()
    {
        var keys = CsvTable.Parse(File.ReadAllText(RepoPaths.StringsCsv, Encoding.UTF8)).Skip(1).Select(r => r[0]).ToHashSet();
        var cast = Template.Agents.Concat(Template.StaticNpcs.Select(n => n.NpcId)).ToList();

        Assert.Equal(5, cast.Count);
        Assert.All(cast, id => Assert.Contains(InvestigationCast.NameKey(id), keys));
        Assert.Equal(cast.Count, cast.Select(InvestigationCast.NameKey).Distinct().Count());
    }

    [Fact]
    public void Names_follow_the_prologue_cast()
    {
        Assert.Equal("npc.agent_a.name", InvestigationCast.NameKey("gamal"));
        Assert.Equal("npc.agent_b.name", InvestigationCast.NameKey("samir"));
        Assert.Equal("npc.static_s1.name", InvestigationCast.NameKey("fouad"));
        Assert.Equal("npc.static_s2.name", InvestigationCast.NameKey("yassin"));
        Assert.Equal("npc.static_s3.name", InvestigationCast.NameKey("nawal"));
    }

    [Fact]
    public void An_unknown_cast_member_is_refused()
    {
        Assert.Throws<ArgumentException>(() => InvestigationCast.NameKey("metwally"));
    }

    [Fact]
    public void Every_cast_member_has_a_model_scene()
    {
        foreach (var id in Template.Agents.Concat(Template.StaticNpcs.Select(n => n.NpcId)))
        {
            Assert.True(File.Exists(GamePath(InvestigationCast.ModelScene(id))), $"{id}: {InvestigationCast.ModelScene(id)} is missing");
        }
    }

    [Fact]
    public void Every_puzzle_type_has_a_prop_from_the_kit()
    {
        foreach (var type in Enum.GetValues<PuzzleType>())
        {
            var scene = PuzzleProps.Scene(type);
            Assert.StartsWith("res://art/props/", scene, StringComparison.Ordinal);
            Assert.True(File.Exists(GamePath(scene)), $"{type}: {scene} is missing");
        }

        Assert.Equal(4, Enum.GetValues<PuzzleType>().Select(PuzzleProps.Scene).Distinct().Count());
    }

    private static string GamePath(string resPath) =>
        Path.Combine([RepoPaths.Root, "game", .. resPath["res://".Length..].Split('/')]);

    [Fact]
    public void Id_for_name_key_maps_the_five()
    {
        foreach (var id in InvestigationCast.Ids)
        {
            Assert.Equal(id, InvestigationCast.IdForNameKey(InvestigationCast.NameKey(id)));
        }

        Assert.Equal("gamal", InvestigationCast.IdForNameKey("npc.agent_a.name"));
        Assert.Null(InvestigationCast.IdForNameKey("npc.elegant_lady.name"));
        Assert.Null(InvestigationCast.IdForNameKey(string.Empty));
    }
}
