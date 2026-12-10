using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The menu's music (DarkOud, looping, on the Master bus). The menu and the topic screen are
/// separate scenes; the track picks up where the last menu scene left it rather than starting
/// over, so moving between them does not restart the music.
/// </summary>
public partial class MenuMusic : AudioStreamPlayer
{
    private static float _resumeAt;

    public override void _Ready() => Play(_resumeAt);

    public override void _ExitTree() => _resumeAt = Playing ? GetPlaybackPosition() : 0f;
}
