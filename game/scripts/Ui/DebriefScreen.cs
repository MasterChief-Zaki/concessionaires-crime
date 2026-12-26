using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>What the debrief shows, handed over by the investigation as it ends.</summary>
/// <param name="Debrief">The verdict, the real killer and their chain, the confession and the ideas.</param>
/// <param name="Names">Each suspect's name: a translation key, or text in the player's language.</param>
/// <param name="Found">The ids of the evidence the player found.</param>
/// <param name="Slots">The template's slots, to name the puzzle each piece came from.</param>
/// <param name="Topic">The topic the case taught, in the case locale.</param>
public sealed record DebriefView(
    DebriefData Debrief,
    IReadOnlyDictionary<string, string> Names,
    IReadOnlyCollection<string> Found,
    IReadOnlyList<SlotTemplate> Slots,
    string Topic);

/// <summary>
/// The end of a case, over a held, graded shot of the hall: the verdict painted as a 1940s Cairo
/// picture-house title ("Case solved" or "Case closed wrongly"), who was accused and what the judge
/// made of the reasoning; then two cards, the truth (the real killer, the evidence that proves it,
/// marked where the player never found it, the killer's confession, and what came after) and the
/// topic recap (each idea's title and explanation in the order found, then the ones left unsolved,
/// marked). It is final: the only way on is Back to menu. Mirrors for Arabic.
/// <para>What came after stands at the end of a long card, so its heading waits at the card's foot,
/// with an arrow, until the text itself is in sight; pressing it goes there.</para>
/// <para>Keys and pads: left and right move between the two cards and Back to menu; up and down
/// (or the right stick) scroll the card in focus, which is ruled in crimson. Up from Back to menu
/// comes to the heading at the card's foot first.</para>
/// <para>Debug builds: <c>--debrief-keys=right,down,down</c> presses those keys once the screen is up, for captures.</para>
/// </summary>
public partial class DebriefScreen : Control
{
    public const string ScenePath = "res://scenes/debrief.tscn";
    public const string MenuScene = "res://scenes/main_menu.tscn";

    private const string HeadlineLatin = "res://ui/fonts/besley_900_title.tres";
    private const string HeadlineArabic = "res://ui/fonts/ruqaa_700.tres";
    private const string HeadlineCyrillic = "res://ui/fonts/podkova_800.tres";
    private const string HeadlineHan = "res://ui/fonts/serif_sc_900.tres";

    /// <summary>The headline's size, in Latin pixels; Ruq'ah and Podkova sit smaller on their bodies, so they are set a step larger.</summary>
    private const int HeadlineSize = 118;
    private const float ArabicHeadlineScale = 1.22f;
    private const float CyrillicHeadlineScale = 1.08f;

    private const float Side = 116f;
    private const float FadeHeight = 56f;
    private const float TopFadeHeight = 26f;
    private const float TruthWidth = 900f;
    private const float LearnedWidth = 760f;
    private const string AfterKey = "ui.debrief.after";

    /// <summary>The held shot of the hall behind the verdict: low, from the side of the room, toward the stair and the lamps.</summary>
    private static readonly Vector3 ShotFrom = new(1.4f, 1.3f, 4.2f);
    private static readonly Vector3 ShotAt = new(-1.0f, 2.0f, -2.5f);

    /// <summary>What became of the treasure, of Dr Fouad and of the quarrymen's story, in the order it is told.</summary>
    private static readonly string[] ClosingKeys = ["case.closing.treasure", "case.closing.fouad", "case.closing.quarrymen"];

    private MenuItemButton _back = null!;
    private KeyScroll _truthScroll = null!;
    private KeyScroll _learnedScroll = null!;
    private Label _afterHeading = null!;
    private AfterLink _afterLink = null!;
    private Control _afterFoot = null!;
    private bool _leaving;

