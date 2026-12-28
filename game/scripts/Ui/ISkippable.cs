namespace Concessionaire.Game.Ui;

/// <summary>
/// A node whose scene can be left by holding the skip key, as the prologue can. It adds itself to the group
/// <see cref="Group"/>, and <see cref="SkipLine"/> does the rest: it names the key, paints the hold and calls
/// <see cref="Skip"/> once. The key counts only while the scene is on the screen, unpaused and with nothing in focus.
/// </summary>
public interface ISkippable
{
    /// <summary>The node group the line looks in.</summary>
    public const string Group = "skippable";

    /// <summary>Whether there is something to skip now.</summary>
    bool CanSkip { get; }

    /// <summary>Whether the key is named from the start, for a few seconds; otherwise only after a press.</summary>
    bool NamedFromStart { get; }

    /// <summary>The translation key of the words beside the key.</summary>
    string HintKey { get; }

    /// <summary>The key was held to the end.</summary>
    void Skip();
}
