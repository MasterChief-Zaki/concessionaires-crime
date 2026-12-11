using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;

namespace Concessionaire.Core.Case;

public static class StructuredCall
{
    /// <summary>The repair problem sent when a reply stopped at the token limit.</summary>
    public const string CutOffProblem =
        "Your reply was cut off at the length limit. Keep every text field shorter and call the tool again.";

    /// <summary>
    /// Offers exactly one tool and requires the model to call it. The arguments are parsed and validated; on failure the
    /// assistant message and the problems go back to the model, at most <paramref name="maxRepairs"/> times.
    /// </summary>
    public static async Task<T> CallAsync<T>(
        IChatModel model,
        string system,
        string user,
        ToolDefinition tool,
        Func<string, T> parse,
        Func<T, IReadOnlyList<string>> validate,
        CancellationToken ct,
        int maxRepairs = 2)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(parse);
        ArgumentNullException.ThrowIfNull(validate);

        var messages = new List<ChatMessage> { ChatMessage.System(system), ChatMessage.User(user) };
        var tools = new[] { tool };
        IReadOnlyList<string> problems = Array.Empty<string>();

        for (var attempt = 0; attempt <= maxRepairs; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var result = await model.CompleteAsync(new ChatRequest(messages.ToArray(), tools, RequiredTool: tool.Name), ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            var call = result.ToolCalls.FirstOrDefault(c => c.Name == tool.Name);
            if (call is null)
            {
                problems = new[] { $"You must reply by calling the tool '{tool.Name}'." };
            }
            else
            {
                problems = Check(call.ArgumentsJson, parse, validate, out var value);
                if (problems.Count == 0)
                {
                    return value!;
                }
            }

            if (result.StopReason == StopReason.Length)
            {
                problems = new[] { CutOffProblem };
            }

            if (attempt == maxRepairs)
            {
                break;
            }

            // A cut-off call's arguments are invalid JSON, which some providers refuse in history.
            messages.Add(result.StopReason == StopReason.Length && result.ToolCalls.Count > 0
                ? result.Message with { ToolCalls = result.ToolCalls.Select(c => c with { ArgumentsJson = "{}" }).ToArray() }
                : result.Message);
            var feedback = "The result was rejected. Fix these problems and call the tool again:\n- " + string.Join("\n- ", problems);
            foreach (var other in result.ToolCalls)
            {
                messages.Add(ChatMessage.ToolResult(other.Id, feedback));
            }

            if (result.ToolCalls.Count == 0)
            {
                messages.Add(ChatMessage.User(feedback));
            }
        }

        throw new CaseGenerationException(
            $"The model did not produce a valid '{tool.Name}' result after {maxRepairs + 1} attempts.",
            problems);
    }

    private static IReadOnlyList<string> Check<T>(string json, Func<string, T> parse, Func<T, IReadOnlyList<string>> validate, out T? value)
    {
        value = default;
        try
        {
            var parsed = parse(json);
            var problems = validate(parsed);
            if (problems.Count == 0)
            {
                value = parsed;
            }

            return problems;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new[] { $"The arguments could not be read: {ex.Message}" };
        }
    }
}