    /// <summary>The debrief to show next; the screen takes it when it opens.</summary>
    public static DebriefView? Pending { get; set; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        if (Pending is not { } view)
        {
            GD.PushWarning("[debrief] there is no debrief to show; back to the menu.");
            Callable.From(() => SceneFader.Instance.ChangeScene(MenuScene)).CallDeferred();
            return;
        }

        Pending = null;
        if (GetTree().CurrentScene?.GetNodeOrNull<Camera3D>("World/Shot") is { } shot)
        {
            shot.LookAtFromPosition(ShotFrom, ShotAt, Vector3.Up);
        }

        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var direction = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        AddChild(PrologueEndCard.Grade(rtl));

        var page = new VBoxContainer { Name = "Page", LayoutDirection = direction, MouseFilter = MouseFilterEnum.Ignore };
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        page.OffsetLeft = Side;
        page.OffsetRight = -Side;
        page.OffsetTop = 54;
        page.OffsetBottom = -40;
        page.AddThemeConstantOverride("separation", 0);
        AddChild(page);

        BuildVerdict(page, view);
        page.AddChild(PanelKit.Spacer(30));
        var cards = new HBoxContainer { Name = "Cards", SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        cards.AddThemeConstantOverride("separation", 48);
        page.AddChild(cards);
        _afterLink = new AfterLink();
        _afterLink.Pressed += GoToAfter;
        _afterFoot = AfterFoot(_afterLink);
        _truthScroll = Card(cards, "Truth", "ui.debrief.truth", TruthWidth, column => FillTruth(column, view), _afterFoot);
        var bar = _truthScroll.GetVScrollBar();
        bar.ValueChanged += _ => ShowAfterLink();
        bar.Changed += ShowAfterLink;
        _learnedScroll = Card(cards, "Learned", "ui.debrief.learned", LearnedWidth, column => FillLearned(column, view));

        page.AddChild(PanelKit.Spacer(26));
        var buttonRow = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        buttonRow.AddThemeConstantOverride("margin_left", 34);
        buttonRow.AddThemeConstantOverride("margin_right", 34);
        page.AddChild(buttonRow);
        _back = new MenuItemButton("ui.case.back_to_menu");
        _back.Pressed += BackToMenu;
        buttonRow.AddChild(_back);
        LinkFocus(rtl);

        Modulate = new Color(1, 1, 1, 0);
        var appear = CreateTween();
        // Let the picture settle before the words come.
        appear.TweenInterval(UiTheme.ReducedMotion ? 0.2 : 0.9);
        appear.TweenProperty(this, "modulate:a", 1f, 1.0).SetTrans(Tween.TransitionType.Sine);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Callable.From(() => _back.GrabFocus()).CallDeferred();
        GD.Print($"[debrief] {(view.Debrief.Solved ? "case solved" : "case closed wrongly")}: accused {view.Debrief.AccusedId}, killer {view.Debrief.KillerId}");

        const string keysArg = "--debrief-keys=";
        if (OS.IsDebugBuild() && OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(keysArg, StringComparison.Ordinal)) is { } keys)
        {
            var start = GetTree().CreateTimer(2.5);
            start.Timeout += async () => await Debug.KeyPresses.Send(
                this,
                keys[keysArg.Length..],
                () => $"truth at {_truthScroll.ScrollVertical}, learned at {_learnedScroll.ScrollVertical}");
        }
    }

