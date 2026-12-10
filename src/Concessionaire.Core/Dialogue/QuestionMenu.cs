using System;
using System.Collections.Generic;
using Concessionaire.Core.World;

namespace Concessionaire.Core.Dialogue;

/// <summary>The questions an asker may currently put to a static NPC, in definition order.</summary>
public static class QuestionMenu
{
    public static IReadOnlyList<QuestionDef> For(StaticNpcDef npc, ActorId asker, WorldState world)
    {
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(world);
        var context = new WorldContext(asker, npc.Npc);
        var menu = new List<QuestionDef>(npc.Questions.Count);
        for (var i = 0; i < npc.Questions.Count; i++)
        {
            if (npc.Questions[i].IsShown(world, context))
            {
                menu.Add(npc.Questions[i]);
            }
        }

        return menu.AsReadOnly();
    }

    /// <summary>An allocation-free membership check for one question.</summary>
    public static bool Contains(StaticNpcDef npc, ActorId asker, WorldState world, string questionId)
    {
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(world);
        var question = npc.FindQuestion(questionId);
        return question is not null && question.IsShown(world, new WorldContext(asker, npc.Npc));
    }
}
