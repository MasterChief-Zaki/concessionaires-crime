using System;
using System.Collections.Generic;
using Concessionaire.Core.Animation;
using Godot;

namespace Concessionaire.Game.Characters;

/// <summary>
/// One of the party in the flesh: the character model for <see cref="CharacterId"/>
/// (<c>res://art/characters/&lt;id&gt;/&lt;id&gt;.tscn</c>), alive on its spot. It idles standing or seated, with an
/// occasional variation (<see cref="IdleVariation"/>); blinks (<see cref="BlinkSchedule"/>); looks about
/// (<see cref="GazePlanner"/>, or at what <see cref="LookAt"/> names); and while speaking moves its mouth from a
/// <see cref="IMouthTrack"/> and gestures now and then in its persona's manner (<see cref="GestureScheduler"/>,
/// <see cref="ActingStyle"/>).
/// <list type="bullet">
/// <item>An AnimationTree plays the idle, a one-shot idle variation over it, and a one-shot gesture over that through
/// an upper-body filter, every change faded: nothing pops.</item>
/// <item><see cref="FaceRig"/> turns the head and eyes and opens the jaw after the animation; the blend shapes
/// (Blink_L/R, Mouth_Wide/Round, Brow_Raise) are set here.</item>
/// <item>The face work sleeps off screen and beyond <see cref="SleepDistance"/>, and wakes again on screen within
/// <see cref="WakeDistance"/>: the gap keeps it from flickering at the edge, and it fades out and back in over
/// <see cref="FaceFade"/> seconds rather than snapping. Nothing is allocated per frame.</item>
/// </list>
/// The root never moves: everything plays in place.
/// </summary>
public partial class CharacterActor : Node3D
{
    public const float WakeDistance = 14f;
    public const float SleepDistance = 16f;
    public const float FaceFade = 0.3f;

    /// <summary>The player counts as near enough to be looked at within this distance.</summary>
    public const float NearPlayer = 4.5f;

    private const double GestureFadeIn = 0.3;
    private const double GestureFadeOut = 0.45;
    private const float ShapeScale = 0.85f;

    private static readonly StringName GestureActive = "parameters/gesture/active";
    private static readonly StringName GestureRequest = "parameters/gesture/request";
    private static readonly StringName VaryActive = "parameters/vary/active";
    private static readonly StringName VaryRequest = "parameters/vary/request";

    private static readonly string[] UpperBones =
        ["Spine", "Chest", "UpperChest", "Neck", "Head", "Jaw", "LeftEye", "RightEye", "Shoulder", "Arm", "Hand", "Thumb", "Index", "Middle", "Ring", "Little"];

    private readonly List<Shape> _blinkL = [];
    private readonly List<Shape> _blinkR = [];
    private readonly List<Shape> _wide = [];
    private readonly List<Shape> _round = [];
    private readonly List<Shape> _brow = [];
    private readonly Random _random;

    private AnimationTree? _tree;
    private AnimationNodeAnimation? _variation;
    private AnimationNodeAnimation? _gesture;
    private FaceRig? _face;
    private VisibleOnScreenNotifier3D? _onScreen;
    private BlinkSchedule _blinks = null!;
    private GestureScheduler _gestures = null!;
    private IdleVariation _idles = null!;
    private GazePlanner _gaze = null!;
    private ActingStyle _style = ActingStyle.Neutral;
    private double _now;
    private double _nextBlink;
    private double _blinkStart = double.NegativeInfinity;
    private double _browStart = double.NegativeInfinity;
    private IMouthTrack? _track;
    private double _trackStart;
    private MouthShape _mouth;
    private bool _awake;
    private float _faceWeight;
    private bool _loadTried;

    private string _selfId;
    private IReadOnlyList<string> _present = [];
    private Func<string, Node3D?> _resolve = _ => null;
    private string? _speakerId;
    private bool _playerNear;
    private GazeInputs? _gazeInputs;
    private Node3D? _explicit;

