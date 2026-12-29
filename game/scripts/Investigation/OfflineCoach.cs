using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// One-time coach cards for an offline case: a small buff card under a crimson tag, at the top of the screen, each
/// shown once ever, at the moment it becomes useful. Examine, as the house opens; looking at the prop, as the first
/// puzzle comes up; the evidence board, at the first evidence; witness questions, when evidence first opens a new
/// question; Accuse, when the evidence first allows it. A card never takes input or focus, so it cannot block play or
/// a test drive: it fades by itself, and the next one waits its turn. While a panel is up a card waits, hidden and
/// with its clock stopped, so it never covers a panel's title; the one card about the puzzle shows only over the
/// puzzle, without its tag, in the strip under the cards that the hint bar leaves free, and goes when the puzzle does.
/// While someone stands in reach to talk to, a card steps aside to the starting corner, clear of their face, and stays
/// there; when the notice about the model is up, it hangs under that. Which cards were seen is kept in <see cref="SeenPath"/>. Mirrors for Arabic.
/// </summary>
public partial class OfflineCoach : CanvasLayer
{
    public const string SeenPath = "user://coach.cfg";
    public const string Examine = "ui.tut.examine";
    public const string Look = "ui.tut.look";
    public const string Board = "ui.tut.board";
    public const string Questions = "ui.tut.questions";
    public const string Accuse = "ui.tut.accuse";

    private const string Section = "seen";
    private const double ShowSeconds = 9;
    private const float TopMargin = 40;
    private const float AsideMargin = 24;
    private const double AsideSeconds = 0.35;

    private readonly Queue<string> _waiting = new();
    private readonly ConfigFile _seen = new();
    private InvestigationSession _session = null!;
    private Func<int> _questionCount = null!;
    private Func<bool> _panelOpen = null!;
    private Func<bool> _puzzleOpen = null!;
    private Func<bool> _facingSomeone = null!;
    private PanelContainer? _card;
    private Tween? _tween;
    private int _questions;
    private bool _canAccuse;
    private bool _stepsAside;
    private double _aside;
    private float _top = TopMargin;

    /// <summary>The key of the card on screen, if any.</summary>
    public string? Showing { get; private set; }

    /// <summary>Every card shown in this run, in order (for test drives).</summary>
    public List<string> Shown { get; } = [];

    /// <summary>Every card shown or waiting its turn in this run (for test drives).</summary>
    public IEnumerable<string> Offered => [.. Shown, .. _waiting];

