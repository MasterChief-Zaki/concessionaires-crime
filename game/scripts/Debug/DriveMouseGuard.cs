using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay: keeps the real mouse out of a debug run. Only <see cref="ScreenshotRunner"/> creates it, and
/// only when the game was started for a capture or a drive (<c>--shot=</c>, <c>--test-drive</c>, <c>--demo=</c>); a
/// normal launch never has one, so the player's mouse is untouched.
/// <para>
/// A windowed drive shares the desktop with whoever is at the PC. Their cursor crossing the window would otherwise hover
/// a painted button (which takes keyboard focus on hover) or, while the mouse is captured, turn the investigator's view.
/// Two layers keep it out:
/// <list type="bullet">
/// <item>Every mouse motion and button event is dropped in <c>_Input</c>, before the GUI and unhandled input see it,
/// unless a drive made it and said so with <see cref="Mark{T}"/>. This keeps it from looking, clicking and pressing.</item>
/// <item>The viewport works out which control is under the pointer (and sends <c>mouse_entered</c>) before any
/// <c>_Input</c> runs, so dropping cannot stop a hover. An invisible shield over the whole window, on the topmost
/// canvas layer, is the only control the pointer can ever be over; the game's buttons never hear of it. It passes
/// events on rather than taking them, so a drive's own marked motion still reaches the look controls; it cannot hover
/// a button either, so drives move focus with keys.</item>
/// </list>
/// </para>
/// <para>
/// The mark is the event's <see cref="InputEvent.Device"/>, set to <see cref="SyntheticDevice"/>: it survives
/// <see cref="Input.ParseInputEvent"/> and the copy the viewport makes to bring a mouse event into its own coordinates
/// (the instance does not), and no real device reports it.
/// </para>
/// </summary>
public sealed partial class DriveMouseGuard : Node
{
    /// <summary>The device id that marks a drive's own mouse event; real mice report 0 (or -1 when emulated from touch).</summary>
    public const int SyntheticDevice = 0x0D21FE;

    /// <summary>Above the scene fader (100) and the perf overlay (120), the highest a canvas layer goes.</summary>
    private const int ShieldLayer = 128;

    /// <summary>Real mouse events dropped so far.</summary>
    public static int Dropped { get; private set; }

    /// <summary>Marks a drive's own mouse event so that the guard lets it through, and returns it.</summary>
    public static T Mark<T>(T @event)
        where T : InputEventMouse
    {
        @event.Device = SyntheticDevice;
        return @event;
    }

    /// <summary>True for a mouse event a drive did not make.</summary>
    public static bool IsReal(InputEvent @event) => @event is InputEventMouse && @event.Device != SyntheticDevice;

    public override void _Ready()
    {
        Name = "DriveMouseGuard";
        ProcessMode = ProcessModeEnum.Always;

        // Real and marked motion arrive as separate events instead of being merged into one.
        Input.UseAccumulatedInput = false;

        // _Input runs from the last node in the tree to the first, so the guard stays the root's last child to come first.
        GetParent().ChildEnteredTree += OnSiblingAdded;
        KeepLast();

        var shield = new Control { Name = "MouseShield", MouseFilter = Control.MouseFilterEnum.Pass, FocusMode = Control.FocusModeEnum.None };
        shield.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var layer = new CanvasLayer { Name = "MouseShieldLayer", Layer = ShieldLayer };
        layer.AddChild(shield);
        AddChild(layer);
        GD.Print("[drive] the real mouse is kept out of this run");
    }

    public override void _ExitTree()
    {
        GetParent().ChildEnteredTree -= OnSiblingAdded;
    }

    public override void _Input(InputEvent @event)
    {
        if (IsReal(@event))
        {
            Dropped++;
            GetViewport().SetInputAsHandled();
        }
    }

    private void OnSiblingAdded(Node node)
    {
        if (node != this)
        {
            Callable.From(KeepLast).CallDeferred();
        }
    }

    private void KeepLast()
    {
        if (IsInsideTree() && GetParent() is { } parent && GetIndex() != parent.GetChildCount() - 1)
        {
            parent.MoveChild(this, -1);
        }
    }
}
