using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// A puzzle's hand on the back of the paper. The view moves the cards of a <see cref="HandPlay"/> and shows what the
/// object answers; it never touches the desk, so nothing done here can open the evidence.
/// </summary>
public abstract partial class HandView : TryOutView
{
    protected HandView(HandPlay play)
    {
        Play = play;
    }

    /// <summary>The player takes the easier hand on offer.</summary>
    public event Action? EasierTaken;

    public HandPlay Play { get; }

    /// <summary>What the button that brings it up says.</summary>
    public virtual string OpenKey => "ui.hand.open";

    /// <summary>The view for the hand's mechanic: a new mechanic adds its own here.</summary>
    public static HandView? Create(HandPlay? play) => play?.Mechanic switch
    {
        RunMechanic => new RunView(play),
        TraysMechanic => new TraysView(play),
        RemoveMechanic => new RemoveView(play),
        SheetsMechanic => new SheetsView(play),
        SlatsMechanic => new SlatsView(play),
        OwnMechanic => new OwnView(play),
        RodsMechanic => new RodsView((MachinePlay)play),
        KnightMechanic => new KnightView((KnightPlay)play),
        ArmMechanic => new ArmView((MachinePlay)play),
        TapsMechanic => new TapsView((MachinePlay)play),
        ValvesMechanic => new ValvesView((MachinePlay)play),
        ShadowsMechanic => new ShadowsView((MachinePlay)play),
        RecordsMechanic => new RecordsView((MachinePlay)play),
        DrumMechanic => new DrumView((MachinePlay)play),
        StarMechanic => new StarView((MachinePlay)play),
        _ => null,
    };

    /// <summary>
    /// Takes over from the view of the same hand in another language, before this one is shown: what the player has in
    /// hand and how far the object has come. Where the cards lie is the <see cref="Play"/>'s.
    /// </summary>
    public virtual void TakeOver(HandView before)
    {
    }

    /// <summary>After an accepted answer: the cards lie right and the object plays its right ending.</summary>
    public abstract void PlayEnding();

    /// <summary>The written answer fell short, and the slot has kept its hand.</summary>
    public virtual void AnswerFellShort()
    {
    }

    /// <summary>The type of the question beside the hand, which the hand's own texts should reach.</summary>
    internal static int QuestionType => UiTheme.Shared.GetFontSize("font_size", "OptionLabel") + 2;

    /// <summary>The height a slip under the board needs for the longest of <paramref name="texts"/>, so that a clue never moves the board.</summary>
    protected static float SlipHeight(Label label, IEnumerable<string> texts, float width)
    {
        var font = label.GetThemeFont("font");
        var size = label.GetThemeFontSize("font_size");
        var spacing = label.GetThemeConstant("line_spacing");
        return texts.Select(t => font.GetMultilineStringSize(t, HorizontalAlignment.Left, width - 2 * SlipPad.X, size).Y).Select(h => h + (h / font.GetHeight(size) - 1) * spacing)
            .DefaultIfEmpty(0).Max() + 2 * SlipPad.Y;
    }

    protected static readonly Vector2I SlipPad = new(16, 8);

    protected static void Sound(HandlingSound sound) => AudioMix.Instance?.Handling.Play(sound);

    protected void TakeEasier() => EasierTaken?.Invoke();
}

/// <summary>
/// A place a card can lie: a slip on the table, or a shelf. Drawn, not themed, so a card, an empty place, the card in
/// hand, the peg and the focus each have a shape of their own beside their colour. Keys and pads press it as they do a button.
/// </summary>
public partial class HandSlip : BaseButton
{
    private const float Pad = 10;
    private const float PegPad = 28;
    private const int MinSize = 13;

    private readonly Label _label = new()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart,

