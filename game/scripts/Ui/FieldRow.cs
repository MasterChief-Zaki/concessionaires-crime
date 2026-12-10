using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A labelled line to write on, on card stock: the prompt in the crimson section face, the
/// field ruled underneath. While the field has focus the prompt gets the crimson brush and
/// cream letters, as an options row does. Typing starts as soon as the field has focus.
/// </summary>
public partial class FieldRow : VBoxContainer
{
    private readonly string _promptKey;
    private readonly int _maxLength;
    private Label _prompt = null!;
    private BrushGround _brush = null!;
    private FocusInk _ink = null!;

    public FieldRow(string promptKey, int maxLength)
    {
        _promptKey = promptKey;
        _maxLength = maxLength;
        Name = promptKey.Replace('.', '_');
    }

    public FieldRow()
        : this(string.Empty, 0)
    {
    }

    public LineEdit Field { get; private set; } = null!;

    /// <summary>The text with surrounding spaces removed.</summary>
    public string Value => Field.Text.Trim();

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 10);
        MouseFilter = MouseFilterEnum.Ignore;

        _prompt = new Label
        {
            Text = _promptKey,
            ThemeTypeVariation = "SectionLabel",
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _brush = new BrushGround(BrushRole.OnCard, ninePatch: false) { Name = "Brush", ShowBehindParent = true };
        _prompt.AddChild(_brush);
        AddChild(_prompt);

        Field = new LineEdit
        {
            Name = "Field",
            ThemeTypeVariation = "CardField",
            MaxLength = _maxLength,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ContextMenuEnabled = false,
            EmojiMenuEnabled = false,
            CaretBlink = true,
            // The player may write in any script: the field follows what is typed, not the UI.
            TextDirection = TextDirection.Auto,
        };
        AddChild(Field);

        _ink = new FocusInk(
            this,
            () => UiTheme.Shared.GetColor("font_color", "SectionLabel"),
            () => UiTheme.Shared.GetColor("focus_ink", "PanelButton"),
            c => _prompt.AddThemeColorOverride("font_color", c));
        _ink.Refresh();
        Field.FocusEntered += () =>
        {
            _brush.Paint();
            _ink.Focus();
            UiSounds.Swish();
            // Focus from the keys or a pad starts editing too, so typing goes straight in.
            if (!Field.IsEditing())
            {
                Field.Edit();
            }
        };
        Field.FocusExited += () =>
        {
            _brush.Fade();
            _ink.Unfocus();
        };
        Field.MouseDefaultCursorShape = CursorShape.Ibeam;
        _prompt.Resized += LayoutBrush;
        UiTheme.Changed += OnUiThemeChanged;
    }

    public override void _ExitTree() => UiTheme.Changed -= OnUiThemeChanged;

    public override void _Notification(int what)
    {
        if (what == NotificationLayoutDirectionChanged && _brush is not null)
        {
            LayoutBrush();
        }
    }

    private void OnUiThemeChanged() => Callable.From(() =>
    {
        _ink.Refresh();
        LayoutBrush();
    }).CallDeferred();

    private void LayoutBrush()
    {
        // As a card button: 14 px of lead before the letters, 4 px above and below, and a
        // quarter again past the end so the dry tail falls clear of the text.
        var size = _prompt.Size;
        var rtl = IsLayoutRtl();
        var width = size.X * 1.25f + 14f + 20f;
        _brush.SetRtl(rtl);
        _brush.Position = new Vector2(rtl ? size.X + 14f - width : -14f, -4);
        _brush.Size = new Vector2(width, size.Y + 8);
    }
}
