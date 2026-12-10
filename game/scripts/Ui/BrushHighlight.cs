using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The ivory dry-brush stroke drawn behind the selected item. Each time the selection moves,
/// the stroke is placed behind the new item and painted in over about 150 ms.
/// Add it to the same full-rect parent as the items, before them, so it draws underneath.
/// </summary>
public partial class BrushHighlight : TextureRect
{
    public const double SweepSeconds = 0.15;

    private readonly RandomNumberGenerator _rng = new();
    private ShaderMaterial _material = null!;
    private Tween? _tween;

    /// <summary>Extra paint before the text, as a fraction of the item height.</summary>
    public float LeadIn { get; set; } = 0.7f;

    /// <summary>Where the end of the text should land along the stroke (0..1); the dry tail follows.</summary>
    public float TextEnd { get; set; } = 0.62f;

    public override void _Ready()
    {
        Texture = GD.Load<Texture2D>("res://ui/textures/brush_stroke.png");
        ExpandMode = ExpandModeEnum.IgnoreSize;
        StretchMode = StretchModeEnum.Scale;
        MouseFilter = MouseFilterEnum.Ignore;
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://ui/shaders/brush_sweep.gdshader") };
        Material = _material;
        Visible = false;
    }

    public void SweepTo(Control target, bool rtl, bool animate = true)
    {
        var parent = GetParent<Control>();
        var rect = target.GetGlobalRect();
        var local = parent.GetGlobalTransform().AffineInverse() * rect.Position;
        var h = rect.Size.Y;
        var lead = h * LeadIn;
        var width = (rect.Size.X + lead) / TextEnd;
        var tail = width - rect.Size.X - lead;
        var height = h * 1.45f;
        var x = rtl ? local.X - tail : local.X - lead;
        Position = new Vector2(x, local.Y + (h - height) * 0.5f + h * 0.04f);
        Size = new Vector2(width, height);
        FlipH = rtl;
        FlipV = _rng.Randf() < 0.5f;
        Visible = true;

        _tween?.Kill();
        if (!animate)
        {
            _material.SetShaderParameter("progress", 1f);
            return;
        }

        _material.SetShaderParameter("progress", 0f);
        _tween = CreateTween();
        _tween.TweenMethod(Callable.From<float>(p => _material.SetShaderParameter("progress", p)), 0f, 1f, SweepSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
    }
}
