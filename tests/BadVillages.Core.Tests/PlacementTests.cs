using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

/// <summary>Buildings that somebody placed by hand stay where they were put.</summary>
public class PlacementTests
{
    private static readonly (string Model, PlotKind Kind)[] Every =
        [("HouseA", PlotKind.Home), ("HouseH", PlotKind.Home), ("TownhouseB", PlotKind.Townhouse), ("BarnA", PlotKind.Barn), ("Tavern", PlotKind.Tavern), ("Smithy", PlotKind.Smithy), ("Chapel", PlotKind.Chapel), ("Windmill", PlotKind.Windmill), ("Watermill", PlotKind.Watermill), ("WarehouseC", PlotKind.Warehouse), ("FishingHutA", PlotKind.Hut)];

    private static Placement New(Catalog catalog, int id, string model, PlotKind kind, Vector2 at, float turn) => Placement.New(id, kind, model, catalog.Blueprint(model)).At(at, turn);
    private static VillageRecipe Empty(params SketchShape[] shapes) => new() { Seed = 5, Shape = VillageShape.Drawn, Sketch = new Sketch(shapes), Placed = Placements.Empty };
    private static readonly SketchShape Road = new(SketchKind.Road, [new(-95, 0), new(0, 4), new(95, 0)]);

    public static TheoryData<Settlement, VillageShape, bool> Places()
    {
        var data = new TheoryData<Settlement, VillageShape, bool>();
        foreach (var shape in Enum.GetValues<VillageShape>().Where(s => s != VillageShape.Drawn))
            foreach (var settlement in Enum.GetValues<Settlement>()) data.Add(settlement, shape, shape is VillageShape.Street or VillageShape.Ring);
        return data;
    }

    [Theory]
    [MemberData(nameof(Places))]
    public void TakingOverMovesNothing(Settlement settlement, VillageShape shape, bool stream)
    {
        var recipe = VillageRecipe.Usual(settlement, shape) with { Shape = shape, Seed = 11, Stream = stream, CityWall = shape == VillageShape.Market ? CityWall.Ashlar : VillageRecipe.Usual(settlement, shape).CityWall };
        var before = Planner.Plan(recipe);
        var mine = recipe.TakenOver(before);
        Assert.True(mine.ByHand);
        var after = Planner.Plan(mine);
        foreach (var b in before.Buildings.Where(b => Placements.Movable(before.Plots.First(p => p.Id == b.Plot).Kind)))
        {
            var twin = after.Buildings.Where(x => x.Plan.Name == b.Plan.Name).MinBy(x => Vector2.Distance(x.Footprint.Center, b.Footprint.Center));
            Assert.True(twin is not null && Vector2.Distance(twin.Footprint.Center, b.Footprint.Center) < 0.05f, $"{b.Plan.Name} is gone. {string.Join(' ', after.Notes)}");
            Assert.True(MathF.Abs(MathF.IEEERemainder(twin.Footprint.Yaw - b.Footprint.Yaw, MathF.Tau)) < 0.01f, b.Plan.Name);
        }
        // Taking over what is taken over already changes nothing at all.
        Assert.Equal(mine, mine.TakenOver(after));
        Assert.Equal(mine, VillageRecipe.FromJson(mine.ToJson()));
    }

    [Fact]
    public void EveryBuildingCanStandOnEmptyLand()
    {
        foreach (var style in BuildingStyle.All)
        {
            var recipe = Empty() with { Style = style.Id, Trades = Trades.None, HomeModels = 1 };
            var catalog = Planner.Plan(recipe).Catalog;
            var placed = new Placements(Every.Select((e, i) => New(catalog, i, e.Model, e.Kind, new(-75 + i % 4 * 45, -60 + i / 4 * 50), i * 40)));
            var plan = Planner.Plan(recipe with { Placed = placed });
            Assert.Equal(Every.Select(e => e.Model).Order(), plan.Buildings.Select(b => b.Plan.Name).Order());
            foreach (var p in placed.All) Assert.True(Vector2.Distance(p.Anchor, plan.Buildings.Single(b => b.Plot == p.Id).Footprint.Center) < 0.05f);
            Assert.DoesNotContain(plan.Instances, i => !float.IsFinite(i.Position.Y));
        }
    }

