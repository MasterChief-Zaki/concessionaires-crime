using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Audio;

/// <summary>How a room sounds. Levels are against the hall, which the rain and the room tone were set for.</summary>
/// <param name="RainDb">The rain outside, as it comes through this room's walls.</param>
/// <param name="GlassDb">The rain on the windows.</param>
/// <param name="ToneDb">The room's own low tone.</param>
/// <param name="TonePitch">The tone's pitch: a small room hums higher.</param>
/// <param name="Reverb">How much the room answers a footstep or a thing put down, 0 to 1.</param>
/// <param name="Size">How long it answers, 0 to 1.</param>
/// <param name="ClockDb">A clock ticking in the room, or null for none.</param>
public sealed record RoomSound(float RainDb, float GlassDb, float ToneDb, float TonePitch, float Reverb, float Size, float? ClockDb = null);

/// <summary>The rooms of the house by id (the name of the room's scene).</summary>
public static class RoomSounds
{
    public const string Hall = "grand_hall";
    public const string Library = "library";
    public const string Office = "office";
    public const string Landing = "upper_landing";

    /// <summary>A room with no sound of its own yet: a plain furnished room.</summary>
    public static readonly RoomSound Plain = new(-3f, -1f, 0f, 1.06f, 0.07f, 0.4f);

    /// <summary>The hall during the reception: the talk and the oud cover the rain, and the guests take the ring off the marble.</summary>
    public static readonly RoomSound Reception = new(-5f, -4f, -2f, 1f, 0.11f, 0.7f);

    private static readonly Dictionary<string, RoomSound> ById = new(StringComparer.Ordinal)
    {
        // Two storeys of marble under a tall window: the storm is close, and every step comes back.
        [Hall] = new RoomSound(0f, 0f, 0f, 1f, 0.16f, 0.78f),

        // Books and carpet soak everything up; what is left is the clock on the chimneypiece.
        [Library] = new RoomSound(-4f, 0f, 1f, 1.12f, 0.04f, 0.32f, -12f),

        // Small and closed in: the rain stays outside, and the room's own hum comes up.
        [Office] = new RoomSound(-6.5f, -3f, 3f, 0.88f, 0.05f, 0.25f, -11f),

        // Open to the hall below at one end.
        [Landing] = new RoomSound(-2f, 0f, 0.5f, 1.04f, 0.1f, 0.6f),
    };

    public static RoomSound For(string? roomId) =>
        roomId is not null && ById.TryGetValue(roomId, out var sound) ? sound : Plain;
}
