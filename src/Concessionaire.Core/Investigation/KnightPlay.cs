using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Save;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// The knight on his board. Held until a forecast is marked, he then jumps where a knight may, as many times as the
/// forecast asks; after that he can be sent on his errand, home in exactly three. The tag may be hung at any time.
/// </summary>
public sealed class KnightPlay : MachinePlay
{
    private readonly List<BoardSquare> _path = [KnightMechanic.Home];

    public KnightPlay(PuzzleHand hand, bool hasEasier = false)
        : base(hand, hasEasier)
    {
    }

    /// <summary>The squares he has stood on, his home first.</summary>
    public IReadOnlyList<BoardSquare> Path => _path;

    public BoardSquare Knight => _path[^1];

    /// <summary>Whether he is on his way home in three rather than on the jumps of the forecast.</summary>
    public bool OnErrand { get; private set; }

    public bool TagHangs { get; private set; }

    /// <summary>The jumps of this walk.</summary>
    public int Jumps => OnErrand ? KnightMechanic.ErrandJumps : KnightMechanic.Jumps(Hand);

    public bool WalkDone => _path.Count > Jumps;

    /// <summary>Where he may jump now: nowhere before a forecast is marked, or once the walk is done.</summary>
    public IReadOnlyList<BoardSquare> Legal => CanWork && !WalkDone ? KnightMechanic.JumpsFrom(Knight) : [];

    /// <summary>Jumps. Returns whether a knight may.</summary>
    public bool Jump(BoardSquare to)
    {
        if (!Legal.Contains(to))
        {
            return false;
        }

        _path.Add(to);
        if (WalkDone)
        {
            Record(string.Join('>', _path));
        }

        return true;
    }

    /// <summary>Back to his home square, to walk again.</summary>
    public void Restart()
    {
        if (!Settled)
        {
            _path.RemoveRange(1, _path.Count - 1);
        }
    }

    /// <summary>Sends him on the errand, once the forecast's jumps have been made.</summary>
    public void SendHome()
    {
        if (HasRun && !Settled)
        {
            OnErrand = true;
            Restart();
        }
    }

    public void TurnTag()
    {
        if (!Settled)
        {
            TagHangs = !TagHangs;
        }
    }

    /// <summary>A new forecast starts the first walk again.</summary>
    public override void Put(string partId, string? place)
    {
        if (!Settled && Marked(partId) != place)
        {
            base.Put(partId, place);
            OnErrand = false;
            Restart();
        }
    }

    /// <summary>The jumps are the player's own; there is no handle to work.</summary>
    public override bool Work() => false;

    /// <summary>The errand walked to its end, on the other colour, with the tag hung.</summary>
    public override void ShowRight()
    {
        Restart();
        OnErrand = TagHangs = true;
        while (!WalkDone)
        {
            _path.Add(KnightMechanic.JumpsFrom(Knight).First(s => !_path.Contains(s)));
        }

        base.ShowRight();
    }

    /// <summary>As every machine, with the errand and the tag. A walk half made starts again from his home.</summary>
    public override HandSave? Capture(string slotId, PuzzleVersion version) =>
        (base.Capture(slotId, version) ?? (TagHangs ? new HandSave(slotId, version, new Dictionary<string, string>()) : null)) is { } save
            ? save with { Errand = OnErrand, Tag = TagHangs }
            : null;

    public override void Restore(HandSave save)
    {
        base.Restore(save);
        if (!Settled)
        {
            TagHangs = save.Tag;
            if (save.Errand)
            {
                SendHome();
            }
        }
    }

    /// <summary>He stands where he stood, also in the middle of a walk.</summary>
    public override void TakeOver(HandPlay lying)
    {
        base.TakeOver(lying);
        if (!Settled && lying is KnightPlay other)
        {
            _path.Clear();
            _path.AddRange(other._path);
        }
    }

    protected override IEnumerable<(string Id, string Value)> Beside() =>
        TagHangs ? base.Beside().Append((KnightMechanic.Tag, "hung")) : base.Beside();
}
