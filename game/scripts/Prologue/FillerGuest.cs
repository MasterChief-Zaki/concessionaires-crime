using System;
using System.Collections.Generic;
using Concessionaire.Core.Prologue;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// A background guest at the party: one of the three guest bodies (<c>res://art/characters/fillers/</c>), dressed by
/// <see cref="GuestWardrobe"/> and alive on its spot. Each body carries every cut, hat, moustache and accessory it can
/// wear; this shows the guest's, blends two of its faces, puts on its skin, hair colour and clothes, and scales its
/// build. It idles seated or standing from its own moment and now and then shifts, glances away or nods; it has no
/// face rig and says nothing with its mouth. Off screen or far away its animation sleeps. The root never moves.
/// </summary>
public partial class FillerGuest : Node3D
{
    /// <summary>Beyond this distance a guest's animation sleeps (as do the main characters' faces at 16 m).</summary>
    public const float SleepDistance = 22f;

    private const string Materials = "res://art/characters/fillers/materials/";

    /// <summary>The neutral cloth patterns are light grey: tints are divided by this (linear) to land on their colour.</summary>
    private const float PatternLinear = 0.79f;

    private static readonly Dictionary<GuestBody, (string Scene, string Prefix)> Bodies = new()
    {
        [GuestBody.TallMan] = ("res://art/characters/fillers/filler_man_tall.tscn", "FillerTall"),
        [GuestBody.StoutMan] = ("res://art/characters/fillers/filler_man_stout.tscn", "FillerStout"),
        [GuestBody.Woman] = ("res://art/characters/fillers/filler_woman.tscn", "FillerWoman"),
    };

    /// <summary>The colour of the film painted under each hair atlas (where the borrowed skin's own hairline shows).</summary>
    private static readonly Dictionary<string, string> ScalpColours = new()
    {
        ["black"] = "1A1512",
        ["dark"] = "2A211B",
        ["silver"] = "9E9A95",
    };

    private static readonly string[] StandingMoments = ["Idle_Stand_Shift", "Idle_Stand_LookAway", "Nod", "Talk_A"];
    private static readonly string[] SeatedMoments = ["Idle_Seated_Shift", "Idle_Seated_Adjust", "Nod_Seated"];

    // Shared between guests: one material per (source, colour). Let go with the last guest, or each party would leave
    // its cloth and skin textures in memory for good.
    private static readonly Dictionary<(ulong, string), Material> Tinted = [];
    private static int _present;

    private readonly Random _random;
    private AnimationPlayer? _player;
    private VisibleOnScreenNotifier3D? _onScreen;
    private string _idle = "Idle_Stand";
    private double _nextMoment;
    private double _now;
    private double _check;

    public FillerGuest(string speakerId, bool seated, GuestLook look)
    {
        ArgumentNullException.ThrowIfNull(speakerId);
        ArgumentNullException.ThrowIfNull(look);
        SpeakerId = speakerId;
        Seated = seated;
        Look = look;
        Name = "Npc_" + speakerId.Replace(':', '_');
        _random = new Random(GuestWardrobe.SeedOf(speakerId));
    }

    public FillerGuest()
        : this("filler:anon", seated: false, GuestWardrobe.ForGuest(0, seated: false))
    {
    }

    /// <summary>The guest bodies' scenes, so the loading screen can read them ahead of the hall.</summary>
    public static IEnumerable<string> ScenePaths
    {
        get
        {
            foreach (var (scene, _) in Bodies.Values)
            {
                yield return scene;
            }
        }
    }

    public string SpeakerId { get; }

    public bool Seated { get; }

    public GuestLook Look { get; }

    /// <summary>Whether the guest's body loaded (if not, a stand-in figure takes its place).</summary>
    public bool Loaded { get; private set; }

    /// <summary>
    /// The model for a named member of the party who is not one of the five, or null: the elegant lady and her
    /// confidante act their lines with a face, like the five.
    /// </summary>
    public static string? ModelFor(string speakerId) => speakerId switch
    {
        "scripted:elegant_lady" => "elegant_lady",
        "filler:g4_confidante" => "confidante",
        _ => null,
    };

