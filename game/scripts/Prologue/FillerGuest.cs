using System;
using System.Collections.Generic;
using Concessionaire.Core.Prologue;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// A background guest at the party: one of the three guest bodies (<c>res://art/characters/fillers/</c>), dressed by
/// <see cref="GuestWardrobe"/> (face, tarboush, moustache, gloves, pearls, capelet, colours) and alive on its spot. It
/// idles seated or standing from its own moment and now and then shifts, glances away or nods; it has no face rig and
/// says nothing with its mouth. Off screen or far away its animation sleeps. The root never moves.
/// </summary>
public partial class FillerGuest : Node3D
{
    /// <summary>Beyond this distance a guest's animation sleeps (as do the main characters' faces at 16 m).</summary>
    public const float SleepDistance = 22f;

    /// <summary>The neutral cloth patterns are light grey: tints are divided by this (linear) to land on their colour.</summary>
    private const float PatternLinear = 0.79f;

    private static readonly Dictionary<GuestBody, (string Scene, string Prefix)> Bodies = new()
    {
        [GuestBody.TallMan] = ("res://art/characters/fillers/filler_man_tall.tscn", "FillerTall"),
        [GuestBody.StoutMan] = ("res://art/characters/fillers/filler_man_stout.tscn", "FillerStout"),
        [GuestBody.Woman] = ("res://art/characters/fillers/filler_woman.tscn", "FillerWoman"),
    };

    private static readonly string[] StandingMoments = ["Idle_Stand_Shift", "Idle_Stand_LookAway", "Nod", "Talk_A"];
    private static readonly string[] SeatedMoments = ["Idle_Seated_Shift", "Idle_Seated_Adjust", "Nod_Seated"];

    // Shared between guests: one material per (source, colour).
    private static readonly Dictionary<(ulong, string), Material> Tinted = [];

    private readonly Random _random;
    private AnimationPlayer? _player;
    private VisibleOnScreenNotifier3D? _onScreen;
    private string _idle = "Idle_Stand";
    private double _nextMoment;
    private double _now;
    private double _check;

    public FillerGuest(string speakerId, bool seated, int seed)
    {
        SpeakerId = speakerId;
        Seated = seated;
        Seed = seed;
        Name = "Npc_" + speakerId.Replace(':', '_');
        _random = new Random(seed);
        Look = GuestWardrobe.For(seed, seated);
    }

    public FillerGuest()
        : this("filler:anon", seated: false, seed: 0)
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

    public int Seed { get; }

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
        if (!Seated)
        {
            root.Scale = Vector3.One * Look.Scale;
        }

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

        // A moment's variation over the idle. Hands-behind guests keep still: the moments are posed hands in front.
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
        for (var k = 0; k < GuestWardrobe.Faces; k++)
        {
            Show(skeleton, $"{prefix}_Skin{k}", k == look.Face);
            Show(skeleton, $"{prefix}_Lashes{k}", k == look.Face);
            Show(skeleton, $"{prefix}_Scalp{k}", k == look.Face);
            Show(skeleton, $"{prefix}_Moustache{k}_fouad", k == look.Face && look.Moustache);
        }

        Show(skeleton, $"{prefix}_Tarboush", look.Tarboush);
        Show(skeleton, $"{prefix}_HairShort", look.Tarboush);
        Show(skeleton, $"{prefix}_Hair", !look.Tarboush);
        Show(skeleton, $"{prefix}_Pearls", look.Pearls);
        Show(skeleton, $"{prefix}_Cape", look.Cape is not null);
        var gloves = look.Gloves is null ? null : ResourceLoader.Load<Material>($"res://art/characters/fillers/materials/{prefix.ToLowerInvariant()}_gloves.tres");
        foreach (var child in skeleton.GetChildren())
        {
            if (child is not MeshInstance3D mesh || !mesh.Visible)
            {
                continue;
            }

            // Strands, lashes and the scalp film shade nothing anyone would miss across a hall: no shadow to draw.
            var meshName = mesh.Name.ToString();
            if (meshName.Contains("_Hair", StringComparison.Ordinal) || meshName.Contains("_Lashes", StringComparison.Ordinal)
                || meshName.Contains("_Moustache", StringComparison.Ordinal) || meshName.Contains("_Scalp", StringComparison.Ordinal))
            {
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }

            for (var i = 0; i < mesh.GetSurfaceOverrideMaterialCount(); i++)
            {
                if (mesh.GetActiveMaterial(i) is not BaseMaterial3D source)
                {
                    continue;
                }

                var name = source.ResourceName;
                Material? dressed = name switch
                {
                    _ when name.EndsWith("_Hands_Skin", StringComparison.Ordinal) && gloves is not null =>
                        Tint(gloves, look.Gloves!, divide: false),
                    _ when name.EndsWith("_Skin", StringComparison.Ordinal) =>
                        Tint(source, Grey(look.SkinTone), divide: false),
                    _ when name.EndsWith("_Cape_Tint", StringComparison.Ordinal) && look.Cape is not null =>
                        Tint(source, look.Cape, divide: true),
                    _ when name.EndsWith("_Tint", StringComparison.Ordinal) => Tint(source, look.Cloth, divide: true),
                    _ when name.EndsWith("_Shoes", StringComparison.Ordinal) && look.Body == GuestBody.Woman =>
                        Tint(source, look.Cloth, divide: false),
                    _ when name.EndsWith("_Hair", StringComparison.Ordinal) || name.EndsWith("_HairCap", StringComparison.Ordinal) =>
                        look.Hair == "FFFFFF" ? null : Tint(source, look.Hair, divide: false, matte: name.EndsWith("_Hair", StringComparison.Ordinal)),
                    _ => null,
                };
                if (dressed is not null)
                {
                    mesh.SetSurfaceOverrideMaterial(i, dressed);
                }
            }
        }
    }

    private static void Show(Node3D skeleton, string name, bool visible)
    {
        if (skeleton.GetNodeOrNull<Node3D>(name) is { } node)
        {
            node.Visible = visible;
        }
    }

    /// <summary>A skin tone multiplier as a colour, a touch warmer as it darkens.</summary>
    private static string Grey(float k)
    {
        var r = (int)Math.Round(Math.Clamp(k, 0, 1) * 255);
        var g = (int)Math.Round(Math.Clamp(k * 0.985f, 0, 1) * 255);
        var b = (int)Math.Round(Math.Clamp(k * 0.97f, 0, 1) * 255);
        return $"{r:X2}{g:X2}{b:X2}";
    }

    /// <summary>
    /// A copy of <paramref name="source"/> coloured <paramref name="hex"/>: multiplied over its texture (or its flat
    /// colour), or (divide) so that the light grey cloth pattern lands on the colour itself; matte softens its sheen.
    /// </summary>
    private static Material Tint(Material source, string hex, bool divide, bool matte = false)
    {
        var key = (source.GetInstanceId(), hex + (divide ? "/d" : "/m"));
        if (Tinted.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var copy = (BaseMaterial3D)source.Duplicate();
        var colour = Color.FromHtml(hex);
        if (divide)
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
}
