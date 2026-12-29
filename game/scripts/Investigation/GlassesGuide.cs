using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Animation;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Voice;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Ui;
using Godot;
using Numerics = System.Numerics;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The pair of glasses that now and then hangs in the villa beside something worth a look.
/// <see cref="GlassesVisits"/> says when and why, <see cref="GlassesSpot"/> where; this watches the house for them,
/// says whether a place is free, and moves the one <see cref="GhostGlasses"/> and its <see cref="GlassesVoice"/>.
/// It only looks on: it takes no input, blocks no ray and no step, and nobody in the house is told of it.
/// </summary>
public partial class GlassesGuide : Node3D
{
    public const string GlassesScene = "res://art/props/ghost_glasses/ghost_glasses.tscn";

    /// <summary>The object whose close-up they are short about.</summary>
    private const string EarringEvidence = "earring";

    /// <summary>How often the house is looked over, in seconds.</summary>
    private const double LookEvery = 0.1;

    /// <summary>A longer move in one step is a placement, not a walk.</summary>
    private const float PlacedMetres = 0.5f;

    /// <summary>A thing in a pocket or a drawer is seen when the line to it ends this near its middle.</summary>
    private const float BesideItsMiddle = 0.25f;

    /// <summary>
    /// The large meshes at the height of a head that have no collider, or a rougher one, by the beginning of their names. The drive's
    /// <c>--glasses=places</c> and <c>--glasses=rooms</c> name the one that is missing here after a change to a room.
    /// </summary>
    private static readonly string[] NoCollider =
    [
        "CopyCounter", "Detail_PendantRods", "DoorLeaf_", "Games_Textiles", "Hall_Stair", "Hall_Trim", "MapRoom_Roller", "Office_Drapes", "Pantry_Trim",
        "Winter_Planting", "Winter_TrailingVines", "Workshop_Stores",
    ];

    /// <summary>How much lower than elsewhere the caption stands over the accusation, whose buttons are where captions are.</summary>
    private const float CaptionBelowCard = 92;

    /// <summary>The frames they are drawn for behind the loading card, so that the first visit does not hold the game up.</summary>
    private const int WarmFrames = 6;

    /// <summary>How they hold themselves on the visits without a word, one after the other.</summary>
    private static readonly GhostMood[] Moods = [GhostMood.Curious, GhostMood.Attentive, GhostMood.Peering, GhostMood.Thinking, GhostMood.Idle];

    private readonly InvestigationScene _scene;
    private readonly List<Watched> _watched = [];
    private readonly HashSet<string> _examined = new(StringComparer.Ordinal);
    private readonly SphereShape3D _ball = new() { Radius = GlassesTuning.RoomRadius };
    private List<Vector3>? _lamps;
    private HouseMeshes? _house;
    private GlassesVisits _visits = null!;
    private GhostGlasses _glasses = null!;
    private GlassesVoice _voice = null!;
    private Vector3 _feet;
    private double _walked;
    private double _sinceLook;
    private bool _wasFree;
    private int _turn;
    private int _warming;

    // The visit under way.
    private bool _seen;
    private double _seconds;
    private Vector3? _subject;
    private bool _spoke;
    private bool _turned;
    private double _glance;
    private bool _glanced;

    // What was open when the house was last looked over.
    private string? _openSlot;
    private string? _openObject;
    private string? _openNpc;

    public GlassesGuide(InvestigationScene scene)
    {
        _scene = scene;
        Name = "GlassesGuide";
    }

    public GlassesGuide()
        : this(null!)
    {
    }

    /// <summary>A visit began, with the place they hang in; null when only their word is there.</summary>
    public event Action<GlassesVisit, Vector3?>? Visited;

    /// <summary>The rules' state, for checks.</summary>
    public GlassesVisits Visits => _visits;

    public GhostGlasses Glasses => _glasses;

    public GlassesVoice Voice => _voice;

    private InvestigatorController Player => _scene.Player;

    private Vector3 Eye => Player.Camera.GlobalPosition;

    /// <summary>Whether they may be about: nothing is over the house, and nobody else is speaking.</summary>
    private bool HouseIsFree =>
        !_scene.PanelOpen && _scene.Pause is null && !SceneFader.Instance.IsBusy
        && (AudioMix.Instance?.Voices.Speaking is not { } line || GlassesLines.All.Contains(line));

