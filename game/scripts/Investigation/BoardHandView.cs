using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// What every card puzzle on the back of the paper has: a line that says what to do and what the object answered, a
/// board laid out by hand and mirrored for Arabic, the clue last read, the easier hand on offer, and one number for the
/// object's motion: 0 at rest, 1 settled, -1 not settled. A subclass builds its board and draws the object.
/// </summary>
public abstract partial class BoardHandView : HandView
{
    protected const float BoardHeight = 476;
    protected const float SideWidth = 104;
    protected const float Gap = 16;

    private readonly Label _status = new()
    {
        Name = "HandStatus",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(0, 76),
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    private readonly Label _clue = new()
    {
        Name = "Clue",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        TextDirection = TextDirection.Auto,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    private readonly PanelContainer _slip = new() { Name = "ClueSlip", MouseFilter = MouseFilterEnum.Ignore };
    private readonly CardButton _easier = new("ui.hand.easier") { Name = "Easier", SizeFlagsHorizontal = SizeFlags.ShrinkCenter, Visible = false };
    private Tween? _motion;

    protected BoardHandView(HandPlay play)
        : base(play)
    {
        Missed = play.ClueOf is not null;
    }

    /// <summary>Where the object stands: 0 at rest, 1 settled, -1 not settled.</summary>
    internal float Travel { get; private set; }

    protected Control Board { get; } = new() { Name = "Board", CustomMinimumSize = new Vector2(0, BoardHeight), MouseFilter = MouseFilterEnum.Ignore };

    /// <summary>The peg's rest, for the puzzles that have one.</summary>
    protected HandGadget Peg { get; } = new("ui.hand.peg") { Name = "Peg" };

    /// <summary>The card in hand.</summary>
    protected string? Held { get; set; }

    protected bool PegInHand { get; set; }

    /// <summary>The object has answered that the cards as they lie are not right.</summary>
    protected bool Missed { get; set; }

    /// <summary>The object was worked too soon: the line above says in red what is still missing.</summary>
    protected bool Early { get; set; }

    protected bool Rtl => IsLayoutRtl();

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 6);
        PanelType.Reading(_status, -2);
        AddChild(_status);
        AddChild(Board);
        Build();
        if (Play.Mechanic.UsesPeg)
        {
            Peg.Pressed += TakePeg;
            Peg.Drawing = DrawPegRest;
            Board.AddChild(Peg);
        }

        AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _slip.AddThemeStyleboxOverride("panel", PanelKit.Slip(16, 8));
        PanelType.Reading(_clue, -3);
        _clue.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        _slip.AddChild(_clue);
        AddChild(_slip);
        AddChild(_easier);
        _easier.Pressed += TakeEasier;
        Travel = Play.Settled ? 1 : Missed ? -1 : 0;
        Board.Resized += LayOut;
        Refresh();
        LayOut();
    }

    public override void PlayEnding()
    {
        Held = null;
        PegInHand = Missed = Early = false;
        Play.ShowRight();
        Refresh();
        Move(1);
    }

    /// <summary>Makes the board's controls.</summary>
    protected abstract void Build();

    /// <summary>Gives them their places on a board <paramref name="width"/> wide, and links their focus.</summary>
    protected abstract void Arrange(float width);

    /// <summary>Shows the cards where they lie now.</summary>
    protected abstract void Lay();

    /// <summary>The line above the board: its string, and whether it is in red.</summary>
    protected abstract (string Key, bool Red) Status();

    /// <summary><see cref="Travel"/> has changed.</summary>
    protected virtual void Moved() => Board.QueueRedraw();

    /// <summary>The next thing to do takes the focus, so keys and pad need no walk back across the board.</summary>
    protected virtual void FocusOnward()
    {
    }

    protected static float Mirror(float x, float width, float whole, bool rtl) => rtl ? whole - x - width : x;

