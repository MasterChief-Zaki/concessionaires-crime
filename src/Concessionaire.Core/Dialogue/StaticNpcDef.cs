using System;
using System.Collections.Generic;
using Concessionaire.Core.World;

namespace Concessionaire.Core.Dialogue;

/// <summary>A static NPC's question set. Question and answer IDs are the seam's content IDs.</summary>
public sealed record StaticNpcDef(ActorId Npc, IReadOnlyList<QuestionDef> Questions)
{
    public QuestionDef? FindQuestion(string questionId)
    {
        for (var i = 0; i < Questions.Count; i++)
        {
            if (Questions[i].Id == questionId)
            {
                return Questions[i];
            }
        }

        return null;
    }
}

/// <summary>A question shown while ShowIf holds (always, when null). Answers are tried in order.</summary>
public sealed record QuestionDef(string Id, ICondition? ShowIf, IReadOnlyList<AnswerRule> Answers)
{
    public bool IsShown(WorldState world, WorldContext context) => ShowIf.Holds(world, context);

    /// <summary>The first rule whose When holds. A valid question ends with an unconditional default.</summary>
    public AnswerRule Resolve(WorldState world, WorldContext context)
    {
        for (var i = 0; i < Answers.Count; i++)
        {
            if (Answers[i].When.Holds(world, context))
            {
                return Answers[i];
            }
        }

        throw new InvalidOperationException($"Question '{Id}' has no matching answer; add an unconditional default.");
    }
}

/// <summary>An answer given when When holds (always, when null), applying Effects in order.</summary>
public sealed record AnswerRule(ICondition? When, string AnswerId, IReadOnlyList<IEffect> Effects)
{
    public AnswerRule(string answerId, params IEffect[] effects)
        : this(null, answerId, effects)
    {
    }
}