    [Fact]
    public void ABlueprintIsTheHouseTheVillageBuilds()
    {
        foreach (var settlement in Enum.GetValues<Settlement>())
        {
            var recipe = VillageRecipe.Usual(settlement) with { HomeModels = 8, Trades = Trades.All };
            var full = Planner.Plan(recipe).Catalog;
            var bare = Planner.Plan(Empty() with { Seed = recipe.Seed, Settlement = settlement, HomeModels = 1, Trades = Trades.None }).Catalog;
            foreach (var model in full.Models.Where(m => m.Plan is not null && Catalog.CanBuild(m.Name)))
            {
                var alone = bare.Blueprint(model.Name);
                Assert.Equal((model.Plan!.Half, model.Plan.DoorX), (alone.Half, alone.DoorX));
            }
        }
    }

    [Fact]
    public void PlacedBuildingsMoveTurnAndGo()
    {
        var recipe = new VillageRecipe { Seed = 8 };
        var plan = Planner.Plan(recipe);
        var mine = recipe.TakenOver(plan);
        var home = mine.Placed!.All.First(p => p.Kind == PlotKind.Farm && p.Buildings.Count == 2);
        // The barn comes along, and everybody else stays.
        var to = new Vector2(70, 70);
        var moved = Planner.Plan(mine with { Placed = mine.Placed.With(home.At(to, 90)) });
        var house = moved.Buildings.First(b => b.Plot == home.Id);
        Assert.True(Vector2.Distance(house.Footprint.Center, to) < 0.05f);
        Assert.Equal(2, moved.Buildings.Count(b => b.Plot == home.Id));
        Assert.Equal(plan.Buildings.Count, moved.Buildings.Count);
        foreach (var b in plan.Buildings.Where(b => b.Plot != home.Id)) Assert.Contains(moved.Buildings, x => x.Plot == b.Plot && Vector2.Distance(x.Footprint.Center, b.Footprint.Center) < 0.05f);

        var gone = Planner.Plan(mine with { Placed = mine.Placed.Without(home.Id) });
        Assert.DoesNotContain(gone.Buildings, b => b.Plot == home.Id);

        var barn = plan.Buildings.Single(b => b.Plot == home.Id && b.Plan.Kind == BuildingKind.Barn);
        var (split, own) = mine.Placed.Detach(home, 1, barn.Plan);
        Assert.Equal(PlotKind.Home, split.Of(home.Id)!.Kind);
        Assert.True(Vector2.Distance(own.Anchor, barn.Footprint.Center) < 0.05f);
        Assert.Contains(Planner.Plan(mine with { Placed = split }).Buildings, b => b.Plot == own.Id && b.Plan.Name == barn.Plan.Name);
    }

    [Fact]
    public void ARoadBringsHomesOnlyWhenAsked()
    {
        var recipe = Empty(Road);
        Assert.Empty(Planner.Plan(recipe).Buildings);
        var catalog = Planner.Plan(recipe).Catalog;
        var mine = recipe with { Placed = new Placements([New(catalog, 0, "Tavern", PlotKind.Tavern, new(0, 30), 180)]), AddHomes = true, Homes = 8 };
        var filled = Planner.Plan(mine);
        Assert.True(filled.Homes >= 6);
        Assert.Equal("Tavern", filled.Buildings.Single(b => b.Plot == 0).Plan.Name);
        // What was added is written down with the next change, and then it stays.
        var kept = mine.TakenOver(filled);
        Assert.False(kept.AddHomes);
        Assert.Equal(filled.Buildings.Count, Planner.Plan(kept).Buildings.Count);
    }

