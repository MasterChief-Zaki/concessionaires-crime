using System;
using System.Collections.Generic;
using Concessionaire.Core.Prologue;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// Everything flat in the opening film: the black it starts from, the amber it goes through, the wide frame that opens
/// before Nadia's view is the player's, the captions, the words over the party, and the way to skip in the lower
/// corner. It sits over the scene's HUD and under the fader. <see cref="Show"/> puts it all where it is at a moment.
/// </summary>
public sealed partial class FilmTitles : CanvasLayer
{
    private const string AmberShader = "res://art/shaders/film_amber.gdshader";

    /// <summary>The picture is 2.39 times as wide as high while the bars are in.</summary>
    private const float Wide = 2.39f;

    /// <summary>How far under their place in play the captions stand, in pixels.</summary>
    private const float CaptionsLower = 172;

    private static readonly Dictionary<string, string> Speakers = new(StringComparer.Ordinal)
    {
        [FilmCut.Nadia] = "npc.nadia.name",
        [FilmCut.Investigator] = "npc.investigator.name",
    };

    private readonly Func<double> _now;
    private Control _root = null!;
    private ColorRect _black = null!;
    private ColorRect _amber = null!;
    private ColorRect _top = null!;
    private ColorRect _bottom = null!;
    private Control _hint = null!;
    private Label _key = null!;
    private BrushTag _title = null!;
    private SubtitleLayer _captions = null!;
    private bool _pad;

    /// <param name="now">The film's own time.</param>
    public FilmTitles(Func<double> now) => _now = now;

    public FilmTitles()
        : this(() => 0)
    {
    }

    /// <summary>How present a captioned line is, for the mix.</summary>
    public float SpeechPresence => _captions.SpeechPresence;

    /// <summary>What the skip hint reads, or null while it is not shown.</summary>
    public string? Hint => _hint.Visible && _hint.Modulate.A > 0.5f ? _key.Text : null;

    /// <summary>The caption lines shown.</summary>
    public SubtitleLayer Captions => _captions;

    public override void _Ready()
    {
        Name = "FilmTitles";
        Layer = 50;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        _root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_root);
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.LayoutDirection = rtl ? Control.LayoutDirectionEnum.Rtl : Control.LayoutDirectionEnum.Ltr;

        var night = UiTheme.Palette("scrim") with { A = 1 };
        _amber = Sheet("Amber", Colors.White);
        _amber.Material = new ShaderMaterial { Shader = GD.Load<Shader>(AmberShader) };
        _black = Sheet("Black", night.Darkened(0.6f));
        _top = Sheet("BarTop", night.Darkened(0.6f));
        _bottom = Sheet("BarBottom", night.Darkened(0.6f));

        BuildTitle();
        _captions = new SubtitleLayer(_now, _ => 1f, Speakers);
        _root.AddChild(_captions);
        _captions.Name = "FilmCaptions";