    /// <summary>Sets a control of the board where it stands in a left-to-right layout. Size before position: in Arabic a control grows from its right edge.</summary>
    protected void Set(Control control, float x, float y, float width, float height)
    {
        control.Size = new Vector2(width, height);
        control.Position = new Vector2(Mirror(x, width, Board.Size.X, Rtl), y);
    }

    /// <summary>One type size for all of <paramref name="slips"/>: the largest in which every one of <paramref name="texts"/> fits every slip.</summary>
    protected void OneSize(IReadOnlyCollection<HandSlip> slips, IReadOnlyCollection<string> texts)
    {
        var type = slips.Select(s => s.Size).Distinct().Min(size => HandSlip.LargestType(_clue, texts, size, Play.Mechanic.UsesPeg));
        foreach (var slip in slips)
        {
            slip.TypeSize = type;
        }
    }

    /// <summary>Where the arrows and the pad's cross lead; <paramref name="before"/> and <paramref name="after"/> are in reading direction.</summary>
    protected void Link(Control from, Control? up, Control? down, Control before, Control after)
    {
        from.FocusNeighborTop = from.GetPathTo(up ?? from);
        from.FocusNeighborBottom = down is null ? new NodePath() : from.GetPathTo(down);
        from.FocusNeighborLeft = from.GetPathTo(Rtl ? after : before);
        from.FocusNeighborRight = from.GetPathTo(Rtl ? before : after);
    }

    protected void Show(HandSlip slip, string? part) =>
        slip.Show(part, part is null ? string.Empty : Play.TextOf(part), part is not null && part == Held, part is not null && part == Play.Peg && !PegInHand);

    protected void Refresh()
    {
        Lay();
        var (key, red) = Status();
        _status.Text = Tr(key);
        _status.AddThemeColorOverride("font_color", UiTheme.Palette(red ? "accent" : "ink"));
        ShowClue(Play.ClueOf);
        _easier.Visible = Play.OffersEasier;
        foreach (var gadget in Board.FindChildren("*", owned: false).OfType<HandGadget>())
        {
            gadget.QueueRedraw();
        }

        Board.QueueRedraw();
    }

    /// <summary>A clue once read stays on its card: it shows again whenever that card has the focus.</summary>
    protected virtual void ShowClue(string? part)
    {
        var card = Play.Cards.FirstOrDefault(p => p.Id == part && Play.Clues.Contains(p.Clue))
            ?? Play.Cards.FirstOrDefault(p => p.Id == Play.ClueOf);
        _slip.Visible = card is not null;
        _clue.Text = card is null ? string.Empty : $"{Play.TextOf(card.Id)}\n{card.Clue}".TrimEnd();
    }

    /// <summary>Moves a card; what the object said of the cards before no longer holds.</summary>
    protected void Put(string part, string? place)
    {
        Sound(HandlingSound.Paper);
        Held = null;
        Missed = Early = false;
        Play.Put(part, place);
        Refresh();
        Move(0);
    }

    /// <summary>The peg goes on the card, or the card is taken in hand, or let go again.</summary>
    protected void ChooseCard(string part)
    {
        Sound(HandlingSound.Paper);
        if (PegInHand)
        {
            PegInHand = false;
            Play.PutPeg(part);
            Refresh();
            FocusOnward();
            return;
        }

        Held = Held == part ? null : part;
        Refresh();
    }

    /// <summary>Works the object. While something is missing it stays latched, and the line above says what.</summary>
    protected void WorkObject()
    {
        if (Play.Settled)
        {
            return;
        }

        Held = null;
        PegInHand = false;
        if (!Play.CanWork)
        {
            Early = true;
            Refresh();
            return;
        }

        Sound(HandlingSound.Metal);
        var settled = Play.Work();
        Missed = !settled;
        Refresh();
        Move(settled ? 1 : -1);
        if (settled)
        {
            UiSounds.Stamp();
        }
        else
        {
            Sound(HandlingSound.Lid);
        }
    }