    [Fact]
    public void ABuildingInTheWaterIsLeftOutWithANote()
    {
        var recipe = Empty(Road, new(SketchKind.Pond, [new(30, 40), new(60, 40), new(60, 70), new(30, 70)]));
        var catalog = Planner.Plan(recipe).Catalog;
        var plan = Planner.Plan(recipe with { Placed = new Placements([New(catalog, 0, "HouseA", PlotKind.Home, new(45, 55), 0), New(catalog, 1, "HouseA", PlotKind.Home, new(-45, 55), 0)]) });
        Assert.Equal(1, Assert.Single(plan.Buildings).Plot);
        Assert.Contains(plan.Notes, n => n.Contains("in the water", StringComparison.Ordinal));
    }

    [Fact]
    public void NonsenseIsRefused()
    {
        string Recipe(string placed) => $$"""{ "shape": "drawn", "placed": [{{placed}}] }""";
        const string yard = """{ "id": 1, "kind": "home", "x": 0, "z": 0, "turn": 0, "width": 20, "depth": 20, "buildings": [{ "model": "HouseA", "x": 0, "z": 0, "turn": 0 }] }""";
        Assert.Single(VillageRecipe.FromJson(Recipe(yard)).Placed!.All);
        foreach (var bad in new[] { yard + "," + yard, yard.Replace("HouseA", "Volcano"), yard.Replace("\"width\": 20", "\"width\": -3"), "null", yard.Replace("""{ "model": "HouseA", "x": 0, "z": 0, "turn": 0 }""", "") })
            Assert.ThrowsAny<Exception>(() => VillageRecipe.FromJson(Recipe(bad)));
        // A recipe from before says nothing about them, and is saved without a word about them.
        Assert.DoesNotContain("placed", new VillageRecipe().ToJson(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [MemberData(nameof(SketchCrashTests.Seeds), MemberType = typeof(SketchCrashTests))]
    public void PlacingAnythingAnywhereNeverThrows(int seed)
    {
        var random = new Random(seed);
        float Any(float reach) => (random.NextSingle() * 2 - 1) * reach;
        var kinds = Enum.GetValues<SketchKind>();
        var sketch = Sketch.Empty;
        for (int n = random.Next(0, 5); n > 0; n--)
        {
            var centre = new Vector2(Any(70), Any(70));
            try { sketch = sketch.With(new SketchShape(kinds[random.Next(kinds.Length)], Enumerable.Range(0, random.Next(3, 7)).Select(_ => centre + new Vector2(Any(45), Any(45))))); }
            catch (FormatException) { }
        }
        var recipe = Empty([.. sketch.Shapes]) with { Seed = (ulong)seed, Style = BuildingStyle.All[seed % BuildingStyle.All.Count].Id, AddHomes = seed % 5 == 0, Ruins = seed % 7 == 0 ? 0.5f : 0 };
        var catalog = Planner.Plan(recipe with { AddHomes = false }).Catalog;
        var placed = new Placements(Enumerable.Range(0, random.Next(1, 12)).Select(i => random.Next(12) == 0 ? Placement.New(i, PlotKind.Green, null, null).At(new(Any(105), Any(105)), Any(180)) : Every[random.Next(Every.Length)] is var e ? New(catalog, i, e.Model, e.Kind, new(Any(105), Any(105)), Any(360)) : null!));
        var plan = Planner.Plan(recipe with { Placed = placed });
        // Whoever is missing is mentioned.
        int missing = placed.All.Count(p => p.Buildings.Count > 0 && plan.Buildings.All(b => b.Plot != p.Id));
        Assert.True(plan.Notes.Count(n => n.Contains("left out", StringComparison.Ordinal)) >= missing, string.Join(' ', plan.Notes));
        Assert.All(plan.Instances, i => Assert.True(float.IsFinite(i.Position.X + i.Position.Y + i.Position.Z)));
        var again = (recipe with { Placed = placed }).TakenOver(plan);
        Assert.True(again.Placed!.All.Count >= placed.All.Count);
    }
}