    /// <summary>The models <see cref="ModelFor"/> names.</summary>
    public static IReadOnlyList<string> NamedModels { get; } = ["elegant_lady", "confidante"];

    public override void _EnterTree() => _present++;

    public override void _ExitTree()
    {
        if (--_present == 0)
        {
            Tinted.Clear();
        }
    }

    public override void _Ready()
    {
        var (path, prefix) = Bodies[Look.Body];
        if (!ResourceLoader.Exists(path) || ResourceLoader.Load<PackedScene>(path) is not { } scene)
        {
            GD.PushWarning($"[guest] no guest body at {path}: a stand-in takes its place.");
            AddChild(new StandInNpc(SpeakerId, Seated));
            return;
        }

        var root = scene.Instantiate<Node3D>();
        root.Name = "Guest";
        AddChild(root);

        // Build: broader or slighter across, taller or shorter (a seated guest keeps the chair's height and depth).
        root.Scale = Seated ? new Vector3(Look.Width, 1, 1) : new Vector3(Look.Width, Look.Height, (Look.Width + 1) / 2);

        var skeleton = root.GetNodeOrNull<Node3D>($"Model/{prefix}/Skeleton3D");
        if (skeleton is not null)
        {
            Dress(skeleton, prefix);
        }

        _player = root.GetNodeOrNull<AnimationPlayer>("Model/AnimationPlayer");
        if (_player is not null)
        {
            _idle = Seated ? "Idle_Seated" : Look.HandsBehind ? "Idle_Stand_B" : "Idle_Stand";
            _player.AnimationFinished += OnFinished;
            _player.Play(_idle);
            _player.Seek(_random.NextDouble() * _player.CurrentAnimationLength, update: true);
            _nextMoment = 4 + (_random.NextDouble() * 14);
        }

        _onScreen = new VisibleOnScreenNotifier3D
        {
            Name = "OnScreen",
            Aabb = new Aabb(new Vector3(-0.6f, 0, -0.6f), new Vector3(1.2f, Seated ? 1.5f : 2.0f, 1.2f)),
        };
        AddChild(_onScreen);
        Loaded = true;
    }

    public override void _Process(double delta)
    {
        if (_player is null)
        {
            return;
        }

        _now += delta;
        _check -= delta;
        if (_check <= 0)
        {
            // A few times a second is enough to wake or sleep.
            _check = 0.25;
            var camera = GetViewport().GetCamera3D();
            var near = camera is null || camera.GlobalPosition.DistanceTo(GlobalPosition) <= SleepDistance;
            _player.Active = near && (_onScreen is null || _onScreen.IsOnScreen());
        }

        // A moment's variation over the idle. Second-pose guests keep still: the moments are posed from the first.
        if (_player.Active && _now >= _nextMoment && !Look.HandsBehind && _player.CurrentAnimation == _idle)
        {
            var moments = Seated ? SeatedMoments : StandingMoments;
            var clip = moments[_random.Next(moments.Length)];
            if (_player.HasAnimation(clip))
            {
                _player.Play(clip, customBlend: 0.6);
            }

            _nextMoment = _now + 8 + (_random.NextDouble() * 16);
        }
    }

