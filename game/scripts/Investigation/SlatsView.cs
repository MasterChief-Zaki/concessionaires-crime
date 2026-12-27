using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The Hanging Slats: a sign of painted slats, one of them false, and the repairs beside it. Choose a repair, choose
/// the false slat: they change places. A press on any other slat marks it to fall. Let go, the marked slats drop and
/// the mended sign holds, or the whole sign sags.
/// </summary>
public partial class SlatsView : BoardHandView
{
    private const float BarY = 9;
    private const float SignTop = 34;
    private const float Lane = 40;
    private const float SlatGap = 26;
    private const float SwingRoom = 16;
    private const float Sag = 0.045f;
    private const float Dropped = 0.038f;

    private readonly Control _sign = new() { Name = "Sign", MouseFilter = MouseFilterEnum.Ignore };
    private readonly List<HandSlip> _slats = [];
    private readonly List<HandSlip> _repairs = [];
    private readonly HandGadget _release = new("ui.slats.release") { Name = "Release" };

    public SlatsView(HandPlay play)
        : base(play)
    {
        Name = "SlatsView";
    }

    public override Control FirstControl => Play.Settled ? _release : Hung is null ? _repairs[0] : _slats[0];

    private string? Pulled => Play.PartAt(SlatsMechanic.Out);

    private string? Hung => Play.PartAt(SlatsMechanic.Hung);

    private bool AnyFalls => Play.Hand.Falls is { Count: > 0 };

    private float Area => Board.Size.X - SideWidth - Gap;

    private float SignWidth => (Area - Lane - SwingRoom) * 0.58f;

    private float Step => (BoardHeight - SignTop - 14) / _slats.Count;

    protected override void Build()
    {
        Board.AddChild(_sign);
        _sign.Draw += DrawSign;
        foreach (var part in Play.Hand.Parts)
        {
            var slip = new HandSlip { Name = "Slat_" + part.Id };
            slip.Pressed += () => ChooseSlat(part.Id);
            slip.FocusEntered += () => ShowClue(slip.Part);
            _slats.Add(slip);
            _sign.AddChild(slip);
        }

        foreach (var repair in Play.Hand.Repairs!)
        {
            var slip = new HandSlip { Name = "Repair_" + repair.Id };
            slip.Pressed += () => ChooseRepair(repair.Id);
            slip.FocusEntered += () => ShowClue(slip.Part);
            _repairs.Add(slip);
            Board.AddChild(slip);
        }

        _release.Pressed += WorkObject;
        _release.Drawing = DrawRelease;
        Board.AddChild(_release);
    }

    protected override void Arrange(float width)
    {
        Set(_sign, SwingRoom, 0, SignWidth, BoardHeight);
        _sign.PivotOffset = new Vector2(Rtl ? SignWidth - 40 : 40, BarY);
        for (var i = 0; i < _slats.Count; i++)
        {
            _slats[i].Size = new Vector2(SignWidth - 12, Step - SlatGap);
            _slats[i].PivotOffset = new Vector2(Rtl ? SignWidth - 40 : 28, 0);
        }

        var room = Area - SwingRoom - SignWidth - Lane;
        var step = Mathf.Min(Step, 122);
        for (var i = 0; i < _repairs.Count; i++)
        {
            Set(_repairs[i], SwingRoom + SignWidth + Lane, SignTop + 26 + i * (step + 8), room, step - SlatGap);
        }

        SetGadgets(_release);
        OneSize(([.. _slats, .. _repairs], [.. Play.Cards.Select(c => c.Text)]));
        for (var i = 0; i < _slats.Count; i++)
        {
            Link(_slats[i], _slats.ElementAtOrDefault(i - 1), _slats.ElementAtOrDefault(i + 1), _slats[i], _repairs[Math.Min(i, _repairs.Count - 1)]);
        }

        for (var i = 0; i < _repairs.Count; i++)
        {
            Link(_repairs[i], _repairs.ElementAtOrDefault(i - 1), _repairs.ElementAtOrDefault(i + 1), _slats[i], _release);
        }

        Link(_release, null, null, _repairs[^1], _release);
    }

    protected override void Lay()
    {
        for (var i = 0; i < _slats.Count; i++)
        {
            var slat = Play.Hand.Parts[i].Id;
            Show(_slats[i], slat == Pulled ? Hung : slat);
        }

        for (var i = 0; i < _repairs.Count; i++)
        {
            var repair = Play.Hand.Repairs![i].Id;
            Show(_repairs[i], repair == Hung ? Pulled : repair);
        }

        _sign.QueueRedraw();
    }

    protected override (string Key, bool Red) Status() =>
        Play.Settled ? (AnyFalls ? "ui.slats.settled" : "ui.slats.settled_easier", true)
        : Held is not null ? ("ui.slats.place", false)
        : Missed ? ("ui.slats.not_settled", true)
        : !Play.IsComplete ? ("ui.slats.start", Early)
        : (AnyFalls ? "ui.slats.work" : "ui.slats.work_easier", false);