    public CharacterActor(string characterId, bool seated, int seed = 0)
    {
        CharacterId = characterId;
        Seated = seated;
        _selfId = characterId;
        Name = "Actor_" + characterId;
        var hash = seed;
        foreach (var ch in characterId)
        {
            hash = (hash * 31) + ch;
        }

        Seed = hash;
        _random = new Random(hash);
    }

    public CharacterActor()
        : this(string.Empty, seated: false)
    {
    }

    public string CharacterId { get; }

    public bool Seated { get; }

    public int Seed { get; }

    /// <summary>Whether the model loaded: if not, the caller puts a stand-in in its place.</summary>
    public bool Loaded { get; private set; }

    /// <summary>Speaking a line now.</summary>
    public bool IsSpeaking => _track is not null;

    /// <summary>Who this character is attending to (the speaker they listen to, or the one they answer).</summary>
    public string? SpeakerId => _speakerId;

    /// <summary>How far the jaw is open now, 0 to 1 (after easing).</summary>
    public float MouthOpen => _mouth.Open;

    /// <summary>Follows the head: where a voice would come from, and what others look at.</summary>
    public Node3D HeadAnchor { get; private set; } = null!;

    /// <summary>The point others look at: between the eyes.</summary>
    public Vector3 EyePoint => HeadAnchor.GlobalPosition + (Vector3.Up * 0.09f);

    /// <summary>The gesture playing (or last played), for captures and logs.</summary>
    public string? LastGesture { get; private set; }

    public override void _Ready() => Load();

    /// <summary>
    /// Loads the model and builds the animation, once (later calls answer the same); true when it loaded. Callers call
    /// it themselves, inside the tree or out, and put a stand-in in its place when it fails.
    /// </summary>
    public bool Load()
    {
        if (_loadTried)
        {
            return Loaded;
        }

        _loadTried = true;
        _style = ActingStyle.For(CharacterId);
        if (!LoadModel())
        {
            return false;
        }

        _blinks = new BlinkSchedule(Seed);
        _gestures = new GestureScheduler(Seed + 1, _style.Standing, _style.Seated, _style.GestureGapScale);
        _idles = new IdleVariation(Seed + 2, ActingStyle.StandingIdles, ActingStyle.SeatedIdles);
        _gaze = new GazePlanner(Seed + 3);
        _nextBlink = 0.5 + (_random.NextDouble() * 2.0);
        if (_face is not null)
        {
            _face.LookScale = _style.LookScale;
            _face.Influence = 0;
            _face.Active = false;
        }

        return true;
    }

    /// <summary>
    /// Starts (with a track) or stops speaking. A new line replaces the one before; stopping lets the mouth close.
    /// <paramref name="elapsed"/> is how far into the line it already is (a line that began a frame or two ago).
    /// </summary>
    public void SetSpeaking(bool speaking, IMouthTrack? track, double elapsed = 0)
    {
        if (speaking && track is not null && track.Seconds > Math.Max(0, elapsed))
        {
            _track = track;
            _trackStart = _now - Math.Max(0, elapsed);
            _browStart = _now;
        }
        else
        {
            _track = null;
        }
    }

    /// <summary>Looks at <paramref name="target"/> (a camera, another actor's anchor) until told otherwise; null hands the eyes back to the gaze planner.</summary>
    public void LookAt(Node3D? target) => _explicit = target;

    /// <summary>
    /// Who this character is among others (<paramref name="selfId"/>, as speakers are named), who else is present, and
    /// how to find each of them (<c>player</c> is the camera).
    /// </summary>
    public void SetCompany(string selfId, IReadOnlyList<string> present, Func<string, Node3D?> resolve)
    {
        _selfId = selfId;
        _present = present;
        _resolve = resolve;
        _gazeInputs = null;
    }

    /// <summary>Who is speaking near this character now (null: nobody); listeners turn to the speaker.</summary>
    public void SetSpeaker(string? speakerId)
    {
        if (_speakerId != speakerId)
        {
            _speakerId = speakerId;
            _gazeInputs = null;
        }
    }

