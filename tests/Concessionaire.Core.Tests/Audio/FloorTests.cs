using Concessionaire.Core.Audio;
using Xunit;

namespace Concessionaire.Core.Tests.Audio;

public class FloorTests
{
    [Theory]
    [InlineData("XG_Flags", FloorSurface.WetStone)]
    [InlineData("X_Setts", FloorSurface.WetStone)]
    [InlineData("X_Stone", FloorSurface.WetStone)]
    [InlineData(null, FloorSurface.WetStone)]
    [InlineData("XG_Garden", FloorSurface.Gravel)]
    [InlineData("XG_Iron", null)]
    [InlineData("X_Water", null)]
    public void Ground_in_the_rain_is_known_by_its_material(string? material, FloorSurface? surface) =>
        Assert.Equal(surface, FloorSurfaces.FromOutdoorMaterial(material));

    [Fact]
    public void The_garden_is_gravel_where_it_is_painted_so()
    {
        Assert.Equal(FloorSurface.Gravel, FloorSurfaces.GardenAt(0.9f));
        Assert.Equal(FloorSurface.WetGrass, FloorSurfaces.GardenAt(0.1f));
    }

    [Theory]
    [InlineData("M_Mosaic", FloorSurface.Stone)]
    [InlineData("M_MarbleWhite", FloorSurface.Stone)]
    [InlineData("M_StoneFlag", FloorSurface.Stone)]
    [InlineData("M_Terrazzo", FloorSurface.Stone)]
    [InlineData("M_Parquet.tres", FloorSurface.Parquet)]
    [InlineData("M_Boards", FloorSurface.Parquet)]
    [InlineData("M_WoodWarm", FloorSurface.Parquet)]
    [InlineData("M_Runner", FloorSurface.Carpet)]
    [InlineData("M_RugMamluk", FloorSurface.Carpet)]
    [InlineData("M_Damask", null)]
    [InlineData("M_Plaster", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void MaterialsNameTheirSurface(string? material, FloorSurface? surface) =>
        Assert.Equal(surface, FloorSurfaces.FromMaterial(material));

    [Fact]
    public void TheHighestFloorWithinReachIsTheOneUnderfoot()
    {
        var map = new FloorMap();
        Square(map, -3, 3, 0f, FloorSurface.Stone);
        Square(map, -1, 1, 0.012f, FloorSurface.Carpet);
        Square(map, -3, 3, 5.4f, FloorSurface.Parquet);

        Assert.Equal(FloorSurface.Carpet, map.At(0.5f, 0f, 0.5f));
        Assert.Equal(FloorSurface.Stone, map.At(2f, 0f, 0.5f));
        Assert.Equal(FloorSurface.Parquet, map.At(0.5f, 5.4f, 0.5f));
        Assert.Null(map.At(0.5f, 2.5f, 0.5f));
        Assert.Null(map.At(9f, 0f, 0f));
    }

    [Fact]
    public void WallsAreNotFloorsAndEitherWindingIs()
    {
        var map = new FloorMap();
        map.Add((0, 0, 0), (0, 3, 0), (3, 0, 0), FloorSurface.Parquet);
        Assert.Equal(0, map.Count);

        map.Add((0, 0, 0), (3, 0, 0), (0, 0, 3), FloorSurface.Parquet);
        map.Add((5, 0, 0), (5, 0, 3), (8, 0, 0), FloorSurface.Stone);
        Assert.Equal(FloorSurface.Parquet, map.At(0.5f, 0f, 0.5f));
        Assert.Equal(FloorSurface.Stone, map.At(5.5f, 0f, 0.5f));
    }

    private static void Square(FloorMap map, float from, float to, float y, FloorSurface surface)
    {
        map.Add((from, y, from), (to, y, from), (to, y, to), surface);
        map.Add((from, y, from), (to, y, to), (from, y, to), surface);
    }
}
