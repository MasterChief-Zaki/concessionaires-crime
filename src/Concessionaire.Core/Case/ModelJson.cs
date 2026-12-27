using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Concessionaire.Core.Case;

/// <summary>
/// Mends the shape of a tool call's arguments, never their content. Some models send a list as text in quotes, and
/// lose or add a bracket inside it. The tool's schema says where a list or an object belongs and which object a name
/// belongs to, which is enough to unwrap the text and to close what was left open.
/// </summary>
internal static class ModelJson
{
    /// <summary>The arguments with every list and object the schema asks for unwrapped; unchanged where they cannot be read.</summary>
    public static string Mend(string json, string schema)
    {
        ArgumentNullException.ThrowIfNull(json);
        var shape = JsonNode.Parse(schema);
        if ((Read(json) ?? Rebalanced(json, shape)) is not { } root)
        {
            return json;
        }

        var changed = Read(json) is null;
        return Unwrap(ref root, shape, ref changed) || changed ? root.ToJsonString() : json;
    }

    /// <summary>Whether a list or an object is still sent as text, so that the model can be told so.</summary>
    public static string? TextInsteadOfJson(string json, string schema)
    {
        var properties = JsonNode.Parse(schema)?["properties"] as JsonObject;
        return (Read(json) as JsonObject)?.FirstOrDefault(p => IsText(p.Value) && Wants(properties?[p.Key])).Key;
    }

    private static bool IsText(JsonNode? node) => node?.GetValueKind() == JsonValueKind.String;

    private static bool Wants(JsonNode? shape) => TypeOf(shape) is "array" or "object";

    private static string? TypeOf(JsonNode? shape) =>
        (shape as JsonObject)?["type"] is JsonValue type && type.TryGetValue<string>(out var name) ? name : null;

    private static bool Unwrap(ref JsonNode node, JsonNode? shape, ref bool changed)
    {
        if (IsText(node) && Wants(shape))
        {
            var text = node.GetValue<string>();
            if (text.TrimStart().FirstOrDefault() is '[' or '{' && (Read(text) ?? Rebalanced(text, shape)) is { } inner)
            {
                node = inner;
                changed = true;
            }
        }

        if (node is JsonObject entries && shape?["properties"] is JsonObject properties)
        {
            foreach (var (name, value) in entries.Where(e => e.Value is not null).ToList())
            {
                var child = value!;
                Unwrap(ref child, properties[name], ref changed);
                if (child != value)
                {
                    entries[name] = child;
                }
            }
        }
        else if (node is JsonArray list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] is { } child)
                {
                    var was = child;
                    Unwrap(ref child, shape?["items"], ref changed);
                    if (child != was)
                    {
                        list[i] = child;
                    }
                }
            }
        }

        return changed;
    }

    private static JsonNode? Read(string json)
    {
        try
        {
            var node = JsonNode.Parse(json);

            // A name used twice in one object is only noticed when the object is read.
            _ = node?.ToJsonString();
            return node;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return null;
        }
    }

    private static JsonNode? Rebalanced(string text, JsonNode? shape) => Read(Balance(text, shape));

    private sealed record Open(char Bracket, JsonNode? Shape)
    {
        /// <summary>The name whose value comes next in an object.</summary>
        public string? Name { get; set; }

        public bool Has(string name) => Bracket == '{' && (Shape?["properties"] as JsonObject)?.ContainsKey(name) == true;

        public bool TakesObjectWith(string name) => Bracket == '[' && (Shape?["items"]?["properties"] as JsonObject)?.ContainsKey(name) == true;
    }

    /// <summary>Copies the text, closing whatever stands open where a name or an entry of an outer list begins, and dropping stray brackets.</summary>
    private static string Balance(string text, JsonNode? shape)
    {
        var output = new StringBuilder(text.Length + 16);
        var open = new Stack<Open>();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"')
            {
                var end = EndOfString(text, i);
                if (NextIs(text, end + 1, ':'))
                {
                    var name = text[(i + 1)..end];
                    if (open.Count > 0 && !open.Peek().Has(name) && open.Any(o => o.Has(name)))
                    {
                        CloseUntil(o => o.Has(name));
                    }

                    if (open.Count > 0)
                    {
                        open.Peek().Name = name;
                    }
                }

                output.Append(text, i, Math.Min(end + 1, text.Length) - i);
                i = end;
            }
            else if (c is '{' or '[')
            {
                if (c == '{' && FirstName(text, i + 1) is { } name && open.Count > 0
                    && open.Peek() is var top && (top.Bracket == '[' ? !top.TakesObjectWith(name) : top.Name is null)
                    && open.Any(o => o.TakesObjectWith(name)))
                {
                    CloseUntil(o => o.TakesObjectWith(name));
                }

                var inner = open.Count == 0 ? shape : open.Peek() is { Bracket: '{' } parent ? parent.Shape?["properties"]?[parent.Name ?? string.Empty] : open.Peek().Shape?["items"];
                open.Push(new Open(c, inner));
                output.Append(c);
            }
            else if (c is '}' or ']')
            {
                if (open.Count > 0 && Closer(open.Peek().Bracket) == c)
                {
                    open.Pop();
                    output.Append(c);
                    if (open.Count == 0)
                    {
                        return output.ToString();
                    }
                }
            }
            else
            {
                if (c == ',' && open.Count > 0)
                {
                    open.Peek().Name = null;
                }

                output.Append(c);
            }
        }

        CloseUntil(_ => false);
        return output.ToString();

        void CloseUntil(Func<Open, bool> found)
        {
            // The closing brackets go before a comma that is already written.
            var end = output.Length;
            while (end > 0 && (char.IsWhiteSpace(output[end - 1]) || output[end - 1] == ','))
            {
                end--;
            }

            output.Length = end;
            while (open.Count > 0 && !found(open.Peek()))
            {
                output.Append(Closer(open.Pop().Bracket));
            }

            if (open.Count > 0)
            {
                output.Append(',');
                open.Peek().Name = null;
            }
        }
    }

    private static char Closer(char bracket) => bracket == '{' ? '}' : ']';

    private static int EndOfString(string text, int start)
    {
        var i = start + 1;
        while (i < text.Length && text[i] != '"')
        {
            i += text[i] == '\\' ? 2 : 1;
        }

        return Math.Min(i, text.Length - 1);
    }

    private static bool NextIs(string text, int from, char wanted)
    {
        while (from < text.Length && char.IsWhiteSpace(text[from]))
        {
            from++;
        }

        return from < text.Length && text[from] == wanted;
    }

    private static string? FirstName(string text, int from)
    {
        while (from < text.Length && char.IsWhiteSpace(text[from]))
        {
            from++;
        }

        if (from >= text.Length || text[from] != '"')
        {
            return null;
        }

        var end = EndOfString(text, from);
        return NextIs(text, end + 1, ':') ? text[(from + 1)..end] : null;
    }
}
