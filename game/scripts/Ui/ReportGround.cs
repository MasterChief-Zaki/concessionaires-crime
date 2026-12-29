using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>The sheet the report is printed on: buff card stock with its shadow, a rule between its two pages, folded once across.</summary>
public partial class ReportGround : Control
{
    private Texture2D _stock = null!;
    private GradientTexture2D _fold = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _stock = GD.Load<Texture2D>("res://ui/textures/card_stock_tile.png");
        var ink = UiTheme.Palette("ink");
        var pale = Colors.White;
        _fold = new GradientTexture2D
        {
            Width = 4,
            Height = 64,
            FillTo = new Vector2(0, 1),
            Gradient = new Gradient
            {
                Offsets = [0f, 0.49f, 0.51f, 1f],
                Colors = [ink with { A = 0f }, ink with { A = 0.13f }, pale with { A = 0.28f }, pale with { A = 0f }],
            },
        };
    }

    public override void _Draw()
    {
        var sheet = new Rect2(Vector2.Zero, Size);
        DrawStyleBox(UiTheme.Shared.GetStylebox("panel", "CardShadow"), new Rect2(new Vector2(0, 10), Size));
        DrawRect(sheet, UiTheme.Palette("card"));
        DrawTextureRect(_stock, sheet, tile: true);
        DrawTextureRect(_fold, new Rect2(0, (Size.Y / 2) - 12, Size.X, 24), tile: false);
        DrawRect(new Rect2((Size.X / 2) - 1.5f, 0, 3, Size.Y), UiTheme.Palette("ink"));
    }
}
