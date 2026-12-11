using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// One sign-painter's brush ground behind a label. Paint lays it from the reading start
/// (180 ms, cubic ease-out in Act I); Fade takes it off (120 ms, linear) and it is never
/// un-painted. Flare lifts it to milk-glass for a press. The look and timings follow the
/// current <see cref="UiStage"/>: a dry soot brush that stutters at half way in Act II,
/// and an instant flat fill with a one-frame flash in Act III.
/// </summary>
public partial class BrushGround : NinePatchRect
{
    private const string ShaderPath = "res://ui/shaders/brush_wipe.gdshader";

    private static Shader? _shader;
    private static ImageTexture? _flat;

    private ShaderMaterial _material = null!;
    private Tween? _tween;
    private Tween? _flareTween;
    private bool _painted;

    public BrushGround(BrushRole role, bool ninePatch = true)
    {
        Role = role;
        NinePatch = ninePatch;
    }

    public BrushGround()
    {
    }

    public BrushRole Role { get; set; }

    /// <summary>Nine-patch with a fixed start and tail (labels of any width); false stretches the whole stroke.</summary>
    public bool NinePatch { get; set; } = true;

    public bool Rtl { get; private set; }

    public bool IsPainted => _painted;

    /// <summary>The tail drawn past the stretched middle, in pixels (selection or tag brush).</summary>
    public int TailLength => UiTheme.Constant(Role == BrushRole.Tag ? "tag_tail" : "selection_tail", "BrushSet");

    /// <summary>The loaded start before the stretched middle, in pixels.</summary>
    public int StartLength => UiTheme.Constant(Role == BrushRole.Tag ? "tag_start" : "selection_start", "BrushSet");

    public override void _Ready()
    {
        // Always laid out left to right: callers place it in visual coordinates, and Godot
        // would otherwise mirror its offsets again whenever an RTL parent re-sorts it.
        // Mirroring is done here instead, with the _rtl texture and the wipe direction.
        LayoutDirection = LayoutDirectionEnum.Ltr;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        _shader ??= GD.Load<Shader>(ShaderPath);
        _material = new ShaderMaterial { Shader = _shader };
        Material = _material;
        SetParam("fade", 0f);
        SetParam("reveal", 0f);
        Restyle();
        UiTheme.Changed += Restyle;
    }

    public override void _ExitTree() => UiTheme.Changed -= Restyle;

    public override void _Notification(int what)
    {
        if (what == NotificationResized && _material is not null)
        {
            SetParam("rect_size", Size);
        }
    }

    /// <summary>Mirrors the stroke for right-to-left layouts (the _rtl texture, swapped margins, wipe from the right).</summary>
    public void SetRtl(bool rtl)
    {
        if (rtl != Rtl)
        {
            Rtl = rtl;
            Restyle();
        }
    }

