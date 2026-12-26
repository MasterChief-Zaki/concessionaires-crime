using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// One of the late wife's crystal coupes that was drunk from on the night (<see cref="Glassware"/>), for the levels to
/// place: standing, or lying on its side with its bowl towards +X, where a hand let it go. Its origin is on what it stands on.
/// </summary>
public partial class UsedCoupe : Node3D
{
    /// <summary>On its side, with a little wine left in the hollow of the bowl.</summary>
    [Export]
    public bool Lying { get; set; }

    /// <summary>Standing, with a last mouthful in it.</summary>
    [Export]
    public bool Mouthful { get; set; }

    public override void _Ready()
    {
        var ware = new Glassware();
        AddChild(Lying ? ware.LyingCoupe("Coupe") : ware.Coupe("Coupe", Mouthful));
    }
}