        // Clipped, a label asks for no height of its own: else it keeps the height its text took in a narrower slip.
        ClipText = true,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        TextDirection = TextDirection.Auto,
        MouseFilter = MouseFilterEnum.Ignore,
        ThemeTypeVariation = "OptionLabel",
    };

    /// <summary>The largest type: a little over the question's.</summary>
    private static int MostType => HandView.QuestionType + 2;

    private bool _held;
    private bool _pegged;
    private bool _fits = true;
    private int? _typeSize;

    /// <summary>The shelf's place in the hand, or null for a slip on the table.</summary>
    public string? Place { get; init; }

    /// <summary>Whether it is only read, never pressed or focused.</summary>
    public bool Passive { get; init; }

    /// <summary>Whether the player may write on the card: it then carries a pencil.</summary>
    public bool Pencilled { get; set; }

    /// <summary>The one type size of the whole hand (<see cref="LargestType"/>); null fits this slip alone.</summary>
    public int? TypeSize
    {
        get => _typeSize;
        set
        {
            _typeSize = value;
            Fit();
        }
    }

    /// <summary>The card lying here; null when the place is empty.</summary>
    public string? Part { get; private set; }

    /// <summary>Whether the whole text shows, on the slip.</summary>
    internal bool TextFits => _fits && new Rect2(Vector2.Zero, Size).Encloses(TextRect);

    internal Rect2 TextRect => _label.GetRect();

    internal int TextType => _label.GetThemeFontSize("font_size");

    public override void _Ready()
    {
        FocusMode = Passive ? FocusModeEnum.None : FocusModeEnum.All;
        MouseFilter = Passive ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddChild(_label);
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        Resized += Fit;
        Fit();
    }

    public void Show(string? part, string text, bool held, bool pegged)
    {
        Part = part;
        _held = held;
        _pegged = pegged;
        _label.Text = part is null ? string.Empty : text;
        Fit();
        QueueRedraw();
    }

    public override void _Draw()
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var box = new Rect2(Vector2.Zero, Size).Grow(-3);
        if (Part is null)
        {
            foreach (var (from, to) in Edges(box))
            {
                DrawDashedLine(from, to, ink with { A = 0.45f }, 2, 7);
            }
        }
        else
        {
            if (_held)
            {
                // Lifted off the table: a hard shadow under it.
                DrawRect(box with { Position = box.Position + new Vector2(4, 5) }, ink with { A = 0.35f });
            }

            DrawRect(box, UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), IsHovered() ? 0.95f : 0.7f));
            DrawRect(box, _held ? red : ink, false, _held ? 5 : 2);
        }

        if (HasFocus())
        {
            // A second line inside and a corner mark: focus is not told by colour alone.
            DrawRect(box.Grow(-5), red, false, 2);
            var corner = IsLayoutRtl() ? new Vector2(box.End.X, box.Position.Y) : box.Position;
            var inward = IsLayoutRtl() ? -1 : 1;
            DrawColoredPolygon([corner, corner + new Vector2(17 * inward, 0), corner + new Vector2(0, 17)], red);
        }

        if (Pencilled && Part is not null)
        {
            DrawPencil(this, new Vector2(IsLayoutRtl() ? 12 : Size.X - 12, Size.Y - 12), IsLayoutRtl() ? -1 : 1);
        }

        if (_pegged)
        {
            DrawPeg(this, new Vector2(IsLayoutRtl() ? 13 : Size.X - 13, 13), 1);
        }
    }

    /// <summary>The largest type in which every one of <paramref name="texts"/> shows on a slip of <paramref name="size"/>, pegged or not.</summary>
    public static int LargestType(Label like, IEnumerable<string> texts, Vector2 size, bool canBePegged)
    {
        var room = Room(size, canBePegged ? PegPad : Pad);
        var font = like.GetThemeFont("font", "OptionLabel");
        var all = texts.ToList();
        var type = MostType;
        while (type > MinSize && !all.All(t => Fits(font, t, room, type)))
        {
            type--;
        }

        return type;
    }

    /// <summary>A pencil with its point at <paramref name="tip"/>'s far side, leaning outwards.</summary>
    public static void DrawPencil(CanvasItem on, Vector2 tip, int outward)
    {
        var ink = UiTheme.Palette("ink");
        var point = tip + new Vector2(-18 * outward, 0);
        var along = new Vector2(outward, -1).Normalized();
        on.DrawLine(point + along * 7, point + along * 25, UiTheme.Palette("accent"), 7, true);
        on.DrawLine(point, point + along * 8, ink, 3, true);
    }

    /// <summary>The peg: a round head over a split point.</summary>
    public static void DrawPeg(CanvasItem on, Vector2 head, float scale)
    {
        var red = UiTheme.Palette("accent");
        var ink = UiTheme.Palette("ink");
        on.DrawColoredPolygon(
            [head + new Vector2(-6, 4) * scale, head + new Vector2(6, 4) * scale, head + new Vector2(4, 28) * scale, head + new Vector2(0, 34) * scale, head + new Vector2(-4, 28) * scale], red);
        on.DrawLine(head + new Vector2(0, 12) * scale, head + new Vector2(0, 33) * scale, ink, 1.5f * scale, true);
        on.DrawCircle(head, 9 * scale, red, true, -1, true);
        on.DrawCircle(head, 9 * scale, ink, false, 2 * scale, true);
    }

    private static (Vector2 From, Vector2 To)[] Edges(Rect2 box)
    {
        var right = new Vector2(box.End.X, box.Position.Y);
        var left = new Vector2(box.Position.X, box.End.Y);
        return [(box.Position, right), (right, box.End), (box.End, left), (left, box.Position)];
    }

    private static Vector2 Room(Vector2 size, float pad) => size - new Vector2(pad * 2, 6);

    private static bool Fits(Font font, string text, Vector2 room, int type)
    {
        var needed = font.GetMultilineStringSize(text, HorizontalAlignment.Center, room.X, type);
        return needed.X <= room.X && needed.Y <= room.Y;
    }

    /// <summary>The hand's one type size, or the largest in which this slip's whole text shows.</summary>
    private void Fit()
    {
        // The text stays clear of the peg, and in the middle.
        var pad = _pegged ? PegPad : Pad;
        var room = Room(Size, pad);
        if (room.X <= 0 || !IsInsideTree())
        {
            return;
        }

        var font = _label.GetThemeFont("font");
        var size = _typeSize ?? MostType;
        while (_typeSize is null && size > MinSize && !Fits(font, _label.Text, room, size))
        {
            size--;
        }

        _fits = Fits(font, _label.Text, room, size);
        _label.AddThemeFontSizeOverride("font_size", size);
        _label.AddThemeConstantOverride("line_spacing", 0);
        _label.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));

        // Size before position: in a right-to-left layout a control grows from its right edge.
        _label.Size = room;
        _label.Position = new Vector2(pad, 3);
    }
}
