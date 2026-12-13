using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Investigation;

/// <summary>What the player does to an examined object to turn up a detail.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<InspectionAction>))]
public enum InspectionAction
{
    /// <summary>Turn the object in the hand until the detail faces the eye.</summary>
    Rotate,

    /// <summary>Move a lamp round the object until its light rakes across the detail (an emboss, a watermark).</summary>
    Light,

    /// <summary>Tilt a hand mirror until reversed writing reads.</summary>
    Mirror,

    /// <summary>Open a folded paper until what is inside shows.</summary>
    Unfold,

    /// <summary>Slide a second item over the object until the two line up.</summary>
    Compare,
}

/// <summary>
/// One detail to turn up on an examined object. Which fields count depends on <see cref="Action"/>:
/// <list type="bullet">
/// <item><see cref="InspectionAction.Rotate"/>: <see cref="Facing"/>, the direction in the model's own space that must
/// face the eye.</item>
/// <item><see cref="InspectionAction.Light"/>: <see cref="LightFrom"/>, the direction in the model's own space the
/// light must come from.</item>
/// <item><see cref="InspectionAction.Mirror"/>: <see cref="Angle"/>, the mirror's tilt in degrees (0 to 90) at which
/// the writing reads.</item>
/// <item><see cref="InspectionAction.Unfold"/>: <see cref="Progress"/>, how far open (0 to 1) the paper must be.</item>
/// <item><see cref="InspectionAction.Compare"/>: <see cref="Offset"/>, where the second item (<see cref="With"/>, a
/// model) lines up, from -1 to 1 on each axis.</item>
/// </list>
/// <see cref="Tolerance"/> is in degrees for the first three and in their own units for the last two; null takes the
/// action's default (<see cref="InspectionRules"/>). It is found once held within tolerance for <see cref="Hold"/>
/// seconds. <see cref="LineKey"/> is the line shown when it is found, in every language. <see cref="At"/> is where it
/// is on the model (its own space), for the highlight; <see cref="Node"/> names a node of the model that shows it, faded
/// in as the player nears it; <see cref="Attach"/> is an extra scene set on the model to show it.
/// </summary>
public sealed record InspectionDetail(string Id, InspectionAction Action, string LineKey)
{
    public Vector3? Facing { get; init; }

    public Vector3? LightFrom { get; init; }

    public float? Angle { get; init; }

    public float? Progress { get; init; }

    public Vector2? Offset { get; init; }

    public Vector2? Start { get; init; }

    public string? With { get; init; }

    public float? Tolerance { get; init; }

    public float Hold { get; init; } = InspectionRules.DefaultHold;

    public Vector3 At { get; init; }

    public string? Node { get; init; }

    public string? Attach { get; init; }

    public Vector3 AttachRotation { get; init; }

    /// <summary>Whether the detail is a story detail still waiting for the user's approval.</summary>
    public bool Provisional { get; init; }
}

/// <summary>
/// An object in the house the player can pick up and examine for scene evidence: its model, the marker it lies on, how
/// it lies (<see cref="Rest"/>, degrees about X, Y and Z against the marker) and the details to find on it, in order.
/// Once every detail is found, its <see cref="Evidence"/> (a scene evidence id of the template) is found.
/// </summary>
public sealed record Inspectable(string Id, string Evidence, string Model, string Marker, string NameKey, IReadOnlyList<InspectionDetail> Details)
{
    public Vector3 Rest { get; init; }

    /// <summary>The model's scale in the house (1 for its own size).</summary>
    public float Scale { get; init; } = 1f;

    /// <summary>The id the progress keeps for one of its details: <c>object.detail</c>.</summary>
    public string DetailId(InspectionDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        return $"{Id}.{detail.Id}";
    }
}