    /// <summary>Whether the body's part called <paramref name="part"/> (its node name without the body prefix) is worn.</summary>
    public static bool Wears(GuestLook look, string part)
    {
        ArgumentNullException.ThrowIfNull(look);
        ArgumentNullException.ThrowIfNull(part);
        var fitted = look.Headwear is GuestHeadwear.Tarboush or GuestHeadwear.Turban;
        return part switch
        {
            _ when part.StartsWith("Hair_", StringComparison.Ordinal) => part[5..] == look.Hair + (fitted ? "Trim" : string.Empty),
            _ when part.StartsWith("HairCap_", StringComparison.Ordinal) => part[8..] == look.Hair + (fitted ? "Trim" : string.Empty),
            _ when part.StartsWith("Scalp_", StringComparison.Ordinal) => part[6..] == look.Hair,
            _ when part.StartsWith("Hat_", StringComparison.Ordinal) => look.Headwear == GuestHeadwear.Hat && part[4..] == look.Hair,
            _ when part.StartsWith("Moustache_", StringComparison.Ordinal) => part[10..] == look.Moustache,
            "DoubleBreast" => look.DoubleBreasted,
            "JacketButtons" => !look.DoubleBreasted,
            "Tarboush" => look.Headwear == GuestHeadwear.Tarboush,
            "Turban" => look.Headwear == GuestHeadwear.Turban,
            "Spectacles" => look.Spectacles is not null,
            "Pearls" => look.Pearls,
            "Cape" => look.Wrap == GuestWrap.Capelet,
            "Bolero" => look.Wrap == GuestWrap.Bolero,
            "Stole" => look.Wrap == GuestWrap.Stole,
            "Bag" => look.Bag is not null,
            _ => true,
        };
    }

    private void OnFinished(StringName clip)
    {
        if (_player is not null && clip != (StringName)_idle)
        {
            _player.Play(_idle, customBlend: 0.7);
        }
    }

    private void Dress(Node3D skeleton, string prefix)
    {
        var look = Look;
        var lower = prefix.ToLowerInvariant();
        var skin = Load($"{Materials}{lower}_{look.Skin}_skin_t{look.Tone}.tres");
        var gloves = look.Gloves is null ? null : Load($"{Materials}{lower}_gloves.tres");
        var hair = Load($"{Materials}guest_{look.HairShade}_hair.tres");
        var cap = Load($"{Materials}guest_{look.HairShade}_haircap.tres");
        var film = look.HairTint is { } tint ? Darker(tint) : ScalpColours.GetValueOrDefault(look.HairShade, "2A211B");
        foreach (var child in skeleton.GetChildren())
        {
            if (child is not MeshInstance3D mesh)
            {
                continue;
            }

            var meshName = mesh.Name.ToString();
            var part = meshName.StartsWith(prefix + "_", StringComparison.Ordinal) ? meshName[(prefix.Length + 1)..] : meshName;
            mesh.Visible = Wears(look, part);
            if (!mesh.Visible)
            {
                continue;
            }

            // Strands, lashes, the scalp film and fine frames shade nothing anyone would miss across a hall.
            var strands = part.StartsWith("Hair", StringComparison.Ordinal) || part.StartsWith("Moustache", StringComparison.Ordinal);
            if (strands || part.StartsWith("Lashes", StringComparison.Ordinal) || part.StartsWith("Scalp", StringComparison.Ordinal)
                || part == "Spectacles")
            {
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }

            if (part is "Skin" or "Lashes" || part.StartsWith("Moustache_", StringComparison.Ordinal))
            {
                SetFace(mesh, look);
            }

            for (var i = 0; i < mesh.GetSurfaceOverrideMaterialCount(); i++)
            {
                var source = mesh.GetActiveMaterial(i) as BaseMaterial3D;
                var name = source?.ResourceName ?? string.Empty;
                Material? dressed = part switch
                {
                    "Skin" when name.EndsWith("_Hands_Skin", StringComparison.Ordinal) && gloves is not null =>
                        Tint(gloves, look.Gloves!, TintMode.Set),
                    "Skin" when skin is not null && name.EndsWith("_Skin", StringComparison.Ordinal) => skin,
                    _ when part.StartsWith("HairCap_", StringComparison.Ordinal) && cap is not null =>
                        Tint(cap, look.HairTint is { } t ? Darker(t) : "9A9A9A", TintMode.Multiply),
                    _ when strands && hair is not null => Hair(hair, look.HairTint, matte: true),
                    _ when part.StartsWith("Scalp_", StringComparison.Ordinal) && source is not null => Tint(source, film, TintMode.Set),
                    _ when source is null => null,
                    _ when name.EndsWith("_Turban_Tint", StringComparison.Ordinal) || name.EndsWith("_Hat_Tint", StringComparison.Ordinal) =>
                        look.HeadwearColour is null ? null : Tint(source, look.HeadwearColour, TintMode.Divide),
                    _ when name.EndsWith("_Cape_Tint", StringComparison.Ordinal) =>
                        look.Cape is null ? null : Tint(source, look.Cape, TintMode.Divide),
                    _ when name.EndsWith("_Tint", StringComparison.Ordinal) => Tint(source, look.Cloth, TintMode.Divide),
                    _ when name.EndsWith("_Frames", StringComparison.Ordinal) && look.Spectacles is not null =>
                        Tint(source, look.Spectacles, TintMode.Set),
                    _ when name.EndsWith("_Bag", StringComparison.Ordinal) && look.Bag is not null => Tint(source, look.Bag, TintMode.Set),
                    _ when name.EndsWith("_Shoes", StringComparison.Ordinal) && look.Body == GuestBody.Woman =>
                        Tint(source, look.Cloth, TintMode.Multiply),
                    _ => null,
                };
                if (dressed is not null)
                {
                    mesh.SetSurfaceOverrideMaterial(i, dressed);
                }
            }
        }
    }

