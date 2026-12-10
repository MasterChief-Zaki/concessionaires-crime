using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Concessionaire.Core.World;

namespace Concessionaire.Core.Dialogue;

/// <summary>
/// Reads one static NPC from JSON. Parse checks shape and throws DialogueFormatException;
/// Validate checks meaning and returns every problem found.
/// </summary>
/// <remarks>
/// Conditions: {"flag": id, "is"?: bool}, {"clue": id, "by"?: actor}, {"item": id, "heldBy": actor},
/// {"actor": id, "in": location}, {"askerIs": actor}, {"asked": question, "by"?: actor, "of"?: actor},
/// {"all": [..]}, {"any": [..]}, {"not": condition}.
/// Effects: {"setFlag": id, "value"?: bool}, {"revealClue": id, "to"?: actor, "global"?: bool},
/// {"moveItem": id, "to": actor or null}, {"moveActor": id, "to": location},
/// {"unlockCodexEntry": id}, {"advanceClock": minutes}.
/// The root may carry "placeholder": true, which marks unfinished content and is otherwise ignored.
/// </remarks>
public static class StaticDialogueLoader
{
    private static readonly JsonDocumentOptions _options = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    public static StaticNpcDef Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            using var document = JsonDocument.Parse(stream, _options);
            return ReadNpc(document.RootElement);
        }
        catch (JsonException exception)
        {
            throw new DialogueFormatException("Dialogue is not valid JSON.", exception);
        }
    }

    public static StaticNpcDef Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json, _options);
            return ReadNpc(document.RootElement);
        }
        catch (JsonException exception)
        {
            throw new DialogueFormatException("Dialogue is not valid JSON.", exception);
        }
    }

    public static IReadOnlyList<DialogueProblem> Validate(StaticNpcDef npc, WorldCatalog? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(npc);
        return new Validator(npc, catalog ?? new WorldCatalog()).Run();
    }

    private static StaticNpcDef ReadNpc(JsonElement root)
    {
        var path = "$";
        RequireKeys(root, path, ["npc", "questions", "placeholder"]);
        if (root.TryGetProperty("placeholder", out var placeholder) &&
            placeholder.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new DialogueFormatException($"{path}.placeholder", "Use true or false.");
        }

        var npc = new ActorId(RequireId(root, "npc", path));
        var questions = new List<QuestionDef>();
        var index = 0;
        foreach (var element in RequireArray(root, "questions", path))
        {
            questions.Add(ReadQuestion(element, $"{path}.questions[{index++}]"));
        }

        return new StaticNpcDef(npc, questions.AsReadOnly());
    }

    private static QuestionDef ReadQuestion(JsonElement element, string path)
    {
        RequireKeys(element, path, ["id", "showIf", "answers"]);
        var showIf = element.TryGetProperty("showIf", out var condition)
            ? ReadCondition(condition, $"{path}.showIf")
            : null;
        var answers = new List<AnswerRule>();
        var index = 0;
        foreach (var answer in RequireArray(element, "answers", path))
        {
            answers.Add(ReadAnswer(answer, $"{path}.answers[{index++}]"));
        }

        return new QuestionDef(RequireId(element, "id", path), showIf, answers.AsReadOnly());
    }

    private static AnswerRule ReadAnswer(JsonElement element, string path)
    {
        RequireKeys(element, path, ["when", "answer", "effects"]);
        var when = element.TryGetProperty("when", out var condition) ? ReadCondition(condition, $"{path}.when") : null;
        var effects = new List<IEffect>();
        if (element.TryGetProperty("effects", out _))
        {
            var index = 0;
            foreach (var effect in RequireArray(element, "effects", path))
            {
                effects.Add(ReadEffect(effect, $"{path}.effects[{index++}]"));
            }
        }

        return new AnswerRule(when, RequireId(element, "answer", path), effects.AsReadOnly());
    }

    private static ICondition ReadCondition(JsonElement element, string path)
    {
        RequireObject(element, path);
        if (Has(element, "flag"))
        {
            RequireKeys(element, path, ["flag", "is"]);
            return new FlagIs(new FlagId(RequireId(element, "flag", path)), OptionalBool(element, "is", path, true));
        }

        if (Has(element, "clue"))
        {
            RequireKeys(element, path, ["clue", "by"]);
            return new ClueKnown(new ClueId(RequireId(element, "clue", path)), OptionalActor(element, "by", path));
        }

        if (Has(element, "item"))
        {
            RequireKeys(element, path, ["item", "heldBy"]);
            return new ItemHeldBy(
                new ItemId(RequireId(element, "item", path)), new ActorId(RequireId(element, "heldBy", path)));
        }

        if (Has(element, "actor"))
        {
            RequireKeys(element, path, ["actor", "in"]);
            return new ActorIn(
                new ActorId(RequireId(element, "actor", path)), new LocationId(RequireId(element, "in", path)));
        }

        if (Has(element, "askerIs"))
        {
            RequireKeys(element, path, ["askerIs"]);
            return new AskerIs(new ActorId(RequireId(element, "askerIs", path)));
        }

        if (Has(element, "asked"))
        {
            RequireKeys(element, path, ["asked", "by", "of"]);
            return new Asked(
                RequireId(element, "asked", path), OptionalActor(element, "by", path), OptionalActor(element, "of", path));
        }

        if (Has(element, "all"))
        {
            RequireKeys(element, path, ["all"]);
            return new All(ReadConditions(element, "all", path));
        }

        if (Has(element, "any"))
        {
            RequireKeys(element, path, ["any"]);
            return new Any(ReadConditions(element, "any", path));
        }

        if (Has(element, "not"))
        {
            RequireKeys(element, path, ["not"]);
            return new Not(ReadCondition(element.GetProperty("not"), $"{path}.not"));
        }

        throw new DialogueFormatException(path, "Unknown condition.");
    }

    private static IReadOnlyList<ICondition> ReadConditions(JsonElement element, string name, string path)
    {
        var conditions = new List<ICondition>();
        var index = 0;
        foreach (var condition in RequireArray(element, name, path))
        {
            conditions.Add(ReadCondition(condition, $"{path}.{name}[{index++}]"));
        }

        return conditions.AsReadOnly();
    }

    private static IEffect ReadEffect(JsonElement element, string path)
    {
        RequireObject(element, path);
        if (Has(element, "setFlag"))
        {
            RequireKeys(element, path, ["setFlag", "value"]);
            return new SetFlag(new FlagId(RequireId(element, "setFlag", path)), OptionalBool(element, "value", path, true));
        }

        if (Has(element, "revealClue"))
        {
            RequireKeys(element, path, ["revealClue", "to", "global"]);
            var to = OptionalActor(element, "to", path);
            var global = OptionalBool(element, "global", path, false);
            if (global && to is not null)
            {
                throw new DialogueFormatException(path, "Reveal a clue either globally or to one actor.");
            }

            return new RevealClue(new ClueId(RequireId(element, "revealClue", path)), to, global);
        }

        if (Has(element, "moveItem"))
        {
            RequireKeys(element, path, ["moveItem", "to"]);
            if (!element.TryGetProperty("to", out _))
            {
                throw new DialogueFormatException($"{path}.to", "Supply an actor, or null for no one.");
            }

            return new MoveItem(new ItemId(RequireId(element, "moveItem", path)), OptionalActor(element, "to", path));
        }

        if (Has(element, "moveActor"))
        {
            RequireKeys(element, path, ["moveActor", "to"]);
            return new MoveActor(
                new ActorId(RequireId(element, "moveActor", path)), new LocationId(RequireId(element, "to", path)));
        }

        if (Has(element, "unlockCodexEntry"))
        {
            RequireKeys(element, path, ["unlockCodexEntry"]);
            return new UnlockCodexEntry(new CodexEntryId(RequireId(element, "unlockCodexEntry", path)));
        }

        if (Has(element, "advanceClock"))
        {
            RequireKeys(element, path, ["advanceClock"]);
            var minutes = element.GetProperty("advanceClock");
            if (minutes.ValueKind != JsonValueKind.Number || !minutes.TryGetInt64(out var value) || value < 0)
            {
                throw new DialogueFormatException($"{path}.advanceClock", "Use a whole, non-negative number of minutes.");
            }

            return new AdvanceClock(value);
        }

        throw new DialogueFormatException(path, "Unknown effect.");
    }

    private static bool Has(JsonElement element, string name) => element.TryGetProperty(name, out _);

    private static void RequireObject(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new DialogueFormatException(path, "Expected an object.");
        }
    }

    private static void RequireKeys(JsonElement element, string path, string[] allowed)
    {
        RequireObject(element, path);
        foreach (var property in element.EnumerateObject())
        {
            if (Array.IndexOf(allowed, property.Name) < 0)
            {
                throw new DialogueFormatException($"{path}.{property.Name}", "Unknown property.");
            }
        }
    }

    private static string RequireId(JsonElement element, string name, string path)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new DialogueFormatException($"{path}.{name}", "Supply a non-empty string ID.");
        }

        return value.GetString()!;
    }

    private static ActorId? OptionalActor(JsonElement element, string name, string path) =>
        element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? new ActorId(RequireId(element, name, path))
            : null;

    private static bool OptionalBool(JsonElement element, string name, string path, bool fallback)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return fallback;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new DialogueFormatException($"{path}.{name}", "Use true or false."),
        };
    }

    private static JsonElement.ArrayEnumerator RequireArray(JsonElement element, string name, string path)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            throw new DialogueFormatException($"{path}.{name}", "Expected an array.");
        }

        return value.EnumerateArray();
    }

    private sealed class Validator(StaticNpcDef npc, WorldCatalog catalog)
    {
        private readonly List<DialogueProblem> _problems = new();
        private readonly HashSet<string> _localQuestions = new(StringComparer.Ordinal);

        public IReadOnlyList<DialogueProblem> Run()
        {
            CheckActor(npc.Npc, "$.npc");
            var answerIds = new HashSet<string>(StringComparer.Ordinal);
            for (var q = 0; q < npc.Questions.Count; q++)
            {
                var question = npc.Questions[q];
                var path = $"$.questions[{q}]";
                if (!_localQuestions.Add(question.Id))
                {
                    Add(DialogueProblemCode.DuplicateId, $"{path}.id", $"Question '{question.Id}' is defined twice.");
                }
            }

            for (var q = 0; q < npc.Questions.Count; q++)
            {
                var question = npc.Questions[q];
                var path = $"$.questions[{q}]";
                if (question.ShowIf is not null)
                {
                    CheckCondition(question.ShowIf, $"{path}.showIf");
                }

                if (question.Answers.Count == 0 || question.Answers[^1].When is not null)
                {
                    Add(DialogueProblemCode.MissingDefaultAnswer, $"{path}.answers",
                        $"End question '{question.Id}' with an answer that has no condition.");
                }

                for (var a = 0; a < question.Answers.Count; a++)
                {
                    var answer = question.Answers[a];
                    var answerPath = $"{path}.answers[{a}]";
                    if (!answerIds.Add(answer.AnswerId))
                    {
                        Add(DialogueProblemCode.DuplicateId, $"{answerPath}.answer",
                            $"Answer '{answer.AnswerId}' is used twice.");
                    }

                    if (answer.When is null && a < question.Answers.Count - 1)
                    {
                        Add(DialogueProblemCode.UnreachableAnswer, $"{path}.answers[{a + 1}]",
                            "Answers after an unconditional answer never match.");
                    }

                    if (answer.When is not null)
                    {
                        CheckCondition(answer.When, $"{answerPath}.when");
                    }

                    for (var e = 0; e < answer.Effects.Count; e++)
                    {
                        CheckEffect(answer.Effects[e], $"{answerPath}.effects[{e}]");
                    }
                }
            }

            return _problems.AsReadOnly();
        }

        private void CheckCondition(ICondition condition, string path)
        {
            switch (condition)
            {
                case FlagIs flag:
                    Check(catalog.Flags, flag.Flag, path, "flag");
                    break;
                case ClueKnown clue:
                    Check(catalog.Clues, clue.Clue, path, "clue");
                    CheckActor(clue.By, path);
                    break;
                case ItemHeldBy item:
                    Check(catalog.Items, item.Item, path, "item");
                    CheckActor(item.Holder, path);
                    break;
                case ActorIn actorIn:
                    CheckActor(actorIn.Actor, path);
                    Check(catalog.Locations, actorIn.Location, path, "location");
                    break;
                case AskerIs askerIs:
                    CheckActor(askerIs.Actor, path);
                    break;
                case Asked asked:
                    CheckActor(asked.By, path);
                    CheckActor(asked.Of, path);
                    CheckQuestion(asked, path);
                    break;
                case All all:
                    for (var i = 0; i < all.Conditions.Count; i++)
                    {
                        CheckCondition(all.Conditions[i], $"{path}.all[{i}]");
                    }

                    break;
                case Any any:
                    for (var i = 0; i < any.Conditions.Count; i++)
                    {
                        CheckCondition(any.Conditions[i], $"{path}.any[{i}]");
                    }

                    break;
                case Not not:
                    CheckCondition(not.Condition, $"{path}.not");
                    break;
            }
        }

        private void CheckEffect(IEffect effect, string path)
        {
            switch (effect)
            {
                case SetFlag flag:
                    Check(catalog.Flags, flag.Flag, path, "flag");
                    break;
                case RevealClue clue:
                    Check(catalog.Clues, clue.Clue, path, "clue");
                    CheckActor(clue.To, path);
                    break;
                case MoveItem item:
                    Check(catalog.Items, item.Item, path, "item");
                    CheckActor(item.To, path);
                    break;
                case MoveActor actor:
                    CheckActor(actor.Actor, path);
                    Check(catalog.Locations, actor.To, path, "location");
                    break;
                case UnlockCodexEntry entry:
                    Check(catalog.CodexEntries, entry.Entry, path, "codex entry");
                    break;
            }
        }

        private void CheckQuestion(Asked asked, string path)
        {
            var known = catalog.QuestionIds is { } all
                ? all.Contains(asked.QuestionId) || _localQuestions.Contains(asked.QuestionId)
                : asked.Of != npc.Npc || _localQuestions.Contains(asked.QuestionId);
            if (!known)
            {
                Add(DialogueProblemCode.UnknownReference, path, $"Unknown question '{asked.QuestionId}'.");
            }
        }

        private void CheckActor(ActorId? actor, string path)
        {
            if (actor is { } id)
            {
                Check(catalog.Actors, id, path, "actor");
            }
        }

        private void Check<T>(IReadOnlySet<T>? known, T id, string path, string kind)
            where T : struct
        {
            if (known is not null && !known.Contains(id))
            {
                Add(DialogueProblemCode.UnknownReference, path, $"Unknown {kind} '{id}'.");
            }
        }

        private void Add(DialogueProblemCode code, string path, string message) =>
            _problems.Add(new DialogueProblem(code, path, message));
    }
}
