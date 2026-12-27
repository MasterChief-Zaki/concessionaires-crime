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
    public const string Kitchen = "kitchen";
    public const string Pantry = "pantry";
    public const string Servery = "servery";
    public const string ServiceCorridor = "service_corridor";
    public const string BackStair = "back_stair";
    public const string UpperEast = "upper_east";
    public const string MusicRoom = "salon";
    public const string Archive = "archive";
    public const string Games = "games";
    public const string Workshop = "workshop";
    public const string WinterGarden = "winter_garden";
    public const string MapRoom = "map_room";

    /// <summary>Not a room: the street and the garden.</summary>
    public const string Outdoors = "outdoors";

    /// <summary>The tone of a room that has a steady sound of its own: well under anything heard.</summary>
    private const float NoToneDb = -24f;

    /// <summary>A room with no sound of its own yet: a plain furnished room.</summary>
    public static readonly RoomSound Plain = new(-3f, -1f, 0f, 1.06f, 0.07f, 0.4f);

    /// <summary>The hall during the reception: the talk and the oud cover the rain, and the guests take the ring off the marble.</summary>
    public static readonly RoomSound Reception = new(-5f, -4f, -2f, 1f, 0.11f, 0.7f);

    /// <summary>Out in the rain: nothing between it and the ear, and nothing to give a step back but the house's front.</summary>
    public static readonly RoomSound OutOfDoors = new(0f, 0f, NoToneDb, 1f, 0.02f, 0.3f);

    private static readonly Dictionary<string, RoomSound> ById = new(StringComparer.Ordinal)
    {
        [Outdoors] = OutOfDoors,

        // Two storeys of marble under a tall window: the storm is close, and every step comes back.
        [Hall] = new RoomSound(0f, 0f, 0f, 1f, 0.16f, 0.78f),

        // Books and carpet soak everything up; what is left is the clock on the chimneypiece and the low fire under it.
        [Library] = new RoomSound(-4f, 0f, 1f, 1.12f, 0.04f, 0.32f, -12f),

        // Small and closed in: the rain stays outside, and the room's own hum comes up.
        [Office] = new RoomSound(-6.5f, -3f, 3f, 0.88f, 0.05f, 0.25f, -11f),

        // Open to the hall below at one end.
        [Landing] = new RoomSound(-2f, 0f, 0.5f, 1.04f, 0.1f, 0.6f),

        // Tile and wet flags: hard, but broken up by the range, the table and the dressers. The range is its tone.
        [Kitchen] = new RoomSound(-3f, -1f, NoToneDb, 1f, 0.12f, 0.45f),

        // Close, cold and full of jars, with one small window high up: little is left but the ice melting.
        [Pantry] = new RoomSound(-6f, -2f, 1f, 0.94f, 0.07f, 0.28f),

        // Narrow, with terrazzo underfoot and the rain along the windows over the counter.
        [Servery] = new RoomSound(-3f, -1f, 0f, 1.08f, 0.1f, 0.42f),

        // Long, bare and without a window: the rain is far off, and a step runs ahead down the flags.
        [ServiceCorridor] = new RoomSound(-6f, -3f, 1.5f, 0.92f, 0.14f, 0.58f),

        // A stone shaft two floors high, hollow and nearly still. Its windows are slits, but the last flight ends beside one.
        [BackStair] = new RoomSound(-5f, -5f, 2.5f, 0.8f, 0.15f, 0.74f),

        // Damask, boards and a long runner, dry after the stair.
        [UpperEast] = new RoomSound(-3f, 0f, 0f, 1.1f, 0.06f, 0.42f),

        // Tall and shut in, its few lights high up: curtains, cushions and a carpet keep a note clear without killing it.
        [MusicRoom] = new RoomSound(-6f, -2f, 0.5f, 0.98f, 0.09f, 0.5f),

        // Paper to the ceiling behind shut shutters: the closest room in the house.
        [Archive] = new RoomSound(-6.5f, -5f, 2f, 0.98f, 0.045f, 0.24f),

        // Boards and panelling under a wide street window: the rain is near, and a step knocks.
        [Games] = new RoomSound(-2f, 1f, 0f, 1.08f, 0.08f, 0.38f),

        // Flags, tile and iron under one small window: hard and close, with the yard's rain beside it.
        [Workshop] = new RoomSound(-3f, 0f, 0.5f, 0.98f, 0.09f, 0.34f),

        // Four openings on the garden: the rain is all round it, and the leaves take the edge off everything else.
        [WinterGarden] = new RoomSound(0f, 2f, 0f, 1.06f, 0.07f, 0.4f),

        // Rolled paper, a runner and one shuttered window: a small dry study.
        [MapRoom] = new RoomSound(-4.5f, -3f, 1f, 1.02f, 0.05f, 0.28f),
    };

    public static RoomSound For(string? roomId) =>
        roomId is not null && ById.TryGetValue(roomId, out var sound) ? sound : Plain;
}