    public override void _Ready()
    {
        Layer = 15;

        // The pause card stops the house, and a card must still step out of its way.
        ProcessMode = ProcessModeEnum.Always;

        // A test drive is coached afresh each run, whatever an earlier run saw.
        if (!(OS.IsDebugBuild() && System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--test-drive") >= 0))
        {
            _seen.Load(SeenPath);
        }
    }

    public override void _Process(double delta)
    {
        if (_card is null || _tween is null)
        {
            return;
        }

        // The puzzle's own card goes with the puzzle.
        if (Showing == Look && !_puzzleOpen())
        {
            _tween.Kill();
            _tween = null;
            ShowNext();
            return;
        }

        if (Showing != Look && !Hold(_card, _tween))
        {
            // Placing the card fixes its size as well, so it is fitted to its words each time: another language may need less.
            _card.ResetSize();
            StepUnder(delta);
            StepAside(delta);
        }
    }

    /// <summary>A card waits under a panel or the pause card, its clock stopped. Returns whether it does.</summary>
    private bool Hold(Control card, Tween tween)
    {
        var hold = _panelOpen();
        if (hold && card.Visible)
        {
            card.Visible = false;
            tween.Pause();
        }
        else if (!hold && !card.Visible)
        {
            card.Visible = true;
            tween.Play();
        }

        return hold;
    }

    /// <summary>Slides the card down under the notice about the model, which hangs in the starting corner, and leaves it there.</summary>
    private void StepUnder(double delta)
    {
        if (InvestigationScene.Current?.Notice.Area is { } notice)
        {
            _top = notice.End.Y + AsideMargin;
        }

        var step = UiTheme.ReducedMotion ? float.MaxValue : (_top - TopMargin) * (float)(delta / AsideSeconds);
        _card!.Position = _card.Position with { Y = Mathf.MoveToward(_card.Position.Y, _top, step) };
    }

    /// <summary>Slides the card from the middle to the starting corner once there is someone to talk to in the middle.</summary>
    private void StepAside(double delta)
    {
        _stepsAside |= _facingSomeone();
        if (!_stepsAside)
        {
            return;
        }

        _aside = UiTheme.ReducedMotion ? 1 : Math.Min(1, _aside + (delta / AsideSeconds));
        var room = GetViewport().GetVisibleRect().Size.X - _card!.Size.X;
        var corner = SettingsService.Instance.CurrentLocale.IsRightToLeft ? room - AsideMargin : AsideMargin;
        _card.Position = _card.Position with { X = Mathf.Lerp(room / 2, corner, Mathf.SmoothStep(0f, 1f, (float)_aside)) };
    }

    /// <summary>
    /// Watches <paramref name="session"/>; <paramref name="questionCount"/> counts the questions now on every
    /// witness's and suspect's menu, so a rise after evidence means evidence opened a question;
    /// <paramref name="panelOpen"/> says whether a panel or the pause card is up, <paramref name="puzzleOpen"/> whether
    /// the puzzle is, <paramref name="facingSomeone"/> whether the prompt offers to talk to someone.
    /// </summary>
    public void Attach(InvestigationSession session, Func<int> questionCount, Func<bool> panelOpen, Func<bool> puzzleOpen, Func<bool> facingSomeone)
    {
        _session = session;
        _questionCount = questionCount;
        _panelOpen = panelOpen;
        _puzzleOpen = puzzleOpen;
        _facingSomeone = facingSomeone;
        _questions = questionCount();
        _canAccuse = session.CanAccuse;
        session.EvidenceFound += _ => Callable.From(AfterEvidence).CallDeferred();
        GetTree().CreateTimer(1.5).Timeout += () => Offer(Examine);
    }

    /// <summary>A puzzle's cards came up over its prop.</summary>
    public void PuzzleOpened() => Offer(Look);

    /// <summary>Queues <paramref name="key"/> unless it was seen before.</summary>
    public void Offer(string key)
    {
        if (!IsInsideTree() || (bool)_seen.GetValue(Section, key, false) || Showing == key || _waiting.Contains(key))
        {
            return;
        }

        _seen.SetValue(Section, key, true);
        _seen.Save(SeenPath);
        if (key == Look && Showing is { } held)
        {
            // The puzzle's card is wanted now, over the puzzle: the card on screen waits behind it.
            var rest = _waiting.ToArray();
            _waiting.Clear();
            foreach (var next in rest.Prepend(held).Prepend(key))
            {
                _waiting.Enqueue(next);
            }

            Shown.Remove(held);
            ShowNext();
            return;
        }

        _waiting.Enqueue(key);
        if (Showing is null)
        {
            ShowNext();
        }
    }

    private void AfterEvidence()
    {
        if (!IsInsideTree())
        {
            return;
        }

        Offer(Board);
        var questions = _questionCount();
        if (questions > _questions)
        {
            Offer(Questions);
        }

        _questions = questions;
        if (!_canAccuse && _session.CanAccuse && !_session.AccusationMade)
        {
            _canAccuse = true;
            Offer(Accuse);
        }
    }

    private void ShowNext()
    {
        _card?.QueueFree();
        _card = null;
        _stepsAside = false;
        _aside = 0;
        _top = TopMargin;
        if (!_waiting.TryDequeue(out var key))
        {
            Showing = null;
            return;
        }

        Showing = key;
        Shown.Add(key);
        GD.Print($"[coach] {key}");
        // The puzzle's card is wide, so its text stays on two lines and clear of the document above it.
        var width = key == Look ? 780 : 600;
        var card = _card = new PanelContainer
        {
            Name = "CoachCard",
            ThemeTypeVariation = "CardPanel",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(width + 40, 0),
        };
        if (key == Look)
        {
            // Over the puzzle: low in the corner across from the hint bar. Godot mirrors it for Arabic.
            card.AnchorLeft = card.AnchorRight = 0f;
            card.AnchorTop = card.AnchorBottom = 1f;
            card.GrowHorizontal = Control.GrowDirection.End;
            card.GrowVertical = Control.GrowDirection.Begin;
            card.OffsetLeft = card.OffsetRight = 24f;
            card.OffsetTop = card.OffsetBottom = -8f;
        }
        else
        {
            card.AnchorLeft = card.AnchorRight = 0.5f;
            card.AnchorTop = card.AnchorBottom = 0f;
            card.GrowHorizontal = Control.GrowDirection.Both;
            card.GrowVertical = Control.GrowDirection.End;
            card.OffsetTop = card.OffsetBottom = TopMargin;
        }

        var body = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", 6);
        card.AddChild(body);
        if (key != Look)
        {
            var tag = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            tag.AddChild(new BrushTag("ui.tut.title", "PanelHeader", 0.6f) { HugsText = true });
            body.AddChild(tag);
        }

        var text = PanelKit.Text(key, translate: true);
        text.CustomMinimumSize = new Vector2(width, 0);
        PanelType.Reading(text);
        body.AddChild(PanelKit.Indent(text));
        if (key != Look)
        {
            body.AddChild(PanelKit.Spacer(8));
        }

        AddChild(card);

        _tween?.Kill();
        card.Modulate = new Color(1, 1, 1, UiTheme.ReducedMotion ? 1 : 0);
        _tween = card.CreateTween();
        if (!UiTheme.ReducedMotion)
        {
            _tween.TweenProperty(card, "modulate:a", 1f, 0.25).SetTrans(Tween.TransitionType.Sine);
        }

        _tween.TweenInterval(ShowSeconds);
        _tween.TweenProperty(card, "modulate:a", 0f, 0.4);
        _tween.TweenCallback(Callable.From(ShowNext));
        if (key != Look)
        {
            Hold(card, _tween);
        }
    }
}