    public override void _Ready()
    {
        var session = _scene.Session!;
        _visits = new GlassesVisits(_scene.ResumedFrom is not null, session.Evidence, session.Suspects.ToHashSet(StringComparer.Ordinal));
        _glasses = GD.Load<PackedScene>(GlassesScene).Instantiate<GhostGlasses>();
        _glasses.StartsPresent = false;
        AddChild(_glasses);
        _voice = new GlassesVoice { Name = "GlassesVoice" };
        AddChild(_voice);
        _watched.AddRange(_scene.Props.Values.Select(p => new Watched(p.SlotId, p, null)));
        _watched.AddRange(_scene.Inspectables.Values.Select(p => new Watched(p.Definition.Id, p, p.Definition.Evidence)));
        session.EvidenceFound += _visits.EvidenceFound;
        _scene.Desk!.Settled += OnSettled;
        _scene.AccusationPanel.ConfirmShown += OnConfirmShown;
        _feet = Player.GlobalPosition;
        if (SceneFader.Instance.IsDark)
        {
            _warming = WarmFrames;
            _glasses.Snap(true);
        }
    }

    public override void _Process(double delta)
    {
        if (_warming == 0)
        {
            return;
        }

        _glasses.GlobalPosition = Eye - Player.Camera.GlobalBasis.Z;
        if (--_warming == 0 || !SceneFader.Instance.IsDark)
        {
            _warming = 0;
            _glasses.Snap(false);
            House();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_warming > 0 || _scene.Session is null)
        {
            return;
        }

        var step = Player.GlobalPosition - _feet;
        _feet = Player.GlobalPosition;
        var across = new Vector2(step.X, step.Z).Length();
        if (across is > 0.002f and < PlacedMetres)
        {
            _walked += across;
        }

        var free = HouseIsFree;
        if (_wasFree && !free)
        {
            Dismiss();
        }

        _wasFree = free;
        FollowPanels();
        if (_visits.Here is not null)
        {
            Stay(delta);
        }
        else
        {
            KeepOutOfTheEye();
        }

        _sinceLook += delta;
        if (_sinceLook < LookEvery)
        {
            return;
        }

        var house = new GlassesHouse(free, _scene.Coach?.Showing is not null, _walked, Look());
        var visit = _visits.Advance(_sinceLook, house);
        _sinceLook = _walked = 0;
        if (visit is not null)
        {
            Begin(visit);
        }
    }

    /// <summary>Whether the glasses may hang at <paramref name="place"/>, seen from <paramref name="eye"/>.</summary>
    public bool IsFreeAt(Vector3 eye, Vector3 place)
    {
        var space = GetWorld3D().DirectSpaceState;
        var ball = new PhysicsShapeQueryParameters3D
        {
            Shape = _ball,
            Transform = new Transform3D(Basis.Identity, place),
            CollisionMask = Interactable.WorldLayer | Interactable.ReachLayer,
            Exclude = [Player.GetRid()],
        };
        if (space.IntersectShape(ball, 1).Count > 0)
        {
            return false;
        }

        var ray = PhysicsRayQueryParameters3D.Create(eye, place, Interactable.WorldLayer | Interactable.ReachLayer, [Player.GetRid()]);
        return space.IntersectRay(ray).Count == 0 && !Lamps().Any(l => l.DistanceTo(place) < GlassesTuning.LampRadius)
            && House().Touched(place, GlassesTuning.RoomRadius) is null;
    }

    private static Numerics.Vector3 Of(Vector3 v) => new(v.X, v.Y, v.Z);

