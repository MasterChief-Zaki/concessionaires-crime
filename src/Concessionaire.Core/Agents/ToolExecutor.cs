using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Agents;

/// <summary>The text returned to the model, and whether the call ended the thought.</summary>
public sealed record ToolOutcome(bool Succeeded, string Content, bool EndsThought, Guid? CommandId = null)
{
    public static ToolOutcome Ok(string content, bool endsThought = false, Guid? commandId = null) =>
        new(true, "ok: " + content, endsThought, commandId);

    public static ToolOutcome Error(string content) => new(false, "error: " + content, false);
}

/// <summary>
/// Maps one agent's tool calls to seam commands, memory updates or gateway actions.
/// Every failure is returned to the model with corrective information, including a message
/// admitted when sent but rejected when the seam pumped it: see <see cref="TakeLateRejections"/>.
/// </summary>
public sealed class ToolExecutor
{
    private readonly AgentProfile _profile;
    private readonly AgentMemory _memory;
    private readonly IAgentWorldView _world;
    private readonly ISeamSender _seam;
    private readonly IActionGateway _gateway;
    private readonly ILeakGuard _leakGuard;
    private readonly Func<Guid> _newId;
    private readonly IReadOnlyList<ToolDefinition> _tools;
    private readonly List<Sent> _awaiting = new();

    public ToolExecutor(
        AgentProfile profile,
        AgentMemory memory,
        IAgentWorldView world,
        ISeamSender seam,
        IActionGateway gateway,
        ILeakGuard? leakGuard = null,
        Func<Guid>? newId = null,
        IReadOnlyList<ToolDefinition>? tools = null)
    {
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _memory = memory ?? throw new ArgumentNullException(nameof(memory));
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _seam = seam ?? throw new ArgumentNullException(nameof(seam));
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _leakGuard = leakGuard ?? new PhraseLeakGuard();
        _newId = newId ?? Guid.NewGuid;
        _tools = tools ?? AgentTools.All;
    }

    private string AgentId => _profile.Id;

