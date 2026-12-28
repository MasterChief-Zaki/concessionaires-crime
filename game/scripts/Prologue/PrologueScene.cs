using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Prologue.Session;
using Concessionaire.Core.Save;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Levels.Villa;
using Concessionaire.Game.Player;
using Concessionaire.Game.Ui;
using Concessionaire.Llm;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// The Chapter 1 prologue: Nadia waits tables at the Sabri reception, overhears every
/// conversation group, and goes up the stair when it opens.
/// <list type="bullet">
/// <item>Loads the level (the villa's grand hall when present, else the greybox), the content
/// and any static dialogue, and composes the <see cref="PrologueSession"/>: the world state,
/// the rule-checked group seams, the <see cref="PrologueDirector"/> and the agent runner, all
/// pumped every frame on the main thread. Agents use the model from <c>llm.json</c> when one is
/// configured (see <see cref="AgentModels"/>), else they run offline.</item>
/// <item>Places Nadia on <c>PlayerStart_prologue</c>, the party (the suspects and witnesses, as
/// <see cref="CharacterActor"/>s) on their seats, and stand-ins for everyone else on the seat, stand
/// and filler markers. <see cref="SpeechActing"/> moves the speakers' mouths and turns their
/// listeners to them, line by line.</item>
/// <item>Reports her entering and leaving each <c>OverhearZone_*</c> Area3D to the director.</item>
/// <item>Shows subtitles, the progress card and the stair line; opens
/// <c>PrologueStairGate</c> when everything is heard; reaching <c>PrologueExit</c> at the head
/// of the stair fades to the <see cref="DiscoveryScene"/>, at the office door.</item>
/// <item>Nadia's own lines and the earring at the foot of the stair (<see cref="NadiaEvening"/>): the player may pick
/// it up with the interact key while there is time, and nothing depends on it.</item>
/// <item>Opens with the <see cref="OpeningFilm"/>. While it runs the evening's clock stands still and she cannot walk; as
/// it ends, however it ends, she can. Nothing in it needs the case.</item>
/// <item>Every beat she hears in full goes into the run's prologue memory on the <c>Cases</c>
/// autoload.</item>
/// </list>
/// </summary>
public partial class PrologueScene : Node3D
{
    /// <summary>SWAP POINT: the villa branch's grand hall. When it exists it replaces the greybox.</summary>
    public const string VillaHallScene = "res://levels/villa/rooms/grand_hall.tscn";

    public const string ContentPath = "res://content/prologue/prologue.json";

    /// <summary>The agents' prologue profiles, one JSON file per agent, keyed by the speaker ID inside.</summary>
    public const string AgentsDir = "res://content/prologue/agents";

    /// <summary>What the agents' model is told of the reception.</summary>
    public const string AgentSettingPath = "res://content/prologue/setting.json";

    /// <summary>The words the evening turns on, which no agent may use in a line of its own.</summary>
    public const string UnsaidPath = "res://content/prologue/unsaid.json";

    /// <summary>Static NPC dialogue, one JSON file per NPC, loaded when present.</summary>
    public const string DialogueDir = "res://content/dialogue";

    /// <summary>The hall's marker in the open arch to the library.</summary>
    public const string LibraryArchMarker = "Door_hall_library";

    /// <summary>The hall's marker in the open door from the gallery to the upper landing.</summary>
    public const string LandingDoorMarker = "Door_gallery_landing";

    /// <summary>Middle of the office's inner window, in the depth of the hall's west wall over the gallery.</summary>
    private static readonly Vector3 OfficeWindow = new(-6.73f, 7.3f, -15.3f);

    private const float DefaultZoneRadius = 2.4f;
    private const float OpeningWidth = 1.8f;
    private const float StopHeight = 2.4f;

    /// <summary>How deep the hall's side of a doorway is, from its wall to the marker.</summary>
    private const float WallDepth = 0.25f;

