using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Core;
using Concessionaire.Game.Debug;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The investigation: the whole house (both floors, through <c>villa.tscn</c>, with its
/// atmosphere, exterior and rain), sealed for the night. The investigator walks it in first
/// person; each puzzle waits on its slot marker as a prop from the kit, and the five people of
/// the case stand (or sit) on their spots with their names over their heads. Every marker is a
/// <see cref="Marker3D"/> in <c>investigation.tscn</c>: the room scenes are not touched.
/// <para>
/// It plays <see cref="CaseGenerationService.ActiveCase"/>: the offline tutorial with no model,
/// or a campaign case on the configured network model, with the ordinary interactive budget
/// (never the long timeout and large token budget the case was written with), and its
/// judgements capped at <see cref="LearningEvaluator.DefaultCallTimeout"/>. A <c>--case=</c> debug
/// case is played on the <see cref="DebugChatModel"/>, with no network. The
/// <see cref="InvestigationSession"/> is built here and updated every frame.
/// </para>
/// <para>
/// Debug builds only: <c>--view=NAME</c> stands the investigator at the <c>DebugView_NAME</c>
/// marker, for captures.
/// </para>
/// </summary>
public partial class InvestigationScene : Node3D
{
    public const string ScenePath = "res://scenes/investigation/investigation.tscn";
    public const string AgentsFolder = "res://content/investigation/agents/";
    public const string MenuScene = "res://scenes/main_menu.tscn";

    /// <summary>A verdict, its feedback and a hint fit easily; an agent's turn budget may not.</summary>
    private const int JudgeTokens = 1024;

    private readonly ManualClock _clock = new();
    private readonly Dictionary<string, PuzzleProp> _props = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CaseNpc> _npcs = new(StringComparer.Ordinal);
    private CanvasLayer _hud = null!;
    private Control _tags = null!;
    private PuzzlePanel _puzzle = null!;
    private ConversationPanel _talk = null!;
    private EvidenceBoard _board = null!;
    private AccusationPanel _accuse = null!;
    private Control _boardHint = null!;
    private CaseTemplate? _template;
    private PauseCard? _pause;

    public static InvestigationScene? Current { get; private set; }

    /// <summary>The session being played, or null if the case could not be opened.</summary>
    public InvestigationSession? Session { get; private set; }

    public InvestigatorController Player { get; private set; } = null!;

    public InteractPrompt Prompt { get; private set; } = null!;

    /// <summary>The player's puzzles: answers being judged and verdicts still to show. Null with no session.</summary>
    public PuzzleDesk? Desk { get; private set; }

    public PuzzlePanel PuzzlePanel => _puzzle;

    public ConversationPanel ConversationPanel => _talk;

    public EvidenceBoard Board => _board;

    public AccusationPanel AccusationPanel => _accuse;

    /// <summary>Whether a panel is up, with the walker paused under it.</summary>
    public bool PanelOpen => _puzzle.OpenSlot is not null || _talk.OpenNpc is not null || _board.IsOpen || _accuse.IsOpen;

    /// <summary>The pause card, while it is up.</summary>
    public PauseCard? Pause => _pause;

    /// <summary>The error card, when the case could not be opened.</summary>
    public CaseWaitCard? FailureCard { get; private set; }

    /// <summary>The puzzle props, by slot id.</summary>
    public IReadOnlyDictionary<string, PuzzleProp> Props => _props;

    /// <summary>The people in the house, by persona id.</summary>
    public IReadOnlyDictionary<string, CaseNpc> Npcs => _npcs;

    /// <summary>The investigator examined a puzzle's prop (its slot id). The puzzle panel opens on it.</summary>
    public event Action<string>? PropExamined;

    /// <summary>The investigator spoke to someone (their persona id). The conversation panel opens on it.</summary>
    public event Action<string>? NpcApproached;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        Session?.Dispose();
        Session = null;
        if (Current == this)
        {
            Current = null;
        }
    }

    public override void _Ready()
    {
        // The prologue's stair gate is not part of the investigation: the house is open.
        FindChild("PrologueStairGate", recursive: true, owned: false)?.QueueFree();
        AddChild(new RainAmbience(RainAmbience.FindWindows(this)));
        BuildHud();

        var cases = CaseGenerationService.Instance;
        if (cases.ActiveCase is not { } c || !Open(cases, c, out var template))
        {
            ShowOpenFailure();
            return;
        }

        _template = template;
        SpawnPlayer();
        PlaceProps(template);
        PlaceNpcs(template, cases);
        AttachPanels();
        if (OS.IsDebugBuild())
        {
            ApplyDebugView();
            if (DebugArg("open") is { Length: > 0 })
            {
                AddChild(new PanelDriver(this));
            }
        }
    }

    public override void _Process(double delta) => Session?.Update(delta);

    /// <summary>
    /// Tab (or the pad's Back) puts the evidence board up, and Esc (or the pad's Start) the pause card, unless a
    /// panel is open: a panel takes its own Esc, to put itself down, before this sees it.
    /// </summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (Session is null || PanelOpen || _pause is not null || SceneFader.Instance.IsBusy)
        {
            return;
        }

        var tab = @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Tab }
            || @event is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Back };
        if (tab)
        {
            GetViewport().SetInputAsHandled();
            OpenBoard();
        }
        else if (PauseCard.IsRequest(@event))
        {
            GetViewport().SetInputAsHandled();
            OpenPause();
        }
    }

    /// <summary>Puts the pause card up, as Esc does when no panel is open: the house stops, and the mouse is free.</summary>
    public void OpenPause()
    {
        if (Session is null || PanelOpen || _pause is not null)
        {
            return;
        }

        SetPanelOpen(true);
        _pause = new PauseCard();
        _pause.Resumed += () =>
        {
            _pause = null;
            SetPanelOpen(false);
        };
        _hud.AddChild(_pause);
    }

    private static string ReadText(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read)
            ?? throw new IOException($"Could not open {path}: {FileAccess.GetOpenError()}");
        return file.GetAsText();
    }

    private static string? DebugArg(string name)
    {
        var prefix = "--" + name + "=";
        return OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
    }

    /// <summary>Builds the session for the case: offline for the tutorial, on a model otherwise.</summary>
    private bool Open(CaseGenerationService cases, GeneratedCase c, out CaseTemplate template)
    {
        void Log(string message) => GD.Print($"[investigation] {message}");
        var locale = SettingsService.Instance.CurrentLocale.Code;
        try
        {
            if (cases.Tutorial is { } tutorial && ReferenceEquals(tutorial.Case, c))
            {
                template = tutorial.Template;
                Session = tutorial.StartSession(_clock, Log);
                GD.Print($"[investigation] the tutorial, offline ({c.Locale})");
            }
            else
            {
                template = CaseJson.DeserializeTemplate(ReadText(CaseGenerationService.TemplatePath));
                var compiled = Compile(c, template);
                if (Models(cases) is not ({ } model, { } judge))
                {
                    GD.PushError("[investigation] there is no model to play the case on.");
                    return false;
                }

                Session = new InvestigationSession(c, template, compiled, model, judge, _clock, cases.PrologueLines, log: Log);
                GD.Print($"[investigation] \"{c.Topic}\" ({c.Locale}), {cases.PrologueLines.Count} prologue lines remembered");
            }
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or InvalidOperationException
            or FormatException or System.Text.Json.JsonException or CaseGenerationException)
        {
            GD.PushError($"[investigation] the case could not be opened: {exception.Message}");
            template = null!;
            return false;
        }

        Session.Locale = locale;
        return true;
    }

    private static CompiledCase Compile(GeneratedCase c, CaseTemplate template)
    {
        var testimony = template.StaticNpcs.ToDictionary(
            n => n.NpcId, n => StaticDialogueLoader.Parse(ReadText(n.TestimonyDialoguePath)), StringComparer.Ordinal);
        var profiles = template.Agents.ToDictionary(
            id => id, id => AgentProfile.FromJson(ReadText(AgentsFolder + id + ".json")), StringComparer.Ordinal);
        return CaseCompiler.Compile(c, template, testimony, profiles, new GodotLineText());
    }

    /// <summary>
    /// The agents' model and the judge: for a debug case, the offline debug model; else fresh network models with
    /// the interactive options from <c>llm.json</c>, the judge's with room for a verdict and a hint. Null when no
    /// network model is configured.
    /// </summary>
    private static (IChatModel Agents, ILearningJudge Judge)? Models(CaseGenerationService cases)
    {
        if (cases.IsDebugCase && OS.IsDebugBuild())
        {
            GD.Print("[investigation] debug case: playing on the debug model, with no network");
            var delay = DebugArg("model-delay") is { } d && double.TryParse(d, System.Globalization.CultureInfo.InvariantCulture, out var seconds)
                ? TimeSpan.FromSeconds(seconds)
                : TimeSpan.Zero;
            var fail = OS.GetCmdlineUserArgs().Contains("--model-fail");
            var failAccusations = OS.GetCmdlineUserArgs().Contains("--accuse-fail");
            var debug = new DebugChatModel { Delay = delay, FailVerdicts = fail, FailAccusations = failAccusations };
            return (debug, new LearningEvaluator(debug));
        }

        var (network, description) = AgentModels.CreateNetwork();
        var (judgeModel, _) = AgentModels.CreateNetwork(o => o with { MaxTokens = Math.Max(o.MaxTokens, JudgeTokens) });
        if (network is null || judgeModel is null)
        {
            GD.PushWarning($"[investigation] no network model: {description}");
            return null;
        }

        GD.Print($"[investigation] model: {description}");
        return (network, new LearningEvaluator(judgeModel, LearningEvaluator.DefaultCallTimeout));
    }

    private T? Marker<T>(string name)
        where T : Node => FindChild(name, recursive: true, owned: false) as T;

    private void SpawnPlayer()
    {
        Player = new InvestigatorController { Name = "Investigator" };
        AddChild(Player);
        if (Marker<Marker3D>("PlayerStart_investigation") is { } start)
        {
            Player.PlaceAt(start.GlobalPosition, Heading(start));
        }
        else
        {
            GD.PushError("[investigation] the scene has no PlayerStart_investigation marker.");
        }

        Player.FocusChanged += focus => Prompt.Show(focus?.VerbKey);
    }

    /// <summary>The yaw a marker faces (its -Z), ignoring any tilt.</summary>
    private static float Heading(Node3D marker)
    {
        var forward = -marker.GlobalBasis.Z;
        return Mathf.Atan2(-forward.X, -forward.Z);
    }

    private void PlaceProps(CaseTemplate template)
    {
        var parent = new Node3D { Name = "Puzzles" };
        AddChild(parent);
        foreach (var slot in template.Slots)
        {
            if (Marker<Marker3D>(slot.Marker) is not { } marker)
            {
                GD.PushError($"[investigation] no marker '{slot.Marker}' for {slot.Id} ({slot.RoomId}).");
                continue;
            }

            var prop = new PuzzleProp(slot.Id, slot.Type);
            parent.AddChild(prop);
            prop.GlobalPosition = marker.GlobalPosition;
            // The kit's props face +Z; the marker's -Z says which way the prop should face.
            prop.Rotation = new Vector3(0, Heading(marker) + Mathf.Pi, 0);
            prop.Activated += _ => Examine(slot.Id);
            _props.Add(slot.Id, prop);
        }
    }

    private void PlaceNpcs(CaseTemplate template, CaseGenerationService cases)
    {
        var parent = new Node3D { Name = "People" };
        AddChild(parent);
        var locale = SettingsService.Instance.CurrentLocale.Code;
        foreach (var id in template.Agents.Concat(template.StaticNpcs.Select(n => n.NpcId)))
        {
            if (Marker<Marker3D>("NpcSpot_" + id) is not { } spot)
            {
                GD.PushError($"[investigation] no marker 'NpcSpot_{id}'.");
                continue;
            }

            var name = cases.Tutorial is { } tutorial ? tutorial.DisplayName(id, locale) : InvestigationCast.NameKey(id);
            var seated = spot.HasMeta("seated") && spot.GetMeta("seated").AsBool();
            var npc = new CaseNpc(id, name, seated, template.Agents.Contains(id));
            parent.AddChild(npc);
            npc.GlobalPosition = spot.GlobalPosition;
            npc.Rotation = new Vector3(0, Heading(spot), 0);
            _tags.AddChild(npc.Tag);
            npc.Activated += _ => Approach(id);
            _npcs.Add(id, npc);
        }
    }

    private void BuildHud()
    {
        var hud = _hud = new CanvasLayer { Name = "Hud", Layer = 10 };
        AddChild(hud);
        _tags = new Control { Name = "NameTags", MouseFilter = Control.MouseFilterEnum.Ignore };
        _tags.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hud.AddChild(_tags);
        Prompt = new InteractPrompt();
        hud.AddChild(Prompt);
        _puzzle = GD.Load<PackedScene>(PuzzlePanel.ScenePath).Instantiate<PuzzlePanel>();
        hud.AddChild(_puzzle);
        _talk = GD.Load<PackedScene>(ConversationPanel.ScenePath).Instantiate<ConversationPanel>();
        hud.AddChild(_talk);
        _board = GD.Load<PackedScene>(EvidenceBoard.ScenePath).Instantiate<EvidenceBoard>();
        hud.AddChild(_board);
        _accuse = GD.Load<PackedScene>(AccusationPanel.ScenePath).Instantiate<AccusationPanel>();
        hud.AddChild(_accuse);
        _puzzle.Closed += () => SetPanelOpen(false);
        _talk.Closed += () => SetPanelOpen(false);
        _board.Closed += () => SetPanelOpen(false);
        _board.AccuseRequested += OpenAccusation;
        _accuse.Closed += withdrawn =>
        {
            // Not yet: back to the board, as it was, saying so if an accusation was withdrawn unused.
            _board.Open(withdrawn ? "ui.accuse.withdrawn" : null);
        };
        _accuse.Judged += EndCase;
        _boardHint = BoardHint();
        hud.AddChild(_boardHint);
    }

    /// <summary>"Tab  Evidence board", small in the bottom corner while walking, in the menu's hint style.</summary>
    private static Control BoardHint()
    {
        var pair = new HBoxContainer { Name = "BoardHint", MouseFilter = Control.MouseFilterEnum.Ignore };
        pair.AddThemeConstantOverride("separation", 10);
        pair.AnchorLeft = pair.AnchorRight = 1f;
        pair.AnchorTop = pair.AnchorBottom = 1f;
        pair.GrowHorizontal = Control.GrowDirection.Begin;
        pair.GrowVertical = Control.GrowDirection.Begin;
        pair.OffsetLeft = pair.OffsetRight = -90f;
        pair.OffsetTop = pair.OffsetBottom = -50f;
        pair.AddChild(new Label
        {
            // Key names stay Latin, in capitals, as the menu's hint bar sets them.
            Text = TranslationServer.Translate("ui.key.tab").ToString().ToUpperInvariant(),
            AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
            ThemeTypeVariation = "HintKey",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TextDirection = Control.TextDirection.Ltr,
        });
        pair.AddChild(new Label
        {
            Text = "ui.hint.board",
            ThemeTypeVariation = "HintLabel",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        });
        return pair;
    }

    private void AttachPanels()
    {
        Desk = new PuzzleDesk(Session!);
        _puzzle.Attach(Session!, Desk);
        _talk.Attach(Session!, NameOf);
        _board.Attach(Session!, NameOf);
        _accuse.Attach(Session!, NameOf);
        if (SettingsService.Instance.CurrentLocale.IsRightToLeft)
        {
            _boardHint.LayoutDirection = Control.LayoutDirectionEnum.Rtl;
        }
    }

    /// <summary>A person's name: text in the player's language for the tutorial, else a translation key.</summary>
    private string NameOf(string id) => _npcs.TryGetValue(id, out var npc) ? npc.DisplayName : InvestigationCast.NameKey(id);

    /// <summary>
    /// A panel is up: the walker stands still and lets go of the mouse, and the name tags and the
    /// prompt step aside. Closing it gives the walk and the mouse back.
    /// </summary>
    private void SetPanelOpen(bool open)
    {
        Player.InputEnabled = !open;
        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        _tags.Visible = !open;
        Prompt.Visible = !open;
        _boardHint.Visible = !open;
    }

    /// <summary>Puts the evidence board up, as Tab does.</summary>
    public void OpenBoard()
    {
        if (Session is null || PanelOpen)
        {
            return;
        }

        SetPanelOpen(true);
        _board.Open();
    }

    /// <summary>The board makes way for the accusation.</summary>
    private void OpenAccusation()
    {
        if (Session is not { AccusationMade: false })
        {
            return;
        }

        _board.Close(quiet: true);
        _accuse.Open();
    }

    /// <summary>The accusation is judged: the case is over, and the debrief takes the stage.</summary>
    private void EndCase(DebriefData debrief)
    {
        if (Session is not { } session || CaseGenerationService.Instance.ActiveCase is not { } c || _template is null)
        {
            // Nothing to debrief from: don't leave the panel locked over the house.
            GD.PushError("[investigation] the case ended with no active case to debrief; back to the menu.");
            SceneFader.Instance.ChangeScene(MenuScene);
            return;
        }

        var names = session.Suspects.ToDictionary(id => id, NameOf, StringComparer.Ordinal);
        var found = session.Evidence.Select(e => e.EvidenceId).ToHashSet(StringComparer.Ordinal);
        DebriefScreen.Pending = new DebriefView(debrief, names, found, _template.Slots, c.Topic);
        SceneFader.Instance.ChangeScene(DebriefScreen.ScenePath);
    }

    /// <summary>Picks up a puzzle, as examining its prop does.</summary>
    public void OpenPuzzle(string slotId)
    {
        if (Session is null || PanelOpen || !_props.TryGetValue(slotId, out var prop))
        {
            return;
        }

        SetPanelOpen(true);
        _puzzle.Open(slotId, prop.Type);
    }

    /// <summary>Starts talking to someone, as approaching them does.</summary>
    public void OpenConversation(string npcId)
    {
        if (Session is null || PanelOpen || !_npcs.ContainsKey(npcId))
        {
            return;
        }

        SetPanelOpen(true);
        _talk.Open(npcId);
        if (_talk.OpenNpc is null)
        {
            SetPanelOpen(false);
        }
    }

    private void Examine(string slotId)
    {
        if (Session is not { } session)
        {
            return;
        }

        var puzzle = session.CurrentPuzzle(slotId);
        GD.Print($"[investigation] examined {slotId}: {puzzle.PropText[..Math.Min(80, puzzle.PropText.Length)]}");
        PropExamined?.Invoke(slotId);
        OpenPuzzle(slotId);
    }

    private void Approach(string npcId)
    {
        GD.Print($"[investigation] spoke to {npcId}");
        NpcApproached?.Invoke(npcId);
        OpenConversation(npcId);
    }

    /// <summary>
    /// The case could not be opened: the error card says so, over the empty house, and its Back to menu (or Esc)
    /// cancels the case and goes back to the menu.
    /// </summary>
    private void ShowOpenFailure()
    {
        GD.PushWarning("[investigation] no case to investigate; showing the error card.");
        _tags.Visible = false;
        Prompt.Visible = false;
        _boardHint.Visible = false;
        FailureCard = new CaseWaitCard { OpenFailed = true };
        _hud.AddChild(FailureCard);
    }

    /// <summary>TEST TOOL: <c>--view=NAME</c> stands the investigator at the <c>DebugView_NAME</c> marker.</summary>
    private void ApplyDebugView()
    {
        if (DebugArg("view") is not { Length: > 0 } view)
        {
            return;
        }

        if (Marker<Marker3D>("DebugView_" + view) is not { } marker)
        {
            GD.PushError($"[investigation] --view={view}: there is no DebugView_{view} marker.");
            return;
        }

        var forward = -marker.GlobalBasis.Z;
        var pitch = Mathf.Asin(Mathf.Clamp(forward.Y, -1f, 1f));
        Player.PlaceAt(marker.GlobalPosition, Heading(marker), pitch);
    }
}