/// <summary>
/// The examinable objects, read from <c>content/investigation/inspectables.json</c>:
/// <c>{"inspectables": [{"id", "evidence", "model", "marker", "nameKey", "rest"?, "scale"?, "details": [{"id", "action",
/// "lineKey", ...}]}]}</c>. Vectors are arrays of numbers. An object is placed only in runs whose scene evidence holds
/// its <c>evidence</c>, so an object that differs by killer is a scene piece with <c>killers</c> and an entry here.
/// </summary>
public static class InspectableContent
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <exception cref="FormatException">The JSON is not the shape above.</exception>
    public static IReadOnlyList<Inspectable> Parse(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        FileDto? file;
        try
        {
            file = JsonSerializer.Deserialize<FileDto>(json, Options);
        }
        catch (JsonException exception)
        {
            throw new FormatException($"The inspectables are not valid: {exception.Message}", exception);
        }

        if (file?.Inspectables is null)
        {
            throw new FormatException("The inspectables have no \"inspectables\" list.");
        }

        return file.Inspectables.Select((o, i) => o?.ToRecord($"inspectables[{i}]") ?? throw new FormatException($"inspectables[{i}] is null."))
            .ToList().AsReadOnly();
    }

    /// <summary>
    /// Every problem with the objects against <paramref name="template"/>: ids, the scene evidence each reveals (one
    /// object each), each action's own fields, and, with <paramref name="hasLine"/>, that each line and name exists.
    /// </summary>
    public static IReadOnlyList<string> Validate(IReadOnlyList<Inspectable> objects, CaseTemplate template, Func<string, bool>? hasLine = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(template);
        var problems = new List<string>();
        var scene = (template.SceneEvidence ?? []).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var evidence = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in objects)
        {
            var where = $"inspectable '{o.Id}'";
            if (!IsName(o.Id))
            {
                problems.Add($"{where}: an id needs letters, digits, '_' or '-', and no dot.");
            }
            else if (!ids.Add(o.Id))
            {
                problems.Add($"{where} is listed twice.");
            }

            if (!scene.Contains(o.Evidence))
            {
                problems.Add($"{where}: '{o.Evidence}' is not scene evidence of the template.");
            }
            else if (!evidence.Add(o.Evidence))
            {
                problems.Add($"{where}: another object already reveals '{o.Evidence}'.");
            }

            if (!o.Model.StartsWith("res://", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(o.Marker))
            {
                problems.Add($"{where}: it needs a res:// model and a marker.");
            }

            if (o.Scale <= 0)
            {
                problems.Add($"{where}: its scale must be above zero.");
            }

            if (o.Details.Count == 0)
            {
                problems.Add($"{where} has no detail to find.");
            }

            if (hasLine is not null && !hasLine(o.NameKey))
            {
                problems.Add($"{where}: its name '{o.NameKey}' has no text.");
            }

            var details = new HashSet<string>(StringComparer.Ordinal);
            foreach (var d in o.Details)
            {
                problems.AddRange(CheckDetail(d, $"{where}, detail '{d.Id}'", details, hasLine));
            }
        }

        return problems.AsReadOnly();
    }

    private static IEnumerable<string> CheckDetail(InspectionDetail d, string where, HashSet<string> seen, Func<string, bool>? hasLine)
    {
        if (!IsName(d.Id))
        {
            yield return $"{where}: an id needs letters, digits, '_' or '-', and no dot.";
        }
        else if (!seen.Add(d.Id))
        {
            yield return $"{where} is listed twice.";
        }

        var missing = d.Action switch
        {
            InspectionAction.Rotate when d.Facing is not { } f || f.LengthSquared() < 1e-6f => "facing",
            InspectionAction.Light when d.LightFrom is not { } l || l.LengthSquared() < 1e-6f => "lightFrom",
            InspectionAction.Mirror when d.Angle is not (>= 0 and <= 90) => "angle (0 to 90)",
            InspectionAction.Unfold when d.Progress is { } p && p is < 0 or > 1 => "progress (0 to 1)",
            InspectionAction.Compare when string.IsNullOrWhiteSpace(d.With) || !d.With.StartsWith("res://", StringComparison.Ordinal) => "with (a res:// model)",
            _ => null,
        };
        if (missing is not null)
        {
            yield return $"{where}: a {d.Action.ToString().ToLowerInvariant()} detail needs {missing}.";
        }

        if (d.Offset is { } o && (MathF.Abs(o.X) > 1 || MathF.Abs(o.Y) > 1))
        {
            yield return $"{where}: its offset must lie within -1 to 1.";
        }

        if (d.Tolerance is <= 0 || d.Hold < 0)
        {
            yield return $"{where}: its tolerance must be above zero and its hold not below zero.";
        }

        if (d.Attach is { } attach && !attach.StartsWith("res://", StringComparison.Ordinal))
        {
            yield return $"{where}: what it attaches must be a res:// scene.";
        }

        if (string.IsNullOrWhiteSpace(d.LineKey) || (hasLine is not null && !hasLine(d.LineKey)))
        {
            yield return $"{where}: its line '{d.LineKey}' has no text.";
        }
    }

    private static bool IsName(string? id) =>
        !string.IsNullOrWhiteSpace(id) && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private static Vector3? V3(float[]? v, string path) => v switch
    {
        null => null,
        [var x, var y, var z] => new Vector3(x, y, z),
        _ => throw new FormatException($"{path} needs three numbers."),
    };

    private static Vector2? V2(float[]? v, string path) => v switch
    {
        null => null,
        [var x, var y] => new Vector2(x, y),
        _ => throw new FormatException($"{path} needs two numbers."),
    };

    private static string Required(string? value, string path) =>
        string.IsNullOrWhiteSpace(value) ? throw new FormatException($"{path} is missing.") : value;

    private sealed class FileDto
    {
        public List<ObjectDto?>? Inspectables { get; set; }
    }

    private sealed class ObjectDto
    {
        public string? Id { get; set; }

        public string? Evidence { get; set; }

        public string? Model { get; set; }

        public string? Marker { get; set; }

        public string? NameKey { get; set; }

        public float[]? Rest { get; set; }

        public float? Scale { get; set; }

        public List<DetailDto?>? Details { get; set; }

        public Inspectable ToRecord(string path) => new(
            Required(Id, $"{path}.id"),
            Required(Evidence, $"{path}.evidence"),
            Required(Model, $"{path}.model"),
            Required(Marker, $"{path}.marker"),
            Required(NameKey, $"{path}.nameKey"),
            (Details ?? throw new FormatException($"{path}.details is missing."))
                .Select((d, i) => d?.ToRecord($"{path}.details[{i}]") ?? throw new FormatException($"{path}.details[{i}] is null."))
                .ToList().AsReadOnly())
        {
            Rest = V3(Rest, $"{path}.rest") ?? Vector3.Zero,
            Scale = Scale ?? 1f,
        };
    }

    private sealed class DetailDto
    {
        public string? Id { get; set; }

        public InspectionAction? Action { get; set; }

        public string? LineKey { get; set; }

        public float[]? Facing { get; set; }

        public float[]? LightFrom { get; set; }

        public float? Angle { get; set; }

        public float? Progress { get; set; }

        public float[]? Offset { get; set; }

        public float[]? Start { get; set; }

        public string? With { get; set; }

        public float? Tolerance { get; set; }

        public float? Hold { get; set; }

        public float[]? At { get; set; }

        public string? Node { get; set; }

        public string? Attach { get; set; }

        public float[]? AttachRotation { get; set; }

        public bool? Provisional { get; set; }

        public InspectionDetail ToRecord(string path) => new(
            Required(Id, $"{path}.id"),
            Action ?? throw new FormatException($"{path}.action is missing."),
            Required(LineKey, $"{path}.lineKey"))
        {
            Facing = V3(Facing, $"{path}.facing"),
            LightFrom = V3(LightFrom, $"{path}.lightFrom"),
            Angle = Angle,
            Progress = Progress,
            Offset = V2(Offset, $"{path}.offset"),
            Start = V2(Start, $"{path}.start"),
            With = With,
            Tolerance = Tolerance,
            Hold = Hold ?? InspectionRules.DefaultHold,
            At = V3(At, $"{path}.at") ?? Vector3.Zero,
            Node = Node,
            Attach = Attach,
            AttachRotation = V3(AttachRotation, $"{path}.attachRotation") ?? Vector3.Zero,
            Provisional = Provisional ?? false,
        };
    }
}
