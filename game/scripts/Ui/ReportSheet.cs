using System;
using System.IO;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Case;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Save;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>What the report lies on.</summary>
public enum SheetFace
{
    /// <summary>A double page of the chapter: it brings no ground of its own, and its foot is printed on the page.</summary>
    Book,

    /// <summary>A sheet of card stock.</summary>
    Paper,

    /// <summary>The same sheet on lamp-black, over the whole screen.</summary>
    Screen,
}

/// <summary>
/// What was learnt, as a school certificate over two pages: the ideas with the player's own words on the first, the
/// corrections, the detective's work and what is worth another look on the second. Each idea opens on the second page, and so
/// does the proof. It fills its parent, which should be about 1640 by 940 or more.
/// <para>Give it the keys with <c>GrabFocus()</c>, once it can be seen. Its lines then come one after another, the mark last,
/// within three seconds; any key or click completes it, and does nothing else. With reduced motion it is complete from the
/// start. The last button then waits for a pause between two presses, so that nobody taps past the report unseen.</para>
/// <para>While anything in it has the focus it answers every key, and whoever shows it reads none: up and down choose on a
/// page and end at the last button, left and right cross between the pages, Enter opens, Esc or the pad's Start closes what
/// is open. One it does not use itself is left unhandled, for the pause card. Its last button is the only way on, and may be
/// pressed again when the way on was not free.</para>
/// </summary>
public partial class ReportSheet : Control
{
    private const float FootHeight = 82f;
    private const float PrintedFootHeight = 66f;
    private const float DuskHeight = 190f;
    private const float TopEdge = 24f;
    private const float SideEdge = 80f;
    private const float WidestSheet = 1780f;
    private const float TallestSheet = 1000f;
    private const double StampSeconds = 0.14;
    private const double FootSeconds = 0.2;

    /// <summary>The pause between two presses that the way on waits for once the sheet is there (<see cref="ComesTooSoon"/>).</summary>
    private const ulong PauseMs = 600;

    private const float StickSpeed = 900f;
    private const float StickDeadZone = 0.3f;
    private const float StickPush = 0.5f;
    private const int ScrollStep = 72;

    /// <summary>The layout has settled when its lines have asked for the same height for this many frames.</summary>
    private const int SettleFrames = 3;

    private readonly ClosedCase? _given;
    private readonly SheetFace _face;
    private readonly string _onwardKey = string.Empty;
    private readonly Action? _onward;

    private ClosedCase _closed = null!;
    private string _locale = string.Empty;
    private ReportWriting _writing = new();
    private HBoxContainer _spread = null!;
    private ReportGround? _ground;
    private Rect2 _spreadPlace;
    private MarginContainer _foot = null!;
    private ReportHints? _hints;
    private Control? _mark;
    private int _settling;
    private (float First, float Second) _needs;
    private bool _asked;
    private bool _hurried;
    private double _stamped;
    private bool _written;
    private ulong _quietUntil;
    private bool _gone;
    private Key _heldKey;
    private bool _heldStick;
    private Control? _last;

    private ReportSheet(ClosedCase closed, SheetFace face, string onwardKey, Action onward)
    {
        _given = closed;
        _face = face;
        _onwardKey = onwardKey;
        _onward = onward;
    }

    public ReportSheet()
    {
    }

    /// <summary>The way on, last on the sheet.</summary>
    public PaintedButton Onward { get; private set; } = null!;

    /// <summary>Whether its lines are still to come or coming.</summary>
    public bool Arriving => !_written;

    private bool HoldsKeys => GetViewport().GuiGetFocusOwner() is { } owner && (owner == this || IsAncestorOf(owner));

