using System;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// One of the five people in the house, on their spot: the character model for the persona id
/// (<see cref="InvestigationCast.ModelScene"/>), idling standing or seated, facing the way the
/// spot faces. If the model does not load, a <see cref="StandInNpc"/> takes its place.
/// <para>
/// Their name rides over their head on a crimson brush tag, as a speaker's name does in the
/// subtitles. The tag lives on the HUD (<see cref="Tag"/>, for the scene to add): it follows the
/// head on screen, fades out with distance, and hides when a wall stands between.
/// </para>
/// </summary>
public partial class CaseNpc : Interactable
{
    private const float TagFull = 7.5f;
    private const float TagGone = 12f;
    private const float StandingHead = 1.92f;
    private const float SeatedHead = 1.42f;

    private readonly string _name;
    private float _tagAlpha;
    private bool _visibleLastCheck;
    private int _checkFrame;

    /// <param name="npcId">The persona id (gamal, samir, nawal, fouad, yassin).</param>
    /// <param name="name">The name on the tag: a translation key, or text already in the player's language.</param>
    /// <param name="seated">Seated on the spot (a chair's seat height) rather than standing.</param>
    /// <param name="isAgent">Whether they are one of the two suspects the model plays.</param>
    public CaseNpc(string npcId, string name, bool seated, bool isAgent)
    {
        NpcId = npcId;
        _name = name;
        Seated = seated;
        IsAgent = isAgent;
        Name = "Npc_" + npcId;
    }

    public CaseNpc()
        : this("nawal", "npc.static_s3.name", seated: false, isAgent: false)
    {
    }

    public string NpcId { get; }

    /// <summary>The name on the tag: a translation key, or text already in the player's language.</summary>
    public string DisplayName => _name;

    public bool Seated { get; }

    public bool IsAgent { get; }

    public override string VerbKey => "ui.interact.talk";

    /// <summary>The name tag, for the scene to put on its HUD.</summary>
    public BrushTag Tag { get; private set; } = null!;

    /// <summary>The body the ray and the walker meet.</summary>
    public StaticBody3D Body { get; private set; } = null!;

    /// <summary>Where the name tag hangs, in the world.</summary>
    public Vector3 TagAnchor => GlobalPosition + (Vector3.Up * (Seated ? SeatedHead : StandingHead));

    public override void _Ready()
    {
        AddChild(LoadModel());
        var height = Seated ? 1.3f : 1.8f;
        var bounds = new Aabb(new Vector3(-0.28f, 0, -0.28f), new Vector3(0.56f, height, 0.56f));

        // The person blocks the walker as well as the ray.
        Body = AddReach(bounds, 0.04f, WorldLayer);
        Tag = new BrushTag(_name, "Tag", 0.8f)
        {
            Name = "NameTag_" + NpcId,
            Modulate = new Color(1, 1, 1, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            HugsText = true,
        };

        // A free-floating Control never shrinks on its own: it would keep the width of the untranslated
        // key (or of a longer name in another language), and the tail would run far past the name.
        Tag.MinimumSizeChanged += FitTag;
        Tag.TreeEntered += () => Callable.From(FitTag).CallDeferred();
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(Tag))
        {
            Tag.QueueFree();
        }
    }

    public override void _Process(double delta)
    {
        if (!IsInstanceValid(Tag) || !Tag.IsInsideTree() || GetViewport().GetCamera3D() is not { } camera)
        {
            return;
        }

        var anchor = TagAnchor;
        var distance = camera.GlobalPosition.DistanceTo(anchor);
        var inFront = !camera.IsPositionBehind(anchor);
        var target = inFront && IsUnobstructed(camera, anchor)
            ? 1f - Mathf.Clamp((distance - TagFull) / (TagGone - TagFull), 0f, 1f)
            : 0f;
        _tagAlpha = Mathf.MoveToward(_tagAlpha, target, (float)delta * 3f);
        Tag.Modulate = new Color(1, 1, 1, _tagAlpha);
        Tag.Visible = _tagAlpha > 0.01f && inFront;
        if (!Tag.Visible)
        {
            return;
        }

        // The name itself (not the brush's dry tail) centred over the head, the tag's foot on the anchor.
        var screen = camera.UnprojectPosition(anchor);
        var text = Tag.GetNodeOrNull<Control>("Text");
        var centre = text is null ? Tag.Size.X / 2f : text.Position.X + (text.Size.X / 2f);
        Tag.Position = (screen - new Vector2(centre, Tag.Size.Y)).Round();
    }

    /// <summary>Shrinks the tag to its content: the name, its lead-in and the brush's tail.</summary>
    private void FitTag()
    {
        if (IsInstanceValid(Tag))
        {
            Tag.Size = Tag.GetCombinedMinimumSize();
        }
    }

    private Node3D LoadModel()
    {
        try
        {
            if (ResourceLoader.Load<PackedScene>(InvestigationCast.ModelScene(NpcId)) is { } scene)
            {
                var model = scene.Instantiate<Node3D>();
                model.Name = "Character";
                Idle(model);
                return model;
            }
        }
        catch (ArgumentException exception)
        {
            GD.PushWarning($"[investigation] {NpcId}: {exception.Message}");
        }

        GD.PushWarning($"[investigation] {NpcId}: the character model did not load; using a stand-in.");
        var prefix = IsAgent ? SpeakerIds.AgentPrefix : SpeakerIds.StaticPrefix;
        return new StandInNpc(prefix + NpcId, Seated);
    }

    /// <summary>Plays the rig's idle (seated if it has one and they sit), each from its own moment so no two breathe together.</summary>
    private void Idle(Node3D model)
    {
        if (model.GetNodeOrNull<AnimationPlayer>("Model/AnimationPlayer") is not { } player)
        {
            return;
        }

        var clip = Seated && player.HasAnimation("Idle_Seated") ? "Idle_Seated" : "Idle_Stand";
        if (!player.HasAnimation(clip))
        {
            return;
        }

        player.Autoplay = clip;
        var length = player.GetAnimation(clip).Length;
        var seed = 0;
        foreach (var ch in NpcId)
        {
            seed = (seed * 31) + ch;
        }

        var offset = (Math.Abs(seed) % 1000) / 1000.0 * length;
        Callable.From(() =>
        {
            player.Play(clip);
            player.Seek(offset, update: true);
        }).CallDeferred();
    }

    /// <summary>Whether the camera sees the head, checked every few frames: walls and furniture hide the tag.</summary>
    private bool IsUnobstructed(Camera3D camera, Vector3 anchor)
    {
        if (++_checkFrame % 4 != 0)
        {
            return _visibleLastCheck;
        }

        var query = PhysicsRayQueryParameters3D.Create(camera.GlobalPosition, anchor + (Vector3.Down * 0.25f), WorldLayer);
        var exclude = Bodies(this);
        if (camera.GetParent()?.GetParent() is CollisionObject3D walker)
        {
            exclude.Add(walker.GetRid());
        }

        query.Exclude = exclude;

        _visibleLastCheck = GetWorld3D().DirectSpaceState.IntersectRay(query).Count == 0;
        return _visibleLastCheck;
    }
}