    protected void Move(float to)
    {
        _motion?.Kill();
        if (Mathf.IsEqualApprox(Travel, to))
        {
            return;
        }

        if (UiTheme.ReducedMotion || !IsInsideTree())
        {
            SetTravel(to);
            return;
        }

        _motion = CreateTween();
        _motion.TweenMethod(Callable.From<float>(SetTravel), Travel, to, to > 0 ? 1.1 : 0.6)
            .SetTrans(to < 0 ? Tween.TransitionType.Bounce : Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
    }

    /// <summary>The same answer again, seen again.</summary>
    protected void MoveAfresh(float to)
    {
        _motion?.Kill();
        SetTravel(0);
        Move(to);
    }

    /// <summary>A handle's latch: a bar across it while the object cannot be worked.</summary>
    protected void DrawLatch(HandGadget on, Vector2 hub)
    {
        if (!Play.CanWork && !Play.Settled)
        {
            on.DrawLine(hub + new Vector2(-32, 18), hub + new Vector2(32, 18), UiTheme.Palette("ink"), 7);
        }
    }

    /// <summary>An arrow pointing up (<paramref name="up"/> = -1) or down (1) at <paramref name="tip"/>: which way the object went.</summary>
    protected static void DrawArrow(CanvasItem on, Vector2 tip, int up) =>
        on.DrawColoredPolygon([tip, tip + new Vector2(-15, -20 * up), tip + new Vector2(15, -20 * up)], UiTheme.Palette("accent"));

    private void TakePeg()
    {
        if (Play.Settled)
        {
            return;
        }

        Sound(HandlingSound.Metal);
        Held = null;
        PegInHand = !PegInHand;
        Refresh();
        if (PegInHand)
        {
            PegTarget.GrabFocus();
        }
    }

    /// <summary>The card the focus goes to when the peg is taken up.</summary>
    protected virtual Control PegTarget => FirstControl;

    private void SetTravel(float travel)
    {
        Travel = travel;
        Moved();
    }

    private void LayOut()
    {
        if (Board.Size.X > 0)
        {
            Arrange(Board.Size.X);
            Moved();
        }
    }

    /// <summary>The peg in its rest; an empty ring while it sits on a card; held high while it is in hand.</summary>
    private void DrawPegRest(HandGadget on)
    {
        var centre = new Vector2(on.Size.X / 2, 34);
        if (PegInHand || Play.Peg is null)
        {
            HandSlip.DrawPeg(on, centre + (PegInHand ? new Vector2(0, -8) : Vector2.Zero), 1.5f);
        }
        else
        {
            on.DrawArc(centre + new Vector2(0, 14), 11, 0, Mathf.Tau, 24, UiTheme.Palette("ink"), 3, true);
        }
    }
}

/// <summary>Something on the board that is pressed and is no card: the peg's rest, a handle, a tray. A drawing over its name, if it has one.</summary>
public sealed partial class HandGadget : BaseButton
{
    private readonly string _key;

    public HandGadget(string key)
    {
        _key = key;
    }

    public HandGadget()
        : this(string.Empty)
    {
    }

    public Action<HandGadget>? Drawing { get; set; }

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
        if (_key.Length == 0)
        {
            return;
        }

        var name = new Label
        {
            Text = _key,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        PanelType.Reading(name, -5);
        AddChild(name);
        name.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        name.OffsetBottom = -8;
    }

    public override void _Draw()
    {
        Drawing?.Invoke(this);
        if (HasFocus())
        {
            // The corner mark beside the frame: focus is not told by colour alone.
            var red = UiTheme.Palette("accent");
            DrawRect(new Rect2(Vector2.Zero, Size).Grow(-2), red, false, 3);
            DrawColoredPolygon([Vector2.Zero, new Vector2(17, 0), new Vector2(0, 17)], red);
        }
    }
}