        // Lower than over the tray in play: here there is a bar for them.
        _captions.OffsetTop = _captions.OffsetBottom = CaptionsLower;
        BuildHint();
    }

    public override void _Input(InputEvent @event)
    {
        var pad = InputDevice.IsPad(@event, _pad);
        if (pad != _pad)
        {
            _pad = pad;
            NameKey();
        }
    }

    public void Say(FilmLine line, long number)
    {
        ArgumentNullException.ThrowIfNull(line);

        // The one before belongs to another picture; it would come up once more, over this one.
        _captions.Clear();
        _captions.Overhear(new OverheardLine(null, line.SpeakerId, line.LineId, line.LineId, SettingsService.Instance.CurrentLocale.Code, false, line.At, line.Until, number));
    }

    /// <summary>Puts the flat layers where they are at <paramref name="at"/> seconds of <paramref name="cut"/>.</summary>
    public void Show(FilmCut cut, double at)
    {
        ArgumentNullException.ThrowIfNull(cut);
        Cover(cut.Moves ? 1 - Ramp(at, cut.HintFrom, cut.HintFrom + 0.7) : StillBlack(cut, at));

        // In as the drops fill the picture, out as the camera leaves the wine in the next glass.
        var party = cut.Part(FilmShot.Party).From;
        var amber = cut.Moves ? Ramp(at, party - 0.45, party - 0.15) * (1 - Ramp(at, party + 0.1, party + 0.85)) : 0;
        _amber.Visible = amber > 0;
        var wine = (ShaderMaterial)_amber.Material;
        wine.SetShaderParameter("amount", amber);
        wine.SetShaderParameter("at", (float)at);
        wine.SetShaderParameter("turned", Ramp(at, party - 0.1, party + 0.6));

        // The still film drops the frame behind the black instead.
        Bars(cut.Moves ? 1 - Ramp(at, party + 0.6, cut.RestsAt - 0.1) : at < cut.PartyShownFrom ? 1 : 0);
        Caption(cut, at);
        _hint.Modulate = new Color(1, 1, 1, Ramp(at, cut.HintFrom, cut.HintFrom + 0.4) * (1 - Ramp(at, cut.Length - 0.5, cut.Length)));
        Title(cut, at);
    }

    /// <summary>Covers the picture with black, 0 to 1.</summary>
    public void Cover(float black)
    {
        _black.Color = _black.Color with { A = black };
        _black.Visible = black > 0;
    }

    /// <summary>Black, with the amber drawn unseen behind it.</summary>
    public void Prepare()
    {
        Cover(1);
        _amber.Visible = true;
        ((ShaderMaterial)_amber.Material).SetShaderParameter("amount", 0.5f);
    }

    /// <summary>The film was left: nothing of it stays but the black, which the film lifts.</summary>
    public void Clear()
    {
        _captions.Visible = _hint.Visible = _title.Visible = _amber.Visible = _top.Visible = _bottom.Visible = false;
    }

    /// <summary>The captions stand in the dark under the picture, and none is left over from one shot to the next.</summary>
    private void Caption(FilmCut cut, double at)
    {
        var alpha = 1f;
        foreach (var line in cut.Spoken)
        {
            if (at >= line.At)
            {
                var cutAt = cut.PartAt(line.At).To;
                alpha = 1 - Ramp(at, cutAt - 0.25, cutAt - 0.03);
            }
        }

        _captions.Modulate = new Color(1, 1, 1, alpha);
    }

    /// <summary>The words over the party, painted on with the brush. <see cref="FilmCut.TitleKey"/>.</summary>
    private void Title(FilmCut cut, double at)
    {
        var shown = Ramp(at, cut.TitleFrom, cut.TitleFrom + 0.3) * (1 - Ramp(at, cut.TitleUntil - 0.4, cut.TitleUntil));
        _title.Visible = shown > 0;
        _title.Modulate = new Color(1, 1, 1, shown);
        _title.Brush?.ShowTo(cut.Moves ? Ramp(at, cut.TitleFrom, cut.TitleFrom + 0.55) : 1);
    }

    private static float StillBlack(FilmCut cut, double at)
    {
        var party = cut.Part(FilmShot.Party).From;
        return at < party
            ? 1 - Ramp(at, cut.HintFrom, cut.HintFrom + 0.4)
            : Ramp(at, party, cut.PartyShownFrom - 0.1) * (1 - Ramp(at, cut.PartyShownFrom + 0.1, cut.Length));
    }

    private void Bars(float shown)
    {
        var screen = _root.Size;
        var bar = Mathf.Max(0, (screen.Y - (screen.X / Wide)) / 2) * shown;
        _top.Visible = _bottom.Visible = bar > 0.5f;
        _top.AnchorBottom = 0;
        _top.OffsetBottom = bar;
        _bottom.AnchorTop = 1;
        _bottom.OffsetTop = -bar;
    }

    private void BuildTitle()
    {
        var holder = new CenterContainer { Name = "Title", MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.AddChild(holder);
        holder.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        holder.OffsetTop = holder.OffsetBottom = -230;
        holder.GrowHorizontal = Control.GrowDirection.Both;
        holder.GrowVertical = Control.GrowDirection.Begin;
        _title = new BrushTag(FilmCut.TitleKey, "PanelHeader", 1.15f);
        holder.AddChild(_title);
    }

    private void BuildHint()
    {
        var hint = new HBoxContainer { Name = "SkipHint", MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        hint.AddThemeConstantOverride("separation", 10);
        _root.AddChild(hint);
        hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        hint.GrowHorizontal = Control.GrowDirection.Begin;
        hint.GrowVertical = Control.GrowDirection.Begin;
        hint.OffsetLeft = hint.OffsetRight = -64;
        hint.OffsetTop = hint.OffsetBottom = -46;
        _hint = hint;
        _key = new Label
        {
            ThemeTypeVariation = "HintKey",
            AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TextDirection = Control.TextDirection.Ltr,
        };
        hint.AddChild(_key);
        hint.AddChild(new Label
        {
            Text = "ui.hint.skip",
            ThemeTypeVariation = "HintLabel",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        });
        _hint.Modulate = Colors.Transparent;
        NameKey();
    }

    private void NameKey() => _key.Text = _pad ? "B" : Tr("ui.key.esc").ToUpperInvariant();

    private ColorRect Sheet(string name, Color colour)
    {
        var sheet = new ColorRect { Name = name, Color = colour, MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.AddChild(sheet);
        sheet.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return sheet;
    }

    /// <summary>0 before <paramref name="from"/>, 1 after <paramref name="to"/>, eased between.</summary>
    private static float Ramp(double at, double from, double to)
    {
        var t = (float)Math.Clamp((at - from) / (to - from), 0, 1);
        return t * t * (3 - (2 * t));
    }
}
