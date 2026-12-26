using System;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

/// <summary>The files a Campaign case is played on: the shipped ones load, and one bad file stops them all, by name.</summary>
public sealed class CampaignContentTests
{
    private const string Gamal = CampaignContent.AgentsFolder + "gamal.json";
    private const string Samir = CampaignContent.AgentsFolder + "samir.json";
    private const string Nawal = "res://content/investigation/npcs/nawal.json";
    private const string Fouad = "res://content/investigation/npcs/fouad.json";

    /// <summary>The game's own files, read as the game reads them.</summary>
    internal static CampaignContent Shipped { get; } = CampaignContent.Load(Read);

    [Fact]
    public void The_shipped_files_hold_everyone()
    {
        Assert.Equal(["gamal", "samir"], Shipped.Profiles.Keys.Order());
        Assert.Equal(["fouad", "nawal", "yassin"], Shipped.Testimony.Keys.Order());
        Assert.Equal("Metwally's house, Zamalek", Shipped.Setting.LocationName);
    }

    public static TheoryData<string, string> Bad()
    {
        var data = new TheoryData<string, string>();
        foreach (var path in new[] { CampaignContent.TemplatePath, CampaignContent.SettingPath, Gamal, Samir, Nawal, Fouad })
        {
            foreach (var text in new[] { "", "null", "[]", "{}", "{ \"id\":" })
            {
                data.Add(path, text);
            }
        }

        data.Add(CampaignContent.SettingPath, """{"brief": "[PLACEHOLDER setting brief]", "locationName": "n", "locationDescription": "d"}""");
        data.Add(Gamal, Read(Samir));
        data.Add(Nawal, Read(Fouad));
        return data;
    }

    [Theory]
    [MemberData(nameof(Bad))]
    public void One_bad_file_stops_them_all_and_is_named(string path, string text)
    {
        var error = Assert.Throws<FormatException>(() => CampaignContent.Load(p => p == path ? text : Read(p)));

        Assert.StartsWith(path + ": ", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CampaignContent.TemplatePath)]
    [InlineData(CampaignContent.SettingPath)]
    [InlineData(Samir)]
    [InlineData(Nawal)]
    public void A_missing_file_stops_them_all(string path) =>
        Assert.Throws<FileNotFoundException>(() => CampaignContent.Load(p => p == path ? throw new FileNotFoundException(path) : Read(p)));

    private static string Read(string path) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, "game", path["res://".Length..]), Encoding.UTF8);
}
