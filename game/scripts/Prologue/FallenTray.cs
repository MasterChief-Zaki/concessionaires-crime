using Concessionaire.Core.Prologue;
using Godot;
using NQuaternion = System.Numerics.Quaternion;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// What Nadia dropped, as it lies at the office door: the silver tray and her two flutes, broken, in a little spilt
/// champagne. The card that ends the prologue shows it and the investigator walks past it, so both use this one
/// arrangement. Its origin is the middle of the doorway on the floor, looking out of the office along +Z; the spot
/// just inside the threshold where Madame Nawal's earring lies is left clear.
/// </summary>
public partial class FallenTray : Node3D
{
    public const string TrayScene = "res://art/props/serving_tray/serving_tray.tscn";

    /// <summary>Where the earring lies, from the middle of the doorway.</summary>
    public static readonly Vector3 Earring = new(-0.12f, 0, -0.18f);

    private const float KeepClear = 0.24f;
    private const float TrayRadius = 0.186f;
    private const int Seed = 11;

    /// <summary>The fall that ends in this arrangement.</summary>
    public static GlassFall Fall() => new(
        [
            new GlassDrop(new FallPose(new(0.05f, 1f, 0.75f), NQuaternion.Identity), new(0.02f, 0, 0.27f), 0),
            new GlassDrop(new FallPose(new(0.3f, 1f, 0.6f), NQuaternion.Identity), new(0.31f, 0, 0.09f), 0),
        ],
        // Clear of the door's casing, and short of the rug's fringe.
        new TrayDrop(new FallPose(new(0.3f, 1f, 0.7f), NQuaternion.Identity), new(0.38f, 0, 0.365f), 0, TrayRadius, 0.5f),
        Seed,
        [(new(Earring.X, 0, Earring.Z), KeepClear)]);

    public override void _Ready()
    {
        var tray = GD.Load<PackedScene>(TrayScene).Instantiate<Node3D>();
        Glassware.Clear(tray);
        AddChild(tray);
        var crash = new TrayCrash(new Glassware(), Fall(), tray, []);
        AddChild(crash);
        crash.ShowSettled();
    }
}