    /// <param name="closed">The case, in the player's language (<see cref="GameFlow.Closing"/>).</param>
    /// <param name="face">What it lies on.</param>
    /// <param name="onwardKey">The translation key of the last button.</param>
    /// <param name="onward">What the last button does.</param>
    public static ReportSheet Create(ClosedCase closed, SheetFace face, string onwardKey, Action onward)
    {
        ArgumentNullException.ThrowIfNull(closed);
        ArgumentException.ThrowIfNullOrWhiteSpace(onwardKey);
        ArgumentNullException.ThrowIfNull(onward);
        return new ReportSheet(closed, face, onwardKey, onward) { Name = "ReportSheet", FocusMode = FocusModeEnum.All };
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        if (_given is null)
        {
            return;
        }

        _closed = _given;
        Build();
        Resized += Place;
        FocusEntered += OnAsked;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _given is not null && IsNodeReady())
        {
            Callable.From(FollowLanguage).CallDeferred();
        }
    }

    /// <summary>Everything is on the sheet at once, the mark with its stamp if that was still to come.</summary>
    public void Complete()
    {
        if (_written)
        {
            return;
        }

        if (_settling > 0)
        {
            _hurried = true;
            return;
        }

        _writing.Finish();
        if (_stamped < StampSeconds && !UiTheme.ReducedMotion)
        {
            UiSounds.Stamp();
        }

        _stamped = StampSeconds + FootSeconds;
        _written = true;
        _quietUntil = Time.GetTicksMsec() + PauseMs;
        ShowMark();
        if (HasFocus())
        {
            PassFocusOn();
        }
    }

    public override void _Process(double delta)
    {
        if (_given is null)
        {
            return;
        }

        if (_settling > 0)
        {
            Settle();
            return;
        }

        if (_written)
        {
            ScrollWithStick(delta);
        }
        else if (UiTheme.ReducedMotion || _hurried)
        {
            Complete();
        }
        else if (_asked && !SceneFader.Instance.IsBusy)
        {
            Write(Math.Min(delta, 0.05));
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (_given is null || !IsVisibleInTree() || !HoldsKeys)
        {
            return;
        }

        if (!_written)
        {
            if (@event is InputEventMouseMotion)
            {
                return;
            }

            GetViewport().SetInputAsHandled();
            switch (@event)
            {
                case InputEventKey { Pressed: true, Echo: false } key:
                    _heldKey = key.PhysicalKeycode;
                    Complete();
                    break;
                case InputEventJoypadButton { Pressed: true }:
                case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right or MouseButton.Middle }:
                    Complete();
                    break;
                case InputEventJoypadMotion motion when Mathf.Abs(motion.AxisValue) > StickPush:
                    _heldStick = true;
                    Complete();
                    break;
            }

            return;
        }

        // The press that completed the sheet goes on doing nothing for as long as it is held.
        if (@event is InputEventKey pressed && _heldKey != Key.None && pressed.PhysicalKeycode == _heldKey)
        {
            if (pressed.Echo)
            {
                GetViewport().SetInputAsHandled();
                return;
            }

            _heldKey = Key.None;
        }
        else if (@event is InputEventJoypadMotion stick && _heldStick)
        {
            _heldStick = Mathf.Abs(stick.AxisValue) > StickDeadZone;
            GetViewport().SetInputAsHandled();
            return;
        }

        if (ComesTooSoon(@event))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_page is not null && (@event.IsActionPressed("ui_cancel") || PauseCard.IsRequest(@event)))
        {
            GetViewport().SetInputAsHandled();
            Shut();
        }
    }

    /// <summary>
    /// A press of the way on by someone still tapping through the pages before: until there is a pause between two presses it
    /// does nothing, or the report would be gone before it was seen.
    /// </summary>
    private bool ComesTooSoon(InputEvent @event)
    {
        var now = Time.GetTicksMsec();
        var presses = now < _quietUntil && (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }
            ? new Rect2(Vector2.Zero, Onward.Size).HasPoint(((InputEventMouseButton)Onward.MakeInputLocal(@event)).Position)
            : Onward.HasFocus() && @event.IsActionPressed("ui_accept"));
        if (presses)
        {
            _quietUntil = now + PauseMs;
        }

        return presses;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // A card laid over the sheet may have left nothing in focus: the first key brings the player back to the line.
        if (_written && !_gone && IsVisibleInTree() && GetViewport().GuiGetFocusOwner() is null
            && @event is InputEventKey { Pressed: true } or InputEventJoypadButton { Pressed: true } && !@event.IsActionPressed("ui_cancel"))
        {
            PassFocusOn();
            GetViewport().SetInputAsHandled();
        }
    }

    private void OnAsked()
    {
        _gone = false;
        if (!_asked && !UiTheme.ReducedMotion)
        {
            AudioMix.Instance?.Handling.Play(HandlingSound.Paper);
        }

        if (!_asked)
        {
            _quietUntil = Time.GetTicksMsec() + PauseMs;
        }

        _asked = true;
        if (_written)
        {
            PassFocusOn();
        }
    }

    private void PassFocusOn() => (_last is not null && IsInstanceValid(_last) && _last.IsVisibleInTree() ? _last : Onward).GrabFocus();

    private void OnOnward()
    {
        _gone = true;
        _onward!();
    }

    /// <summary>The game's language changed: the same report again, in it, with nothing more to be written.</summary>
    private void FollowLanguage()
    {
        if (!IsInsideTree() || _locale == SettingsService.Instance.CurrentLocale.Code)
        {
            return;
        }

        var held = HoldsKeys;
        if (GameFlow.Closing is { } now && now.CaseHash == _given!.CaseHash && now.Debrief.AccusedId == _given.Debrief.AccusedId)
        {
            _closed = now;
        }

        Build();
        if (held)
        {
            GrabFocus();
        }
    }

    /// <summary>What the report says; null when the case was closed without one, or with one that does not fit it.</summary>
    private static ReportContent? Read(ClosedCase closed, string locale)
    {
        if ((closed.Report ?? closed.Debrief.Report) is not { } report)
        {
            return null;
        }

        try
        {
            if (closed.Mode == SaveMode.Tutorial && closed.OfflineCaseId is { } id)
            {
                var offline = TutorialCaseLoader.Load(id, closed.Debrief.KillerId, locale);
                return ReportContent.Of(report, closed.Debrief, offline.Template with { Slots = closed.Slots }, offline.Text, locale, offline.Case);
            }

            return ReportContent.Of(report, closed.Debrief, InvestigationScene.LoadContent().Template with { Slots = closed.Slots }, new GodotLineText(), locale);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or FormatException or IOException or CaseGenerationException)
        {
            GD.PushWarning($"[report] the report does not fit its case, so only the ideas are shown: {exception.Message}");
            return null;
        }
    }

    private void Build()
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        var settings = SettingsService.Instance;
        _locale = settings.CurrentLocale.Code;
        LayoutDirection = settings.CurrentLocale.IsRightToLeft ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        _writing = new ReportWriting();
        (_page, _close, _origin, _scroll, _last, _mark, _hints) = (null, null, null, null, null, null, null);
        if (_face == SheetFace.Screen)
        {
            var dark = new ColorRect { Name = "Dark", Color = UiTheme.Palette("scrim"), MouseFilter = MouseFilterEnum.Stop };
            dark.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(dark);
        }

        _spread = new HBoxContainer { Name = "Spread", MouseFilter = MouseFilterEnum.Stop };
        _spread.AddThemeConstantOverride("separation", 0);
        _ground = null;
        if (_face != SheetFace.Book)
        {
            if (_face == SheetFace.Paper)
            {
                AddChild(Dusk());
            }

            _ground = new ReportGround { Name = "Ground" };
            AddChild(_ground);
        }

        AddChild(_spread);
        _spread.Resized += () => Callable.From(Hold).CallDeferred();
        BuildPages(Read(_closed, _locale));
        BuildFoot();
        ShowMark();
        Place();
        if (_written)
        {
            _writing.Finish();
        }
    }

    /// <summary>The dark that lets the foot be read, whatever the paper lies on.</summary>
    private static TextureRect Dusk()
    {
        var dark = UiTheme.Palette("scrim");
        var dusk = new TextureRect
        {
            Name = "Dusk",
            Texture = new GradientTexture2D
            {
                Width = 4,
                Height = 64,
                FillTo = new Vector2(0, 1),
                Gradient = new Gradient { Offsets = [0f, 0.6f, 1f], Colors = [dark with { A = 0f }, dark with { A = 0.86f }, dark with { A = 0.94f }] },
            },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        dusk.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        dusk.OffsetTop = -DuskHeight;
        return dusk;
    }

    private void BuildFoot()
    {
        var printed = _face == SheetFace.Book;
        _foot = new MarginContainer { Name = "Foot", MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_foot);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _foot.AddChild(row);
        Onward = printed ? new CardButton(_onwardKey) : new MenuItemButton(_onwardKey);
        Onward.Name = "Onward";
        Onward.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        Onward.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Onward.Pressed += OnOnward;
        if (_content is null)
        {
            Onward.GuiInput += ScrollWithKeys;
        }

        Remember(Onward);
        row.AddChild(Onward);
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _hints = new ReportHints(printed) { Name = "Hints" };
        row.AddChild(_hints);
    }

    /// <summary>Where the keys were last, and what they do there.</summary>
    private void Remember(Control control) => control.FocusEntered += () =>
    {
        _last = control;
        ShowHints(control);
    };

    private void ShowHints(Control? focused) =>
        _hints?.Show(_page is not null, _scroll is { CanScroll: true }, focused is ReportHit, alone: _content is null);

    /// <summary>Lays the sheet and its foot into the size given.</summary>
    private void Place()
    {
        var printed = _face == SheetFace.Book;
        var foot = printed ? PrintedFootHeight : FootHeight;
        var width = printed ? Size.X : Math.Min(Size.X - (SideEdge * 2), WidestSheet);
        var room = printed ? Size.Y - foot : Size.Y - TopEdge - foot;
        var height = printed ? room : Math.Min(room, TallestSheet);
        var left = (Size.X - width) / 2;
        var top = printed ? 0 : TopEdge + ((room - height) / 2);
        _spread.LayoutDirection = LayoutDirection;
        _foot.LayoutDirection = LayoutDirection;
        _spreadPlace = new Rect2(left, top, width, height);
        Hold();
        var inset = printed ? Margin(width) : 34;
        Lay(_foot, new Rect2(left + inset, top + height + (printed ? 6 : 0), width - (inset * 2), foot - (printed ? 16 : 6)));
        SetMargins(width);
        _tightness = [0, 0];
        Tighten();
        _settling = SettleFrames;
    }

    /// <summary>
    /// Keeps the sheet to its size. Words that have not been given their width yet ask for a great height, and a container
    /// that grew for them does not shrink again by itself.
    /// </summary>
    private void Hold()
    {
        if (!IsInstanceValid(_spread))
        {
            return;
        }

        Lay(_spread, _spreadPlace);
        if (_ground is not null)
        {
            Lay(_ground, _spreadPlace);
        }
    }

    /// <summary>The size first: read from right to left, a control grows to the left of where it stands.</summary>
    private static void Lay(Control control, Rect2 place)
    {
        if (control.Size != place.Size)
        {
            control.Size = place.Size;
        }

        if (control.Position != place.Position)
        {
            control.Position = place.Position;
        }
    }

    /// <summary>Waits until the pages' heights stand still, then looks whether they fit.</summary>
    private void Settle()
    {
        Hold();
        var needs = (_pages[0].GetCombinedMinimumSize().Y, _pages[1].GetCombinedMinimumSize().Y);
        _settling = needs == _needs ? _settling - 1 : SettleFrames;
        _needs = needs;
        if (_settling == 0)
        {
            Fit();
        }
    }

    /// <summary>A page too full for its height gives up lines, a step at a time, until it fits.</summary>
    private void Fit()
    {
        for (var i = 0; i < _pages.Count; i++)
        {
            if (_pages[i].GetCombinedMinimumSize().Y <= _spreadPlace.Size.Y + 0.5f)
            {
                continue;
            }

            if (_tightness[i] < Tightest)
            {
                _tightness[i]++;
                _settling = SettleFrames;
            }
            else
            {
                GD.PushWarning($"[report] page {i + 1} needs {_pages[i].GetCombinedMinimumSize().Y:0} px and has {_spreadPlace.Size.Y:0}.");
            }
        }

        if (_settling > 0)
        {
            Tighten();
            return;
        }

        LinkFocus();
        if (_written && HasFocus())
        {
            PassFocusOn();
        }
    }

    /// <summary>The lines, then the mark, brought down like a stamp, then the way on.</summary>
    private void Write(double delta)
    {
        if (!_writing.IsDone)
        {
            _writing.Advance(delta);
            return;
        }

        var before = _stamped;
        _stamped += delta;
        ShowMark();
        if (before < StampSeconds && _stamped >= StampSeconds)
        {
            UiSounds.Stamp();
        }

        if (_stamped >= StampSeconds + FootSeconds)
        {
            Complete();
        }
    }

    private void ShowMark()
    {
        var down = (float)Math.Clamp(_stamped / StampSeconds, 0, 1);
        if (_mark is not null)
        {
            _mark.PivotOffset = _mark.Size / 2;
            _mark.Scale = Vector2.One * Mathf.Lerp(1.7f, 1f, down * down);
            _mark.Modulate = Colors.White with { A = down };
        }

        _foot.Modulate = Colors.White with { A = (float)Math.Clamp((_stamped - StampSeconds) / FootSeconds, 0, 1) };
    }
}
