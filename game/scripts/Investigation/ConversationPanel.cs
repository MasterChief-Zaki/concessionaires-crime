using System;
using System.Collections.Generic;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Seam;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// Talking to someone in the house, on a card at the reading start with the person left in view
/// beside it (the card and its shadow keep to the first 40% of the width, so the face stays clear): their name on the crimson band, then what has been said (each speaker's name over
/// their words), and below it the way to speak:
/// <list type="bullet">
/// <item>A witness (a static NPC) is asked from their menu: one painted button per question
/// they will answer now (<see cref="InvestigationSession.MenuFor"/>).</item>
/// <item>A suspect the model plays is spoken to freely: a line to write on and Say, with an
/// "Ask about…" row of ready questions. Their reply comes when it comes: three ink blots stand
/// under their name in the transcript until it does.</item>
/// </list>
/// Esc, or Leave, ends the conversation. Each person's transcript is kept for the next talk.
/// Mirrors for Arabic.
/// </summary>
public partial class ConversationPanel : Control
{
    public const string ScenePath = "res://scenes/investigation/conversation_panel.tscn";

    /// <summary>The ready questions on the "Ask about…" row: the label's key, and the line said.</summary>
    private static readonly string[] Topics = ["night", "others", "found"];

    /// <summary>How long an addressed agent may sit idle, with nothing pending, before its reply is given up.</summary>
    private const double IdleGrace = 1.5;

    private const float SideMargin = 64f;
    private const float CardWidth = 700f;

    /// <summary>Where the shadow behind the card has faded out, as a share of the width: short of the speaker's face.</summary>
    private const float ScrimReach = 0.42f;
    private const float CardHeight = 900f;

    /// <summary>The tallest the questions stand before they scroll, so the answers above always keep room to be read.</summary>
    private const float MenuHeight = 500f;

    private readonly Dictionary<string, ConversationTranscript> _transcripts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _idle = new(StringComparer.Ordinal);
    private InvestigationSession _session = null!;
    private Func<string, string> _nameOf = id => id;
    private string _npcId = string.Empty;
    private bool _open;
    private bool _isAgent;
    private Tween? _fade;

    private Scrim _scrim = null!;
    private PaperCard _card = null!;
    private Control? _title;
    private KeyScroll _scroll = null!;
    private VBoxContainer _lines = null!;
    private Control? _thinking;
    private VBoxContainer _speak = null!;
    private Label _error = null!;
    private LineEdit? _field;
    private CardButton _leave = null!;
    private InputHints _hints = null!;

    /// <summary>The conversation was left.</summary>
    public event Action? Closed;

    /// <summary>The card's rectangle on screen, for checks that the speaker's face stays clear of it.</summary>
    public Rect2 CardRect => _card.GetGlobalRect();

    /// <summary>The part of a view <paramref name="view"/> in size that the card leaves clear, for the face of whoever is spoken to.</summary>
    public static ScreenRect ClearOf(Vector2 view) =>
        TalkFraming.BesideCard((SideMargin + CardWidth) / view.X, SettingsService.Instance.CurrentLocale.IsRightToLeft);

    /// <summary>Who the player is talking to, or null when the panel is closed.</summary>
    public string? OpenNpc => _open ? _npcId : null;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        LayoutDirection = LayoutDirectionEnum.Ltr;
        Visible = false;

        _scrim = new Scrim { Name = "Scrim", Reach = ScrimReach };
        AddChild(_scrim);

        _card = new PaperCard { Name = "Card", CustomMinimumSize = new Vector2(CardWidth, CardHeight) };
        AddChild(_card);
        // Start side, centred on the height; Godot mirrors the anchors for RTL.
        _card.AnchorLeft = _card.AnchorRight = 0f;
        _card.AnchorTop = _card.AnchorBottom = 0.5f;
        _card.GrowHorizontal = GrowDirection.End;
        _card.GrowVertical = GrowDirection.Both;
        _card.OffsetLeft = _card.OffsetRight = SideMargin;
        _card.OffsetTop = _card.OffsetBottom = -10f;
        BuildCard();