    private static Vector3 Of(Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    private static float Across(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

    /// <summary>What is drawn in the house, once the things have come to rest.</summary>
    private HouseMeshes House()
    {
        if (_house is null)
        {
            var started = Time.GetTicksMsec();
            _house = new HouseMeshes(_scene, node => NoCollider.Any(name => node.Name.ToString().StartsWith(name, StringComparison.Ordinal)));
            GD.Print($"[glasses] read {_house.Count.Read} of {_house.Count.All} meshes in {Time.GetTicksMsec() - started} ms");
        }

        return _house;
    }

    /// <summary>The middle of every lamp of the house; the small lights that things and people carry with them are none.</summary>
    private List<Vector3> Lamps() => _lamps ??= [.. _scene.FindChildren("*", nameof(Light3D), recursive: true, owned: false)
        .OfType<Light3D>()
        .Where(l => l is OmniLight3D or SpotLight3D && l.GetParent() is not (Interactable or TalkLight) && !IsAncestorOf(l))
        .Select(l => l.GlobalPosition)];

    // ---------------------------------------------------------------- watching the house

    private void FollowPanels()
    {
        var slot = _scene.PuzzlePanel.OpenSlot;
        if (_openSlot is { } closed && slot is null)
        {
            _visits.PuzzleClosed(closed, _scene.Session!.Progress(closed).Solved);
        }

        _openSlot = slot;
        var thing = _scene.Inspection.IsOpen ? _scene.Inspection.Prop?.Definition : null;
        if (thing is not null)
        {
            _examined.Add(thing.Id);
        }
        else if (_openObject is { } put && _scene.Inspectables[put].Definition.Evidence == EarringEvidence)
        {
            _visits.EarringClosed(put);
        }

        _openObject = thing?.Id;
        var npc = _scene.ConversationPanel.OpenNpc;
        if (_openNpc is { } left && npc is null && !_scene.Npcs[left].IsAgent && _visits.TalkEnded(left) is { } visit)
        {
            Begin(visit);
        }

        _openNpc = npc;
    }

    private List<GlassesThing> Look()
    {
        var feet = Player.GlobalPosition;
        var room = _watched.Any(w => Across(w.Middle, feet) < GlassesTuning.LeftBehindMetres) ? _scene.Rooms.Locate(feet) : string.Empty;
        var things = new List<GlassesThing>();
        foreach (var thing in _watched)
        {
            var distance = Across(thing.Middle, feet);
            var same = distance < GlassesTuning.LeftBehindMetres
                && Mathf.Abs(thing.Middle.Y - feet.Y) < GlassesTuning.SameFloorMetres
                && (thing.Room ??= _scene.Rooms.LocateThing(thing.Middle)) == room;
            var done = thing.Evidence is { } evidence
                ? _examined.Contains(thing.Id) || _scene.Session!.Evidence.Any(e => e.EvidenceId == evidence)
                : _scene.Session!.Progress(thing.Id).Solved;
            var inView = same && !done && distance <= GlassesTuning.NearMetres && InFront(thing.Middle) && Sees(thing);
            things.Add(new(thing.Id, thing.Evidence is null, distance, same, inView, done));
        }

        return things;
    }

    private bool InFront(Vector3 point)
    {
        var forward = -Player.GlobalBasis.Z;
        var to = point - Eye;
        return new Vector2(forward.X, forward.Z).Normalized().Dot(new Vector2(to.X, to.Z).Normalized()) >= Math.Cos(Mathf.DegToRad(GlassesTuning.FrontDegrees));
    }

    /// <summary>A free line to it: its reach volume is the first thing met, or what it rests in hides only its middle.</summary>
    private bool Sees(Watched thing)
    {
        var ray = PhysicsRayQueryParameters3D.Create(Eye, thing.Middle, Interactable.WorldLayer | Interactable.ReachLayer, [Player.GetRid()]);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
        return hit.Count == 0 || thing.Prop.IsAncestorOf((Node)hit["collider"].AsGodotObject())
            || hit["position"].AsVector3().DistanceTo(thing.Middle) < BesideItsMiddle;
    }

    private void OnSettled(string slotId, AnswerResult result)
    {
        if (result.Verdict is { } verdict)
        {
            _visits.Answered(slotId, verdict.Kind == VerdictKind.Correct);
        }
    }

    /// <summary>A flat page is up, so there is nothing to see: only the word, its caption below the card and its two buttons.</summary>
    private void OnConfirmShown()
    {
        if (_visits.ConfirmShown() is { } line && _voice.Say(null, line) is > 0 and var seconds)
        {
            _voice.Offset = new Vector2(0, CaptionBelowCard);
            _visits.Said(line, seconds);
        }
    }

    // ---------------------------------------------------------------- a visit

    private void Begin(GlassesVisit visit)
    {
        if (visit.Place == GlassesPlace.AsTheyAre)
        {
            _visits.Came(visit);
            _subject = null;
            _spoke = _turned = _glanced = true;
            Turn(visit);
            Speak(visit);
            Tell(visit, _glasses.IsPresent ? _glasses.GlobalPosition : null);
            return;
        }

        if (!_glasses.IsGone || Find(visit) is not { } place)
        {
            return;
        }

        _turn++;
        _visits.Came(visit);
        _seconds = _glance = 0;
        _spoke = _turned = _glanced = false;
        _glasses.GlobalPosition = place;
        _glasses.Mood = visit.Line is null ? Moods[_turn % Moods.Length] : GhostMood.Attentive;
        FacePlayer();
        if (visit.Place == GlassesPlace.AtShoulder && BehindTheCard(place))
        {
            // The card that is just going hides the place: they were there all along.
            _glasses.Snap(true);
        }
        else
        {
            _glasses.Appear();
        }

        Tell(visit, place);
    }

    private void Tell(GlassesVisit visit, Vector3? place)
    {
        GD.Print($"[glasses] {visit.Moment} {visit.Subject}{(place is { } at ? $" at {at:0.00}" : string.Empty)}");
        Visited?.Invoke(visit, place);
    }

    /// <summary>The first free place for a visit, and the thing or person it is measured from (<see cref="_subject"/>).</summary>
    private Vector3? Find(GlassesVisit visit)
    {
        var eye = Of(Eye);
        var floor = Player.GlobalPosition.Y;
        bool Free(Numerics.Vector3 place) => IsFreeAt(Eye, Of(place));
        if (visit.Place == GlassesPlace.AtShoulder)
        {
            var npc = _scene.Npcs[visit.Subject!];
            var places = GlassesSpot.AtShoulder(eye, Of(npc.FacePoint), _turn).ToList();
            _subject = npc.GlobalPosition;
            return At(GlassesSpot.FirstFree(places.Where(p => BehindTheCard(Of(p))), Free) ?? GlassesSpot.FirstFree(places, Free));
        }

        if (visit.Place == GlassesPlace.BesideThing && _watched.Find(w => w.Id == visit.Subject) is { } thing
            && Across(thing.Middle, Player.GlobalPosition) < GlassesTuning.LeftBehindMetres && InFront(thing.Middle)
            && At(FirstSeen(GlassesSpot.Beside(eye, Of(thing.Middle), PaceTo(thing.Middle), floor, _turn), floor)) is { } beside)
        {
            _subject = thing.Middle;
            return beside;
        }

        if (visit.Line is null)
        {
            return null;
        }

        _subject = null;
        var ahead = -Player.GlobalBasis.Z;
        return At(FirstSeen(GlassesSpot.Ahead(eye, Of(ahead), PaceTo(Eye + ahead), floor, _turn), floor));
    }

    /// <summary>The first free place that he sees as he looks now, if need be a lower one; else any that is free.</summary>
    private Numerics.Vector3? FirstSeen(IEnumerable<Numerics.Vector3> places, float floor)
    {
        var all = places.ToList();
        bool Free(Numerics.Vector3 place) => IsFreeAt(Eye, Of(place));
        bool Seen(Numerics.Vector3 place) => InPicture(Of(place)) && Free(place);
        return GlassesSpot.FirstFree(all, Seen) ?? GlassesSpot.FirstFree(all.Select(p => GlassesSpot.Low(p, floor)), Seen) ?? GlassesSpot.FirstFree(all, Free);
    }

    private bool InPicture(Vector3 place)
    {
        var size = GetViewport().GetVisibleRect().Size;
        return !Player.Camera.IsPositionBehind(place)
            && new Rect2(size * GlassesTuning.EdgeOfView, size * (1 - (2 * GlassesTuning.EdgeOfView))).HasPoint(Player.Camera.UnprojectPosition(place));
    }

    /// <summary>How fast he is walking towards a point, in metres a second.</summary>
    private float PaceTo(Vector3 point)
    {
        var to = point - Eye;
        return Player.InputEnabled ? new Vector2(Player.Velocity.X, Player.Velocity.Z).Dot(new Vector2(to.X, to.Z).Normalized()) : 0;
    }

    private static Vector3? At(Numerics.Vector3? place) => place is { } p ? Of(p) : null;

    /// <summary>Whether the conversation's card covers the place with room to spare.</summary>
    private bool BehindTheCard(Vector3 place)
    {
        var camera = Player.Camera;
        return !camera.IsPositionBehind(place) && _scene.ConversationPanel.CardRect.Grow(-60).HasPoint(camera.UnprojectPosition(place));
    }

    /// <summary>They hang turned to him, so that the two lights are what he sees first.</summary>
    private void FacePlayer()
    {
        var to = Eye - _glasses.GlobalPosition;
        _glasses.Rotation = new Vector3(0, Mathf.Atan2(-to.X, -to.Z), 0);
        _glasses.LookAhead();
        _glasses.Watch(Player.Camera);
    }

    /// <summary>Then they look at what they came for.</summary>
    private void Turn(GlassesVisit visit)
    {
        switch (visit.Gaze)
        {
            case GlassesGaze.Thing when _subject is { } thing:
                _glasses.LookAtPoint(thing);
                break;
            case GlassesGaze.OpenPuzzle when NearestOpenPuzzle() is { } puzzle:
                _glasses.LookAtPoint(puzzle);
                break;
            case GlassesGaze.Ahead:
                _glasses.LookAtPoint(_glasses.GlobalPosition - (Player.GlobalBasis.Z * 4f));
                break;
            default:
                break;
        }
    }

    private Vector3? NearestOpenPuzzle()
    {
        var open = _watched.Where(w => _visits.OpenPuzzles.Contains(w.Id)).ToList();
        return open.Count == 0 ? null : open.MinBy(w => w.Middle.DistanceTo(Eye))!.Middle;
    }

    private void Stay(double delta)
    {
        var visit = _visits.Here!;
        _seconds += delta;
        var toThem = _glasses.IsPresent ? _glasses.GlobalPosition.DistanceTo(Eye) : GlassesTuning.AheadMetres;
        if (!_spoke && _seconds >= GlassesTuning.WordAfterSeconds)
        {
            _spoke = true;
            Speak(visit);
        }

        if (!_turned && _seconds >= GlassesTuning.TurnAfterSeconds)
        {
            _turned = true;
            Turn(visit);
        }

        if (_visits.IsOver(_seconds, _subject is { } subject ? Across(subject, Player.GlobalPosition) : null, toThem))
        {
            // The lights go last, and he is to see them.
            if (visit.Gaze != GlassesGaze.Ahead)
            {
                _glasses.Watch(Player.Camera);
            }

            _glasses.Vanish();
            _visits.Gone();
            return;
        }

        if (visit is { Line: null, Gaze: GlassesGaze.Thing })
        {
            Glance(delta);
        }
    }

    /// <summary>Once he has the thing in reach they look at him, and back at it.</summary>
    private void Glance(double delta)
    {
        if (!_glanced && _glance <= 0 && _seconds >= GlassesTuning.GlanceAfterSeconds && _subject is { } near && near.DistanceTo(Eye) <= Interactable.Reach)
        {
            _glanced = true;
            _glance = GlassesTuning.GlanceSeconds;
            _glasses.Watch(Player.Camera);
        }
        else if (_glance > 0 && (_glance -= delta) <= 0 && _subject is { } thing)
        {
            _glasses.LookAtPoint(thing);
        }
    }

    private void Speak(GlassesVisit visit)
    {
        if (visit.Gesture is { } gesture)
        {
            _glasses.Play(gesture);
        }

        _voice.Offset = Vector2.Zero;
        if (visit.Line is { } line && _voice.Say(_glasses.IsPresent ? _glasses : null, line) is > 0 and var seconds)
        {
            _visits.Said(line, seconds);
        }
    }

    /// <summary>A panel opens: they hush and are gone at once.</summary>
    private void Dismiss()
    {
        _voice.Hush();
        _glasses.Snap(false);
        if (_visits.Here is not null)
        {
            _visits.Gone();
        }
    }

    /// <summary>Going takes a moment, and he may walk into them meanwhile.</summary>
    private void KeepOutOfTheEye()
    {
        if (!_glasses.IsGone && _glasses.GlobalPosition.DistanceTo(Eye) < GlassesTuning.AtTheEyeMetres)
        {
            _glasses.Snap(false);
        }
    }

    /// <summary>A puzzle's prop or an object to examine, where it has come to rest.</summary>
    private sealed class Watched(string id, Interactable prop, string? evidence)
    {
        public string Id { get; } = id;

        public Interactable Prop { get; } = prop;

        /// <summary>The evidence it holds; null for a puzzle.</summary>
        public string? Evidence { get; } = evidence;

        public string? Room { get; set; }

        /// <summary>The middle of its reach volume.</summary>
        public Vector3 Middle => (_shape ??= Prop.GetNode<Node3D>("Reach/Shape")).GlobalPosition;

        private Node3D? _shape;
    }
}
