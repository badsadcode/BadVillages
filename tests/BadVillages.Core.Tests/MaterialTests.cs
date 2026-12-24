using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

public sealed class MaterialTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("badvillages").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    public static TheoryData<Pattern> AllPatterns => [.. Patterns.All.Select(p => p.Kind)];

    /// <summary>A picture that does not repeat: dark on the left, light on the right.</summary>
    private string Photo(string name = "photo.png", int width = 96, int height = 64)
    {
        var image = new Image(width, height);
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) image.Set(x, y, new Vector3(0.2f + 0.6f * x / width, 0.4f, 0.7f - 0.5f * y / height));
        string path = Path.GetFullPath(name, _folder);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, image.ToPng());
        return path;
    }

    private static double Step(Image image, bool sideways, int from, int to)
    {
        double sum = 0;
        int n = sideways ? image.Height : image.Width;
        for (int i = 0; i < n; i++) sum += Vector3.Distance(sideways ? image.Get(from, i) : image.Get(i, from), sideways ? image.Get(to, i) : image.Get(i, to));
        return sum / n;
    }

    [Theory, MemberData(nameof(AllPatterns))]
    public void EveryPatternRepeatsBothWaysAndHasRelief(Pattern pattern)
    {
        foreach (var m in new[] { new Material { Pattern = pattern }, new Material { Pattern = pattern, Size = 1.7f, Wear = 1, Turned = true, Seed = 9 } })
        {
            var (color, normal) = Patterns.Tile(m, 256);
            foreach (var image in new[] { color, normal })
                foreach (bool sideways in new[] { true, false })
                {
                    double worst = 0;
                    for (int i = 0; i < 255; i++) worst = Math.Max(worst, Step(image, sideways, i, i + 1));
                    Assert.True(Step(image, sideways, 255, 0) <= worst * 1.15 + 0.01, $"{pattern}, sideways {sideways}, normal {image == normal}");
                }
            Assert.Contains(normal.Pixels.Chunk(4), p => Math.Abs(p[0] - 128) > 8 || Math.Abs(p[1] - 128) > 8);
        }
    }

    [Theory, MemberData(nameof(AllPatterns))]
    public void PatternsWearTheColourSomebodyPicked(Pattern pattern)
    {
        var average = Patterns.Average(new Material { Pattern = pattern, Color = "#3060c0", Joint = "#3060c0", Wear = 0 });
        Assert.True(average.Z > average.X * 1.5f, $"{pattern}: {average}");
    }

    [Fact]
    public void SeedAndSettingsChangeAPatternAndNothingElseDoes()
    {
        var m = new Material { Pattern = Pattern.Fieldstone };
        byte[] Pixels(Material x) => Patterns.Tile(x, 128).Color.Pixels;
        Assert.Equal(Pixels(m), Pixels(m));
        Assert.NotEqual(Pixels(m), Pixels(m with { Seed = 2 }));
        Assert.NotEqual(Pixels(m), Pixels(m with { Size = 2 }));
        Assert.NotEqual(Pixels(m), Pixels(m with { Wear = 1 }));
    }

    [Fact]
    public void PhotosAreMadeToRepeatAndTilesAreLeftAlone()
    {
        var photo = Picture.Get(Photo());
        Assert.Null(photo.Problem);
        Assert.Equal((84, 56), (photo.Image.Width, photo.Image.Height));
        Assert.True(Step(photo.Image, true, photo.Image.Width - 1, 0) < 0.1);

        string tile = Path.Combine(_folder, "tile.png");
        File.WriteAllBytes(tile, Patterns.Tile(new Material { Pattern = Pattern.Bricks }, 128).Color.ToPng());
        Assert.Equal(128, Picture.Get(tile).Image.Width);
    }

    [Fact]
    public void AChangedPictureIsReadAgain()
    {
        string path = Photo();
        var before = Picture.Get(path);
        Assert.Same(before, Picture.Get(path));
        Photo(width: 48);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        Assert.NotEqual(before.Image.Width, Picture.Get(path).Image.Width);
    }

    [Fact]
    public void PicturesThatCannotBeUsedLeaveTheStylesLookAndANote()
    {
        string broken = Path.Combine(_folder, "broken.png");
        File.WriteAllText(broken, "not a picture");
        string cut = Path.Combine(_folder, "cut.png");
        File.WriteAllBytes(cut, File.ReadAllBytes(Photo())[..60]);
        var recipe = new VillageRecipe { Homes = 4 };
        var plain = Village.Generate(recipe, 512);
        foreach (string file in new[] { broken, cut, Path.Combine(_folder, "missing.jpg") })
        {
            var village = Village.Generate(recipe with { Materials = new() { Wall = new() { Pattern = Pattern.Picture, File = file } } }, 512);
            Assert.Equal(plain.Atlas.Pixels, village.Atlas.Pixels);
            Assert.Contains(village.Plan.Notes, n => n.Contains(Path.GetFileName(file)) && n.Contains("walls"));
        }
    }

    [Theory, InlineData(Look.Rich), InlineData(Look.Simple)]
    public void OnlyTheChosenSurfaceChangesInTheAtlas(Look look)
    {
        var recipe = new VillageRecipe { Homes = 4, Look = look };
        var plain = Village.Generate(recipe, 512);
        var own = Village.Generate(recipe with { Materials = new() { Roof = new() { Pattern = Pattern.Slates } } }, 512);
        double Change(Strip s)
        {
            double sum = 0;
            for (int y = s.Top / 2 + 2; y < (s.Top + s.Rows) / 2 - 2; y++) for (int x = 0; x < 512; x++) sum += Vector3.Distance(plain.Atlas.Get(x, y), own.Atlas.Get(x, y));
            return sum;
        }
        Assert.True(Change(Atlas.Roof0) > 1000);
        foreach (var strip in new[] { Atlas.Wall, Atlas.Boards, Atlas.Stone, Atlas.Roof1, Atlas.Wood, Atlas.Leaf }) Assert.Equal(0, Change(strip));
    }

    [Theory, InlineData("slavic"), InlineData("medieval"), InlineData("nordic"), InlineData("highland"), InlineData("mediterranean")]
    public void MaterialsMoveNothing(string style)
    {
        var recipe = new VillageRecipe { Seed = 3, Style = style };
        VillagePlan plain = Planner.Plan(recipe), own = Planner.Plan(recipe with { Materials = new() { Wall = new() { Pattern = Pattern.Bricks }, Grass = new() { Pattern = Pattern.Gravel }, Stone = new() { Pattern = Pattern.Blocks } } });
        Assert.Equal(plain.Instances, own.Instances);
    }

    [Fact]
    public void BrickHousesLoseTheirLogEnds()
    {
        var recipe = new VillageRecipe { Homes = 4 };
        var bricks = Village.Generate(recipe with { Materials = new() { Wall = new() { Pattern = Pattern.Bricks } } }, 512);
        var house = bricks.Models.First(m => m.Plan?.Kind == BuildingKind.House);
        Assert.Equal(WallKind.Plaster, house.Plan!.Hall.Style.Walls);
        foreach (int i in Enumerable.Range(0, bricks.Models.Count).Where(i => bricks.Models[i].Plan is not null)) _ = bricks.InteriorOf(i);
        var logs = Village.Generate(recipe with { Materials = new() { Wall = new() { Pattern = Pattern.Logs } } }, 512);
        Assert.Equal(WallKind.Logs, logs.Models.First(m => m.Plan?.Kind == BuildingKind.House).Plan!.Hall.Style.Walls);
    }

    [Fact]
    public void RecipesNamePicturesRelativeToThemselves()
    {
        var recipe = new VillageRecipe { Materials = new() { Roof2 = new() { Pattern = Pattern.Picture, File = Photo("pictures/roof.png"), Metres = 3, Color = "#ffeedd" }, Paving = new() { Pattern = Pattern.Gravel } } };
        string json = recipe.ToJson(_folder), file = Path.Combine(_folder, "own.village.json");
        Assert.Contains("\"pictures/roof.png\"", json);
        File.WriteAllText(file, json);
        Assert.Equal(recipe, VillageRecipe.Load(file));
        Assert.DoesNotContain("materials", new VillageRecipe().ToJson());
        Assert.Null(Materials.With(new() { Wall = new() }, Surface.Wall, null));
        Assert.Throws<FormatException>(() => VillageRecipe.FromJson("""{"materials": {"wall": {"pattern": "picture"}}}"""));
        Assert.Throws<FormatException>(() => VillageRecipe.FromJson("""{"materials": {"wall": {"pattern": "bricks", "color": "red-ish"}}}"""));
    }

    [Fact]
    public void ExportsBringTheirPictures()
    {
        string folder = Path.Combine(_folder, "out");
        var recipe = new VillageRecipe { Homes = 4, Materials = new() { Wall = new() { Pattern = Pattern.Picture, File = Photo() }, Earth = new() { Pattern = Pattern.Gravel } } };
        var files = Exporter.WriteVillage(Village.Generate(recipe, 512), folder, "own", VillageLayout.Instanced, true);
        Assert.Contains(files, f => f.EndsWith("wall.png", StringComparison.Ordinal));
        // Nothing of its own may overwrite what another village in the folder uses.
        Assert.Contains(files, f => Path.GetFileName(f) == "own_ground_earth_detail.png");
        Assert.Contains(files, f => Path.GetFileName(f) == "ground_grass_detail.png");
        var village = Village.Generate(recipe with { Name = "own" }, 512);
        Assert.Contains(Exporter.WriteModels(village, folder, [0]), f => Path.GetFileName(f) == "own_atlas.png");
        string json = File.ReadAllText(Path.Combine(folder, "own.village.json"));
        Assert.Contains("own_textures/wall.png", json);
        Assert.DoesNotContain(Path.GetFileName(_folder), json);
        Assert.Null(Picture.Get(VillageRecipe.Load(Path.Combine(folder, "own.village.json")).Materials!.Wall!.File!).Problem);
    }

    [Fact]
    public void MaterialsCanBeWrittenAsText()
    {
        Assert.Equal(new Material { Pattern = Pattern.Bricks, Color = "#a05040", Size = 1.5f, Wear = 0.8f, Turned = true, Seed = 7 }, Material.Parse("bricks,color=#a05040,size=1.5,wear=0.8,turned=yes,seed=7"));
        var picture = Material.Parse("my, old wall.jpg,metres=3");
        Assert.Equal((Pattern.Picture, "my, old wall.jpg", 3f), (picture.Pattern, Path.GetFileName(picture.File), picture.Metres));
        foreach (string wrong in new[] { "brocks", "bricks,size=big", "bricks,color=blue", "7", "picture" }) Assert.Throws<FormatException>(() => Material.Parse(wrong));
    }
}