        _hints = new InputHints { Name = "Hints" };
        AddChild(_hints);
        _hints.AnchorLeft = _hints.AnchorRight = 1f;
        _hints.AnchorTop = _hints.AnchorBottom = 1f;
        _hints.GrowHorizontal = GrowDirection.Begin;
        _hints.GrowVertical = GrowDirection.Begin;
        _hints.OffsetLeft = _hints.OffsetRight = -90f;
        _hints.OffsetTop = _hints.OffsetBottom = -50f;
    }

    public override void _ExitTree()
    {
        if (_session is not null)
        {
            _session.PlayerHeard -= OnHeard;
        }
    }

    /// <param name="session">The session the conversation runs on.</param>
    /// <param name="nameOf">The name shown for a person in the house: a translation key or text.</param>
    public void Attach(InvestigationSession session, Func<string, string> nameOf)
    {
        _session = session;
        _nameOf = nameOf;
        _session.PlayerHeard += OnHeard;
    }

    /// <summary>Starts talking to <paramref name="npcId"/>.</summary>
    public void Open(string npcId)
    {
        if (!_session.Talk(npcId))
        {
            return;
        }

        _npcId = npcId;
        _isAgent = _session.Agents.ContainsKey(npcId);
        _open = true;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var direction = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        _card.LayoutDirection = direction;
        _hints.LayoutDirection = direction;
        _scrim.SetRtl(rtl);
        Visible = true;
        _fade?.Kill();
        Modulate = new Color(1, 1, 1, 0);
        _fade = CreateTween();
        _fade.TweenProperty(this, "modulate:a", 1f, 0.18).SetTrans(Tween.TransitionType.Sine);
        UiSounds.Swish();

        SetTitle(_nameOf(npcId));
        _error.Visible = false;
        RenderTranscript();
        BuildSpeak();
        Callable.From(FocusFirst).CallDeferred();
    }

    /// <summary>Leaves the conversation: what was said is delivered; a reply still being thought is given up.</summary>
    public void Close()
    {
        if (!_open)
        {
            return;
        }

        _open = false;
        _session.LeaveConversation();
        if (_transcripts.TryGetValue(_npcId, out var transcript))
        {
            // A reply still being thought is thrown away; the question gets a note that it went unanswered.
            foreach (var id in transcript.Awaiting)
            {
                if (_session.Agents.ContainsKey(id))
                {
                    _session.Runner.Invalidate(id);
                }
            }

            foreach (var line in transcript.LeaveUnanswered())
            {
                GD.Print($"[talk] left {line.SpeakerId} before the reply");
            }
        }

        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(this, "modulate:a", 0f, 0.12);
        _fade.TweenCallback(Callable.From(() => Visible = false));
        GetViewport().GuiReleaseFocus();
        Closed?.Invoke();
    }

    /// <summary>TEST TOOL: asks the menu's question at <paramref name="index"/> (from 0).</summary>
    public void DebugAsk(int index)
    {
        var menu = _session.MenuFor(_npcId);
        if (index >= 0 && index < menu.Count)
        {
            Ask(menu[index].Id);
        }
    }

    /// <summary>TEST TOOL: says <paramref name="text"/>, as the player would.</summary>
    public void DebugSay(string text) => Say(text);

    /// <summary>TEST TOOL: whether a reply is still awaited.</summary>
    public bool DebugAwaiting => Transcript(_npcId).Awaiting.Count > 0;

    public override void _Input(InputEvent @event)
    {
        if (_open && @event.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
    }

    public override void _Process(double delta)
    {
        if (!_open || !_isAgent)
        {
            return;
        }

        // An addressed agent whose thought came to nothing (dropped, or the conversation moved on) is given up.
        var transcript = Transcript(_npcId);
        foreach (var id in new List<string>(transcript.Awaiting))
        {
            var thinking = _session.Agents.ContainsKey(id) && (_session.Runner.IsBusy(id) || _session.Runner.HasPending(id));
            _idle[id] = thinking ? 0 : _idle.GetValueOrDefault(id) + delta;
            if (_idle[id] > IdleGrace)
            {
                transcript.Release(id);
                ShowThinking();
            }
        }
    }

    private static Control Spacer(float height) => new() { CustomMinimumSize = new Vector2(0, height), MouseFilter = MouseFilterEnum.Ignore };

    private static MarginContainer Indent(Control child, int margin = 22)
    {
        var box = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("margin_left", margin);
        box.AddThemeConstantOverride("margin_right", margin);
        box.AddChild(child);
        return box;
    }

    private ConversationTranscript Transcript(string npcId)
    {
        if (!_transcripts.TryGetValue(npcId, out var transcript))
        {
            transcript = new ConversationTranscript(_session.Line);
            _transcripts.Add(npcId, transcript);
        }

        return transcript;
    }

    /// <summary>A scroll column whose bar is a thin ink rule.</summary>
    private static ScrollContainer InkScroll(string name)
    {
        var scroll = new ScrollContainer
        {
            Name = name,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var bar = scroll.GetVScrollBar();
        var ink = UiTheme.Palette("ink");
        bar.AddThemeStyleboxOverride("scroll", new StyleBoxFlat { BgColor = ink with { A = 0.1f }, ContentMarginLeft = 3, ContentMarginRight = 3 });
        bar.AddThemeStyleboxOverride("grabber", new StyleBoxFlat { BgColor = ink with { A = 0.45f }, ContentMarginLeft = 3, ContentMarginRight = 3 });
        bar.AddThemeStyleboxOverride("grabber_highlight", new StyleBoxFlat { BgColor = UiTheme.Palette("accent"), ContentMarginLeft = 3, ContentMarginRight = 3 });
        bar.AddThemeStyleboxOverride("grabber_pressed", new StyleBoxFlat { BgColor = UiTheme.Palette("accent"), ContentMarginLeft = 3, ContentMarginRight = 3 });
        return scroll;
    }

    private void BuildCard()
    {
        var body = _card.Body;
        _scroll = PanelKit.InkScroll();
        _scroll.Name = "Transcript";
        var scrollBox = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        scrollBox.AddChild(Indent(_scroll));
        scrollBox.AddChild(Indent(PanelKit.Overlay(_scroll, null, 0, 0), 8));
        body.AddChild(scrollBox);
        // An answer can run longer than the room left for it: keys and pads reach the transcript then, up from the questions.
        _scroll.FocusMode = FocusModeEnum.None;
        _scroll.GetVScrollBar().Changed += () => _scroll.FocusMode = _scroll.CanScroll ? FocusModeEnum.All : FocusModeEnum.None;
        _lines = new VBoxContainer { Name = "Lines", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        _lines.AddThemeConstantOverride("separation", 18);
        _scroll.AddChild(_lines);
        // New lines keep the transcript at its foot.
        _lines.Resized += () => Callable.From(() => _scroll.ScrollVertical = (int)_scroll.GetVScrollBar().MaxValue).CallDeferred();

        body.AddChild(Spacer(14));
        body.AddChild(Indent(new ColorRect { Color = UiTheme.Palette("ink") with { A = 0.3f }, CustomMinimumSize = new Vector2(0, 2), MouseFilter = MouseFilterEnum.Ignore }));
        body.AddChild(Spacer(14));

        _error = new Label
        {
            Name = "Error",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        PanelType.Reading(_error);
        _error.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
        body.AddChild(Indent(_error));

        _speak = new VBoxContainer { Name = "Speak", MouseFilter = MouseFilterEnum.Ignore };
        _speak.AddThemeConstantOverride("separation", 8);
        body.AddChild(Indent(_speak));

        body.AddChild(Spacer(18));
        var buttons = new HBoxContainer { Name = "Buttons" };
        body.AddChild(buttons);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
        _leave = new CardButton("ui.talk.leave");
        _leave.Pressed += Close;
        buttons.AddChild(_leave);
        body.AddChild(Spacer(10));
    }

    private void SetTitle(string name)
    {
        _title?.QueueFree();
        _title = new PanelTitleBand(name) { Name = "Title" };
        _card.Body.AddChild(_title);
        _card.Body.MoveChild(_title, 0);
    }

    private void RenderTranscript()
    {
        foreach (var child in _lines.GetChildren())
        {
            _lines.RemoveChild(child);
            child.QueueFree();
        }

        _thinking = null;
        var transcript = Transcript(_npcId);
        if (transcript.Lines.Count == 0)
        {
            var empty = new Label { Name = "Opening", Text = "ui.talk.opening", MouseFilter = MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            PanelType.Reading(empty);
            empty.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.55f });
            _lines.AddChild(empty);
        }

        foreach (var line in transcript.Lines)
        {
            _lines.AddChild(LineRow(line));
        }

        ShowThinking();
    }

    /// <summary>One line: the speaker's name in the painted face (crimson for the person spoken to), their words under it.</summary>
    private Control LineRow(TranscriptLine line)
    {
        var row = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 2);
        row.AddChild(SpeakerName(line.SpeakerId));
        var silence = line.Kind is TranscriptKind.Silence or TranscriptKind.Unanswered;
        var text = new Label
        {
            Text = line.Kind switch
            {
                TranscriptKind.Silence => Tr("ui.talk.silence"),
                TranscriptKind.Unanswered => Tr("ui.talk.unanswered"),
                _ => line.Text,
            },
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            // Free speech follows its own script; authored lines follow the layout.
            TextDirection = line.Kind == TranscriptKind.Speech ? TextDirection.Auto : TextDirection.Inherited,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        PanelType.Reading(text, 1);
        if (silence)
        {
            text.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.55f });
        }

        row.AddChild(text);
        return row;
    }

    private Label SpeakerName(string speakerId)
    {
        var player = speakerId == InvestigationSession.PlayerId;
        var name = new Label
        {
            Text = player ? _session.InvestigatorName : Tr(_nameOf(speakerId)),
            ThemeTypeVariation = "SectionLabel",
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        name.AddThemeFontSizeOverride("font_size", name.GetThemeFontSize("font_size", "SectionLabel") - 3);
        if (player)
        {
            name.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.72f });
        }

        return name;
    }

    /// <summary>The ink blots under the name of each agent still to reply, at the foot of the transcript.</summary>
    private void ShowThinking()
    {
        _thinking?.QueueFree();
        _thinking = null;
        var awaiting = Transcript(_npcId).Awaiting;
        if (awaiting.Count == 0)
        {
            return;
        }

        var block = new VBoxContainer { Name = "Thinking", MouseFilter = MouseFilterEnum.Ignore };
        block.AddThemeConstantOverride("separation", 4);
        foreach (var id in awaiting)
        {
            block.AddChild(SpeakerName(id));
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 14);
            row.AddChild(new InkBlotSpinner { SizeFlagsVertical = SizeFlags.ShrinkCenter });
            var label = new Label { Text = "ui.talk.thinking", MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
            PanelType.Reading(label);
            label.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.6f });
            row.AddChild(label);
            block.AddChild(row);
        }

        _thinking = block;
        _lines.AddChild(block);
    }

    /// <summary>The way to speak: a witness's menu, or a line to write on for a suspect.</summary>
    private void BuildSpeak()
    {
        foreach (var child in _speak.GetChildren())
        {
            _speak.RemoveChild(child);
            child.QueueFree();
        }

        _field = null;
        if (_isAgent)
        {
            BuildChat();
        }
        else
        {
            BuildMenu();
        }
    }

    private void BuildMenu()
    {
        _speak.AddChild(new Label { Text = "ui.talk.ask", ThemeTypeVariation = "SectionLabel", MouseFilter = MouseFilterEnum.Ignore });
        var menu = _session.MenuFor(_npcId);
        if (menu.Count == 0)
        {
            var none = new Label { Text = "ui.talk.no_questions", MouseFilter = MouseFilterEnum.Ignore };
            PanelType.Reading(none);
            _speak.AddChild(none);
            return;
        }

        var list = new VBoxContainer { Name = "Menu", MouseFilter = MouseFilterEnum.Ignore };
        list.AddThemeConstantOverride("separation", 6);
        var box = Indent(list, 10);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        // Focus moving through the questions brings each one into view.
        var scroll = InkScroll("MenuScroll");
        scroll.FollowFocus = true;
        scroll.AddChild(box);
        _speak.AddChild(scroll);
        void Fit()
        {
            var height = box.GetCombinedMinimumSize().Y;
            scroll.CustomMinimumSize = new Vector2(0, Mathf.Min(height, MenuHeight));
            // The brush overhangs its question, so it is cut only where there is more to scroll to.
            scroll.ClipContents = height > MenuHeight;
        }

        box.MinimumSizeChanged += Fit;
        Fit();
        foreach (var question in menu)
        {
            var button = new QuestionButton(question.Id, _session.Line(question.Id));
            button.Pressed += () => Ask(button.QuestionId);
            list.AddChild(button);
        }
    }

    private void BuildChat()
    {
        var row = new HBoxContainer { Name = "AskAbout", MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 22);
        var label = new Label
        {
            Text = "ui.talk.ask_about",
            MouseFilter = MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
        };
        PanelType.Reading(label);
        label.AddThemeColorOverride("font_color", UiTheme.Palette("ink") with { A = 0.72f });
        row.AddChild(label);

        // The questions wrap under one another when a language's words are long: a row of them would widen the card, over
        // the face of whoever is spoken to.
        var topics = new HFlowContainer { Name = "Topics", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        topics.AddThemeConstantOverride("h_separation", 22);
        topics.AddThemeConstantOverride("v_separation", 6);
        row.AddChild(topics);
        foreach (var topic in Topics)
        {
            var button = new CardButton($"ui.talk.topic.{topic}");
            var line = $"ui.talk.topic.{topic}.line";
            button.Pressed += () => Say(Tr(line));
            topics.AddChild(button);
        }

        // The label keeps to the first line of them.
        topics.Resized += () => label.CustomMinimumSize = new Vector2(0, topics.GetChild<Control>(0).Size.Y);

        _speak.AddChild(row);
        _speak.AddChild(Spacer(6));

        var say = new HBoxContainer { Name = "Say", MouseFilter = MouseFilterEnum.Ignore };
        say.AddThemeConstantOverride("separation", 20);
        _field = new LineEdit
        {
            Name = "Field",
            ThemeTypeVariation = "CardField",
            PlaceholderText = Tr("ui.talk.say_placeholder"),
            MaxLength = 400,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ContextMenuEnabled = false,
            EmojiMenuEnabled = false,
            CaretBlink = true,
            // The player may write in any script: the field follows what is typed.
            TextDirection = UiTheme.IsArabic ? TextDirection.Rtl : TextDirection.Auto,
        };
        _field.TextSubmitted += Say;
        _field.FocusEntered += () =>
        {
            if (_field is { } field && !field.IsEditing())
            {
                field.Edit();
            }
        };
        say.AddChild(_field);
        var send = new CardButton("ui.talk.send");
        send.Pressed += () => Say(_field?.Text ?? string.Empty);
        say.AddChild(send);
        say.AddChild(new Control { CustomMinimumSize = new Vector2(6, 0) });
        _speak.AddChild(say);
    }

    private void FocusFirst()
    {
        if (!_open)
        {
            return;
        }

        if (_field is { } field)
        {
            field.GrabFocus();
        }
        else if (_speak.FindChild("Menu", recursive: true, owned: false) is Container { } menu && menu.GetChildCount() > 0)
        {
            menu.GetChild<Control>(0).GrabFocus();
        }
        else
        {
            _leave.GrabFocus();
        }
    }

    private void Ask(string questionId)
    {
        if (!_open)
        {
            return;
        }

        Report(_session.Ask(_npcId, questionId));
    }

    private void Say(string text)
    {
        if (!_open || !_isAgent || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var result = _session.Say(_npcId, text);
        Report(result);
        if (result.Status != CommandStatus.Rejected)
        {
            _field?.Clear();
            _idle[_npcId] = 0;
            Transcript(_npcId).Expect(_npcId);
            ShowThinking();
        }
    }

    private void Report(CommandResult result)
    {
        _error.Visible = result.Status == CommandStatus.Rejected;
        if (_error.Visible)
        {
            GD.Print($"[talk] {_npcId} did not take it: {result.Rejection?.Code} {result.Rejection?.Message}");
            _error.Text = "ui.talk.rejected";
        }
    }

    private void OnHeard(ConversationMessage message)
    {
        if (_npcId.Length == 0)
        {
            return;
        }

        var line = Transcript(_npcId).Add(message);
        if (!_open || line is null)
        {
            return;
        }

        // The opening note gives way to the first line.
        if (_lines.GetNodeOrNull("Opening") is { } opening)
        {
            _lines.RemoveChild(opening);
            opening.QueueFree();
        }

        _thinking?.QueueFree();
        _thinking = null;
        _lines.AddChild(LineRow(line));
        ShowThinking();
        if (line.Kind == TranscriptKind.Answer && !_isAgent)
        {
            // An answer may open (or close) questions: the menu follows the world.
            var focused = GetViewport().GuiGetFocusOwner() is QuestionButton;
            BuildSpeak();
            if (focused)
            {
                Callable.From(FocusFirst).CallDeferred();
            }
        }
    }
}
