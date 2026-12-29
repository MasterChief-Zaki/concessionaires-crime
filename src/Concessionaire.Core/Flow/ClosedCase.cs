using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tutorial;

namespace Concessionaire.Core.Flow;

/// <summary>
/// A case after the accusation: all the closing steps need once the investigation's session is gone. It is kept on disk
/// beside the case's save (<see cref="SaveStore.WriteClosed"/>) with ids and keys in place of every text the game can
/// look up, and <see cref="Worded(TutorialCase)"/> or <see cref="Worded(CaseTemplate, ILineText, string)"/> puts those
/// texts back in the player's language.
/// </summary>
public sealed record ClosedCase
{
    public required SaveMode Mode { get; init; }

    /// <summary>The offline case of a Tutorial run; null for the Campaign.</summary>
    public string? OfflineCaseId { get; init; }

    /// <summary>What the case is known by, as the save has it (<see cref="SaveGame.CaseHash"/>).</summary>
    public required string CaseHash { get; init; }

    public required DebriefData Debrief { get; init; }

    /// <summary>The translation key of each suspect's name (<see cref="InvestigationCast.NameKey"/>), by id.</summary>
    public required IReadOnlyDictionary<string, string> Names { get; init; }

    /// <summary>The <see cref="EvidenceEntry.FactId"/> of every piece found, in a puzzle or at the scene.</summary>
    public required IReadOnlyCollection<string> FoundFacts { get; init; }

    /// <summary>The slots as the puzzles lay in this run, to name the room each piece came from.</summary>
    public required IReadOnlyList<SlotTemplate> Slots { get; init; }

    public required string Topic { get; init; }

    public required string InvestigatorName { get; init; }

    /// <summary>
    /// The language of the topic, the ideas and the judge's words. A case written by a model keeps the one it was
    /// written in; an offline case has them all.
    /// </summary>
    public required string CaseLocale { get; init; }

    /// <summary>Where the player is in <see cref="ClosingOrder"/>.</summary>
    public ClosingStep Step { get; init; }

    /// <summary>The report's own part, or null; every step works without it.</summary>
    public LearningReport? Report { get; init; }

    /// <summary>
    /// Whether the right one was accused. This decides the way and every headline. <see cref="DebriefData.Solved"/> asks
    /// for sound reasons too, and is false after a right name with a thin explanation.
    /// </summary>
    public bool NameIsRight => string.Equals(Debrief.AccusedId, Debrief.KillerId, StringComparison.Ordinal);

    /// <summary>Whether <paramref name="piece"/> was found, or anything that shows the same fact.</summary>
    public bool HasFound(EvidenceEntry piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        return FoundFacts.Contains(piece.FactId);
    }

    /// <summary>
    /// The offline case with its texts in the language of <paramref name="offline"/>: the same case and killer, loaded in
    /// that language.
    /// </summary>
    /// <exception cref="ArgumentException">It is another case, or lacks something this one names.</exception>
    public ClosedCase Worded(TutorialCase offline)
    {
        ArgumentNullException.ThrowIfNull(offline);
        var c = offline.Case;
        if (Mode != SaveMode.Tutorial || offline.Info.Id != OfflineCaseId || c.KillerId != Debrief.KillerId)
        {
            throw new ArgumentException($"'{offline.Info.Id}' with killer '{c.KillerId}' is not this case.", nameof(offline));
        }

        var worded = Worded(offline.Template, offline.Text, c.Locale);
        return worded with
        {
            Topic = c.Topic,
            InvestigatorName = c.InvestigatorName,
            CaseLocale = c.Locale,
            Report = Report?.Worded(c, offline.Judge, c.Locale),
            Debrief = worded.Debrief with
            {
                Feedback = offline.Judge.AccusationFeedback(Debrief.KillerId, NameIsRight, Debrief.Solved, c.Locale),
                IdeasInFoundOrder = Ideas(Debrief.IdeasInFoundOrder),
                UnsolvedIdeas = Ideas(Debrief.UnsolvedIdeas),
            },
        };

        List<TopicIdea> Ideas(IReadOnlyList<TopicIdea> named) =>
            [.. named.Select(n => c.Ideas.FirstOrDefault(i => i.Id == n.Id) ?? throw Unknown("idea", n.Id))];
    }

    /// <summary>
    /// The case with its evidence and confession in <paramref name="locale"/>. What a model or the player wrote stays as
    /// it is.
    /// </summary>
    /// <exception cref="ArgumentException">The template lacks something this case names.</exception>
    public ClosedCase Worded(CaseTemplate template, ILineText text, string locale)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(locale);
        var pieces = template.Evidence.TryGetValue(Debrief.KillerId, out var all) ? all : throw Unknown("killer", Debrief.KillerId);
        return this with
        {
            Debrief = Debrief with
            {
                KillerChain = [.. Debrief.KillerChain.Select(e => e with
                {
                    Text = text.Resolve((pieces.FirstOrDefault(p => p.Id == e.EvidenceId) ?? throw Unknown("piece", e.EvidenceId)).TextKey, locale),
                })],
                Confession = Debrief.Confession is null ? null
                    : template.KillerSecretKeys.TryGetValue(Debrief.KillerId, out var key) ? text.Resolve(key, locale)
                    : throw Unknown("confession of", Debrief.KillerId),
            },
        };
    }

    /// <summary>The case as it is kept: every text that <c>Worded</c> puts back is blank.</summary>
    internal ClosedCase WithoutWords()
    {
        var bare = Debrief with
        {
            KillerChain = [.. Debrief.KillerChain.Select(e => e with { Text = string.Empty })],
            Confession = Debrief.Confession is null ? null : string.Empty,
        };
        return Mode != SaveMode.Tutorial ? this with { Debrief = bare } : this with
        {
            Topic = string.Empty,
            InvestigatorName = string.Empty,
            Debrief = bare with
            {
                Feedback = string.Empty,
                IdeasInFoundOrder = [.. bare.IdeasInFoundOrder.Select(Bare)],
                UnsolvedIdeas = [.. bare.UnsolvedIdeas.Select(Bare)],
            },
        };

        static TopicIdea Bare(TopicIdea idea) => new(idea.Id, string.Empty, string.Empty, string.Empty, [], idea.Difficulty);
    }

    private static ArgumentException Unknown(string what, string id) => new($"The case has no {what} '{id}'.");
}
