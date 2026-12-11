using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// Card stock laid on the scene, as the menu's panels are: buff stock with die-cut corners (the
/// theme's <c>CardPanel</c>) over a <see cref="CardShadow"/>. Holds a column, <see cref="Body"/>.
/// Unlike <see cref="MenuPanel"/> it does not fit itself to its content, so a container or its
/// own size places it.
/// </summary>
public partial class PaperCard : PanelContainer
{
    private CardShadow _shadow = null!;

    public VBoxContainer Body { get; private set; } = null!;

    public override void _Ready()
    {
        ThemeTypeVariation = "CardPanel";
        MouseFilter = MouseFilterEnum.Stop;
        _shadow = new CardShadow { ShowBehindParent = true };
        AddChild(_shadow);
        Body = new VBoxContainer { Name = "Body", MouseFilter = MouseFilterEnum.Ignore };
        Body.AddThemeConstantOverride("separation", 0);
        AddChild(Body);
        Resized += () => _shadow.Resize(Size);
    }
}
