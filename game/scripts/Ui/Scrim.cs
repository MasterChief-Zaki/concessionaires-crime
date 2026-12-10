using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The shadow of the hall laid under painted UI, the only gradient allowed: 84% at the start
/// edge, 62% at 30% across, nothing by 56%; and along the bottom 55% fading out over 22%.
/// Mirrors for right-to-left layouts. UI text never sits on the hall without it.
/// </summary>
public partial class Scrim : Control
{
    private TextureRect _side = null!;
    private TextureRect _bottom = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _side = Layer(Gradient([0f, 0.30f, 0.56f], [0.84f, 0.62f, 0f]), new Vector2(0, 0), new Vector2(1, 0));
        _bottom = Layer(Gradient([0f, 0.22f], [0.55f, 0f]), new Vector2(0, 1), new Vector2(0, 0));
        UiTheme.Changed += Recolour;
        Recolour();
    }

    public override void _ExitTree() => UiTheme.Changed -= Recolour;

    public void SetRtl(bool rtl) => _side.FlipH = rtl;

    private void Recolour() => Modulate = UiTheme.Palette("scrim") with { A = 1f };

    private TextureRect Layer(Gradient gradient, Vector2 from, Vector2 to)
    {
        var rect = new TextureRect
        {
            Texture = new GradientTexture2D { Gradient = gradient, FillFrom = from, FillTo = to, Width = 512, Height = 512 },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        rect.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(rect);
        return rect;
    }

    private static Gradient Gradient(float[] offsets, float[] alphas)
    {
        var colors = new Color[alphas.Length];
        for (var i = 0; i < alphas.Length; i++)
        {
            colors[i] = new Color(1, 1, 1, alphas[i]);
        }

        return new Gradient { Offsets = offsets, Colors = colors };
    }
}
