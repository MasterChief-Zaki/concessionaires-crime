using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The last screen of a case, over a held, graded shot of the hall: the verdict painted as a 1940s Cairo picture-house
/// title ("Case solved" or "Case closed wrongly", by the name alone), who was accused and what the judge made of the
/// reasoning; then two cards, the truth (the real killer, the evidence that proves it, marked where it was never found,
/// and the killer's confession) and what came after. The report follows on the same screen
/// (<see cref="ReportSheet"/>). It draws the step of <see cref="GameFlow.Closing"/>, and stands in for a step whose own
/// scene is not there. Mirrors for Arabic, and follows a change of language on the pause card.
/// <para>The way on works once the words are fully up and the screen is not changing, and any press after that takes
/// it. Esc (or Start) puts the pause card up; from there the menu keeps the case to go on with.</para>
/// <para>Keys and pads: left and right move between the two cards and the way on; up and down (or the right stick)
/// scroll the card in focus, which is ruled in crimson.</para>
/// </summary>
public partial class DebriefScreen : Control
{
    public const string ScenePath = "res://scenes/debrief.tscn";

    private const string HeadlineLatin = "res://ui/fonts/besley_900_title.tres";
    private const string HeadlineArabic = "res://ui/fonts/ruqaa_700.tres";
    private const string HeadlineCyrillic = "res://ui/fonts/podkova_800.tres";
    private const string HeadlineHan = "res://ui/fonts/serif_sc_900.tres";

    /// <summary>The headline's size, in Latin pixels; Ruq'ah and Podkova sit smaller on their bodies, so they are set a step larger.</summary>
    private const int HeadlineSize = 118;
    private const float ArabicHeadlineScale = 1.22f;
    private const float CyrillicHeadlineScale = 1.08f;

    private const float ArabicOnwardScale = 0.78f;

    private const float Side = 116f;
    private const float FadeHeight = 56f;
    private const float TopFadeHeight = 26f;
    private const float TruthWidth = 900f;
    private const float AfterWidth = 740f;

    /// <summary>How long the words take to come up, and the report after them.</summary>
    private const double AppearSeconds = 1.0;
    private const double SheetSeconds = 0.6;

    /// <summary>The held shot of the hall behind the verdict: low, from the side of the room, toward the stair and the lamps.</summary>
    private static readonly Vector3 ShotFrom = new(1.4f, 1.3f, 4.2f);
    private static readonly Vector3 ShotAt = new(-1.0f, 2.0f, -2.5f);

    /// <summary>What became of the treasure, of Dr Fouad and of the quarrymen's story, in the order it is told.</summary>
    private static readonly string[] ClosingKeys = ["case.closing.treasure", "case.closing.fouad", "case.closing.quarrymen"];

    /// <summary>The step on the screen, and while it comes up the one before it.</summary>
    private readonly List<Control> _steps = [];
    private Control _content = null!;
    private Control _onward = null!;
    private PauseCard? _pause;
    private string _locale = string.Empty;
    private bool _begun;

    /// <summary>Whether the words of this step are fully up, so that the way on is open.</summary>
    private bool _up;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        if (GameFlow.Closing is not { } closed)
        {
            GD.PushWarning("[debrief] no case is being closed; back to the menu.");
            Callable.From(GameFlow.ToMenu).CallDeferred();
            return;
        }

        if (GetTree().CurrentScene?.GetNodeOrNull<Camera3D>("World/Shot") is { } shot)
        {
            shot.LookAtFromPosition(ShotFrom, ShotAt, Vector3.Up);
        }