    /// <summary>
    /// Left and right go round the two cards and Back to menu, in reading order; from Back, up
    /// goes to the link at the truth card's foot, and from there, or while it is hidden, to the card.
    /// </summary>
    private void LinkFocus(bool rtl)
    {
        Control[] ring = [_truthScroll, _learnedScroll, _back];
        for (var i = 0; i < ring.Length; i++)
        {
            var next = ring[(i + 1) % ring.Length].GetPath();
            var previous = ring[(i + ring.Length - 1) % ring.Length].GetPath();
            ring[i].FocusNeighborRight = rtl ? previous : next;
            ring[i].FocusNeighborLeft = rtl ? next : previous;
        }

        _afterLink.FocusNeighborLeft = _truthScroll.FocusNeighborLeft;
        _afterLink.FocusNeighborRight = _truthScroll.FocusNeighborRight;
        _afterLink.FocusNeighborTop = _truthScroll.GetPath();
        _afterLink.FocusNeighborBottom = _back.GetPath();
        _back.FocusNeighborTop = _afterLink.GetPath();
        _truthScroll.FocusNeighborBottom = _back.GetPath();
        _learnedScroll.FocusNeighborBottom = _back.GetPath();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_back is not null && GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            _back.GrabFocus();
        }
    }

    private static string NameOf(DebriefView view, string id) => view.Names.TryGetValue(id, out var name) ? name : id;

    /// <summary>The crimson tag, the painted headline, who was accused and the judge's word on the reasoning.</summary>
    private void BuildVerdict(VBoxContainer page, DebriefView view)
    {
        var debrief = view.Debrief;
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
            Text = debrief.Solved ? "ui.debrief.solved" : "ui.debrief.wrong",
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
        var accused = Subtitle(PanelKit.Format(this, "ui.debrief.accused", Tr(NameOf(view, debrief.AccusedId))));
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

    /// <summary>A card of the debrief: card stock, a crimson title band, a scrolling column and, if given, a foot that stays put.</summary>
    private static KeyScroll Card(HBoxContainer parent, string name, string titleKey, float width, Action<VBoxContainer> fill, Control? foot = null)
    {
        var card = new PaperCard { Name = name, CustomMinimumSize = new Vector2(width, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        parent.AddChild(card);
        card.Body.AddChild(new PanelTitleBand(titleKey) { Name = "Title" });
        var scroll = PanelKit.InkScroll();
        scroll.Name = "Scroll_" + name;
        var box = PanelKit.Indent(scroll, 6);
        box.SizeFlagsVertical = SizeFlags.ExpandFill;
        card.Body.AddChild(box);
        if (foot is not null)
        {
            card.Body.AddChild(foot);
        }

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

    /// <summary>The real killer, every piece that proves it (marked where it was never found), the confession, and what came after.</summary>
    private void FillTruth(VBoxContainer column, DebriefView view)
    {
        var debrief = view.Debrief;
        var arabic = UiTheme.IsArabic;
        var ink = UiTheme.Palette("ink");
        var killer = PanelKit.Text(PanelKit.Format(this, "ui.debrief.killer", Tr(NameOf(view, debrief.KillerId))));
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
            var found = view.Found.Contains(piece.EvidenceId);
            var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            header.AddThemeConstantOverride("separation", 14);
            var slot = new Label { Text = SlotName(view, piece.SlotId), AutoTranslateMode = AutoTranslateModeEnum.Disabled, MouseFilter = MouseFilterEnum.Ignore };
            PanelType.Reading(slot, -5);
            slot.AddThemeColorOverride("font_color", ink with { A = 0.62f });
            header.AddChild(slot);
            if (!found)
            {
                var missed = new Label { Text = "ui.debrief.not_found", MouseFilter = MouseFilterEnum.Ignore };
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

        FillAfter(column);
    }

    /// <summary>
    /// What came after: the treasure, Dr Fouad and the quarrymen. It is printed, spoken by no one, and is the same whoever
    /// the killer was and whoever was accused.
    /// </summary>
    private void FillAfter(VBoxContainer column)
    {
        column.AddChild(PanelKit.Spacer(6));
        _afterHeading = PanelKit.Section(AfterKey);
        _afterHeading.Name = "AfterHeading";
        column.AddChild(_afterHeading);
        column.AddChild(PanelKit.Spacer(10));
        foreach (var key in ClosingKeys)
        {
            var text = PanelKit.Text(key, translate: true);
            text.Name = "After_" + key[(key.LastIndexOf('.') + 1)..];
            PanelType.Reading(text, -1);
            text.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
            column.AddChild(text);
            column.AddChild(PanelKit.Spacer(16));
        }
    }

    /// <summary>
    /// The truth card's foot while there is more below: a crimson rule closes off the text above it, and "Read on" stands
    /// before the link, so it does not pass for the card's last heading.
    /// </summary>
    private static VBoxContainer AfterFoot(AfterLink link)
    {
        var foot = new VBoxContainer { Name = "AfterFoot", MouseFilter = MouseFilterEnum.Ignore };
        foot.AddThemeConstantOverride("separation", 6);
        foot.AddChild(PanelKit.Indent(new ColorRect { Color = UiTheme.Palette("accent"), CustomMinimumSize = new Vector2(0, 3), MouseFilter = MouseFilterEnum.Ignore }, 22));
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 0);
        var readOn = new Label { Name = "ReadOn", Text = "ui.debrief.read_on", SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        PanelType.Reading(readOn, -1);
        readOn.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
        row.AddChild(readOn);
        row.AddChild(link);
        foot.AddChild(PanelKit.Indent(row, 22));
        return foot;
    }

    /// <summary>
    /// The link shows until the heading it repeats is on the page. Hiding it makes the page longer, which only brings
    /// the heading further in, so the two never take turns.
    /// </summary>
    private void ShowAfterLink()
    {
        var bar = _truthScroll.GetVScrollBar();
        _afterFoot.Visible = AfterTop() > bar.Value + bar.Page - FadeHeight;
    }

    /// <summary>How far down the truth card's whole column what came after begins, wherever it is scrolled to.</summary>
    private float AfterTop() => _afterHeading.GetGlobalRect().Position.Y - _truthScroll.GetChild<Control>(0).GetGlobalRect().Position.Y;

    /// <summary>Scrolls the truth card to what came after and leaves the keys there, to read on.</summary>
    private void GoToAfter()
    {
        _truthScroll.GrabFocus();
        _truthScroll.ScrollVertical = Mathf.RoundToInt(AfterTop() - TopFadeHeight);
    }

    /// <summary>Each idea in the order solved, then those left unsolved, marked and faded.</summary>
    private void FillLearned(VBoxContainer column, DebriefView view)
    {
        var debrief = view.Debrief;
        var ink = UiTheme.Palette("ink");
        if (view.Topic.Length > 0)
        {
            var topic = PanelKit.Text(view.Topic);
            topic.Name = "Topic";
            topic.ThemeTypeVariation = "SectionLabel";
            topic.AddThemeFontSizeOverride("font_size", topic.GetThemeFontSize("font_size", "SectionLabel") + 6);
            topic.AddThemeColorOverride("font_color", ink);
            column.AddChild(topic);
            column.AddChild(PanelKit.Spacer(16));
        }

        var ideas = debrief.IdeasInFoundOrder.Select(i => (Idea: i, Solved: true))
            .Concat(debrief.UnsolvedIdeas.Select(i => (Idea: i, Solved: false)));
        foreach (var (idea, solved) in ideas)
        {
            var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            header.AddThemeConstantOverride("separation", 14);
            var title = PanelKit.Text(idea.Title);
            title.Name = "Idea_" + idea.Id;
            title.ThemeTypeVariation = "SectionLabel";
            title.AddThemeColorOverride("font_color", solved ? ink : ink with { A = 0.6f });
            header.AddChild(title);
            if (!solved)
            {
                var mark = new Label { Text = "ui.debrief.unsolved", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
                PanelType.Reading(mark, -5);
                mark.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
                header.AddChild(mark);
            }

            column.AddChild(header);
            column.AddChild(PanelKit.Spacer(4));
            var explanation = PanelKit.Text(idea.Explanation);
            PanelType.Reading(explanation, -2);
            explanation.AddThemeColorOverride("font_color", solved ? ink : ink with { A = 0.6f });
            column.AddChild(explanation);
            column.AddChild(PanelKit.Spacer(20));
        }
    }

    private string SlotName(DebriefView view, string slotId)
    {
        var index = view.Slots.ToList().FindIndex(s => s.Id == slotId);
        if (index < 0)
        {
            return string.Empty;
        }

        var number = NumberFormat.Integer(index + 1, SettingsService.Instance.CurrentLocale);
        return PanelKit.Format(this, "ui.board.slot", number, Tr("ui.room." + view.Slots[index].RoomId));
    }

    private void BackToMenu()
    {
        if (_leaving)
        {
            return;
        }

        _leaving = true;
        // The case is over: the menu should not offer to carry on with it.
        CaseGenerationService.Instance.Cancel();
        SceneFader.Instance.ChangeScene(MenuScene);
    }

    /// <summary>The heading of what came after, at the truth card's foot, with a painted arrow down to it.</summary>
    private sealed partial class AfterLink : CardButton
    {
        private const float ArrowRoom = 20f;

        public AfterLink()
            : base(AfterKey)
        {
        }

        public override void _Ready()
        {
            base._Ready();
            Alignment = HorizontalAlignment.Left;
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            CustomMinimumSize = new Vector2(GetCombinedMinimumSize().X + ArrowRoom, 0);
        }

        public override void _Draw()
        {
            const float w = 16f;
            const float h = 12f;
            var centre = new Vector2(IsLayoutRtl() ? w / 2 : Size.X - w / 2, Size.Y / 2);
            DrawColoredPolygon(
                [centre + new Vector2(-w / 2, -h / 2), centre + new Vector2(w / 2, -h / 2), centre + new Vector2(0, h / 2)],
                GetThemeColor("font_color"));
        }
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
