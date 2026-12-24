using Xunit;

namespace BadVillages.Core.Tests;

/// <summary>Smithies, taverns and the looks of facades.</summary>
public class TradeTests
{
    [Fact]
    public void RecipesFromBeforeTradesKeepTheirVillage()
    {
        var old = VillageRecipe.FromJson("""{"version": 3, "seed": 5}""");
        Assert.Equal((Trades.None, 0f), (old.Trades, old.Facades));
        var plan = Planner.Plan(old);
        Assert.DoesNotContain(plan.Plots, p => p.Kind is PlotKind.Smithy or PlotKind.Tavern);
        Assert.All(plan.Catalog.Models.Where(m => m.Plan?.Kind == BuildingKind.House), m => Assert.Same(Facade.Plain, m.Plan!.Hall.Facade));
        // Saved again, it still says so.
        var again = VillageRecipe.FromJson(old.ToJson());
        Assert.Equal((Trades.None, 0f), (again.Trades, again.Facades));
        // New ones have both, and what an old file says itself counts.
        var young = VillageRecipe.FromJson("""{"version": 4, "seed": 5}""");
        Assert.Equal(Trades.All, young.Trades);
        Assert.True(young.Facades > 0);
        Assert.Equal(Trades.Tavern, VillageRecipe.FromJson("""{"version": 3, "trades": "tavern"}""").Trades);
    }

    [Theory, InlineData("slavic"), InlineData("medieval")]
    public void AVillageHasOneOfEachTradeItAsksFor(string style)
    {
        foreach (var trades in new[] { Trades.None, Trades.Smithy, Trades.Tavern, Trades.All })
            for (ulong seed = 1; seed <= 6; seed++)
            {
                var plan = Planner.Plan(new VillageRecipe { Style = style, Seed = seed, Trades = trades });
                int Count(BuildingKind kind) => plan.Buildings.Count(b => b.Plan.Kind == kind);
                foreach (var (trade, kind) in new[] { (Trades.Smithy, BuildingKind.Smithy), (Trades.Tavern, BuildingKind.Tavern) })
                    Assert.True(Count(kind) == (trades.HasFlag(trade) ? 1 : 0) || trades.HasFlag(trade) && plan.Notes.Count > 0, $"seed {seed}, {trades}: {Count(kind)} of {kind}, and no word about it");
            }
    }

    [Theory, InlineData("slavic"), InlineData("medieval")]
    public void TavernsAndSmithiesHaveWhatTheyNeed(string style)
    {
        var look = BuildingStyle.Find(style);
        for (ulong seed = 1; seed <= 60; seed++)
        {
            var recipe = new VillageRecipe { Style = style, Seed = seed, BuildingScale = 0.8f + seed % 4 * 0.15f };
            var tavern = InteriorPlanner.Plan(BuildingPlan.Tavern(look, recipe, seed), seed);
            Assert.All(new[] { RoomUse.Taproom, RoomUse.Kitchen, RoomUse.Chamber }, use => Assert.Contains(tavern.Rooms, r => r.Use == use));
            Assert.All(new[] { "Bar", "TableSet", "Bed" }, thing => Assert.Contains(tavern.Furnishings, f => f.Model == thing));
            var smithy = InteriorPlanner.Plan(BuildingPlan.Smithy(look, recipe, seed), seed);
            Assert.NotNull(smithy.Hearth);
            Assert.All(new[] { "Anvil", "Bellows", "Trough" }, thing => Assert.Contains(smithy.Furnishings, f => f.Model == thing));
            Assert.NotEqual(RoofKind.Thatch, look.Roofs[smithy.Hall.Style.Roof]);
        }
    }

    [Theory, InlineData("slavic"), InlineData("medieval")]
    public void FacadesDifferButHousesStayTheSameSize(string style)
    {
        var look = BuildingStyle.Find(style);
        var facades = new HashSet<string>();
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var recipe = new VillageRecipe { Style = style, Seed = seed };
            BuildingPlan plain = BuildingPlan.House(look, recipe with { Facades = 0 }, "House", seed), dressed = BuildingPlan.House(look, recipe with { Facades = 1 }, "House", seed);
            Assert.Equal((plain.Hall.Width, plain.Hall.Depth, plain.Hall.Storeys, plain.Half, plain.DoorX), (dressed.Hall.Width, dressed.Hall.Depth, dressed.Hall.Storeys, dressed.Half, dressed.DoorX));
            Assert.Equal(plain.Hall.Openings.Select(o => (o.Face, o.Along, o.Sill)), dressed.Hall.Openings.Select(o => (o.Face, o.Along, o.Sill)));
            var f = dressed.Hall.Facade;
            facades.Add($"{f.Walls}{f.Roof}{f.Paint}{f.Framing}{f.StoneGround}{f.FlowerBoxes}{f.Crowns}{f.Finials}{f.Dormers.Count}");
            foreach (int lod in new[] { 0, 1, 2 }) VillageTests.CheckMesh($"house {seed}", BuildingMesher.Build(dressed, look, lod));
        }
        Assert.True(facades.Count > 25, $"only {facades.Count} looks among 40 houses");
    }

    [Fact]
    public void CrampedLandGoesToHomesFirst()
    {
        var plan = Planner.Plan(new VillageRecipe { Style = "medieval", Seed = 3, Relief = 24, HillSize = 60, Roughness = 1.5f });
        Assert.True(plan.Homes >= 2);
        Assert.Equal(Trades.All, plan.Recipe.Trades);
    }
}