    /// <summary>How long past its own length the film may hold the scene before it is stopped, in seconds.</summary>
    private const double FilmGrace = 5;

    /// <summary>Yassin, who sits facing the foot of the stair and saw her take the earring.</summary>
    private const string WitnessId = "static:S2";

    /// <summary>How long he looks after her, in seconds.</summary>
    private const double WitnessLooks = 3.5;

    private readonly ManualClock _clock = new();
    private readonly Dictionary<string, (Vector3 Centre, float Radius)> _zones = new(StringComparer.Ordinal);
    private Node3D _level = null!;
    private CanvasLayer _hud = null!;
    private ProgressCard _progress = null!;
    private SubtitleLayer _subtitles = null!;
    private InteractPrompt _prompt = null!;
    private HallEarring? _earring;

    /// <summary>The earring, while she looks at it from within reach and may still take it.</summary>
    private HallEarring? _reached;
    private Control _hudRoot = null!;
    private RainAmbience _rain = null!;
    private HallMurmur _murmur = null!;
    private double _filmFor;
    private bool _finished;
    private bool _left;
    private bool _changePending;
    private bool _sessionStopped;
    private bool _rtl;

    public static PrologueScene? Current { get; private set; }

    public PrologueSession Session { get; private set; } = null!;

    public PrologueDirector Director => Session.Director;

    public NadiaController Player { get; private set; } = null!;

    /// <summary>The acting: who has a face, and who is speaking.</summary>
    public SpeechActing Acting { get; private set; } = null!;

    /// <summary>Nadia's own lines, and the earring.</summary>
    public NadiaEvening Evening { get; private set; } = null!;

    /// <summary>The earring while it lies at the foot of the stair, else null.</summary>
    public HallEarring? Earring => _earring is { } earring && IsInstanceValid(earring) && Evening.EarringOnFloor ? earring : null;

    /// <summary>What the prompt offers now, a <c>ui.interact.*</c> key, or null.</summary>
    public string? Prompt => _prompt.Verb;

    /// <summary>The opening film: running at first, then null once it and its last words have gone.</summary>
    public OpeningFilm? Film { get; private set; }

    /// <summary>The pause card, while it is up.</summary>
    public PauseCard? Pause { get; private set; }

    /// <summary>Raised when she reaches the head of the stair and the scene starts fading to the discovery.</summary>
    public event Action? Finished;

    public double Now => _clock.Now;

