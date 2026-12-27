using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Levels.Annex;

/// <summary>The annex's plain materials, by the names in its model: a colour, and a picture the house already has.</summary>
public sealed class AnnexMaterials
{
    private const string Pictures = "res://art/rooms/textures/";

    private static readonly Dictionary<string, Look> Looks = new()
    {
        ["wall_band"] = new("efe8d9", 0.82f, "limewash_diff", 2f, 0.6f, Dado: true),
        ["front_band"] = new("ede6d6", 0.82f, "ablaq_diff", 3f, 0.12f, Dado: true),
        ["hall_wall"] = new("eee6d5", 0.82f, "ablaq_diff", 3f, 0.08f, Dado: true),
        ["wall_blue"] = new("c6d3d4", 0.82f, "limewash_diff", 2f, 0.6f, Dado: true),
        ["wall_rose"] = new("dfc6b6", 0.82f, "limewash_diff", 2f, 0.6f, Dado: true),
        ["stone_upper"] = new("e6decc", 0.7f, "limewash_diff", 2f, 0.6f, Dado: true),
        ["vault_blue"] = new("c6d3d4", 0.82f, "limewash_diff", 2f, 0.6f),
        ["wall_wash"] = new("eee9dc", 0.82f, "limewash_diff", 2f, 0.5f),
        ["yard_wall"] = new("ede6d6", 0.82f, "limewash_diff", 2f, 0.7f),
        ["front"] = new("ede6d6", 0.82f, "limewash_diff", 2f, 0.7f),
        ["ceiling"] = new("f2ecdf", 0.8f, "limewash_diff", 2f, 0.5f),
        ["hall_ceiling"] = new("f2ecdf", 0.8f, "limewash_diff", 2f, 0.5f),
        ["beam_paint"] = new("e6dfcd", 0.55f, "paint_worn_diff", 1f, 0.3f),
        ["floor"] = new("dcd8cc", 0.38f, "terrazzo_diff", 1.6f, 0.6f, Surface: "Terrazzo"),
        ["flags"] = new("d8cfbd", 0.75f, "stone_flag_diff", 2.4f, 0.85f, Surface: "Flag"),
        ["tile"] = new("f0f0ec", 0.25f, "tile_white_diff", 1.2f, 0.6f, Surface: "Tile"),
        ["skirting"] = new("b9bdb0", 0.45f, "terrazzo_diff", 1.6f, 0.4f),
        ["marble"] = new("e6e1d6", 0.35f, "marble_white_diff", 1.7f, 0.9f, Surface: "Marble"),
        ["slab"] = new("dfe2dc", 0.2f, "marble_white_diff", 1.7f, 0.9f),
        ["pool"] = new("22332c", 0.4f),
        ["paint_white"] = new("e9e4d6", 0.4f, "paint_worn_diff", 1f, 0.4f),
        ["paint_door"] = new("7f9787", 0.4f, "paint_worn_diff", 1f, 0.4f),
        ["deal"] = new("a98f69", 0.6f, "wood_scrubbed_diff", 1f, 0.8f),
        ["wood"] = new("9a7f5b", 0.55f, "wood_scrubbed_diff", 1f, 0.8f),
        ["M_Enamel"] = new("e8e5da", 0.28f),
        ["enamel"] = new("f1efe8", 0.2f),
        ["iron_w"] = new("e8e5da", 0.4f),
        ["iron_g"] = new("53665f", 0.45f),
        ["brass"] = new("b08d50", 0.32f, Metal: 0.55f),
        ["steel"] = new("c8cbc8", 0.3f, Metal: 0.55f),
        ["bakelite"] = new("2a1a14", 0.3f),
        ["dark"] = new("2a2622", 0.6f),
        ["globe"] = new("f4f0e4", 0.2f),
        ["sheet"] = new("efede6", 0.9f, Through: 0.3f),
        ["sheet_hung"] = new("efede6", 0.9f, Through: 0.45f),
        ["striped_cotton"] = new("c3cbcd", 0.9f, Through: 0.4f),
        ["M_Linen"] = new("efede6", 0.9f),
        ["M_Blanket"] = new("938878", 0.97f),
        ["blanket_fold"] = new("938878", 0.97f),
        ["M_Ticking"] = new("d9d3c3", 0.9f),
        ["towel"] = new("e4e0d4", 0.95f),
        ["screen_cloth"] = new("e6e3d8", 0.9f, Through: 0.3f),
        ["paper"] = new("e4dcc6", 0.85f),
        ["print"] = new("dcd0b4", 0.85f),
        ["draughts"] = new("9a8460", 0.5f),
        ["wicker"] = new("a98a5a", 0.8f),
        ["earth"] = new("6e5c45", 0.95f),
        ["bark"] = new("6b5a48", 0.9f),
        ["M_Bark"] = new("6b5a48", 0.9f),
        ["leaf"] = new("4a6a35", 0.5f, Through: 0.4f),
        ["M_Leaf"] = new("2f4a2a", 0.35f, Through: 0.2f),
        ["fruit"] = new("d9822b", 0.5f),
        ["M_Brass"] = new("b08d50", 0.32f, Metal: 0.55f),
        ["M_Bakelite"] = new("1c1512", 0.25f),
        ["M_Cord"] = new("3a2a20", 0.9f),
        ["M_PhoneDial"] = new("e4dcc6", 0.5f),
        ["M_PhoneWheel"] = new("c8cbc8", 0.3f, Metal: 0.55f),
        ["M_Soil"] = new("4a3a2c", 0.95f),
        ["M_Sheath"] = new("8a4a34", 0.6f),
        ["M_Stone"] = new("c9bda6", 0.8f),
        ["M_StoneCarved"] = new("c9bda6", 0.8f),
    };

