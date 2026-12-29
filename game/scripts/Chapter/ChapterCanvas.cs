using Godot;

namespace Concessionaire.Game.Chapter;

/// <summary>
/// The picture of one double page: ink on nothing, which <c>book_paper.gdshader</c> lays into the paper. It is measured in
/// the pixels of a 1080 line screen, as every card is, and drawn finer. Seen from straight above it stands on the
/// screen in its own size.
/// </summary>
public partial class ChapterCanvas : SubViewport
{
    public const int PageWidth = 820;
    public const int PageHeight = 940;

    /// <summary>How many of its pixels make a metre of paper.</summary>
    public const float PixelsPerMetre = PageHeight / BookShape.PageHeight;

    public ChapterCanvas(string name, float detail)
    {
        Name = name;
        Disable3D = true;
        TransparentBg = true;
        Size2DOverride = new Vector2I(PageWidth * 2, PageHeight);
        Size2DOverrideStretch = true;
        Size = new Vector2I(Mathf.RoundToInt(PageWidth * 2 * detail), Mathf.RoundToInt(PageHeight * detail));
        RenderTargetUpdateMode = UpdateMode.Disabled;
        Sheet = new Control { Name = "Sheet", Size = new Vector2(PageWidth * 2, PageHeight), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(Sheet);
    }

    public ChapterCanvas()
        : this("Canvas", 1)
    {
    }

    /// <summary>What everything on the double page hangs on.</summary>
    public Control Sheet { get; }

    /// <summary>How much finer than the screen's own pixels a page is drawn, for a window of this height.</summary>
    public static float DetailFor(int windowHeight) => Mathf.Clamp(windowHeight / 1080f * 1.5f, 1.5f, 2.5f);

    /// <summary>Draws it in every frame, while something on it moves; otherwise once more, and then it stays as it is.</summary>
    public void KeepDrawing(bool on) => RenderTargetUpdateMode = on ? UpdateMode.Always : UpdateMode.Once;
}
