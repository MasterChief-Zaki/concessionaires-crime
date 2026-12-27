using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Xunit;

namespace Concessionaire.Core.Tests;

/// <summary>
/// A texture imported lossless takes four bytes a pixel on the graphics card, four to eight times what a compressed one
/// takes, and nothing on the screen shows it: the game only grows, until it no longer fits the player's machine. So
/// everything seen in the 3D world is compressed for the card, and only the interface and the papers held up to be
/// read are kept exactly as painted.
/// </summary>
public sealed partial class TextureImportTests
{
    /// <summary>Papers the inspection view holds up to be read, a few centimetres from the eye.</summary>
    private static readonly HashSet<string> ReadUpClose = new(StringComparer.Ordinal)
    {
        "art/props/ev_blotter_sheet/ev_blotter_sheet_story_blotter_diff.jpg",
        "art/props/ev_cigarette_case/ev_cigarette_case_story_ticket_diff.jpg",
        "art/props/ev_moneylender_letter/ev_moneylender_letter_story_letter_diff.jpg",
        "art/props/ev_phone_message/ev_phone_message_story_slip_diff.jpg",
        "art/props/ev_private_ledger/ev_private_ledger_story_private_diff.jpg",
        "art/props/ev_salver_note/ev_salver_note_story_cheque_diff.jpg",
        "art/props/ev_salver_note/ev_salver_note_story_note_diff.jpg",
        "art/props/ev_salver_note/ev_salver_note_story_note_out_diff.jpg",
        "art/props/ev_tura_report/ev_tura_report_story_receipt_diff.jpg",
        "art/props/ev_tura_report/ev_tura_report_story_report_diff.jpg",
        "art/props/fumigation_register/fumigation_register_story_register_diff.jpg",
    };

    /// <summary>Normal maps whose shader reads all three channels itself: the two-channel format would drop the third.</summary>
    private static readonly HashSet<string> ThreeChannelNormals = new(StringComparer.Ordinal)
    {
        "art/exterior/textures/grounds_hedge_nor.jpg",
        "art/exterior/textures/grounds_leaves_nor.jpg",
    };

    /// <summary>
    /// The grain of the skin, finer than a pixel in most views: smaller copies of it would average it away. And the
    /// annex's baked light, whose shader reads it at full size only: in smaller copies the light of one wall would run
    /// into the next, and they would take a third more memory for nothing.
    /// </summary>
    private static readonly HashSet<string> WithoutMipmaps = new(StringComparer.Ordinal)
    {
        "art/annex/annex_light.exr",
        "art/characters/common/skin_detail_alb.png",
        "art/characters/common/skin_detail_nor.png",
    };

    private static string Game { get; } = Path.Combine(RepoPaths.Root, "game");

    [Fact]
    public void TexturesOfTheWorldAreCompressedForTheGraphicsCard()
    {
        var textures = 0;
        var faults = new List<string>();
        foreach (var (path, settings) in Imports("*.import"))
        {
            if (Setting(settings, "importer") != "\"texture\"")
            {
                continue;
            }

            textures++;
            if (Fault(path, settings) is { } fault)
            {
                faults.Add($"{path}: {fault}");
            }
        }

        Assert.True(textures > 400, $"Only {textures} textures were found; the scan is looking in the wrong place.");
        Assert.True(faults.Count == 0, "Textures with the wrong import settings (set them in the editor's Import dock, or in the script that writes the .import file):\n" + string.Join('\n', faults));
    }

    [Fact]
    public void ModelsKeepNoPicturesOfTheirOwn()
    {
        // 0 leaves the model's pictures out, 1 takes them out into files the test above sees; 2 and 3 keep them inside.
        var inside = Imports("*.glb.import")
            .Where(i => Setting(i.Settings, "gltf/embedded_image_handling") is not ("0" or "1"))
            .Select(i => i.Path);

        Assert.Empty(inside);
    }

