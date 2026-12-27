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

    private async Task PlayDrum(MachinePlay play, MachineView view)
    {
        // The pattern's pins: the first by mouse, the second by keys, the others with the pad, which then goes on to the last flag's marks.
        var pattern = DrumMechanic.Pattern(play.Hand);
        var pins = Enumerable.Range(1, pattern.Count).Where(s => pattern[s - 1] != (s > 1 && pattern[s - 2])).ToList();
        await Click(Named<Control>("Hole_" + DrumMechanic.Hole(pins[0])));
        await KeyPresses.Send(this, string.Join(',', Enumerable.Repeat(Forward, pins[1] - pins[0]).Append("enter")));
        await Pad([.. pins.Skip(2).Zip(pins.Skip(1)).SelectMany(p => Enumerable.Repeat(Ahead, p.First - p.Second).Append(JoyButton.A)), Ahead, JoyButton.A]);
        Require(DrumMechanic.Pins(play.Hand, DrumMechanic.Own, play.Arrangement).SequenceEqual(pins), $"the pins are not where they were put ({play.Arrangement.Signature})");
        Require(play.PlaceOf(DrumMechanic.Own) == DrumMechanic.Again && play.CanWork == play.Hand.Easier, "the pad did not mark the last flag");
        if (!play.Hand.Easier)
        {
            await Click(Named<Control>("first_again"));
            await Click(Named<Control>("second_again"));
        }

        CheckMachine(view);
        await Shot("drum_forecast");
        await Click(Named<Control>("Handle"));
        await Finish(view, 9);
        Require(play.Shown[DrumMechanic.Own] == DrumMechanic.Over && (play.Hand.Easier || play.Shown[DrumMechanic.Second] == DrumMechanic.Again), "the drum turned wrongly");
        CheckMachine(view);
        await Shot("drum_ran");

        // A new mark turns the drum back; from it the keys go down to the crank.
        await Click(Named<Control>("own_over"));
        Require(view.Progress == 0, "a new mark did not turn the drum back");
        await KeyPresses.Send(this, "down,enter");
        await Finish(view, 9);
        CheckMachine(view);
    }

    private async Task PlayStar(MachinePlay play, MachineView view)
    {
        var (place, wrong) = play.Hand.Easier ? ("60", "90") : ("45", "60");
        await Click(Named<Control>("place_" + place));
        await KeyPresses.Send(this, $"down,{Forward},enter");
        Require(play.PlaceOf(StarMechanic.Place) == place && play.PlaceOf(StarMechanic.Height) == wrong, $"the keys did not tilt the sight ({play.Arrangement.Signature})");
        CheckMachine(view);
        await Shot("star_forecast");
        await Pad(JoyButton.DpadDown, JoyButton.A);
        await Finish(view, 6);
        Require(play.Shown[StarMechanic.Height] == place, "the star stands wrongly");
        CheckMachine(view);
        await Shot("star_ran");

        await Click(Named<Control>("place_0"));
        Require(view.Progress == 0, "a new place did not bring the traveller back");
        await Click(Named<Control>("Handle"));
        await Finish(view, 6);
        Require(play.Shown[StarMechanic.Height] == "0", "the star does not touch the horizon at the equator");
        CheckMachine(view);
    }

    private string Forward => _locale == "ar_EG" ? "left" : "right";

    private JoyButton Behind => _locale == "ar_EG" ? JoyButton.DpadRight : JoyButton.DpadLeft;
}
