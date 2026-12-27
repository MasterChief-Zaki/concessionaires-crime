using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// Which scenes this computer has already shown. The first time, the graphics driver prepares a scene's shaders, which
/// can take most of a minute; the loading card then says that later loads are shorter.
/// </summary>
public static class FirstLoads
{
    public const string SeenPath = "user://loading.cfg";
    private const string Section = "shown";

    public static bool IsFirst(string path)
    {
        // The menu is on screen from the start, so it is never slow to come back to.
        return path != CaseWaitCard.MenuScene && !Read().HasSectionKey(Section, Key(path));
    }

    public static void MarkShown(string path)
    {
        if (!IsFirst(path))
        {
            return;
        }

        var seen = Read();
        seen.SetValue(Section, Key(path), true);
        seen.Save(SeenPath);
    }

    private static string Key(string path) => path.GetFile().GetBaseName();

    private static ConfigFile Read()
    {
        var seen = new ConfigFile();
        if (FileAccess.FileExists(SeenPath))
        {
            seen.Load(SeenPath);
        }

        return seen;
    }
}
