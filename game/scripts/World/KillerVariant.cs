using System;
using System.Linq;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.World;

/// <summary>
/// Shows its children only in runs whose killer matches <see cref="Killer"/>: the evidence one
/// killer's chain leaves in the villa (levels/villa/story/story_evidence.tscn). Hidden, its
/// physics bodies are taken out of the world too, so nothing unseen can be bumped or examined.
/// Decided once when it enters the tree, from the active case's killer id.
/// </summary>
public partial class KillerVariant : Node3D
{
    /// <summary>
    /// The killer ids (comma separated) this group belongs to, e.g. <c>gamal</c>; a leading
    /// <c>!</c> inverts it (<c>!gamal</c>: every run but Gamal's). With no active case (a dev
    /// scene) only inverted groups show.
    /// </summary>
    [Export]
    public string Killer { get; set; } = "";

    public override void _Ready()
    {
        var killer = GetNodeOrNull<CaseGenerationService>("/root/Cases")?.ActiveCase?.KillerId;
        Apply(Matches(Killer, killer));
    }

    /// <summary>Whether a group for <paramref name="spec"/> shows when the killer is <paramref name="killer"/>.</summary>
    public static bool Matches(string spec, string? killer)
    {
        var inverted = spec.StartsWith('!');
        var ids = spec.TrimStart('!').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var listed = killer is not null && ids.Contains(killer, StringComparer.Ordinal);
        return inverted ? !listed : listed;
    }

    private void Apply(bool shown)
    {
        Visible = shown;
        ProcessMode = shown ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        foreach (var node in FindChildren("*", "CollisionObject3D", true, false))
        {
            if (node is CollisionObject3D body && !shown)
            {
                body.CollisionLayer = 0;
                body.CollisionMask = 0;
            }
        }
    }
}
