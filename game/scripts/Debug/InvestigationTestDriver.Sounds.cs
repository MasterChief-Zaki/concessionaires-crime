using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>The drives of The Slow Record and its neighbours (see <see cref="MachinesDrive"/>).</summary>
public partial class InvestigationTestDriver
{
    /// <summary>Returns the view in use at the end: the paper is put down once and taken up again.</summary>
    private async Task<MachineView> PlayRecords(MachinePlay play, RecordsView view)
    {
        var tune = view.GetNode<AudioStreamPlayer>("Tune");
        Require(tune.Bus == AudioMix.MusicBus && !view.Sounds, "the tune is not on the music bus, or sounds by itself");
        await Click(Named<Control>("Listen"));
        Require(view.Sounds && tune.PitchScale == 1 && !play.HasRun, "the disc was not heard as it was recorded");
        await Click(Named<Control>("Listen"));
        Require(!view.Sounds && !AudioMix.Instance!.Music.Hushed, "a second press did not stop it");

        // By mouse the first mark, by keys the second, which lies under it; both wrong.
        await Click(Named<Control>("pitch_same"));
        await KeyPresses.Send(this, $"down,{Forward},enter");
        Require(play.PlaceOf(RecordsMechanic.Pitch) == RecordsMechanic.Same && play.PlaceOf(RecordsMechanic.Length) == "3" && play.CanWork,
            $"the keys did not mark the length ({play.PlaceOf(RecordsMechanic.Length)})");
        CheckMachine(view);
        await Shot("records_forecast");
        await Click(Named<Control>("Handle"));
        Require(view.Sounds && tune.PitchScale == 0.5f && AudioMix.Instance!.Music.Hushed, "the slow tune does not sound alone");
        await Finish(view, 9);
        Require(play.Shown[RecordsMechanic.Pitch] == RecordsMechanic.Lower && play.Shown[RecordsMechanic.Length] == "6", "the disc played wrongly");
        CheckMachine(view);
        await Shot("records_ran");

        if (!play.Hand.Easier)
        {
            // The pad goes from the marks to the other speed and plays again; the handle stops it on the way.
            await Click(Named<Control>("pitch_lower"));
            Require(view.Progress == 0 && !view.Sounds, "a new mark did not bring the disc back");
            await Pad(Behind, JoyButton.A);
            Require(play.PlaceOf(RecordsMechanic.Speed) == "75" && play.Shown[RecordsMechanic.Length] == "4", $"the pad did not change the speed ({play.PlaceOf(RecordsMechanic.Speed)})");
            await Pad(JoyButton.DpadDown, JoyButton.DpadDown, JoyButton.A);
            Require(view.Sounds && tune.PitchScale == 0.75f, "the pad did not play the disc");
            if (!UiTheme.ReducedMotion)
            {
                await Pad(JoyButton.A);
                Require(view.Progress == 0 && !view.Sounds, "the handle did not stop the disc");
                await Pad(JoyButton.A);
            }

            await Finish(view, 9);
            CheckMachine(view);
        }

        // Putting the paper down in the middle of the tune stops it.
        await Click(Named<Control>("Listen"));
        Require(view.Sounds, "the disc does not sound again");
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, "Esc did not put the paper down");
        Require((!IsInstanceValid(view) || !view.Sounds) && !AudioMix.Instance!.Music.Hushed, "the tune goes on after the board is closed");
        await Stand(_scene.Props[MachineSlot], "the prop of the machine");
        await KeyPresses.Send(this, "e");
        await WaitFor(() => _scene.PuzzlePanel.OpenSlot == MachineSlot, 12, "the paper did not come up again");
        await Seconds(0.8);
        view = _scene.PuzzlePanel.FindChildren("*", owned: false).OfType<RecordsView>().Last(v => !v.IsQueuedForDeletion());
        if (!view.IsVisibleInTree())
        {
            await KeyPresses.Send(this, "padx");
        }

        Require(view.IsVisibleInTree() && !view.Sounds && play.HasRun, $"the machine did not come back quiet (visible {view.IsVisibleInTree()}, sounds {view.Sounds}, run {play.HasRun})");
        return view;
    }

    private string Forward => _locale == "ar_EG" ? "left" : "right";

    private JoyButton Behind => _locale == "ar_EG" ? JoyButton.DpadRight : JoyButton.DpadLeft;
}
