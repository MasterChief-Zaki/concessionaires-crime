using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// What every machine shares: a line that says what to do next, the machine itself, and a handle that is latched until
/// a forecast is marked. Working it shows what happens, with no tick and no cross, as often as the player likes. With
/// reduced motion the handle steps through still pictures instead.
/// </summary>
public abstract partial class MachineView : HandView
{
    private const int Stills = 3;

    private readonly string _workKey;
    private readonly string _backKey;
    private readonly Label _status = new()
    {
        Name = "HandStatus",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(0, 64),
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    private readonly CardButton _easier = new("ui.hand.easier") { Name = "Easier", SizeFlagsVertical = SizeFlags.ShrinkCenter, Visible = false };
    private Tween? _motion;
    private bool _early;

    protected MachineView(MachinePlay play, string workKey, string backKey)
        : base(play)
    {
        Machine = play;
        _workKey = workKey;
        _backKey = backKey;
        Board = new Control { Name = "Board", CustomMinimumSize = new Vector2(0, 400), SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
    }

    public override string OpenKey => "ui.machine.open";

    /// <summary>How far the machine has come: 0 at rest, 1 when it has shown what happens.</summary>
    internal float Progress { get; private set; }

    protected MachinePlay Machine { get; }

    protected Control Board { get; }

    /// <summary>All the height the paper leaves.</summary>
    protected float BoardHeight => Board.Size.Y;

    protected MachinePart Handle { get; } = new() { Name = "Handle" };

    protected bool Rtl => IsLayoutRtl();

    /// <summary>The seconds the machine takes.</summary>
    protected virtual float Duration => 1.1f;

    /// <summary>Slow at both ends, unless the machine does the same several times over.</summary>
    protected virtual Tween.TransitionType Pace => Tween.TransitionType.Sine;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 6);
        PanelType.Reading(_status);

        // The easier hand is offered beside the line, so that the offer never takes height from the board.
        var top = new HBoxContainer { Name = "Top", MouseFilter = MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("separation", 16);
        _status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(_status);
        top.AddChild(_easier);
        AddChild(top);
        AddChild(Board);
        Build();
        Board.AddChild(Handle);
        Handle.Pressed += Press;
        Board.Draw += Paint;
        Board.Resized += Place;
        BuildBelow();
        _easier.Pressed += TakeEasier;
        Refresh();
        Place();
    }

    public override void TakeOver(HandView before)
    {
        if (before is MachineView machine)
        {
            (Progress, _early) = (machine.Progress, machine._early);
        }
    }

    public override void PlayEnding()
    {
        Machine.ShowRight();
        Rest();
        Go(1);
    }

    protected static string Number(int number) => NumberFormat.Integer(number, SettingsService.Instance.CurrentLocale);

    /// <summary>Makes the machine's parts on the board.</summary>
    protected abstract void Build();

    /// <summary>Anything under the board, above the easier hand's button.</summary>
    protected virtual void BuildBelow()
    {
    }

    /// <summary>Lays the parts out for the board's size, mirrored for Arabic, and links their focus.</summary>
    protected abstract void Arrange();

    /// <summary>Draws the machine on the board, behind its parts.</summary>
    protected abstract void Paint();

    /// <summary>The line that says what to do; <paramref name="early"/> when the latched handle was tried.</summary>
    protected abstract string Status(bool early);

    /// <summary>The marks have changed or the machine has moved: bring the parts' texts up to date.</summary>
    protected virtual void Update()
    {
    }

    /// <summary>The player changed a setting or a mark: the machine goes back to rest.</summary>
    protected void Changed()
    {
        Sound(HandlingSound.Paper);
        Rest();
    }

    protected virtual void Press()
    {
        if (Play.Settled)
        {
            return;
        }

        if (!Play.CanWork)
        {
            Refuse();
            return;
        }

        Sound(HandlingSound.Metal);
        if (Progress >= 1)
        {
            Go(0);
            return;
        }

        if (Progress <= 0)
        {
            Play.Work();
        }

        if (UiTheme.ReducedMotion)
        {
            SetProgress(Mathf.Min(1, (Mathf.Floor(Progress * Stills + 0.5f) + 1) / Stills));
        }
        else
        {
            Go(1);
        }
    }

    /// <summary>Latched: the line above says, in red, what is still missing.</summary>
    protected void Refuse()
    {
        _early = true;
        Refresh();
    }

    protected void Rest()
    {
        _early = false;
        _motion?.Kill();
        SetProgress(0);
    }

    protected void Refresh()
    {
        _status.Text = Play.Settled ? Tr("ui.machine.ending") : Status(_early);
        _status.AddThemeColorOverride("font_color", UiTheme.Palette(_early || Play.Settled ? "accent" : "ink"));
        Handle.SetText(Tr(HandleKey()));
        _easier.Visible = Play.OffersEasier;
        Update();
        Repaint();
    }

    protected virtual string HandleKey() =>
        Progress >= 1 ? _backKey : Progress > 0 && UiTheme.ReducedMotion ? "ui.machine.step" : _workKey;

    protected void Repaint()
    {
        Board.QueueRedraw();
        foreach (var child in Board.GetChildren())
        {
            (child as CanvasItem)?.QueueRedraw();
        }
    }

    /// <summary>The x of something <paramref name="width"/> wide on the board, on the other side in Arabic.</summary>
    protected float Mirror(float x, float width = 0) => Rtl ? Board.Size.X - x - width : x;

    protected void Lay(Control part, float x, float y, float width, float height)
    {
        // Size before position: in a right-to-left layout a control grows from its right edge.
        part.Size = new Vector2(width, height);
        part.Position = new Vector2(Mirror(x, width), y);
    }

    /// <summary>Where the arrows and the pad's cross lead from <paramref name="from"/>; null leaves it to the layout.</summary>
    protected void Link(Control from, Control? up, Control? down, Control? before, Control? after)
    {
        from.FocusNeighborTop = To(up);
        from.FocusNeighborBottom = To(down);
        from.FocusNeighborLeft = To(Rtl ? after : before);
        from.FocusNeighborRight = To(Rtl ? before : after);

        NodePath To(Control? to) => to is null ? new NodePath() : from.GetPathTo(to);
    }

    /// <summary>The latch across the handle until a forecast is marked.</summary>
    protected void DrawLatch(MachinePart on, Vector2 centre)
    {
        if (!Play.CanWork && !Play.Settled)
        {
            on.DrawLine(centre + new Vector2(-34, 0), centre + new Vector2(34, 0), UiTheme.Palette("ink"), 7);
        }
    }

    private void Place()
    {
        if (Board.Size.X > 0)
        {
            Arrange();
            Repaint();
        }
    }

    private void Go(float to)
    {
        _motion?.Kill();
        if (UiTheme.ReducedMotion || !IsInsideTree())
        {
            SetProgress(to);
            return;
        }

        _motion = CreateTween();
        _motion.TweenMethod(Callable.From<float>(SetProgress), Progress, to, Duration * Mathf.Abs(to - Progress))
            .SetTrans(Pace).SetEase(Tween.EaseType.InOut);
    }

    private void SetProgress(float progress)
    {
        Progress = progress;
        Refresh();
        Place();
    }
}

/// <summary>
/// A part of a machine the player presses: drawn by its view, with an optional text of its own that shrinks to fit.
/// The focus is a second line and a corner mark, never colour alone.
/// </summary>
public partial class MachinePart : BaseButton
{
    private const int MinSize = 13;