    public override void _Process(double delta)
    {
        if (!Loaded)
        {
            return;
        }

        _now += delta;
        if (_track is { } track && _now - _trackStart >= track.Seconds)
        {
            _track = null;
        }

        Act();
        Mouth(delta);
        var camera = GetViewport().GetCamera3D();
        var distance = camera is null ? float.MaxValue : camera.GlobalPosition.DistanceTo(GlobalPosition);
        var seen = _onScreen is null || _onScreen.IsOnScreen();
        _awake = _awake ? seen && distance <= SleepDistance : seen && distance < WakeDistance;
        if (_awake && _faceWeight <= 0)
        {
            _face?.ResetLook();
        }

        var was = _faceWeight;
        _faceWeight = Mathf.MoveToward(_faceWeight, _awake ? 1f : 0f, (float)delta / FaceFade);
        if (_face is not null)
        {
            _face.Influence = _faceWeight;
            _face.Active = _faceWeight > 0;
        }

        if (_faceWeight <= 0)
        {
            if (was > 0)
            {
                // Asleep: the shapes rest, written once.
                Set(_blinkL, 0);
                Set(_blinkR, 0);
                Set(_wide, 0);
                Set(_round, 0);
                Set(_brow, 0);
            }

            return;
        }

        if (camera is not null)
        {
            Look(delta, camera);
        }

        Shapes();
        Blink();
    }

    // ---------------------------------------------------------------- loading

    /// <summary>Where a character's model scene lives.</summary>
    public static string ScenePathFor(string characterId) => $"res://art/characters/{characterId}/{characterId}.tscn";

    /// <summary>Models that no scene of the game places yet. Take one out when a scene does.</summary>
    private static readonly HashSet<string> Unplaced = ["investigator"];

    /// <summary>Every character model the game's scenes place, so a loader can read them ahead of the scene.</summary>
    public static IEnumerable<string> AllScenePaths()
    {
        foreach (var id in DirAccess.GetDirectoriesAt("res://art/characters"))
        {
            var path = ScenePathFor(id);
            if (!Unplaced.Contains(id) && ResourceLoader.Exists(path))
            {
                yield return path;
            }
        }
    }

    private bool LoadModel()
    {
        if (CharacterId.Length == 0)
        {
            GD.PushWarning("[actor] no character id to load.");
            return false;
        }

        var path = ScenePathFor(CharacterId);
        if (!ResourceLoader.Exists(path) || ResourceLoader.Load<PackedScene>(path) is not { } scene)
        {
            GD.PushWarning($"[actor] {CharacterId}: no character scene at {path}.");
            return false;
        }

        var root = scene.Instantiate<Node3D>();
        root.Name = "Character";
        AddChild(root);
        var model = root.GetNodeOrNull<Node3D>("Model");
        var player = model?.GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
        var skeleton = model is null ? null : FindSkeleton(model);
        if (model is null || player is null || skeleton is null)
        {
            GD.PushWarning($"[actor] {CharacterId}: the model has no AnimationPlayer or skeleton.");
            HeadAnchor = this;
            Loaded = true;
            return true;
        }

        // The tree drives the rig from here: the scene's own autoplay idle is stopped.
        player.Stop();
        BuildTree(model, player, skeleton);
        _face = new FaceRig { Name = "FaceRig" };
        skeleton.AddChild(_face);
        var anchor = new BoneAttachment3D { Name = "HeadAnchor", BoneName = "Head" };
        skeleton.AddChild(anchor);
        HeadAnchor = anchor;
        FindShapes(skeleton);

        _onScreen = new VisibleOnScreenNotifier3D
        {
            Name = "OnScreen",
            Aabb = new Aabb(new Vector3(-0.6f, 0, -0.6f), new Vector3(1.2f, Seated ? 1.5f : 2.0f, 1.2f)),
        };
        AddChild(_onScreen);
        Loaded = true;
        return true;
    }