    /// <summary>Whether Esc may pause: she is walking the hall, with no card over it and no fade under way.</summary>
    private bool CanPause => !_finished && !_left && Pause is null && Player.InputEnabled && !SceneFader.Instance.IsBusy;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        SettingsService.Instance.Changed -= OnSettingsChanged;
        StopSession();
        if (AudioMix.Instance is { } mix)
        {
            mix.SpeechPresence = null;
        }
        if (Current == this)
        {
            Current = null;
        }
    }

    public override void _Ready()
    {
        _level = LoadLevel();
        AddChild(_level);

        // A new prologue: nothing has been overheard yet in this run.
        CaseGenerationService.Instance.Memory.Clear();
        var content = LoadContent(ContentPath);
        var text = new GodotLineText();
        var gate = FindIn<StaticBody3D>("PrologueStairGate");
        if (gate is null)
        {
            GD.PushError("The level has no PrologueStairGate; the stair is not blocked.");
        }

        // The Tutorial plays offline from its first scene: its guests never ask for the network model.
        var (model, description) = CaseGenerationService.Instance.Mode == SaveMode.Tutorial
            ? (new ScriptedChatModel(), "scripted remarks (Tutorial)")
            : AgentModels.Create(LlmRole.Agents);
        GD.Print($"[agents] model: {description}");
        Session = new PrologueSession(
            content,
            _clock,
            text,
            gate is null ? new MissingGate() : new StairGate(gate),
            model,
            LoadAgents(content, problem => GD.PushError($"[prologue] {problem}")),
            LoadDialogue(),
            message => GD.Print($"[prologue] {message}"))
        {
            Locale = SettingsService.Instance.CurrentLocale.Code,
        };

        ShutOpening(this, LibraryArchMarker);
        ShutOpening(this, LandingDoorMarker);
        ScreenOfficeWindow();
        SpawnPlayer();
        SpawnNpcs(content);
        BindZones();
        BindExit();
        BuildHud(content);
        BuildEvening(text);
        _rain = new RainAmbience(RainAmbience.FindWindows(this));
        AddChild(_rain);
        _murmur = new HallMurmur(
            Director.Content.Groups.Where(g => _zones.ContainsKey(g.ZoneId)).Select(g => new HallMurmur.Table(g.Id, _zones[g.ZoneId].Centre, _zones[g.ZoneId].Radius)),
            () => Player.GlobalPosition,
            () => Director.FocusedGroupId,
            id => !Director.HasUnheard(id),
            () => _subtitles.SpeechPresence);
        AddChild(_murmur);
        if (AudioMix.Instance is { } mix)
        {
            mix.SpeechPresence = () => Math.Max(_subtitles.SpeechPresence, Film?.SpeechPresence ?? 0);
        }

        Director.BeatHeard += e =>
        {
            Remember(content, e);
            _progress.SetProgress(Director.Progress);
            _progress.Pulse();
        };
        Director.AllComplete += OnAllComplete;
        SettingsService.Instance.Changed += OnSettingsChanged;
        OpenWithFilm();
    }

    public override void _Process(double delta)
    {
        if (_finished && _changePending)
        {
            ChangeToDiscovery();
        }

        // Skipped, the prologue is over: no more conversation, and no more model calls.
        if (_left)
        {
            return;
        }

        if (Film is { Running: true } film)
        {
            WatchFilm(film, delta);
            return;
        }

        // Where rings overlap, she listens to the nearest table.
        Session.UpdatePlayerPosition(Player.GlobalPosition.X, Player.GlobalPosition.Z);
        Session.Update(delta);
        Player.Listening = Director.FocusedGroupId is not null;
        if (!_finished)
        {
            UpdateEvening();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        _reached = !_finished && !_left && Player.InputEnabled && Evening.CanPickUpEarring ? Interactable.Probe(Player.Camera, Player) as HallEarring : null;
        _prompt.Show(_reached?.VerbKey);
    }

    /// <summary>The interact key picks up the earring she looks at; Esc (or the pad's Start) while she has the walk puts the pause card up.</summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("interact") && Player.InputEnabled && _reached is { } reached && IsInstanceValid(reached))
        {
            GetViewport().SetInputAsHandled();
            reached.Activate();
            return;
        }

        if (PauseCard.IsRequest(@event) && CanPause)
        {
            GetViewport().SetInputAsHandled();
            OpenPause();
        }
    }

    /// <summary>Puts the opening film before the evening. If it cannot be made, the evening simply begins.</summary>
    private void OpenWithFilm()
    {
        Player.InputEnabled = false;
        _hudRoot.Modulate = Colors.Transparent;
        try
        {
            var film = new OpeningFilm(Player, _rain, _murmur);
            film.Ended += OnFilmEnded;
            film.TreeExited += () => Film = null;
            Film = film;
            AddChild(film);
        }
        catch (Exception exception)
        {
            GD.PushError($"[prologue] no opening film: {exception}");
            OnFilmEnded();
        }
    }

    /// <summary>Holds the evening while the film runs, and never lets it run past its time.</summary>
    private void WatchFilm(OpeningFilm film, double delta)
    {
        // Counted as the film counts, so a slow machine is not taken for a film that is stuck.
        _filmFor += SceneFader.Instance.IsBusy ? 0 : Math.Min(delta, OpeningFilm.LongestStep);
        if (_filmFor > film.Cut.Length + FilmGrace)
        {
            GD.PushError($"[prologue] the opening film has not ended after {_filmFor:0.0} s; it is stopped.");
            film.Stop();
        }
    }

    /// <summary>The evening begins: her view, the walk, and the order card fading in.</summary>
    private void OnFilmEnded()
    {
        Player.Camera.MakeCurrent();
        Player.InputEnabled = true;
        CreateTween().TweenProperty(_hudRoot, "modulate:a", 1f, 0.6);
    }

    /// <summary>Her own lines, the earring on the floor, and what becomes of it.</summary>
    private void BuildEvening(ILineText text)
    {
        var asides = new NadiaAsides(_clock, text, _subtitles) { Locale = Session.Locale };
        asides.BrokeOff += _subtitles.BreakOff;
        Session.PlayerEars = asides;
        Evening = new NadiaEvening(Director, asides);

        _earring = new HallEarring { Position = HallEarring.Spot };
        AddChild(_earring);
        _earring.Activated += _ => Evening.PickUpEarring();
        Evening.EarringGone += OnEarringGone;
    }

    private void UpdateEvening()
    {
        Evening.Update(Player.InputEnabled && !SceneFader.Instance.IsBusy && Film?.ShowsTitle is not true);
        if (!Evening.IsTooLate || Earring is not { } earring)
        {
            return;
        }

        earring.Fade();
        if (!earring.IsSeenBy(Player.Camera))
        {
            Evening.LoseSight();
        }
    }

    /// <summary>It is in her apron. If the player put it there, it is seen to go, and Yassin sees it too.</summary>
    private void OnEarringGone(bool byPlayer)
    {
        if (!byPlayer)
        {
            _earring?.QueueFree();
            return;
        }

        _earring?.Take(Player.Camera);
        ShowTag("ui.inspect.name.earring");
        if (Acting.Actor(WitnessId) is { } witness)
        {
            witness.LookAt(Player.Camera);
            GetTree().CreateTimer(WitnessLooks, processAlways: false).Timeout += () =>
            {
                if (IsInstanceValid(witness))
                {
                    witness.LookAt(null);
                }
            };
        }
    }

    /// <summary>What she has picked up, on a brush tag for two seconds: above the middle of the view, where no caption reaches.</summary>
    private void ShowTag(string key)
    {
        var holder = new CenterContainer { Name = "PickedUp", MouseFilter = Control.MouseFilterEnum.Ignore, LayoutDirection = Direction(_rtl), Modulate = new Color(1, 1, 1, 0) };
        _hudRoot.AddChild(holder);
        holder.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        holder.OffsetTop = holder.OffsetBottom = -104;
        holder.GrowHorizontal = Control.GrowDirection.Both;
        holder.GrowVertical = Control.GrowDirection.Begin;
        holder.AddChild(new BrushTag(key, "Tag", 1.2f));
        var tween = holder.CreateTween();
        tween.TweenProperty(holder, "modulate:a", 1f, 0.25);
        tween.TweenInterval(2.0);
        tween.TweenProperty(holder, "modulate:a", 0f, 0.5);
        tween.TweenCallback(Callable.From(holder.QueueFree));
    }

    /// <summary>Puts the pause card up: the scene stops, she stands still and the mouse is free, until Resume.</summary>
    public void OpenPause()
    {
        if (!CanPause)
        {
            return;
        }

        // The film's last words may be up still; stopped with the scene, they would stay over the card.
        Film?.QueueFree();
        var walking = Player.InputEnabled;
        Player.InputEnabled = false;
        Pause = new PauseCard();
        Pause.Resumed += () =>
        {
            Pause = null;
            Player.InputEnabled = walking;
            Input.MouseMode = Input.MouseModeEnum.Captured;
        };
        _hud.AddChild(Pause);
    }

    /// <summary>Keeps a beat she heard in full in the run's prologue memory.</summary>
    public static void Remember(PrologueContent content, BeatHeardEvent heard)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(heard);
        CaseGenerationService.Instance.Memory.Record(OverheardBeat.Of(content, heard.GroupId, heard.Beat));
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

    /// <summary>
    /// The agents' setting, unsaid words and profiles. A missing or broken file is reported as an error and leaves
    /// whoever needed it to his written lines (see <see cref="PrologueAgents.Load"/>): the prologue always plays.
    /// </summary>
    public static PrologueAgents? LoadAgents(PrologueContent content, Action<string> error)
    {
        var files = DirAccess.DirExistsAbsolute(AgentsDir) ? DirAccess.GetFilesAt(AgentsDir) : [];
        return PrologueAgents.Load(
            content.Groups.SelectMany(g => g.AgentSpeakers),
            AgentSettingPath,
            UnsaidPath,
            files.Where(n => n.EndsWith(".json", StringComparison.Ordinal)).Select(n => $"{AgentsDir}/{n}"),
            ReadText,
            error);
    }

    private static string ReadText(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read)
            ?? throw new IOException($"Could not open {path}: {FileAccess.GetOpenError()}");
        return file.GetAsText();
    }

    private static List<StaticNpcDef> LoadDialogue()
    {
        var definitions = new List<StaticNpcDef>();
        if (!DirAccess.DirExistsAbsolute(DialogueDir))
        {
            return definitions;
        }

        foreach (var name in DirAccess.GetFilesAt(DialogueDir).Where(n => n.EndsWith(".json", StringComparison.Ordinal)))
        {
            var path = $"{DialogueDir}/{name}";
            try
            {
                using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
                var definition = StaticDialogueLoader.Parse(file.GetAsText());
                foreach (var problem in StaticDialogueLoader.Validate(definition))
                {
                    GD.PushWarning($"{path}: {problem}");
                }

                definitions.Add(definition);
            }
            catch (DialogueFormatException exception)
            {
                GD.PushError($"{path}: {exception.Message}");
            }
        }

        return definitions;
    }

    /// <summary>
    /// Shuts one of the hall's open doorways, for a scene that does not load the room behind it: there is no floor beyond,
    /// and the garden would show where that room should be. The leaves are those of the same door in the wall opposite,
    /// turned round. It is done by the scene, not in the hall, because the investigation loads those rooms too and lets the
    /// player through.
    /// </summary>
    internal static void ShutOpening(Node3D scene, string marker)
    {
        StopOpening(scene, marker);
        var (key, head) = marker == LibraryArchMarker ? ("hall_salon", "Hall_SalonLattice") : ("gallery_east_corridor", null);
        if (scene.FindChild(marker, recursive: true, owned: false) is not Node3D opening
            || scene.FindChild($"Door_{key}", recursive: true, owned: false) is not Node3D opposite
            || scene.FindChild($"Swing_{key}", recursive: true, owned: false) is not VillaDoor door)
        {
            GD.PushError($"The level has no door {key} to shut {marker} with.");
            return;
        }

        var across = opening.GlobalTransform * new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero) * opposite.GlobalTransform.AffineInverse();
        Node?[] parts =
        [
            .. door.Leaves.Select(door.GetNodeOrNull), door.GetNodeOrNull(door.Dark), door.GetNodeOrNull("Shut"),
            head is null ? null : scene.FindChild(head, recursive: true, owned: false),
        ];
        foreach (var part in parts.OfType<Node3D>())
        {
            var copy = (Node3D)part.Duplicate();
            copy.Name = $"{part.Name}_{marker}";
            scene.AddChild(copy);
            copy.GlobalTransform = across * part.GlobalTransform;
        }

        // The threshold, too, belongs to the room behind: without it the garden shows under the leaves.
        var threshold = new MeshInstance3D
        {
            Name = $"Threshold_{marker}",
            Mesh = new PlaneMesh { Size = new Vector2(WidthOf(opening), WallDepth), Material = GD.Load<Material>("res://art/rooms/materials/M_MarbleWhite.tres") },
        };
        scene.AddChild(threshold);
        threshold.GlobalTransform = opening.GlobalTransform.TranslatedLocal(new Vector3(0, 0, -WallDepth / 2));
    }

    /// <summary>
    /// The lattice in the office's inner window on to the west gallery, with darkness behind it. Both belong to the office,
    /// which this scene does not load either.
    /// </summary>
    private void ScreenOfficeWindow()
    {
        var lattice = (BaseMaterial3D)GD.Load<Material>("res://art/rooms/materials/M_Mashrabiya.tres").Duplicate();
        lattice.Uv1Scale = new Vector3(2f, 3.6f, 1f);
        var dark = GD.Load<Material>("res://art/rooms/materials/M_Void.tres");
        foreach (var (material, depth) in new[] { (lattice, 0f), (dark, 0.05f) })
        {
            AddChild(new MeshInstance3D
            {
                Name = depth > 0 ? "OfficeWindowDark" : "OfficeWindowLattice",
                Mesh = new QuadMesh { Size = new Vector2(1f, 1.8f), Material = material },
                Position = OfficeWindow + (Vector3.Left * depth),
                Rotation = new Vector3(0, Mathf.Pi / 2, 0),
            });
        }
    }

    /// <summary>An invisible stop across one of the hall's doorways.</summary>
    private static void StopOpening(Node3D scene, string marker)
    {
        if (scene.FindChild(marker, recursive: true, owned: false) is not Node3D opening)
        {
            GD.PushError($"The level has no {marker}; that doorway is not blocked.");
            return;
        }

        // The marker stands on the floor at the middle of the opening, facing through it; the stop laps the jambs.
        var stop = new StaticBody3D { Name = $"Stop_{marker}" };
        stop.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(WidthOf(opening) + 0.1f, StopHeight, 0.12f) },
            Position = new Vector3(0, StopHeight / 2, 0),
        });
        scene.AddChild(stop);
        stop.GlobalTransform = opening.GlobalTransform;
    }

    private static float WidthOf(Node3D opening) => opening.HasMeta("width") ? opening.GetMeta("width").AsSingle() : OpeningWidth;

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
        ServeFlutes();
    }

    /// <summary>
    /// Four full flutes for the reception, on the left of the tray: clear of her hand, and of the middle of the view, where
    /// the player looks for the earring. Never two: that is the order upstairs, and the trays must be told apart.
    /// </summary>
    private void ServeFlutes() => new Glassware().Serve(
        Player.Tray,
        ("Flute_1", new Vector2(0.13f, 0.035f)),
        ("Flute_2", new Vector2(0.07f, 0.115f)),
        ("Flute_3", new Vector2(0.058f, 0.03f)),
        ("Flute_4", new Vector2(0.105f, -0.055f)));

    private void SpawnNpcs(PrologueContent content)
    {
        var npcs = new Node3D { Name = "Npcs" };
        AddChild(npcs);
        Acting = new SpeechActing { Name = "SpeechActing" };
        AddChild(Acting);
        PopulateHall(_level, npcs, content, Acting);
        Acting.AttachPrologue(Director, () => _clock.Now);
    }

    /// <summary>
    /// Seats the content's speakers on their markers in <paramref name="level"/>, then fillers on
    /// every remaining seat, stand and filler spot, under <paramref name="parent"/>. A speaker
    /// whose display name is one of the party's (<see cref="InvestigationCast.IdForNameKey"/>) is
    /// that character's model; everyone else is a stand-in. With <paramref name="acting"/>, each
    /// speaker joins it with their group.
    /// </summary>
    public static void PopulateHall(Node level, Node3D parent, PrologueContent content, SpeechActing? acting = null)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(content);
        var used = new HashSet<string>(StringComparer.Ordinal);

        // Guests are dressed in the order they are placed, so neighbours never look alike.
        var dealt = 0;
        foreach (var group in content.Groups)
        {
            foreach (var (speaker, markerName) in group.Seats)
            {
                if (level.FindChild(markerName, recursive: true, owned: false) is Node3D marker && used.Add(markerName))
                {
                    var seated = markerName.StartsWith("NpcSeat_", StringComparison.Ordinal);
                    var body = Body(content, speaker, seated, parent, ref dealt);
                    Place(parent, body, marker, seated);
                    if (body is CharacterActor actor)
                    {
                        acting?.AddActor(speaker, actor, group.Id, [.. group.Seats.Keys]);
                    }
                    else
                    {
                        acting?.AddBody(speaker, body, group.Id);
                    }
                }
                else
                {
                    GD.PushWarning($"No free marker '{markerName}' for {speaker}.");
                }
            }
        }

        // Fillers on every remaining seat, stand and filler spot.
        var index = 0;
        foreach (var marker in level.FindChildren("*", "Node3D", recursive: true, owned: false).OfType<Node3D>())
        {
            var name = marker.Name.ToString();

            // Filler spots at seat height (the lounge's sofa and bergeres) are seats too.
            var seated = name.StartsWith("NpcSeat_", StringComparison.Ordinal)
                || (name.StartsWith("FillerSpot_", StringComparison.Ordinal) && marker.Position.Y > 0.3f);
            if ((seated || name.StartsWith("NpcStand_", StringComparison.Ordinal) || name.StartsWith("FillerSpot_", StringComparison.Ordinal)) && used.Add(name))
            {
                var id = $"filler:background_{index++}";
                Place(parent, new FillerGuest(id, seated, GuestWardrobe.ForGuest(dealt++, seated)), marker, seated);
            }
        }
    }

    /// <summary>Reads the prologue's content file (the hall's, or the door's).</summary>
    public static PrologueContent LoadContent(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read)
            ?? throw new InvalidOperationException($"Could not open {path}: {FileAccess.GetOpenError()}");
        return PrologueContentParser.Parse(file.GetAsText());
    }

    /// <summary>The party member's model (loaded); the lady's table's and the guests' bodies; a stand-in for anyone else or a model that will not load.</summary>
    private static Node3D Body(PrologueContent content, string speaker, bool seated, Node3D parent, ref int dealt)
    {
        if (content.SpeakerNames.TryGetValue(speaker, out var key) && InvestigationCast.IdForNameKey(key) is { } id)
        {
            var actor = new CharacterActor(id, seated, parent.GetChildCount());
            if (actor.Load())
            {
                return actor;
            }

            actor.Free();
        }

        if (FillerGuest.ModelFor(speaker) is { } model)
        {
            var actor = new CharacterActor(model, seated, parent.GetChildCount());
            if (actor.Load())
            {
                return actor;
            }

            actor.Free();
        }

        return SpeakerIds.IsFiller(speaker) ? new FillerGuest(speaker, seated, GuestWardrobe.ForGuest(dealt++, seated)) : new StandInNpc(speaker, seated);
    }

    private static void Place(Node3D parent, Node3D npc, Node3D marker, bool seated)
    {
        parent.AddChild(npc);
        var forward = -marker.GlobalBasis.Z;
        npc.GlobalPosition = marker.GlobalPosition;
        npc.Rotation = new Vector3(0, Mathf.Atan2(-forward.X, -forward.Z), 0);
        if (!seated)
        {
            PersonBody.Stand(npc);
        }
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
            Director.SetZoneCentre(id, zone.GlobalPosition.X, zone.GlobalPosition.Z);
            zone.Monitoring = true;
            zone.CollisionMask |= 1;
            zone.BodyEntered += body =>
            {
                if (body == Player)
                {
                    Session.PlayerEnteredZone(id);
                }
            };
            zone.BodyExited += body =>
            {
                if (body == Player)
                {
                    Session.PlayerExitedZone(id);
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
        _rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        root.LayoutDirection = Direction(_rtl);
        _hud.AddChild(root);
        _hudRoot = root;

        _subtitles = new SubtitleLayer(() => _clock.Now, Audibility, content.SpeakerNames);
        root.AddChild(_subtitles);
        _prompt = new InteractPrompt { HasAimDot = false, HangsAbove = true };
        root.AddChild(_prompt);

        _progress = new ProgressCard();
        root.AddChild(_progress);
        _progress.AnchorLeft = _progress.AnchorRight = 0;
        _progress.AnchorTop = _progress.AnchorBottom = 0;
        _progress.OffsetLeft = _progress.OffsetRight = 64;
        _progress.OffsetTop = _progress.OffsetBottom = 56;
        _progress.SetProgress(Director.Progress);
    }

    private static Control.LayoutDirectionEnum Direction(bool rtl) =>
        rtl ? Control.LayoutDirectionEnum.Rtl : Control.LayoutDirectionEnum.Ltr;

    /// <summary>A locale switched mid-scene: new lines speak it, and the HUD flips its layout at once.</summary>
    private void OnSettingsChanged(GameSettings settings)
    {
        var locale = SettingsService.Instance.CurrentLocale;
        Session.Locale = Evening.Asides.Locale = locale.Code;
        Earring?.Still(settings.ReducedMotion);
        if (locale.IsRightToLeft == _rtl)
        {
            return;
        }

        _rtl = locale.IsRightToLeft;
        foreach (var control in _hud.FindChildren("*", "Control", recursive: true, owned: false).OfType<Control>())
        {
            if (control == _hudRoot || control.LayoutDirection != Control.LayoutDirectionEnum.Inherited)
            {
                control.LayoutDirection = Direction(_rtl);
            }
        }

        _progress.SetProgress(Director.Progress);
    }

    /// <summary>How clearly she hears a group: full near its centre, still clear (0.85) at the zone's edge, gone outside.</summary>
    private float Audibility(string? groupId)
    {
        if (groupId is null)
        {
            return Director.FocusedGroupId is null ? 0.7f : 0f;
        }

        if (groupId == NadiaAsides.GroupId)
        {
            return 1f;
        }

        if (Director.FocusedGroupId != groupId)
        {
            return 0f;
        }

        var (centre, radius) = Zone(groupId);
        var offset = Player.GlobalPosition - centre;
        var distance = new Vector2(offset.X, offset.Z).Length();
        return Mathf.Lerp(1f, 0.85f, Mathf.SmoothStep(radius * 0.7f, radius, distance));
    }

    private void OnAllComplete()
    {
        var toast = new BrushTag("ui.prologue.stair_open", "PanelHeader") { Name = "StairToast", Modulate = new Color(1, 1, 1, 0) };
        var holder = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        holder.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        holder.OffsetTop = 150;
        holder.GrowHorizontal = Control.GrowDirection.Both;
        holder.LayoutDirection = Direction(_rtl);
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
        if (_finished || _left)
        {
            return;
        }

        _finished = true;
        Player.InputEnabled = false;
        _subtitles.Visible = false;
        _prompt.Visible = false;
        _progress.Visible = false;
        DiscoveryScene.StillToSay = Evening.LeaveHall();
        Finished?.Invoke();
        _changePending = true;
        ChangeToDiscovery();
    }

    /// <summary>Mid-fade the fader ignores a change: it is tried again each frame until it takes.</summary>
    private void ChangeToDiscovery()
    {
        if (SceneFader.Instance.IsBusy)
        {
            return;
        }

        _changePending = false;
        SceneFader.Instance.ChangeScene(DiscoveryScene.ScenePath);
    }

    /// <summary>Stops the session once: its agents' thoughts are cancelled.</summary>
    private void StopSession()
    {
        if (_sessionStopped || Session is null)
        {
            return;
        }

        _sessionStopped = true;
        Session.Dispose();
    }

    /// <summary>Used when a level lacks the gate: the stair is then never blocked.</summary>
    private sealed class MissingGate : IStairGate
    {
        public void Open()
        {
        }
    }
}