    private readonly Label _label = new()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        ClipText = true,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        TextDirection = TextDirection.Auto,
        MouseFilter = MouseFilterEnum.Ignore,
        ThemeTypeVariation = "OptionLabel",
    };

    private Rect2? _room;
    private int _most = HandView.QuestionType;

    public Action<MachinePart>? Drawing { get; set; }

    /// <summary>Whether the whole text shows.</summary>
    internal bool TextFits { get; private set; } = true;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddChild(_label);
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
        Resized += Fit;
        Fit();
    }

    public void SetText(string text, string colour = "ink")
    {
        _label.AddThemeColorOverride("font_color", UiTheme.Palette(colour));
        if (_label.Text != text)
        {
            _label.Text = text;
            Fit();
        }
    }

    /// <summary>Where the text goes, as it lies in a left-to-right layout, and its largest type.</summary>
    public void SetRoom(Rect2 room, int most)
    {
        _room = room;
        _most = most;
        Fit();
    }

    public override void _Draw()
    {
        Drawing?.Invoke(this);
        if (HasFocus())
        {
            var red = UiTheme.Palette("accent");
            var box = new Rect2(Vector2.Zero, Size).Grow(-2);
            DrawRect(box, red, false, 3);
            var corner = IsLayoutRtl() ? new Vector2(box.End.X, box.Position.Y) : box.Position;
            var inward = IsLayoutRtl() ? -1 : 1;
            DrawColoredPolygon([corner, corner + new Vector2(17 * inward, 0), corner + new Vector2(0, 17)], red);
        }
    }

    /// <summary>The largest type in which the whole text shows inside <paramref name="room"/>; false if not even the smallest does.</summary>
    public static bool FitText(Label label, Rect2 room, int most)
    {
        if (room.Size.X <= 0 || !label.IsInsideTree())
        {
            return true;
        }

        var font = label.GetThemeFont("font");
        var size = most;
        while (size > MinSize && !Fits(size))
        {
            size--;
        }

        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeConstantOverride("line_spacing", 0);
        label.Size = room.Size;
        label.Position = room.Position;
        return Fits(size);

        bool Fits(int at)
        {
            var needed = font.GetMultilineStringSize(label.Text, HorizontalAlignment.Center, room.Size.X, at);
            return needed.X <= room.Size.X && needed.Y <= room.Size.Y;
        }
    }

    /// <summary>One type for all: the largest, up to <paramref name="most"/>, in which every label shows in its room.</summary>
    public static int FitTogether(IReadOnlyCollection<(Label Label, Rect2 Room)> texts, int most)
    {
        var type = most;
        foreach (var (label, room) in texts)
        {
            FitText(label, room, type);
            type = Mathf.Min(type, label.GetThemeFontSize("font_size"));
        }

        foreach (var (label, room) in texts)
        {
            FitText(label, room, type);
        }

        return type;
    }

    /// <summary>One type for several parts, by the rooms set before.</summary>
    public static int FitTogether(IReadOnlyCollection<MachinePart> parts, int most)
    {
        var type = parts.Count == 0 ? most : parts.Min(p =>
        {
            p._most = most;
            p.Fit();
            return p._label.GetThemeFontSize("font_size");
        });
        foreach (var part in parts)
        {
            part._most = type;
            part.Fit();
        }

        return type;
    }

    private void Fit()
    {
        var room = _room ?? new Rect2(Vector2.Zero, Size);
        if (IsLayoutRtl())
        {
            room.Position = room.Position with { X = Size.X - room.End.X };
        }

        TextFits = FitText(_label, room, _most);
    }
}