    /// <summary>The spines on the shelves, in turn.</summary>
    private static readonly string[] Spines = ["6b2f2a", "38513f", "4b4538", "7a6238", "2f3f52"];

    private readonly Dictionary<(string Name, bool Mapped), Material> _made = [];
    private readonly Shader _surface = GD.Load<Shader>("res://levels/annex/shaders/annex_surface.gdshader");
    private readonly Shader _water = GD.Load<Shader>("res://levels/annex/shaders/annex_water.gdshader");
    private readonly Texture2D _light = GD.Load<Texture2D>("res://art/annex/annex_light.exr");
    private readonly NoiseTexture2D _ripples = new()
    {
        Width = 256,
        Height = 256,
        Seamless = true,
        AsNormalMap = true,
        BumpStrength = 6f,
        GenerateMipmaps = true,
        Noise = new FastNoiseLite { Frequency = 0.02f, FractalOctaves = 3 },
    };

    /// <summary>The material for a surface called <paramref name="source"/>; <paramref name="mapped"/>: lit from the light map.</summary>
    public Material For(string source, bool mapped)
    {
        var name = source.Split('.')[0];
        if (!_made.TryGetValue((name, mapped), out var material))
        {
            material = (Material?)Glass(name) ?? Water(name) ?? Surface(name, mapped);
            _made[(name, mapped)] = material;
        }

        return material;
    }

    private static StandardMaterial3D? Glass(string name) => name switch
    {
        "glass" or "tumbler" => Pane("dfe9e6", 0.10f),
        "glass_blue" => Pane("9fbbd8", 0.42f),
        "glass_frost" => Glow("e6e8df", 0.5f),
        "glass_old" => Glow("fff3da", 2.2f),
        _ => null,
    };

    private static StandardMaterial3D Pane(string colour, float alpha) => new()
    {
        AlbedoColor = new Color(colour) with { A = alpha },
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        Roughness = 0.04f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    private static StandardMaterial3D Glow(string colour, float energy) => new()
    {
        AlbedoColor = Colors.Black,
        Roughness = 0.5f,
        EmissionEnabled = true,
        Emission = new Color(colour),
        EmissionEnergyMultiplier = energy,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    private ShaderMaterial? Water(string name)
    {
        if (!name.StartsWith("water", System.StringComparison.Ordinal))
        {
            return null;
        }

        var sheet = name == "water_sheet";
        var made = new ShaderMaterial { Shader = _water };
        made.SetShaderParameter("ripples", _ripples);
        made.SetShaderParameter("tint", new Color(sheet ? "eaf1ee" : "86b5aa"));
        made.SetShaderParameter("depth_alpha", sheet ? 0.22f : 0.4f);
        made.SetShaderParameter("sky", sheet ? 0.25f : 1f);
        made.SetShaderParameter("metres", sheet ? 0.35f : 1.1f);
        made.SetShaderParameter("strength", sheet ? 0.35f : 0.3f);
        made.SetShaderParameter("drift", sheet ? new Vector2(0.02f, -0.9f) : new Vector2(0.02f, 0.03f));
        return made;
    }

    private ShaderMaterial Surface(string name, bool mapped)
    {
        if (!Looks.TryGetValue(name, out var look))
        {
            look = new Look(name.StartsWith("book", System.StringComparison.Ordinal) ? Spines[name[^1] % Spines.Length] : "c8c4b8", 0.8f);
        }

        var made = new ShaderMaterial { Shader = _surface, ResourceName = "M_" + (look.Surface ?? name) };
        made.SetShaderParameter("tint", new Color(look.Colour));
        made.SetShaderParameter("gloss_roughness", look.Roughness);
        made.SetShaderParameter("metal", look.Metal);
        made.SetShaderParameter("through", look.Through);
        made.SetShaderParameter("dado", look.Dado);
        made.SetShaderParameter("mapped", mapped);
        if (mapped)
        {
            made.SetShaderParameter("light_map", _light);
        }

        if (look.Picture is { } picture)
        {
            made.SetShaderParameter("picture", GD.Load<Texture2D>($"{Pictures}{picture}.jpg"));
            made.SetShaderParameter("metres", look.Metres);
            made.SetShaderParameter("strength", look.Strength);
        }

        return made;
    }

    /// <summary>One material. <c>Surface</c> is the name the footsteps know a floor by.</summary>
    private sealed record Look(
        string Colour,
        float Roughness,
        string? Picture = null,
        float Metres = 1f,
        float Strength = 0f,
        float Metal = 0f,
        float Through = 0f,
        bool Dado = false,
        string? Surface = null);
}
