using System.Linq;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// What the player's own keyboard types for keys the game reads by their place. The walking keys sit where a British
/// keyboard has WASD; a French one types ZQSD there, and the hints must say so.
/// </summary>
public static class KeyLetters
{
    /// <summary>The letters on <paramref name="places"/> (named by a British keyboard), in the layout in use now, in capitals.</summary>
    public static string At(params Key[] places) => string.Concat(places.Select(Letter));

    private static char Letter(Key place)
    {
        // Run headless, there is no keyboard to ask, and asking prints an engine error every time.
        if (DisplayServer.GetName() == "headless")
        {
            return (char)place;
        }

        // A key's code is its character. Arabic and Russian layouts answer with the Latin letter on the same key; one
        // with nothing printable to give leaves the British letter to go by.
        var typed = DisplayServer.KeyboardGetKeycodeFromPhysical(place);
        return (char)(typed is > Key.Space and < Key.Asciitilde ? typed : place);
    }
}
