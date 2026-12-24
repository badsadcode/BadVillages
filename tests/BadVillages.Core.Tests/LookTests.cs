using Xunit;
using System.Numerics;
using System.Text.Json.Nodes;

namespace BadVillages.Core.Tests;

public class LookTests
{
    [Fact]
    public void OlderRecipesKeepTheirSimpleLook()
    {
        Assert.Equal(Look.Simple, VillageRecipe.FromJson("""{"version": 4, "seed": 5}""").Look);
        Assert.Equal(Look.Rich, VillageRecipe.FromJson("""{"version": 5, "seed": 5}""").Look);
        Assert.Equal(Look.Rich, VillageRecipe.FromJson("""{"version": 3, "look": "rich"}""").Look);
        Assert.Equal(Trades.All, VillageRecipe.FromJson("""{"version": 4}""").Trades);
        Assert.Throws<FormatException>(() => new VillageRecipe { Look = (Look)9 }.Checked());
    }

    [Theory, InlineData("slavic"), InlineData("medieval")]
    public void TheLookMovesNothing(string style)
    {
        var recipe = new VillageRecipe { Seed = 11, Style = style, HomeModels = 8 };
        VillagePlan rich = Planner.Plan(recipe), simple = Planner.Plan(recipe with { Look = Look.Simple });
        Assert.Equal(simple.Instances, rich.Instances);
        foreach (var (a, b) in simple.Catalog.Models.Zip(rich.Catalog.Models))
        {
            Assert.Equal(a.Name, b.Name);
            Assert.Equal(a.Lods[0].Mesh.Bounds, b.Lods[0].Mesh.Bounds);
            Assert.True(b.Lods[0].Mesh.TriangleCount <= a.Lods[0].Mesh.TriangleCount);
        }
    }

    [Theory, InlineData("slavic"), InlineData("medieval")]
    public void EverySurfaceIsPaintedAndItsNormalsPointOutwards(string style)
    {
        var (color, normal) = RichAtlas.Get(BuildingStyle.Find(style), 512);
        var simple = Atlas.Get(BuildingStyle.Find(style), 512);
        foreach (var strip in new[] { Atlas.Wall, Atlas.Boards, Atlas.Stone, Atlas.Roof0, Atlas.Roof1, Atlas.Wood, Atlas.Leaf })
        {
            Vector3 rich = Vector3.Zero, plain = Vector3.Zero, slope = Vector3.Zero;
            int count = 0;
            for (int y = strip.Top / 2 + 2; y < (strip.Top + strip.Rows) / 2 - 2; y++)
                for (int x = 0; x < 512; x++, count++) { rich += color.Get(x, y); plain += simple.Get(x, y); slope += normal.Get(x, y) * 2 - Vector3.One; }
            // The same material in both looks, so a style's colours mean the same.
            Assert.InRange(Vector3.Distance(rich, plain) / count, 0, 0.16f);
            slope /= count;
            Assert.InRange(MathF.Abs(slope.X), 0, 0.03f); // repeats sideways, so it cannot lean
            Assert.True(slope.Z > 0.7f, $"{strip}: {slope}");
        }
        for (int i = 0; i < normal.Pixels.Length; i += 4) Assert.True(normal.Pixels[i + 2] > 128);
    }

    [Fact]
    public void GroundTilesKeepThePicturesColoursAndRepeatWithoutASeam()
    {
        foreach (var tile in new[] { GroundDetail.Grass, GroundDetail.Earth })
        {
            int n = tile.Width;
            double sum = 0, seam = 0, inside = 0;
            for (int i = 0; i < tile.Pixels.Length; i += 4) sum += tile.Pixels[i];
            Assert.InRange(sum / (n * n) / 255, 0.48, 0.52);
            for (int k = 0; k < n; k++)
            {
                seam += Math.Abs(tile.Get(k, 0).X - tile.Get(k, n - 1).X) + Math.Abs(tile.Get(0, k).X - tile.Get(n - 1, k).X);
                inside += Math.Abs(tile.Get(k, n / 2).X - tile.Get(k, n / 2 - 1).X) + Math.Abs(tile.Get(n / 2, k).X - tile.Get(n / 2 - 1, k).X);
            }
            Assert.True(seam < inside * 1.3, $"seam {seam}, inside {inside}");
        }
    }

    [Fact]
    public void ExportBringsNormalMapsAndGroundDetail()
    {
        string folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var village = Village.Generate(new VillageRecipe { Seed = 3, Homes = 4 }, 512);
            var files = Exporter.WriteVillage(village, folder, "v", VillageLayout.Instanced).Select(Path.GetFileName).ToList();
            Assert.Contains("v_ground_earth.png", files);
            Assert.Contains("ground_grass_detail.png", files);
            Assert.Contains("ground_earth_detail.png", files);
            var atlas = Material("v_LOD0.glb");
            Assert.NotEqual((int)atlas["pbrMetallicRoughness"]!["baseColorTexture"]!["index"]!, (int)atlas["normalTexture"]!["index"]!);
            Assert.Null(Material("v_LOD2.glb")["normalTexture"]);
            Assert.True(new FileInfo(Path.Combine(folder, "v_LOD1.glb")).Length < new FileInfo(Path.Combine(folder, "v_LOD0.glb")).Length / 2);

            // The street is earth, a meadow is not.
            var street = village.Plan.Streets[0];
            Assert.True(Earth(street.At(street.Length / 2).Position) > 150);
            Assert.True(village.GroundTexture.Pixels.Where((_, i) => i % 4 == 3).Count(a => a < 40) > village.GroundTexture.Width * village.GroundTexture.Height / 3);

            var simple = Exporter.WriteVillage(Village.Generate(village.Recipe with { Look = Look.Simple }, 512), folder, "s", VillageLayout.Instanced);
            Assert.Equal(5, simple.Count);
            Assert.Null(Material("s_LOD0.glb")["normalTexture"]);

            int Earth(Vector2 p)
            {
                var picture = village.GroundTexture;
                int x = (int)((p.X / village.Recipe.Size + 0.5f) * picture.Width), y = (int)((p.Y / village.Recipe.Size + 0.5f) * picture.Height);
                return picture.Pixels[(y * picture.Width + x) * 4 + 3];
            }

            JsonNode Material(string file)
            {
                var bytes = File.ReadAllBytes(Path.Combine(folder, file));
                return JsonNode.Parse(bytes.AsSpan(20, BitConverter.ToInt32(bytes, 12)))!["materials"]![0]!;
            }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