    public void Paint(bool animate = true)
    {
        _tween?.Kill();
        _painted = true;
        SetParam("fade", 1f);
        var wipe = UiTheme.Constant("wipe_ms", "Brush") / 1000.0;
        var hold = UiTheme.Constant("hold_frames", "Brush");
        var flash = UiTheme.Constant("flash_frames", "Brush");
        if (!animate || !IsInsideTree())
        {
            SetParam("reveal", 1f);
            return;
        }

        _tween = CreateTween();
        if (UiTheme.ReducedMotion)
        {
            SetParam("reveal", 1f);
            SetParam("fade", 0f);
            _tween.TweenMethod(Callable.From<float>(v => SetParam("fade", v)), 0f, 1f, 0.08);
        }
        else if (wipe <= 0 || flash > 0)
        {
            // The maze: no wipe, the fill is simply there, with a white flash.
            SetParam("reveal", 1f);
            if (flash > 0 && !UiTheme.SteadyInterface)
            {
                SetParam("flare_color", UiTheme.Palette("flash"));
                SetParam("flare", 1f);
                _tween.TweenInterval(flash / 60.0);
                _tween.TweenCallback(Callable.From(() => SetParam("flare", 0f)));
            }
        }
        else if (hold > 0 && !UiTheme.SteadyInterface)
        {
            // Soot: the brush catches half way, holds for a couple of frames, then drags on.
            SetParam("reveal", 0f);
            _tween.TweenMethod(Callable.From<float>(v => SetParam("reveal", v)), 0f, 0.5f, wipe * 0.5)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            _tween.TweenInterval(hold / 60.0);
            _tween.TweenMethod(Callable.From<float>(v => SetParam("reveal", v)), 0.5f, 1f, wipe * 0.5)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
        else
        {
            SetParam("reveal", 0f);
            _tween.TweenMethod(Callable.From<float>(v => SetParam("reveal", v)), 0f, 1f, wipe)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }

    /// <summary>
    /// Holds the paint laid part way from the reading start, <paramref name="reveal"/> from 0 (bare) to 1 (the whole
    /// stroke): a stroke that tracks progress rather than playing its wipe.
    /// </summary>
    public void ShowTo(float reveal)
    {
        _tween?.Kill();
        _painted = true;
        SetParam("fade", 1f);
        SetParam("reveal", Mathf.Clamp(reveal, 0f, 1f));
    }

    /// <summary>Takes the paint off by fading; a wipe still in progress jumps straight to the fade.</summary>
    public void Fade(bool animate = true)
    {
        _tween?.Kill();
        _painted = false;
        if (!animate || !IsInsideTree())
        {
            SetParam("fade", 0f);
            return;
        }

        var from = (float)_material.GetShaderParameter("fade");
        var seconds = UiTheme.Constant("fade_ms", "Brush") / 1000.0;
        _tween = CreateTween();
        _tween.TweenMethod(Callable.From<float>(v => SetParam("fade", v)), from, 0f, seconds * from);
    }

    /// <summary>The press: the paint flares to milk-glass for 60 ms and settles back.</summary>
    public void Flare()
    {
        if (!IsInsideTree())
        {
            return;
        }

        _flareTween?.Kill();
        var flare = UiTheme.Constant("flare_ms", "Brush") / 1000.0;
        var squash = UiTheme.Constant("squash_ms", "Brush") / 1000.0;
        SetParam("flare_color", UiTheme.Palette("milk"));
        SetParam("flare", 1f);
        _flareTween = CreateTween();
        _flareTween.TweenInterval(flare);
        _flareTween.TweenMethod(Callable.From<float>(v => SetParam("flare", v)), 1f, 0f, squash);
    }

    private void Restyle()
    {
        if (_material is null)
        {
            return;
        }

        var texture = UiTheme.BrushTexture(Role, Rtl);
        if (texture is null)
        {
            Texture = WhiteTexture();
            SelfModulate = UiTheme.FlatBrushColor(Role);
            PatchMarginLeft = PatchMarginRight = PatchMarginTop = PatchMarginBottom = 0;
        }
        else
        {
            Texture = texture;
            SelfModulate = Colors.White;
            var start = NinePatch ? StartLength : 0;
            var tail = NinePatch ? TailLength : 0;
            PatchMarginLeft = Rtl ? tail : start;
            PatchMarginRight = Rtl ? start : tail;
            PatchMarginTop = PatchMarginBottom = 0;
        }

        AxisStretchHorizontal = AxisStretchMode.Stretch;
        AxisStretchVertical = AxisStretchMode.Stretch;
        SetParam("rtl", Rtl);
        SetParam("rect_size", Size);
        SetParam("edge_noise", UiTheme.Icon("edge_noise"));
    }

    private static ImageTexture WhiteTexture()
    {
        if (_flat is null)
        {
            var image = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
            image.Fill(Colors.White);
            _flat = ImageTexture.CreateFromImage(image);
        }

        return _flat;
    }

    private void SetParam(string name, Variant value) => _material.SetShaderParameter(name, value);
}