    protected override void Moved()
    {
        _sign.Rotation = Mathf.Min(0, Travel) * (Rtl ? Sag : -Sag);
        for (var i = 0; i < _slats.Count; i++)
        {
            // A marked slat hangs a little out of line; settled, it drops from its hooks into the gap below it.
            var falls = Play.PlaceOf(Play.Hand.Parts[i].Id) == SlatsMechanic.Falling;
            var drop = falls ? Mathf.Max(0, Travel) : 0;
            _slats[i].Position = new Vector2(6 + (falls ? Rtl ? -9 : 9 : 0), SignTop + i * Step + drop * 4);
            _slats[i].Rotation = drop * (Rtl ? -Dropped : Dropped);
            _slats[i].Modulate = Colors.White with { A = Mathf.Lerp(1, 0.55f, drop) };
        }

        // The slat that was pulled out lies crooked where its repair was.
        for (var i = 0; i < _repairs.Count; i++)
        {
            _repairs[i].PivotOffset = _repairs[i].Size / 2;
            _repairs[i].Rotation = _repairs[i].Part is { } part && part == Pulled ? -0.06f : 0;
        }

        _sign.QueueRedraw();
        _release.QueueRedraw();
        base.Moved();
    }

    private void ChooseRepair(string repair)
    {
        if (Play.Settled)
        {
            return;
        }

        if (repair == Hung)
        {
            // Its place holds the slat that was pulled out: that goes back up, and the repair comes down.
            var slat = Pulled;
            Put(repair, null);
            if (slat is not null)
            {
                Put(slat, null);
            }

            Moved();
            return;
        }

        ChooseCard(repair);
        if (Held == repair)
        {
            _slats[0].GrabFocus();
        }
    }

    private void ChooseSlat(string slat)
    {
        if (Play.Settled)
        {
            return;
        }

        if (Held is { } repair)
        {
            Put(repair, SlatsMechanic.Hung);
            if (slat != Pulled)
            {
                Put(slat, null);
                Put(slat, SlatsMechanic.Out);
            }

            if (AnyFalls)
            {
                _slats.First(s => s.Part != Hung).GrabFocus();
            }
            else
            {
                _release.GrabFocus();
            }
        }
        else if (slat == Pulled)
        {
            ChooseCard(Hung!);
        }
        else if (AnyFalls)
        {
            Put(slat, Play.PlaceOf(slat) is null ? SlatsMechanic.Falling : null);
        }

        Moved();
    }

    private void DrawSign()
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        foreach (var x in new[] { 40f, SignWidth - 40 })
        {
            // Only between the slats: a dropped one is pale, and a cord behind it would cross its text.
            for (var i = 0; i < _slats.Count; i++)
            {
                _sign.DrawLine(new Vector2(x, i == 0 ? BarY : SignTop + i * Step - SlatGap), new Vector2(x, SignTop + i * Step + 4), ink with { A = 0.6f }, 4);
            }
        }

        _sign.DrawLine(new Vector2(0, BarY), new Vector2(SignWidth, BarY), ink, 12);
        for (var i = 0; i < _slats.Count; i++)
        {
            var slat = Play.Hand.Parts[i].Id;
            var beside = new Vector2(Rtl ? -Lane / 2 + 2 : SignWidth + Lane / 2 - 2, SignTop + (i + 0.5f) * Step - SlatGap / 2);
            if (Play.PlaceOf(slat) == SlatsMechanic.Falling)
            {
                _sign.DrawLine(beside - new Vector2(0, 24), beside, red, 6);
                DrawArrow(_sign, beside + new Vector2(0, 18), 1);
            }
            else if (slat == Pulled)
            {
                // A cross: this one was false.
                _sign.DrawLine(beside - new Vector2(10, 10), beside + new Vector2(10, 10), red, 6, true);
                _sign.DrawLine(beside + new Vector2(-10, 10), beside + new Vector2(10, -10), red, 6, true);
            }
        }
    }

    /// <summary>The cleat the sign's cord is tied to; let go, the cord is loose.</summary>
    private void DrawRelease(HandGadget on)
    {
        var ink = UiTheme.Palette("ink");
        var hub = new Vector2(on.Size.X / 2, 50);
        var loose = Mathf.Abs(Travel);
        on.DrawLine(hub - new Vector2(28, 0), hub + new Vector2(28, 0), ink, 11);
        on.DrawLine(new Vector2(hub.X, 4), hub, ink, 4);
        on.DrawArc(hub, Mathf.Lerp(17, 26, loose), 0.3f + loose, Mathf.Tau - 0.3f * (1 - loose), 30, Play.CanWork || Play.Settled ? UiTheme.Palette("accent") : ink, 5, true);
        DrawLatch(on, hub);
    }
}
