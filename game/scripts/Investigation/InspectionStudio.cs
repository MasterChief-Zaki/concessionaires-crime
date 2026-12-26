using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The item in hand, lit separately from the furniture it was picked up from. The real model moves into a
/// transparent viewport for the inspection. A coat, a cabinet door or the glare of a lamp can no longer hide it.
/// </summary>
public partial class InspectionStudio : Control
{
    private static readonly Vector2I StageSize = new(1440, 960);

    /// <summary>The stage put away: a viewport keeps its render buffers, about 60 MB at its full size, for as long as it has that size.</summary>
    private static readonly Vector2I PutAway = new(2, 2);

    private readonly SubViewport _stage = new()
    {
        OwnWorld3D = true,
        TransparentBg = true,
        Msaa3D = Viewport.Msaa.Msaa2X,
        Size = PutAway,
        RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
    };

    private readonly TextureRect _picture = new();
    private Tween? _fade;

    public Camera3D Camera { get; } = new() { Position = Vector3.Back * 2, Near = 0.04f, Fov = 27, Current = true };

    public Node3D Stand { get; } = new();

    public override void _Ready()
    {
        Name = "InspectionStudio";
        MouseFilter = MouseFilterEnum.Ignore;
        ShowBehindParent = true;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Visible = false;
        AddChild(PanelKit.Dim());
        AddChild(_stage);
        _stage.AddChild(Stand);
        _stage.AddChild(Camera);
        _stage.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.9f, 0.85f, 0.78f),
                AmbientLightEnergy = 0.48f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
            },
        });
        Light(new Vector3(-1, 2, 3), new Color(1f, 0.93f, 0.82f), 0.88f);
        Light(new Vector3(2, -0.7f, 1), new Color(0.84f, 0.88f, 1f), 0.55f);
        Light(new Vector3(-1, 1, -1), new Color(1f, 0.78f, 0.53f), 1.1f);

        var shadow = new TextureRect { SelfModulate = new Color(0, 0, 0, 0.42f) };
        Picture(shadow, 14);
        Picture(_picture, 0);
    }

    public void Take(Node3D model)
    {
        model.Reparent(Stand);
        _stage.Size = StageSize;
        _stage.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        Visible = true;
        _fade?.Kill();
        Modulate = Colors.White;
        if (!UiTheme.ReducedMotion)
        {
            Modulate = Colors.Transparent;
            _fade = CreateTween();
            _fade.TweenProperty(this, "modulate", Colors.White, 0.18);
        }
    }

    public void PutBack(InspectableProp prop)
    {
        _fade?.Kill();
        prop.Model.Reparent(prop, keepGlobalTransform: false);
        _stage.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        _stage.Size = PutAway;
        Visible = false;
    }

    public Vector2 Project(Vector3 point) =>
        _picture.Position + (Camera.UnprojectPosition(point) * _picture.Size / _stage.Size);

    private void Light(Vector3 from, Color colour, float energy)
    {
        var light = new DirectionalLight3D { LightColor = colour, LightEnergy = energy, LightSpecular = 0.32f };
        _stage.AddChild(light);
        light.LookAtFromPosition(from, Vector3.Zero);
    }

    private void Picture(TextureRect picture, int shift)
    {
        picture.Texture = _stage.GetTexture();
        picture.MouseFilter = MouseFilterEnum.Ignore;
        picture.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        AddChild(picture);
        picture.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        picture.AnchorTop = picture.AnchorBottom = 0.41f;
        picture.OffsetLeft = -540 + shift;
        picture.OffsetRight = 540 + shift;
        picture.OffsetTop = -360 + shift;
        picture.OffsetBottom = 360 + shift;
    }
}
