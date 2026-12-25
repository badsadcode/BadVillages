using System.Numerics;
using BadVillages.Core;
using Xunit;

namespace BadVillages.Core.Tests;

public class FortressTests
{
    private static VillageRecipe Fort(ulong seed, Settlement place = Settlement.Village) => VillageRecipe.Usual(place, VillageShape.Fortress) with { Seed = seed };
    private static List<PlacedBuilding> Soldiers(VillagePlan plan) => [.. plan.Buildings.Where(b => plan.Plots.Any(p => p.Id == b.Plot && p.Kind == PlotKind.Garrison))];

    [Theory, InlineData(Settlement.Hamlet), InlineData(Settlement.Village), InlineData(Settlement.Town)]
    public void ACitadelStandsInsideAWallInsideAMoat(Settlement place)
    {
        for (ulong seed = 1; seed <= 15; seed++)
        {
            var plan = Planner.Plan(Fort(seed, place) with { Style = BuildingStyle.All[(int)seed % BuildingStyle.All.Count].Id });
            string at = $"{place} {seed}: {string.Join(" ", plan.Notes)}";
            Assert.True(plan.Rampart is not null && plan.Castle?.Wall is not null, at);
            var (outer, inner) = (plan.Rampart, plan.Castle.Wall);
            Assert.All(inner.Solids(), s => Assert.True(outer.Ring.Contains(s.Center), at));
            // One way in through either wall, and one bridge.
            Assert.True(outer.Gates.Count == 1 && inner.Gates.Count == 1, $"{at} {outer.Gates.Count} and {inner.Gates.Count} gates");
            var moat = Assert.Single(plan.Watercourses);
            Assert.True(moat.Line.IsLoop, at);
            Assert.Single(plan.Bridges);
            Assert.True(moat.Levels.Max() - moat.Levels.Min() < 0.01f, at + " water stands level");
            Assert.All(outer.Solids(), s => Assert.All(s.Corners(), c => Assert.True(plan.ToWater(c) > 0.3f, at)));
            Assert.All(moat.Line.Points, p => Assert.False(outer.Ring.Contains(p), at));

            var soldiers = Soldiers(plan);
            Assert.True(soldiers.Count(b => b.Plan.Kind == BuildingKind.Barracks) >= plan.Recipe.Barracks * 0.7f, $"{at} {soldiers.Count(b => b.Plan.Kind == BuildingKind.Barracks)} barracks");
            Assert.True(soldiers.Count(b => b.Plan.Kind == BuildingKind.Armoury) == 1, at + " armoury");
            Assert.True(plan.Buildings.Count(b => b.Plan.Kind == BuildingKind.Keep) == 1, at + " keep");
            Assert.True(plan.Buildings.Count(b => b.Plan.Kind == BuildingKind.Smithy) <= 1 && plan.Buildings.Count(b => b.Plan.Kind == BuildingKind.Chapel) <= 1, at);
            var walk = new Walkability(plan);
            Assert.All(plan.Buildings, b => Assert.True(walk.CanReach(b), $"{at} {b.Plan.Name}"));
            Assert.All(soldiers, b => Assert.All(b.Footprint.Corners(), c => Assert.True(plan.Garrisons[0].Contains(c) && !plan.Castle.Area.Contains(c), at)));
            foreach (var b in soldiers) Assert.DoesNotContain(plan.Ramparts.SelectMany(w => w.Solids()), s => s.Overlaps(b.Footprint));
            // Nobody else lives in there.
            Assert.All(plan.Buildings.Where(b => b.Plan.Kind == BuildingKind.House && b.Plan.Name != "GuardHouse"), b => Assert.False(outer.Ring.Contains(b.Footprint.Center), at));
            Assert.True(plan.Homes >= plan.Recipe.Homes * 0.5f, $"{at} {plan.Homes} homes");
        }
    }

    [Fact]
    public void EveryManHasABedAndAWayToIt()
    {
        foreach (var style in BuildingStyle.All)
            for (ulong seed = 1; seed <= 12; seed++)
            {
                var recipe = Fort(seed) with { Style = style.Id };
                foreach (var building in new[] { BuildingPlan.Barracks(style, recipe, "BarracksA", seed), BuildingPlan.Armoury(style, recipe, seed) })
                {
                    string at = $"{style.Id} {building.Name} {seed}";
                    var plan = InteriorPlanner.Plan(building, seed);
                    var walk = new RoomWalk(plan, 0, plan.Door);
                    Assert.All(plan.Furnishings, f => Assert.True(walk.Near(f.Use), $"{at}: {f.Model}"));
                    int beds = plan.Furnishings.Count(f => f.Model == "Bed"), racks = plan.Furnishings.Count(f => f.Model == "WeaponRack");
                    Assert.True(building.Kind == BuildingKind.Barracks ? beds >= 8 && racks >= 1 : beds == 0 && racks >= 4, $"{at}: {beds} beds, {racks} racks");
                }
            }
    }

