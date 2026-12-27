using System;
using System.IO;
using System.Linq;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Xunit;

namespace Concessionaire.Core.Tests.Audio;

public class RoomAndHandlingSoundsTests
{
    private static readonly string[] Rooms =
    [
        RoomSounds.Hall, RoomSounds.Library, RoomSounds.Office, RoomSounds.Landing, RoomSounds.Kitchen, RoomSounds.Pantry,
        RoomSounds.Servery, RoomSounds.ServiceCorridor, RoomSounds.BackStair, RoomSounds.UpperEast,
        RoomSounds.MusicRoom,
        RoomSounds.Archive, RoomSounds.Games, RoomSounds.Workshop, RoomSounds.WinterGarden, RoomSounds.MapRoom,
    ];

    [Fact]
    public void TheRoomsOfTheHouseAreAllDifferentAndNamedAsTheirScenes()
    {
        Assert.Equal(Rooms.Length, Rooms.Select(RoomSounds.For).Distinct().Count());
        Assert.All(Rooms, id => Assert.True(File.Exists(Path.Combine(RepoPaths.Root, "game", "levels", "villa", "rooms", id + ".tscn")), $"No room scene '{id}'."));
        Assert.DoesNotContain(RoomSounds.Plain, Rooms.Select(RoomSounds.For));
    }

    [Theory]
    [InlineData("cellar")]
    [InlineData("")]
    [InlineData(null)]
    public void ARoomWithNoSoundOfItsOwnIsPlain(string? id) => Assert.Same(RoomSounds.Plain, RoomSounds.For(id));

    [Fact]
    public void TheMarbleHallRingsMostAndTheBooksLeast()
    {
        Assert.Equal(RoomSounds.Hall, Rooms.MaxBy(id => RoomSounds.For(id).Reverb));
        Assert.Equal(RoomSounds.Library, Rooms.MinBy(id => RoomSounds.For(id).Reverb));
    }

    [Fact]
    public void OnlyTheKitchenHasNoToneOfItsOwnForTheRangeIsItsTone()
    {
        Assert.True(RoomSounds.For(RoomSounds.Kitchen).ToneDb <= -20f);
        Assert.All(Rooms.Where(id => id != RoomSounds.Kitchen), id => Assert.InRange(RoomSounds.For(id).ToneDb, -3f, 3f));
    }

    [Fact]
    public void TheStoneStairIsTheMostHollowRoomAfterTheHall()
    {
        Assert.Equal(RoomSounds.BackStair, Rooms.Where(id => id != RoomSounds.Hall).MaxBy(id => RoomSounds.For(id).Size));
        Assert.Equal(RoomSounds.BackStair, Rooms.MinBy(id => RoomSounds.For(id).TonePitch));
    }

    [Theory]
    [InlineData("res://art/props/evidence/ev_blotter_sheet.glb", HandlingSound.Paper)]
    [InlineData("res://art/props/evidence/ev_cigarette_case.glb", HandlingSound.Metal)]
    [InlineData("res://art/characters/nawal/earring_single.tscn", HandlingSound.Metal)]
    [InlineData("res://art/props/evidence/ev_private_ledger.glb", HandlingSound.Book)]
    [InlineData("res://art/props/fumigation_register/fumigation_register.glb", HandlingSound.Book)]
    [InlineData("res://art/props/evidence/ev_velvet_thread.glb", HandlingSound.Cloth)]
    [InlineData(null, HandlingSound.Paper)]
    public void EvidenceSoundsLikeWhatItIsMadeOf(string? model, HandlingSound sound) =>
        Assert.Equal(sound, HandlingSounds.ForEvidence(model));

    [Fact]
    public void OnlyUnfoldingIsHeardAgain()
    {
        Assert.Equal(HandlingSound.Paper, HandlingSounds.ForDetail("ev_salver_note.glb", InspectionAction.Unfold));
        Assert.All(
            Enum.GetValues<InspectionAction>().Where(a => a != InspectionAction.Unfold),
            a => Assert.Null(HandlingSounds.ForDetail("ev_salver_note.glb", a)));
    }

    [Fact]
    public void EachPuzzlePropHasASoundOfItsOwn() =>
        Assert.Equal(4, Enum.GetValues<PuzzleType>().Select(HandlingSounds.ForPuzzle).Distinct().Count());

    [Fact]
    public void TheClockBeatsOnceASecondAndLoopsInSilence()
    {
        var clock = Synth.ClockTick();

        Assert.Equal(Synth.SampleRate * 2, clock.Length);
        Assert.Equal(0f, clock[0]);
        Assert.Equal(0f, clock[^1], 0.0001f);
        var first = clock.Take(Synth.SampleRate).Max(Math.Abs);
        var second = clock.Skip(Synth.SampleRate).Max(Math.Abs);
        Assert.InRange(first, 0.2f, 1f);
        Assert.True(second < first && second > 0.1f);
    }

    [Fact]
    public void TheLowFireIsQuietAndLoopsWithoutAJump()
    {
        var fire = Synth.LowFire(7, 6f);

        Assert.Equal(Synth.SampleRate * 6, fire.Length);
        Assert.InRange(Synth.Peak(fire), 0.05f, 0.6f);
        Assert.True(Synth.Rms(fire) < 0.03f, "the bed under the crackles is loud enough to cover speech");
        Assert.InRange(Math.Abs(fire[0] - fire[^1]), 0f, 0.03f);
    }
}