    public ToolOutcome Execute(ToolCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        JsonElement args;
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson);
            args = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return ToolOutcome.Error("arguments must be a JSON object.");
        }

        if (args.ValueKind != JsonValueKind.Object)
        {
            return ToolOutcome.Error("arguments must be a JSON object.");
        }

        // A model may name a tool it was not offered.
        var offered = _tools.Any(t => t.Name == call.Name);
        var scene = _world.GetScene(AgentId);
        return (offered ? call.Name : null) switch
        {
            AgentTools.Say => Say(scene, Text(args, "text"), Text(args, "to")),
            AgentTools.SayBeat => SayBeat(scene, Text(args, "beat_id"), Text(args, "to")),
            AgentTools.Ask => Ask(scene, Text(args, "npc"), Text(args, "question_id")),
            AgentTools.Pass => Pass(scene),
            AgentTools.Reveal => Reveal(scene, Text(args, "fact_id")),
            AgentTools.NoteBelief => NoteBelief(Text(args, "key"), Text(args, "text"), Number(args, "confidence")),
            AgentTools.AdjustAttitude => AdjustAttitude(
                scene, Text(args, "actor"), Number(args, "trust_delta"), Number(args, "fear_delta")),
            AgentTools.MoveTo => MoveTo(scene, Text(args, "location")),
            _ => ToolOutcome.Error(
                $"unknown tool '{call.Name}'. Use one of: {string.Join(", ", _tools.Select(t => t.Name))}."),
        };
    }

    /// <summary>
    /// Tool errors for messages that were admitted but then rejected when the seam pumped them,
    /// for example because another speaker took the floor first. Each is reported once;
    /// messages still queued are checked again on the next call.
    /// </summary>
    public IReadOnlyList<string> TakeLateRejections()
    {
        var errors = new List<string>();
        for (var i = _awaiting.Count - 1; i >= 0; i--)
        {
            var sent = _awaiting[i];
            var result = _seam.GetResult(sent.ConversationId, sent.CommandId);
            if (result is { Status: CommandStatus.Queued })
            {
                continue;
            }

            _awaiting.RemoveAt(i);
            if (result is { Status: CommandStatus.Rejected, Rejection: { } rejection })
            {
                errors.Add($"error: your earlier {sent.Tool} was not heard. {rejection.Code}: {rejection.Message}{Hint(rejection.Code)}");
            }
        }

        errors.Reverse();
        return errors;
    }

    /// <summary>Sends a Pass for an agent whose thought ended without speaking.</summary>
    public ToolOutcome Pass(AgentScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.ConversationId is not { } conversationId)
        {
            return ToolOutcome.Ok("you stay silent.", endsThought: true);
        }

        return Send(scene, conversationId, null, new MessagePayload.Pass(), "you pass.", AgentTools.Pass);
    }

    private ToolOutcome Say(AgentScene scene, string? text, string? to)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return ToolOutcome.Error("say needs non-empty text.");
        }

        if (CheckSpeech(scene, to, out var conversationId) is { } error)
        {
            return error;
        }

        var locked = _profile.Secrets.Where(s => !scene.UnlockedSecrets.Contains(s.Id));
        if (_leakGuard.FindLeak(text, locked) is { } leaked)
        {
            return ToolOutcome.Error(
                $"that line would give away your secret '{leaked.Id}', which is still locked. Say something else in character.");
        }

        return Send(scene, conversationId, to, new MessagePayload.Say(text.Trim(), scene.Locale), "said.", AgentTools.Say);
    }

    private ToolOutcome SayBeat(AgentScene scene, string? beatId, string? to)
    {
        var beat = scene.Beats.FirstOrDefault(b => b.BeatId == beatId);
        if (beat is null)
        {
            return ToolOutcome.Error(scene.Beats.Count == 0
                ? "no story beats are available now; use say instead."
                : $"unknown beat '{beatId}'. Available beats: {string.Join(", ", scene.Beats.Select(b => b.BeatId))}.");
        }

        if (CheckSpeech(scene, to, out var conversationId) is { } error)
        {
            return error;
        }

        var text = _world.BeatText(beat.BeatId, scene.Locale);
        if (string.IsNullOrWhiteSpace(text))
        {
            return ToolOutcome.Error($"beat '{beat.BeatId}' has no text in {scene.Locale}; use say instead.");
        }

        var outcome = Send(scene, conversationId, to, new MessagePayload.Say(text, scene.Locale), "beat spoken.", AgentTools.SayBeat);
        if (outcome.Succeeded && outcome.CommandId is { } commandId)
        {
            _gateway.BeatDelivered(AgentId, beat.BeatId, commandId);
        }

        return outcome;
    }

    private ToolOutcome Ask(AgentScene scene, string? npc, string? questionId)
    {
        var target = scene.Present.FirstOrDefault(a => a.Id == npc);
        if (target is null || target.Kind != ActorKind.Scripted)
        {
            var scripted = scene.Present.Where(a => a.Kind == ActorKind.Scripted).Select(a => a.Id).ToArray();
            return ToolOutcome.Error(scripted.Length == 0
                ? "no scripted character is here to ask."
                : $"'{npc}' is not a scripted character here. Ask one of: {string.Join(", ", scripted)}.");
        }

        var menu = scene.Menus.FirstOrDefault(m => m.NpcId == target.Id);
        if (menu is null || menu.Questions.All(q => q.QuestionId != questionId))
        {
            return ToolOutcome.Error($"'{questionId}' is not on {target.Id}'s menu. {DescribeMenu(scene, target.Id)}");
        }

        if (scene.ConversationId is not { } conversationId)
        {
            return ToolOutcome.Error("you are not in a conversation with them.");
        }

        return Send(scene, conversationId, target.Id, new MessagePayload.Ask(questionId!), "asked.", AgentTools.Ask);
    }

    private ToolOutcome Reveal(AgentScene scene, string? factId)
    {
        if (string.IsNullOrWhiteSpace(factId) || !_profile.Knows.Contains(factId))
        {
            return ToolOutcome.Error($"you do not know fact '{factId}'. Known facts: {string.Join(", ", _profile.Knows)}.");
        }

        var secret = _profile.Secrets.FirstOrDefault(s => s.FactId == factId);
        if (secret is not null && (secret.Policy != SecretPolicy.RevealWhenUnlocked || !scene.UnlockedSecrets.Contains(secret.Id)))
        {
            return ToolOutcome.Error($"fact '{factId}' is protected by your secret '{secret.Id}' and is locked.");
        }

        var result = _gateway.Reveal(AgentId, factId);
        return result.Succeeded
            ? ToolOutcome.Ok($"fact '{factId}' revealed. Now say it in your own words.")
            : ToolOutcome.Error(result.Error ?? "the reveal was refused.");
    }

    private ToolOutcome NoteBelief(string? key, string? text, double? confidence)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(text) || confidence is null)
        {
            return ToolOutcome.Error("note_belief needs key, text and confidence (0..1).");
        }

        var belief = _memory.NoteBelief(key, text, confidence.Value);
        return ToolOutcome.Ok($"belief '{belief.Key}' noted at {Format(belief.Confidence)}.");
    }

    private ToolOutcome AdjustAttitude(AgentScene scene, string? actor, double? trustDelta, double? fearDelta)
    {
        // The prompt lists people as "Name (id)". Any actor is accepted here, so the whole of it would be kept as one
        // more person beside the id.
        if (actor?.TrimEnd() is { } read && read.EndsWith(')') && read.LastIndexOf('(') is >= 0 and var open)
        {
            actor = read[(open + 1)..^1].Trim();
        }

        if (string.IsNullOrWhiteSpace(actor) || actor == AgentId)
        {
            return ToolOutcome.Error(
                $"adjust_attitude needs another actor id, such as: {string.Join(", ", OtherActors(scene))}.");
        }

        var attitude = _memory.AdjustAttitude(actor, trustDelta ?? 0, fearDelta ?? 0);
        return ToolOutcome.Ok($"{actor}: trust {Format(attitude.Trust)}, fear {Format(attitude.Fear)}.");
    }

    private ToolOutcome MoveTo(AgentScene scene, string? location)
    {
        if (string.IsNullOrWhiteSpace(location) || scene.Exits.All(e => e.LocationId != location))
        {
            return ToolOutcome.Error(scene.Exits.Count == 0
                ? "there is nowhere to go from here."
                : $"cannot reach '{location}'. Exits: {string.Join(", ", scene.Exits.Select(e => e.LocationId))}.");
        }

        var result = _gateway.MoveTo(AgentId, location);
        return result.Succeeded
            ? ToolOutcome.Ok($"you go to {location}.", endsThought: true)
            : ToolOutcome.Error(result.Error ?? "you cannot go there now.");
    }

    private ToolOutcome? CheckSpeech(AgentScene scene, string? to, out Guid conversationId)
    {
        conversationId = scene.ConversationId ?? Guid.Empty;
        if (scene.ConversationId is null)
        {
            return ToolOutcome.Error("you are not in a conversation, so nobody can hear you. Use move_to or pass.");
        }

        if (to is null)
        {
            return null;
        }

        var target = scene.Present.FirstOrDefault(a => a.Id == to);
        if (target is null || target.Id == AgentId)
        {
            return ToolOutcome.Error($"'{to}' is not someone here. Present: {string.Join(", ", OtherActors(scene))}.");
        }

        return target.Kind == ActorKind.Scripted
            ? ToolOutcome.Error($"{target.Id} only answers written questions; use ask. {DescribeMenu(scene, target.Id)}")
            : null;
    }

    private ToolOutcome Send(AgentScene scene, Guid conversationId, string? to, MessagePayload payload, string success, string tool)
    {
        var command = new SendCommand(_newId(), conversationId, AgentId, to, payload);
        var result = _seam.Send(command);
        if (result.Status != CommandStatus.Rejected)
        {
            if (result.Status == CommandStatus.Queued && payload is not MessagePayload.Pass)
            {
                _awaiting.Add(new Sent(conversationId, command.CommandId, tool));
            }

            return ToolOutcome.Ok(success, endsThought: true, command.CommandId);
        }

        var rejection = result.Rejection ?? new MessageRejection(RejectionCode.InvalidCommand, "Rejected.");
        var hint = rejection.Code switch
        {
            RejectionCode.QuestionNotAvailable or RejectionCode.KindNotAccepted when to is not null => " " + DescribeMenu(scene, to),
            RejectionCode.RecipientNotPresent => $" Present: {string.Join(", ", OtherActors(scene))}.",
            _ => Hint(rejection.Code),
        };
        return ToolOutcome.Error($"{rejection.Code}: {rejection.Message}{hint}");
    }

    private static string Hint(RejectionCode code) => code switch
    {
        RejectionCode.NotYourTurn => " Wait for your turn: call pass.",
        RejectionCode.TurnLimitReached or RejectionCode.ConversationClosed => " Call pass.",
        RejectionCode.TooLong => " Say it again, shorter.",
        _ => string.Empty,
    };

    private static string DescribeMenu(AgentScene scene, string npcId)
    {
        var menu = scene.Menus.FirstOrDefault(m => m.NpcId == npcId);
        return menu is null || menu.Questions.Count == 0
            ? $"{npcId} has no questions available."
            : $"Valid questions for {npcId}: " +
              string.Join("; ", menu.Questions.Select(q => $"{q.QuestionId} (\"{q.EnglishText}\")")) + ".";
    }

    private IEnumerable<string> OtherActors(AgentScene scene) =>
        scene.Present.Where(a => a.Id != AgentId).Select(a => a.Id);

    private static string? Text(JsonElement args, string name) =>
        args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double? Number(JsonElement args, string name)
    {
        if (!args.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDouble(),
            JsonValueKind.String when double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };
    }

    private static string Format(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private sealed record Sent(Guid ConversationId, Guid CommandId, string Tool);
}