    [Fact]
    public void ModelsAreSoundInEveryStyleAndGetSimplerFurtherAway()
    {
        foreach (var style in BuildingStyle.All)
            foreach (var kind in Enum.GetValues<CityWall>().Where(k => k != CityWall.None))
            {
                var village = Village.Generate(Fort(2) with { Style = style.Id, CityWall = kind, CastleWall = kind });
                Assert.Equal(kind is CityWall.Ashlar or CityWall.Brick, village.Models.Any(m => m.Name == "Bartizan"));
                foreach (var m in village.Models.Where(m => m.Kind == ModelKind.Wall || m.Plan?.Kind is BuildingKind.Barracks or BuildingKind.Armoury or BuildingKind.Warehouse || m.Name is "TrainingDummy" or "ArcheryTarget"))
                {
                    foreach (var l in m.Lods) VillageTests.CheckMesh($"{style.Id} {kind} {m.Name}", l.Mesh);
                    if (m.Kind != ModelKind.Wall || m.Name.Contains("Bartizan")) for (int i = 1; i < m.Lods.Count; i++) Assert.True(m.Lods[i].Mesh.TriangleCount < m.Lods[i - 1].Mesh.TriangleCount, $"{style.Id} {kind} {m.Name}");
                }
            }
    }

    [Fact]
    public void BattlementsStandOutOnlyWhereSomebodyAskedForIt()
    {
        foreach (var kind in (CityWall[])[CityWall.Ashlar, CityWall.Brick])
        {
            var recipe = new VillageRecipe { Seed = 4, CityWall = kind };
            float Reach(bool jut) => Village.Generate(recipe with { Machicolations = jut }) is var v ? v.Models[v.Plan.Catalog.WallPanel(0)].Lods[0].Mesh.Bounds.Max.Z : 0;
            Assert.True(Reach(true) > Reach(false) + 0.4f, $"{kind}");
        }
        Assert.False(VillageRecipe.FromJson("""{ "version": 17, "shape": "castle" }""").Machicolations);
        // Comes and goes with the fortress, unless somebody chose otherwise.
        var fortress = new VillageRecipe().Shaped(VillageShape.Fortress);
        Assert.True(fortress.Machicolations && fortress.CityWall == CityWall.Ashlar);
        Assert.False(fortress.Shaped(VillageShape.Street).Machicolations);
        Assert.Equal(new VillageRecipe(), fortress.Shaped(new VillageRecipe().Shape));
    }

    [Fact]
    public void AFortressCanDoWithoutItsMoatOrItsWall()
    {
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var dry = Planner.Plan(Fort(seed) with { Moat = false });
            Assert.Empty(dry.Watercourses);
            Assert.Empty(dry.Bridges);
            Assert.NotNull(dry.Rampart);
            var open = Planner.Plan(Fort(seed) with { CityWall = CityWall.None });
            Assert.Null(open.Rampart);
            Assert.Contains(Soldiers(open), b => b.Plan.Kind == BuildingKind.Barracks);
        }
    }

    [Fact]
    public void AGarrisonCanBeDrawn()
    {
        Vector2[] square = [new(-34, -30), new(34, -30), new(34, 30), new(-34, 30)];
        var road = new SketchShape(SketchKind.Road, [new(0, 100), new(0, 40), new(0, 0), new(0, -10)]);
        var sketch = new Sketch([road, new(SketchKind.Garrison, square)]);
        var plan = Planner.Plan(new VillageRecipe { Seed = 5, Size = 220, Homes = 12 }.Drawn(sketch));
        Assert.True(Soldiers(plan).Count >= 4, string.Join(" ", plan.Notes));
        Assert.All(plan.Buildings.Except(Soldiers(plan)), b => Assert.False(plan.Garrisons[0].Contains(b.Footprint.Center)));
        // Without a road nobody could get there.
        var lost = Planner.Plan(new VillageRecipe { Seed = 5, Size = 220 }.Drawn(new Sketch([new(SketchKind.Garrison, square)])));
        Assert.Empty(Soldiers(lost));
        Assert.Contains(lost.Notes, n => n.Contains("garrison"));
        // A generated fortress that somebody starts to change by hand keeps everything.
        var fort = Planner.Plan(Fort(3));
        var drawn = Planner.Plan(fort.Recipe.Drawn(fort.Sketch));
        Assert.Equal(fort.Buildings.Select(b => (b.Plan.Name, b.Footprint.Center)), drawn.Buildings.Select(b => (b.Plan.Name, b.Footprint.Center)));
        Assert.Equal(fort.Sketch, Sketch_(VillageRecipe.FromJson(fort.Recipe.Drawn(fort.Sketch).ToJson())));

        static Sketch? Sketch_(VillageRecipe r) => r.Sketch;
    }
}
