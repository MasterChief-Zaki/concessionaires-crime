using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Prologue;
using Concessionaire.Game.Core;
using Concessionaire.Game.Player;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// The Chapter 1 prologue: Nadia waits tables at the Sabri reception, overhears every
/// conversation group, and goes up the stair when it opens.
/// <list type="bullet">
/// <item>Loads the level (the villa's grand hall when present, else the greybox), the content
/// and the <see cref="PrologueDirector"/>, which runs on a clock advanced every frame.</item>
/// <item>Places Nadia on <c>PlayerStart_prologue</c> and stand-in NPCs on the seat, stand and
/// filler markers.</item>
/// <item>Reports her entering and leaving each <c>OverhearZone_*</c> Area3D to the director.</item>
/// <item>Shows subtitles, the progress card and the stair line; opens
/// <c>PrologueStairGate</c> when everything is heard; reaching <c>PrologueExit</c> on the
/// landing shows the end card.</item>
/// </list>
/// </summary>
public partial class PrologueScene : Node3D
{
    /// <summary>SWAP POINT: the villa branch's grand hall. When it exists it replaces the greybox.</summary>
    public const string VillaHallScene = "res://levels/villa/rooms/grand_hall.tscn";

    public const string ContentPath = "res://content/prologue/prologue.json";

    private const float DefaultZoneRadius = 2.4f;

    private readonly ManualClock _clock = new();
    private readonly Dictionary<string, (Vector3 Centre, float Radius)> _zones = new(StringComparer.Ordinal);
    private Node3D _level = null!;
    private CanvasLayer _hud = null!;
    private ProgressCard _progress = null!;
    private SubtitleLayer _subtitles = null!;
    private bool _finished;

    public static PrologueScene? Current { get; private set; }

    public PrologueDirector Director { get; private set; } = null!;

    public NadiaController Player { get; private set; } = null!;

    /// <summary>Raised when the end card is up.</summary>
    public event Action? Finished;