    private static Skeleton3D? FindSkeleton(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is Skeleton3D skeleton)
            {
                return skeleton;
            }

            if (FindSkeleton(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// idle (from this actor's own moment) → one-shot idle variation → one-shot gesture through an upper-body filter.
    /// The persona's amplitude is baked into each rig's clips, so a gesture plays in full.
    /// </summary>
    private void BuildTree(Node3D model, AnimationPlayer player, Skeleton3D skeleton)
    {
        var idleName = Seated && player.HasAnimation("Idle_Seated") ? "Idle_Seated" : "Idle_Stand";
        var blend = new AnimationNodeBlendTree();
        var idle = new AnimationNodeAnimation { Animation = idleName };
        if (player.HasAnimation(idleName))
        {
            // Each from its own moment, so no two breathe together.
            var length = player.GetAnimation(idleName).Length;
            idle.UseCustomTimeline = true;
            idle.TimelineLength = length;
            idle.StretchTimeScale = false;
            idle.LoopMode = Animation.LoopModeEnum.Linear;
            idle.StartOffset = Math.Abs(Seed % 1000) / 1000.0 * length;
        }

        _variation = new AnimationNodeAnimation { Animation = idleName };
        _gesture = new AnimationNodeAnimation { Animation = idleName };
        var vary = new AnimationNodeOneShot { FadeInTime = 0.6, FadeOutTime = 0.7, MixMode = AnimationNodeOneShot.MixModeEnum.Blend };
        var gesture = new AnimationNodeOneShot { FadeInTime = GestureFadeIn, FadeOutTime = GestureFadeOut, MixMode = AnimationNodeOneShot.MixModeEnum.Blend, FilterEnabled = true };
        var skeletonPath = model.GetPathTo(skeleton).ToString();
        for (var i = 0; i < skeleton.GetBoneCount(); i++)
        {
            var bone = skeleton.GetBoneName(i);
            if (IsUpper(bone))
            {
                gesture.SetFilterPath($"{skeletonPath}:{bone}", true);
            }
        }

        blend.AddNode("idle", idle);
        blend.AddNode("variation", _variation);
        blend.AddNode("vary", vary);
        blend.AddNode("gesture_clip", _gesture);
        blend.AddNode("gesture", gesture);
        blend.ConnectNode("vary", 0, "idle");
        blend.ConnectNode("vary", 1, "variation");
        blend.ConnectNode("gesture", 0, "vary");
        blend.ConnectNode("gesture", 1, "gesture_clip");
        blend.ConnectNode("output", 0, "gesture");

        _tree = new AnimationTree { Name = "AnimationTree", TreeRoot = blend };
        model.AddChild(_tree);
        _tree.RootNode = _tree.GetPathTo(model);
        _tree.AnimPlayer = _tree.GetPathTo(player);
        _tree.Active = true;
    }

    private static bool IsUpper(string bone)
    {
        if (bone.Contains("Leg", StringComparison.Ordinal) || bone.Contains("Foot", StringComparison.Ordinal) || bone.Contains("Toes", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var part in UpperBones)
        {
            if (bone == part || bone.EndsWith(part, StringComparison.Ordinal) || bone.Contains(part, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void FindShapes(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Mesh is ArrayMesh array && array.GetBlendShapeCount() > 0)
            {
                Add(_blinkL, mesh, "Blink_L");
                Add(_blinkR, mesh, "Blink_R");
                Add(_wide, mesh, "Mouth_Wide");
                Add(_round, mesh, "Mouth_Round");
                Add(_brow, mesh, "Brow_Raise");
            }

            FindShapes(child);
        }

        static void Add(List<Shape> list, MeshInstance3D mesh, string name)
        {
            var index = mesh.FindBlendShapeByName(name);
            if (index >= 0)
            {
                list.Add(new Shape(mesh, index));
            }
        }
    }

    // ---------------------------------------------------------------- acting

    /// <summary>Gestures while speaking, idle variations while not, each as a one-shot over the idle.</summary>
    private void Act()
    {
        if (_tree is null || _gesture is null || _variation is null)
        {
            return;
        }

        var posture = Seated ? Posture.Seated : Posture.Standing;
        var gesturing = _tree.Get(GestureActive).AsBool();
        var varying = _tree.Get(VaryActive).AsBool();
        if (!gesturing && _gestures.Next(_now, IsSpeaking, posture) is { } gesture && HasClip(gesture))
        {
            _gesture.Animation = gesture;
            LastGesture = gesture;
            _tree.Set(GestureRequest, (int)AnimationNodeOneShot.OneShotRequest.Fire);
            _browStart = _now;
        }

        if (!IsSpeaking && !gesturing && !varying && _idles.Next(_now, posture) is { } variation && HasClip(variation))
        {
            _variation.Animation = variation;
            _tree.Set(VaryRequest, (int)AnimationNodeOneShot.OneShotRequest.Fire);
        }
    }

    private bool HasClip(string name) =>
        _tree?.GetNodeOrNull<AnimationPlayer>(_tree.AnimPlayer) is { } player && player.HasAnimation(name);

    private void Look(double delta, Camera3D camera)
    {
        if (_face is null)
        {
            return;
        }

        var near = camera.GlobalPosition.DistanceTo(GlobalPosition) < NearPlayer;
        if (near != _playerNear || _gazeInputs is null)
        {
            _playerNear = near;
            _gazeInputs = new GazeInputs(_selfId, _speakerId, near, _present);
        }

        Node3D? target = _explicit;
        if (target is null || !IsInstanceValid(target))
        {
            _explicit = null;
            var choice = _gaze.Update(delta, _gazeInputs);
            target = choice.TargetId is null ? null : choice.TargetId == GazePlanner.PlayerId ? camera : _resolve(choice.TargetId);
        }

        _face.HasTarget = target is not null;
        if (target is not null)
        {
            _face.Target = target is CharacterActor other && other.Loaded ? other.EyePoint : target.GlobalPosition;
        }
    }

    private void Mouth(double delta)
    {
        var target = _track is { } track ? track.At(_now - _trackStart) : default;
        // Ease towards the track: it is already smooth, so this only keeps a cut line from popping shut.
        var k = 1f - MathF.Exp(-(float)delta / 0.03f);
        _mouth = new MouthShape(
            _mouth.Open + ((target.Open - _mouth.Open) * k),
            _mouth.Wide + ((target.Wide - _mouth.Wide) * k),
            _mouth.Round + ((target.Round - _mouth.Round) * k));
    }

    /// <summary>The mouth and brow on the face, only while it is seen.</summary>
    private void Shapes()
    {
        if (_face is not null)
        {
            _face.JawOpen = _mouth.Open;
        }

        Set(_wide, _mouth.Wide * ShapeScale * _faceWeight);
        Set(_round, _mouth.Round * ShapeScale * _faceWeight);
        var since = _now - _browStart;
        var brow = since is >= 0 and < 1.2 ? (float)Math.Sin(Math.PI * since / 1.2) * 0.5f * _style.GestureWeight : 0f;
        Set(_brow, brow * _faceWeight);
    }

    private void Blink()
    {
        if (_now >= _nextBlink)
        {
            _blinkStart = _now;
            _nextBlink = _now + _blinks.NextInterval();
        }

        var closure = BlinkSchedule.Closure(_now - _blinkStart) * _faceWeight;
        Set(_blinkL, closure);
        Set(_blinkR, closure);
    }

    private static void Set(List<Shape> shapes, float value)
    {
        foreach (var shape in shapes)
        {
            shape.Mesh.SetBlendShapeValue(shape.Index, value);
        }
    }

    private readonly record struct Shape(MeshInstance3D Mesh, int Index);
}