        DrawStep(closed);
        _content.Modulate = Colors.Transparent;
        SettingsService.Instance.Changed += OnSettingsChanged;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        GD.Print($"[debrief] {(closed.NameIsRight ? "the right name" : "a wrong name")}: accused {closed.Debrief.AccusedId}, killer {closed.Debrief.KillerId}; at the {closed.Step}");
    }

    public override void _ExitTree() => SettingsService.Instance.Changed -= OnSettingsChanged;

    public override void _Process(double delta)
    {
        if (!_begun && _content is not null && !SceneFader.Instance.IsBusy)
        {
            // Let the picture settle before the words come.
            _begun = true;
            Appear(UiTheme.ReducedMotion ? 0.2 : 0.9, AppearSeconds);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_content is null || _pause is not null || SceneFader.Instance.IsBusy)
        {
            return;
        }

        if (PauseCard.IsRequest(@event))
        {
            GetViewport().SetInputAsHandled();
            OpenPause();
        }
        else if (GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            _onward.GrabFocus();
        }
    }

    private void OpenPause()
    {
        var focus = GetViewport().GuiGetFocusOwner();
        _pause = new PauseCard { Leaving = GameFlow.LeaveClosing };
        _pause.Resumed += () =>
        {
            _pause = null;
            (focus is not null && IsInstanceValid(focus) && focus.IsInsideTree() ? focus : _onward).GrabFocus();
        };
        AddChild(_pause);
    }

    /// <summary>Draws the step the closing is at, in the player's language, over what stood here.</summary>
    private void DrawStep(ClosedCase closed)
    {
        _locale = SettingsService.Instance.CurrentLocale.Code;
        _content = new Control { Name = "Step", MouseFilter = MouseFilterEnum.Ignore };
        _content.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _steps.Add(_content);
        AddChild(_content);
        if (_pause is not null)
        {
            MoveChild(_pause, -1);
        }

        _content.AddChild(PrologueEndCard.Grade(SettingsService.Instance.CurrentLocale.IsRightToLeft));
        var last = ClosingOrder.Next(closed.Step, closed.NameIsRight) == ClosingStep.Menu;
        var onwardKey = last ? "ui.case.back_to_menu" : "ui.closing.go_on";
        if (closed.Step == ClosingStep.Report)
        {
            var sheet = ReportSheet.Create(closed, SheetFace.Screen, onwardKey, GoOn);
            _content.AddChild(sheet);
            _onward = sheet;
        }
        else
        {
            BuildPage(closed, onwardKey);
        }

        if (_pause is null)
        {
            Callable.From(() => _onward.GrabFocus()).CallDeferred();
        }
    }

    /// <summary>Takes every step off the screen but <paramref name="kept"/>.</summary>
    private void ClearSteps(Control? kept = null)
    {
        foreach (var step in _steps.Where(s => s != kept))
        {
            RemoveChild(step);
            step.QueueFree();
        }

        _steps.RemoveAll(s => s != kept);
    }

    private void Appear(double wait, double seconds)
    {
        _up = false;
        _content.Modulate = Colors.Transparent;
        var appear = _content.CreateTween();
        appear.TweenInterval(wait);
        appear.TweenProperty(_content, "modulate:a", 1f, seconds).From(0f).SetTrans(Tween.TransitionType.Sine);
        appear.TweenCallback(Callable.From(() =>
        {
            _up = true;
            ClearSteps(_content);
        }));
    }

    /// <summary>The way on. A press that comes too early is nothing at all, and the next one counts again.</summary>
    private void GoOn()
    {
        if (!_up || !GameFlow.NextClosing() || SceneFader.Instance.IsBusy || GameFlow.Closing is not { } closed)
        {
            return;
        }

        // The page before stays under it until it is fully up, so the bright hall never shows between them.
        DrawStep(closed);
        Appear(0, UiTheme.ReducedMotion ? 0.2 : SheetSeconds);
    }

    private void OnSettingsChanged(GameSettings settings)
    {
        // Once the theme has its fonts for the new language too.
        if (SettingsService.Instance.CurrentLocale.Code != _locale)
        {
            Callable.From(FollowLanguage).CallDeferred();
        }
    }

    private void FollowLanguage()
    {
        if (IsInsideTree() && SettingsService.Instance.CurrentLocale.Code != _locale && GameFlow.Closing is { } closed)
        {
            var up = _up;
            ClearSteps();
            DrawStep(closed);
            if (_begun && !up)
            {
                Appear(0, AppearSeconds);
            }
            else if (!_begun)
            {
                _content.Modulate = Colors.Transparent;
            }
        }
    }

    private void BuildPage(ClosedCase closed, string onwardKey)
    {
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var page = new VBoxContainer { Name = "Page", LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr, MouseFilter = MouseFilterEnum.Ignore };
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        page.OffsetLeft = Side;
        page.OffsetRight = -Side;
        page.OffsetTop = 54;
        page.OffsetBottom = -40;
        page.AddThemeConstantOverride("separation", 0);
        _content.AddChild(page);

        BuildVerdict(page, closed);
        page.AddChild(PanelKit.Spacer(30));
        var cards = new HBoxContainer { Name = "Cards", SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        cards.AddThemeConstantOverride("separation", 48);
        page.AddChild(cards);
        var truth = Card(cards, "Truth", "ui.debrief.truth", TruthWidth, column => FillTruth(column, closed));
        var after = Card(cards, "After", "ui.debrief.after", AfterWidth, column => FillAfter(column, closed));

        page.AddChild(PanelKit.Spacer(26));
        var onward = new MenuItemButton(onwardKey) { Name = "Onward" };
        onward.Pressed += GoOn;
        onward.Ready += () =>
        {
            if (UiTheme.IsArabic)
            {
                // The arm of a kaf at the start of the word stands above the brush at the menu's size, dark on dark.
                onward.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(onward.GetThemeFontSize("font_size") * ArabicOnwardScale));
            }
        };
        _onward = onward;
        page.AddChild(Indented(onward));
        LinkFocus([truth, after, onward], rtl);
    }

    /// <summary>Left and right go round the two cards and the way on, in reading order; from the way on, up goes to the first card.</summary>
    private static void LinkFocus(Control[] ring, bool rtl)
    {
        for (var i = 0; i < ring.Length; i++)
        {
            var next = ring[(i + 1) % ring.Length].GetPath();
            var previous = ring[(i + ring.Length - 1) % ring.Length].GetPath();
            ring[i].FocusNeighborRight = rtl ? previous : next;
            ring[i].FocusNeighborLeft = rtl ? next : previous;
            ring[i].FocusNeighborBottom = ring[^1].GetPath();
        }

        ring[^1].FocusNeighborTop = ring[0].GetPath();
    }

    private string NameOf(ClosedCase closed, string id) => Tr(closed.Names.TryGetValue(id, out var key) ? key : id);

    /// <summary>The crimson tag, the painted headline, who was accused and the judge's word on the reasoning.</summary>
    private void BuildVerdict(VBoxContainer page, ClosedCase closed)
    {
        var debrief = closed.Debrief;
        var arabic = UiTheme.IsArabic;
        page.AddChild(new BrushTag("ui.debrief.tag", "PanelHeader") { Name = "Tag", SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        page.AddChild(PanelKit.Spacer(arabic ? 2 : 10));

        var (fontPath, scale) = UiTheme.Script switch
        {
            UiScript.Arabic => (HeadlineArabic, ArabicHeadlineScale),
            UiScript.Cyrillic => (HeadlineCyrillic, CyrillicHeadlineScale),
            UiScript.Han => (HeadlineHan, 1f),
            _ => (HeadlineLatin, 1f),
        };
        var size = Mathf.RoundToInt(HeadlineSize * scale);
        var headline = new Label
        {
            Name = "Headline",
            Text = closed.NameIsRight ? "ui.debrief.solved" : "ui.debrief.wrong",
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var font = GD.Load<Font>(fontPath);
        if (arabic)
        {
            // Ruq'ah's tall ascent and deep descent would push the line apart: trim the box to the letters.
            font = new FontVariation { BaseFont = font, SpacingTop = -Mathf.RoundToInt(size * 0.22f), SpacingBottom = -Mathf.RoundToInt(size * 0.2f) };
        }

        headline.AddThemeFontOverride("font", font);
        headline.AddThemeFontSizeOverride("font_size", size);
        headline.AddThemeColorOverride("font_color", UiTheme.Palette("text"));
        // The picture-house painter's hard shade, down and toward the trailing side.
        headline.AddThemeColorOverride("font_shadow_color", UiTheme.Palette("accent"));
        var shade = Mathf.RoundToInt(size * 0.045f);
        headline.AddThemeConstantOverride("shadow_offset_x", arabic ? -shade : shade);
        headline.AddThemeConstantOverride("shadow_offset_y", shade);
        headline.AddThemeConstantOverride("shadow_outline_size", 0);
        var lead = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        lead.AddThemeConstantOverride("margin_left", 26);
        lead.AddThemeConstantOverride("margin_right", 26);
        lead.AddChild(headline);
        page.AddChild(lead);

        page.AddChild(PanelKit.Spacer(arabic ? 10 : 18));
        var accused = Subtitle(PanelKit.Format(this, "ui.debrief.accused", NameOf(closed, debrief.AccusedId)));
        accused.Name = "Accused";
        page.AddChild(Indented(accused));
        if (!string.IsNullOrWhiteSpace(debrief.Feedback))
        {
            page.AddChild(PanelKit.Spacer(4));
            var feedback = Subtitle(debrief.Feedback);
            feedback.Name = "Feedback";
            feedback.TextDirection = TextDirection.Auto;
            feedback.AddThemeColorOverride("font_color", UiTheme.Palette("text") with { A = 0.86f });
            feedback.MaxLinesVisible = 3;
            feedback.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            page.AddChild(Indented(feedback));
        }
    }

    private static Label Subtitle(string text)
    {
        var label = new Label
        {
            Text = text,
            ThemeTypeVariation = "Subtitle",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            CustomMinimumSize = new Vector2(1500, 0),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        return label;
    }

    private static MarginContainer Indented(Control child)
    {
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 34);
        margin.AddThemeConstantOverride("margin_right", 34);
        child.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        margin.AddChild(child);
        return margin;
    }

    /// <summary>A card of the debrief: card stock, a crimson title band, and a scrolling column.</summary>
    private static KeyScroll Card(HBoxContainer parent, string name, string titleKey, float width, Action<VBoxContainer> fill)
    {
        var card = new PaperCard { Name = name, CustomMinimumSize = new Vector2(width, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        parent.AddChild(card);
        card.Body.AddChild(new PanelTitleBand(titleKey) { Name = "Title" });
        var scroll = PanelKit.InkScroll();
        scroll.Name = "Scroll_" + name;
        var box = PanelKit.Indent(scroll, 6);
        box.SizeFlagsVertical = SizeFlags.ExpandFill;
        card.Body.AddChild(box);
        card.Body.AddChild(PanelKit.Spacer(10));
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 0);
        var inner = PanelKit.Indent(column, 16);
        inner.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(inner);
        fill(column);
        // Room for the first and last lines to clear the fades at either end.
        var lead = PanelKit.Spacer(TopFadeHeight);
        column.AddChild(lead);
        column.MoveChild(lead, 0);
        column.AddChild(PanelKit.Spacer(FadeHeight));
        box.AddChild(PanelKit.Overlay(scroll, UiTheme.Palette("card"), TopFadeHeight, FadeHeight));
        return scroll;
    }

    /// <summary>The real killer, every piece that proves it (marked where it was never found) and the confession.</summary>
    private void FillTruth(VBoxContainer column, ClosedCase closed)
    {
        var debrief = closed.Debrief;
        var arabic = UiTheme.IsArabic;
        var ink = UiTheme.Palette("ink");
        var killer = PanelKit.Text(PanelKit.Format(this, "ui.debrief.killer", NameOf(closed, debrief.KillerId)));
        killer.Name = "Killer";
        killer.TextDirection = TextDirection.Inherited;
        killer.ThemeTypeVariation = "SectionLabel";
        killer.AddThemeFontSizeOverride("font_size", killer.GetThemeFontSize("font_size", "SectionLabel") + 6);
        killer.AddThemeColorOverride("font_color", ink);
        column.AddChild(killer);
        column.AddChild(PanelKit.Spacer(18));
        column.AddChild(PanelKit.Section("ui.debrief.chain"));
        column.AddChild(PanelKit.Spacer(10));

        foreach (var piece in debrief.KillerChain)
        {
            var found = closed.HasFound(piece);
            var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            header.AddThemeConstantOverride("separation", 14);
            var slot = new Label { Text = SlotName(closed, piece.SlotId), AutoTranslateMode = AutoTranslateModeEnum.Disabled, MouseFilter = MouseFilterEnum.Ignore };
            PanelType.Reading(slot, -5);
            slot.AddThemeColorOverride("font_color", ink with { A = 0.62f });
            header.AddChild(slot);
            if (!found)
            {
                var missed = new Label { Name = "Missed_" + piece.EvidenceId, Text = "ui.debrief.not_found", MouseFilter = MouseFilterEnum.Ignore };
                PanelType.Reading(missed, -5);
                missed.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
                header.AddChild(missed);
            }

            column.AddChild(header);
            column.AddChild(PanelKit.Spacer(2));
            var text = PanelKit.Text(piece.Text);
            text.Name = "Piece_" + piece.EvidenceId;
            PanelType.Typed(text, 19);
            text.AddThemeConstantOverride("line_spacing", arabic ? 0 : 3);
            text.AddThemeColorOverride("font_color", found ? ink : ink with { A = 0.72f });
            column.AddChild(text);
            column.AddChild(PanelKit.Spacer(16));
        }

        if (debrief.Confession is { Length: > 0 } confession)
        {
            column.AddChild(PanelKit.Spacer(6));
            column.AddChild(PanelKit.Section("ui.debrief.confession"));
            column.AddChild(PanelKit.Spacer(12));
            column.AddChild(new Confession(confession) { Name = "Confession" });
            column.AddChild(PanelKit.Spacer(14));
        }
    }

    /// <summary>
    /// What came after: that whoever was accused wrongly went free, then the treasure, Dr Fouad and the quarrymen. It is
    /// printed, spoken by no one, and but for its first line the same whoever the killer was.
    /// </summary>
    private void FillAfter(VBoxContainer column, ClosedCase closed)
    {
        if (!closed.NameIsRight)
        {
            Add("other", PanelKit.Format(this, "case.closing.other", NameOf(closed, closed.Debrief.AccusedId)), translate: false);
        }

        foreach (var key in ClosingKeys)
        {
            Add(key[(key.LastIndexOf('.') + 1)..], key, translate: true);
        }

        void Add(string name, string words, bool translate)
        {
            var text = PanelKit.Text(words, translate);
            text.Name = "After_" + name;
            PanelType.Reading(text, -1);
            text.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
            column.AddChild(text);
            column.AddChild(PanelKit.Spacer(16));
        }
    }

    private string SlotName(ClosedCase closed, string slotId)
    {
        var index = closed.Slots.ToList().FindIndex(s => s.Id == slotId);
        if (index < 0)
        {
            return string.Empty;
        }

        var number = NumberFormat.Integer(index + 1, SettingsService.Instance.CurrentLocale);
        return PanelKit.Format(this, "ui.board.slot", number, Tr("ui.room." + closed.Slots[index].RoomId));
    }

    /// <summary>The confession on a pale slip, ruled in crimson at its start, in the reading face.</summary>
    private sealed partial class Confession : PanelContainer
    {
        private readonly string _text;

        public Confession(string text)
        {
            _text = text;
        }

        public Confession()
            : this(string.Empty)
        {
        }

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var slip = PanelKit.Slip(26, 16);
            slip.BorderColor = UiTheme.Palette("accent");
            if (IsLayoutRtl())
            {
                slip.BorderWidthRight = 4;
            }
            else
            {
                slip.BorderWidthLeft = 4;
            }

            AddThemeStyleboxOverride("panel", slip);
            var text = PanelKit.Text(_text);
            PanelType.Reading(text, -1);
            text.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
            AddChild(text);
        }
    }
}
