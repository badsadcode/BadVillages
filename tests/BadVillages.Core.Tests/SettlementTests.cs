using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

public class SettlementTests
{
    public static IEnumerable<object[]> Styles() => BuildingStyle.All.Select(s => new object[] { s.Id });

    private static VillageRecipe Usual(Settlement place, string style, ulong seed) => VillageRecipe.Usual(place) with { Style = style, Seed = seed };

    [Theory, MemberData(nameof(Styles))]
    public void EachKindOfSettlementLooksLikeOne(string style)
    {
        for (ulong seed = 1; seed <= 6; seed++)
        {
            VillagePlan hamlet = Planner.Plan(Usual(Settlement.Hamlet, style, seed)), village = Planner.Plan(Usual(Settlement.Village, style, seed)), town = Planner.Plan(Usual(Settlement.Town, style, seed));
            Assert.InRange(hamlet.Homes, 3, 6);
            Assert.True(village.Homes > hamlet.Homes && town.Homes > 40, $"seed {seed}: {hamlet.Homes}, {village.Homes} and {town.Homes} homes");
            Assert.DoesNotContain(hamlet.Buildings.Concat(village.Buildings), b => b.Plan.Name.StartsWith("Townhouse", StringComparison.Ordinal));
            Assert.Single(town.Squares);
            Assert.True(town.Paved && !village.Paved && !hamlet.Paved);
            Assert.Contains(town.Plots, p => p.Kind == PlotKind.Chapel);

            // Rows: most houses in a town have a neighbour closer than a cart is wide.
            var houses = town.Buildings.Where(b => b.Plan.Name.StartsWith("Townhouse", StringComparison.Ordinal)).ToList();
            int close = houses.Count(a => houses.Any(b => b != a && Vector2.Distance(a.Footprint.Center, b.Footprint.Center) < a.Footprint.Half.X + b.Footprint.Half.X + 1.8f));
            Assert.True(close > houses.Count * 0.55f, $"seed {seed}: only {close} of {houses.Count} town houses stand in a row");
        }
    }

    [Fact]
    public void AMarketSquareIsLevelAndInUse()
    {
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var town = Planner.Plan(Usual(Settlement.Town, "medieval", seed));
            var square = town.Squares[0];
            var inside = Enumerable.Range(0, 400).Select(i => square.Centre + new Vector2(i % 20 - 10, i / 20 - 10) * 1.2f).Where(p => square.Distance(p) < -1).ToList();
            var heights = inside.Select(town.Terrain.HeightAt).ToList();
            Assert.True(heights.Max() - heights.Min() < 1.2f, $"seed {seed}: the square drops {heights.Max() - heights.Min():0.00} m");
            Assert.Contains(town.Instances, i => town.Catalog.Models[i.Model].Name.StartsWith("Stall", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void ChangingTheSettlementKeepsWhatSomebodySet()
    {
        var mine = new VillageRecipe { Seed = 9, Trees = 0.9f, Landmark = Landmark.Windmill };
        var town = mine.As(Settlement.Town);
        Assert.Equal((0.9f, Landmark.Windmill, 9ul), (town.Trees, town.Landmark, town.Seed));
        Assert.Equal((VillageRecipe.Usual(Settlement.Town).Homes, VillageShape.Market), (town.Homes, town.Shape));
        Assert.Equal(mine, town.As(Settlement.Village));
    }

    [Fact]
    public void OlderRecipesAreVillages() => Assert.Equal(Settlement.Village, VillageRecipe.FromJson("""{"version":5,"seed":3}""").Settlement);

    [Fact]
    public void PavingIsExportedOnlyWhereThereIsSome()
    {
        string folder = Path.Combine(Path.GetTempPath(), "badvillages-" + Guid.NewGuid());
        try
        {
            List<string> Files(Settlement place) => [.. Exporter.WriteVillage(Village.Generate(Usual(place, "slavic", 2), 512), folder, place.ToString(), VillageLayout.Merged).Select(f => Path.GetFileName(f)!)];
            Assert.Contains("Town_ground_paving.png", Files(Settlement.Town));
            Assert.DoesNotContain(Files(Settlement.Village), f => f.Contains("paving", StringComparison.Ordinal));
        }
        finally { Directory.Delete(folder, true); }
    }
}