    public double Now => _clock.Now;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this)
        {
            Current = null;
        }
    }

    public override void _Ready()
    {
        _level = LoadLevel();
        AddChild(_level);

        var content = LoadContent();
        var text = new GodotLineText();
        var gate = FindIn<StaticBody3D>("PrologueStairGate");
        if (gate is null)
        {
            GD.PushError("The level has no PrologueStairGate; the stair is not blocked.");
        }

        Director = new PrologueDirector(
            content,
            _clock,
            text,
            gate is null ? new MissingGate() : new StairGate(gate),
            new ScriptedAgentChatter(content.AgentChatter, text))
        {
            Locale = SettingsService.Instance.CurrentLocale.Code,
        };

        SpawnPlayer();
        SpawnNpcs(content);
        BindZones();
        BindExit();
        BuildHud(content);

        Director.GroupComplete += _ => _progress.SetProgress(Director.CompletedGroups, Director.GroupCount);
        Director.AllComplete += OnAllComplete;
    }

    public override void _Process(double delta)
    {
        Director.Locale = SettingsService.Instance.CurrentLocale.Code;
        _clock.Advance(delta);
        Director.Update();
    }

    /// <summary>Where a group's hearing zone is, and how far it reaches.</summary>
    public (Vector3 Centre, float Radius) Zone(string groupId)
    {
        var zoneId = Director.Content.Groups.First(g => g.Id == groupId).ZoneId;
        return _zones.TryGetValue(zoneId, out var zone) ? zone : (Vector3.Zero, DefaultZoneRadius);
    }

    public T? FindIn<T>(string name)
        where T : Node => _level.FindChild(name, recursive: true, owned: false) as T;

    private static Node3D LoadLevel()
    {
        if (ResourceLoader.Exists(VillaHallScene))
        {
            return GD.Load<PackedScene>(VillaHallScene).Instantiate<Node3D>();
        }

        return new GreyboxHall { Name = "GreyboxHall" };
    }

    private static PrologueContent LoadContent()
    {
        using var file = FileAccess.Open(ContentPath, FileAccess.ModeFlags.Read)
            ?? throw new InvalidOperationException($"Could not open {ContentPath}: {FileAccess.GetOpenError()}");
        return PrologueContentParser.Parse(file.GetAsText());
    }

    private void SpawnPlayer()
    {
        Player = new NadiaController { Name = "Nadia" };
        AddChild(Player);
        var start = FindIn<Node3D>("PlayerStart_prologue");
        if (start is null)
        {
            GD.PushError("The level has no PlayerStart_prologue marker.");
            return;
        }

        // Keep only her heading: she stands upright whatever the marker's tilt.
        var forward = -start.GlobalBasis.Z;
        Player.GlobalPosition = start.GlobalPosition + new Vector3(0, 0.05f, 0);
        Player.Rotation = new Vector3(0, Mathf.Atan2(-forward.X, -forward.Z), 0);
    }

    private void SpawnNpcs(PrologueContent content)
    {
        var npcs = new Node3D { Name = "Npcs" };
        AddChild(npcs);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in content.Groups)
        {
            foreach (var (speaker, markerName) in group.Seats)
            {
                if (FindIn<Node3D>(markerName) is { } marker && used.Add(markerName))
                {
                    Place(npcs, new StandInNpc(speaker, markerName.StartsWith("NpcSeat_", StringComparison.Ordinal)), marker);
                }
                else
                {
                    GD.PushWarning($"No free marker '{markerName}' for {speaker}.");
                }
            }
        }

        // Fillers on every remaining seat, stand and filler spot.
        var index = 0;
        foreach (var marker in _level.FindChildren("*", "Node3D", recursive: true, owned: false).OfType<Node3D>())
        {
            var name = marker.Name.ToString();
            var seated = name.StartsWith("NpcSeat_", StringComparison.Ordinal);
            if ((seated || name.StartsWith("NpcStand_", StringComparison.Ordinal) || name.StartsWith("FillerSpot_", StringComparison.Ordinal)) && used.Add(name))
            {
                Place(npcs, new StandInNpc($"filler:background_{index++}", seated), marker);
            }
        }
    }

    private static void Place(Node3D parent, StandInNpc npc, Node3D marker)
    {
        parent.AddChild(npc);
        var forward = -marker.GlobalBasis.Z;
        npc.GlobalPosition = marker.GlobalPosition;
        npc.Rotation = new Vector3(0, Mathf.Atan2(-forward.X, -forward.Z), 0);
    }

    private void BindZones()
    {
        foreach (var zone in _level.FindChildren("OverhearZone_*", "Area3D", recursive: true, owned: false).OfType<Area3D>())
        {
            var id = zone.Name.ToString();
            var radius = zone.GetChildren().OfType<CollisionShape3D>().Select(s => s.Shape switch
            {
                CylinderShape3D c => c.Radius,
                SphereShape3D s2 => s2.Radius,
                _ => DefaultZoneRadius,
            }).DefaultIfEmpty(DefaultZoneRadius).Max();
            _zones[id] = (zone.GlobalPosition, radius);
            zone.Monitoring = true;
            zone.CollisionMask |= 1;
            zone.BodyEntered += body =>
            {
                if (body == Player)
                {
                    Director.PlayerEnteredZone(id);
                }
            };
            zone.BodyExited += body =>
            {
                if (body == Player)
                {
                    Director.PlayerExitedZone(id);
                }
            };
        }

        foreach (var group in Director.Content.Groups.Where(g => !_zones.ContainsKey(g.ZoneId)))
        {
            GD.PushError($"The level has no hearing zone '{group.ZoneId}' for group {group.Id}.");
        }
    }

    private void BindExit()
    {
        var exit = FindIn<Area3D>("PrologueExit");
        if (exit is null)
        {
            GD.PushError("The level has no PrologueExit area on the stair.");
            return;
        }

        exit.Monitoring = true;
        exit.CollisionMask |= 1;
        exit.BodyEntered += body =>
        {
            if (body == Player && Director.IsStairOpen)
            {
                Finish();
            }
        };
    }

    private void BuildHud(PrologueContent content)
    {
        _hud = new CanvasLayer { Name = "Hud", Layer = 10 };
        AddChild(_hud);
        var root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.LayoutDirection = SettingsService.Instance.CurrentLocale.IsRightToLeft ? Control.LayoutDirectionEnum.Rtl : Control.LayoutDirectionEnum.Ltr;
        _hud.AddChild(root);

        _subtitles = new SubtitleLayer(() => _clock.Now, Audibility, content.SpeakerNames);
        root.AddChild(_subtitles);
        Director.Listener = _subtitles;

        _progress = new ProgressCard();
        root.AddChild(_progress);
        _progress.AnchorLeft = _progress.AnchorRight = 0;
        _progress.AnchorTop = _progress.AnchorBottom = 0;
        _progress.OffsetLeft = _progress.OffsetRight = 64;
        _progress.OffsetTop = _progress.OffsetBottom = 56;
        _progress.SetProgress(0, Director.GroupCount);
    }

    /// <summary>How clearly she hears a group: full near its centre, fading to the zone's edge.</summary>
    private float Audibility(string? groupId)
    {
        if (groupId is null)
        {
            return Director.FocusedGroupId is null ? 0.7f : 0f;
        }

        if (Director.FocusedGroupId != groupId)
        {
            return 0f;
        }

        var (centre, radius) = Zone(groupId);
        var offset = Player.GlobalPosition - centre;
        var distance = new Vector2(offset.X, offset.Z).Length();
        return Mathf.Lerp(1f, 0.3f, Mathf.SmoothStep(radius * 0.55f, radius, distance));
    }

    private void OnAllComplete()
    {
        var toast = new BrushTag("ui.prologue.stair_open", "PanelHeader") { Name = "StairToast", Modulate = new Color(1, 1, 1, 0) };
        var holder = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        holder.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        holder.OffsetTop = 150;
        holder.GrowHorizontal = Control.GrowDirection.Both;
        holder.LayoutDirection = SettingsService.Instance.CurrentLocale.IsRightToLeft ? Control.LayoutDirectionEnum.Rtl : Control.LayoutDirectionEnum.Ltr;
        holder.AddChild(toast);
        _hud.AddChild(holder);
        var tween = toast.CreateTween();
        tween.TweenProperty(toast, "modulate:a", 1f, 0.5);
        tween.TweenInterval(4.5);
        tween.TweenProperty(toast, "modulate:a", 0f, 1.2);
        tween.TweenCallback(Callable.From(holder.QueueFree));
    }

    private void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        Player.InputEnabled = false;
        _subtitles.Visible = false;
        _progress.Visible = false;
        _hud.AddChild(new PrologueEndCard());
        Finished?.Invoke();
    }

    /// <summary>Used when a level lacks the gate: the stair is then never blocked.</summary>
    private sealed class MissingGate : IStairGate
    {
        public void Open()
        {
        }
    }
}
