using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A panel title painted on a crimson brush band, 64 px tall, the text 34 px in from the
/// band's start. Sits first in a card's content; the band bleeds 14 px past the card's top
/// and start edges (the card's content margin is 14, so 28 px past the content).
/// </summary>
public partial class PanelTitleBand : Control
{
    private const float BandHeight = 64f;
    private const float Bleed = 14f;
    private const float ContentMargin = 14f;
    private const float TextInset = 34f;
    private const float GapBelow = 18f;

    private readonly string _key;
    private BrushGround _band = null!;
    private Label _label = null!;

    public PanelTitleBand(string key)
    {
        _key = key;
    }

    public PanelTitleBand()
        : this(string.Empty)
    {
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var outside = Bleed + ContentMargin;
        CustomMinimumSize = new Vector2(0, BandHeight - outside + GapBelow);
        _band = new BrushGround(BrushRole.Tag) { Name = "Band" };
        AddChild(_band);
        _label = new Label
        {
            Text = _key,
            ThemeTypeVariation = "PanelHeader",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            LayoutDirection = LayoutDirectionEnum.Ltr,
        };
        AddChild(_label);
        Resized += Layout;
        _band.Paint(animate: false);
    }

    public override void _Notification(int what)
    {
        if (what is (int)NotificationLayoutDirectionChanged or (int)NotificationThemeChanged or (int)NotificationTranslationChanged && _band is not null)
        {
            // After the label has taken its new text or font.
            Callable.From(Layout).CallDeferred();
        }
    }

    private void Layout()
    {
        var outside = Bleed + ContentMargin;
        var rtl = IsLayoutRtl();
        // Bleeds past the start edge; ends 40 px short of the card's far edge, so the tail
        // breaks up on the card rather than off it.
        var width = Size.X + outside + ContentMargin - 40f;
        _band.SetRtl(rtl);
        _band.Size = new Vector2(width, BandHeight);
        _band.Position = new Vector2(rtl ? Size.X + outside - width : -outside, -outside);
        var labelSize = _label.GetMinimumSize();
        _label.Size = new Vector2(labelSize.X, BandHeight);
        var x = -outside + TextInset;
        _label.Position = new Vector2(rtl ? Size.X - x - labelSize.X : x, -outside);
    }
}