    private static void SetFace(MeshInstance3D mesh, GuestLook look)
    {
        for (var k = 0; k < GuestWardrobe.Faces; k++)
        {
            var index = mesh.FindBlendShapeByName($"Face{k}");
            if (index >= 0)
            {
                mesh.SetBlendShapeValue(index, k == look.Face ? 1 - look.Blend : k == look.SecondFace ? look.Blend : 0);
            }
        }

        for (var k = 0; k < GuestWardrobe.Features.Count && k < look.Features.Count; k++)
        {
            var index = mesh.FindBlendShapeByName(GuestWardrobe.Features[k]);
            if (index >= 0)
            {
                mesh.SetBlendShapeValue(index, look.Features[k]);
            }
        }
    }

    private static BaseMaterial3D? Load(string path) =>
        ResourceLoader.Exists(path) ? ResourceLoader.Load<BaseMaterial3D>(path) : null;

    private static Material Hair(BaseMaterial3D atlas, string? tint, bool matte) =>
        tint is null ? atlas : Tint(atlas, tint, TintMode.Multiply, matte);

    /// <summary>The colour a tint lands on over the silver atlas, a shade darker (hair seen as a mass reads darker than a strand).</summary>
    private static string Darker(string hex)
    {
        var c = Color.FromHtml(hex) * 0.75f;
        return c.ToHtml(includeAlpha: false);
    }

    /// <summary>
    /// A copy of <paramref name="source"/> coloured <paramref name="hex"/>: set as its colour, multiplied over its
    /// texture, or (divide) so that the light grey cloth pattern lands on the colour itself; matte softens its sheen.
    /// </summary>
    private static Material Tint(BaseMaterial3D source, string hex, TintMode mode, bool matte = false)
    {
        var key = (source.GetInstanceId(), $"{hex}/{mode}/{matte}");
        if (Tinted.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var copy = (BaseMaterial3D)source.Duplicate();
        var colour = Color.FromHtml(hex);
        if (mode == TintMode.Divide)
        {
            var lin = colour.SrgbToLinear();
            colour = new Color(Math.Min(1, lin.R / PatternLinear), Math.Min(1, lin.G / PatternLinear), Math.Min(1, lin.B / PatternLinear)).LinearToSrgb();
        }

        copy.AlbedoColor = colour;
        if (matte)
        {
            // Dark-tinted strands caught the lamps in white streaks: a softer sheen.
            copy.Roughness = Math.Max(copy.Roughness, 0.62f);
        }

        Tinted[key] = copy;
        return copy;
    }

    private enum TintMode
    {
        Set,
        Multiply,
        Divide,
    }
}