    [Fact]
    public void EveryPictureOfTheHouseIsStoredOnce()
    {
        var copies = new[] { "props", "rooms", "exterior" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Game, "art", folder), "*.*", SearchOption.AllDirectories))
            .Where(file => Path.GetExtension(file) is ".jpg" or ".png" or ".webp")
            .GroupBy(file => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))))
            .Where(group => group.Count() > 1)
            .Select(group => string.Join(", ", group.Select(file => Path.GetRelativePath(Game, file).Replace('\\', '/'))))
            .ToList();

        Assert.True(copies.Count == 0, "Pictures stored more than once, each copy taking memory of its own (python art/source/props/share_textures.py shares the props'):\n" + string.Join('\n', copies));
    }

    [Fact]
    public void ANewTextureComesInCompressed()
    {
        var project = File.ReadAllText(Path.Combine(Game, "project.godot"));
        var defaults = ImporterDefaults().Match(project).Groups["body"].Value;

        Assert.Contains("\"compress/mode\": 2", defaults, StringComparison.Ordinal);
        Assert.Contains("\"compress/high_quality\": true", defaults, StringComparison.Ordinal);
        Assert.Contains("\"mipmaps/generate\": true", defaults, StringComparison.Ordinal);
    }

    [Fact]
    public void TheVillasReflectionProbesFitTheirAtlas()
    {
        var project = File.ReadAllText(Path.Combine(Game, "project.godot"));
        var slots = int.Parse(Setting(project, "reflections/reflection_atlas/reflection_count") ?? "0", System.Globalization.CultureInfo.InvariantCulture);
        var probes = Directory.EnumerateFiles(Path.Combine(Game, "levels", "villa", "rooms"), "*.tscn")
            .Sum(room => ReflectionProbe().Count(File.ReadAllText(room)));

        Assert.True(probes > 0, "No reflection probes were found; the scan is looking in the wrong place.");
        Assert.True(probes <= slots, $"The rooms hold {probes} reflection probes and the atlas {slots}: rooms past the last slot lose their reflections. Raise reflection_count in project.godot (6 MB of video memory a slot).");
    }

    [Theory]
    [InlineData("art/props/a/a_diff.jpg", 2, true, 2, true, null)]
    [InlineData("art/props/a/a_rough.png", 2, false, 2, true, null)]
    [InlineData("art/props/a/a_nor.jpg", 2, false, 1, true, null)]
    [InlineData("art/props/a/a_nor.jpg", 2, true, 2, true, null)]
    [InlineData("ui/textures/brush.png", 0, false, 0, false, null)]
    [InlineData("art/props/a/a_diff.jpg", 0, false, 2, true, "is not compressed for the graphics card (compress/mode=2)")]
    [InlineData("art/props/a/a_diff.jpg", 2, true, 2, false, "has no mipmaps (mipmaps/generate=true)")]
    [InlineData("art/props/a/a_nor.jpg", 2, false, 0, true, "is a normal map in blocks (compress/normal_map=1, or compress/high_quality=true)")]
    [InlineData("ui/textures/brush.png", 2, true, 0, false, "is part of the interface and must stay as painted (compress/mode=0)")]
    public void AWrongSettingIsFound(string path, int mode, bool highQuality, int normalMap, bool mipmaps, string? fault)
    {
        var settings = $"[params]\n\ncompress/mode={mode}\ncompress/high_quality={(highQuality ? "true" : "false")}\ncompress/normal_map={normalMap}\nmipmaps/generate={(mipmaps ? "true" : "false")}\n";

        Assert.Equal(fault, Fault(path, settings));
    }

    /// <summary>What is wrong with a texture's import settings, or null.</summary>
    private static string? Fault(string path, string settings)
    {
        var compressed = Setting(settings, "compress/mode") == "2";
        if (path.StartsWith("ui/", StringComparison.Ordinal))
        {
            return Setting(settings, "compress/mode") == "0" ? null : "is part of the interface and must stay as painted (compress/mode=0)";
        }

        if (!compressed && !ReadUpClose.Contains(path))
        {
            return "is not compressed for the graphics card (compress/mode=2)";
        }

        if (Setting(settings, "mipmaps/generate") != "true" && !WithoutMipmaps.Contains(path))
        {
            return "has no mipmaps (mipmaps/generate=true)";
        }

        return NormalMap().IsMatch(path)
            && !ThreeChannelNormals.Contains(path)
            && Setting(settings, "compress/normal_map") != "1"
            && Setting(settings, "compress/high_quality") != "true"
            ? "is a normal map in blocks (compress/normal_map=1, or compress/high_quality=true)"
            : null;
    }

    private static string? Setting(string text, string key)
    {
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith(key + "=", StringComparison.Ordinal))
            {
                return line[(key.Length + 1)..].Trim();
            }
        }

        return null;
    }

    private static IEnumerable<(string Path, string Settings)> Imports(string pattern) =>
        Directory.EnumerateFiles(Game, pattern, SearchOption.AllDirectories)
            .Select(file => (Path: Path.GetRelativePath(Game, file).Replace('\\', '/')[..^".import".Length], File: file))
            .Where(i => !i.Path.StartsWith(".godot/", StringComparison.Ordinal))
            .Select(i => (i.Path, File.ReadAllText(i.File)));

    [GeneratedRegex(@"\[importer_defaults\]\s+texture=\{(?<body>[^}]*)\}")]
    private static partial Regex ImporterDefaults();

    [GeneratedRegex("type=\"ReflectionProbe\"")]
    private static partial Regex ReflectionProbe();

    [GeneratedRegex(@"_nor(_[a-z0-9_]+)?\.[a-z]+$")]
    private static partial Regex NormalMap();
}
