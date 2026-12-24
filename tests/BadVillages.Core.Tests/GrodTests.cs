using System.Numerics;
using BadVillages.Core;
using Xunit;

namespace BadVillages.Core.Tests;

public class GrodTests
{
    private static VillageRecipe Grod(ulong seed, Settlement place = Settlement.Village) => VillageRecipe.Usual(place, VillageShape.Grod) with { Seed = seed };

    [Theory, InlineData(Settlement.Hamlet), InlineData(Settlement.Village), InlineData(Settlement.Town)]
    public void MostPeopleLiveInRowsBehindTheRampart(Settlement place)
    {
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var plan = Planner.Plan(Grod(seed, place));
            var rows = plan.Plots.Where(p => p.Kind == PlotKind.Rowhouse).ToList();
            Assert.True(rows.Count >= plan.Homes * 0.6f, $"seed {seed}: {rows.Count} of {plan.Homes}");
            Assert.InRange(plan.Households, (int)(plan.Recipe.Homes * 0.8f), (int)plan.Recipe.Homes);
            var wall = Assert.IsType<Rampart>(plan.Rampart);
            Assert.Equal(CityWall.Timber, wall.Kind);
            Assert.All(rows, r => Assert.All(r.Area.Corners(), c => Assert.True(wall.Ring.Contains(c))));
            Assert.All(plan.Plots.Except(rows), p => Assert.False(wall.Ring.Contains(p.Area.Center)));
            Assert.Contains(wall.Gates, g => g.Kind == GateKind.Street);
            Assert.DoesNotContain(plan.Notes, n => n.Contains("gap", StringComparison.Ordinal));

            // One model, one direction, and neighbours wall to wall.
            var houses = plan.Buildings.Where(b => b.Plan.Name == "Rowhouse").ToList();
            Assert.Equal(rows.Count, houses.Count);
            Assert.Single(houses.Select(h => h.Model).Distinct());
            Assert.Single(houses.Select(h => h.Footprint.Yaw).Distinct());
            int beside = houses.Count(h => houses.Any(o => o != h && Vector2.Distance(o.Footprint.Center, h.Footprint.Center) < h.Footprint.Half.X * 2 + 0.05f && MathF.Abs(o.Floor - h.Floor) < 0.3f));
            Assert.True(beside >= houses.Count * 0.9f, $"seed {seed}: {beside} of {houses.Count} have a neighbour");
            if (place != Settlement.Hamlet) Assert.Contains(plan.Piers, p => wall.Gates.Any(g => g.Kind == GateKind.Track && Vector2.Distance(g.Area.Center, p.Root) < 9));
        }
    }

    [Fact]
    public void NoSliderTurnsTheLakeInsideOut()
    {
        foreach (float size in new[] { 120f, 150, 200, 320 })
            foreach (float homes in new[] { 3f, 12, 90 })
                foreach (float beach in new[] { VillageParameters.All.First(p => p.Key == "beach").Min, VillageParameters.All.First(p => p.Key == "beach").Max })
                {
                    var plan = Planner.Plan(Grod(3) with { Size = size, Homes = homes, Beach = beach });
                    string at = $"{size} m, {homes} homes, beach {beach}";
                    Assert.True(plan.Plots.Any(p => p.Kind == PlotKind.Rowhouse), at);
                    Assert.True(plan.Rampart is not null, at);
                    Assert.True(plan.Sea!.Distance(plan.Quarters[0].Area.Centre) > 0, at);
                }
    }

    [Fact]
    public void LogsLieOnTheGround()
    {
        foreach (var recipe in new[] { Grod(2), Grod(3, Settlement.Town), new VillageRecipe { Seed = 4, Paving = StreetPaving.Logs } })
        {
            var plan = Planner.Plan(recipe);
            var ground = new VillageTests.GroundMesh(plan.Terrain.BuildMesh(0.05f), plan.Terrain.Size);
            var logs = plan.Instances.Where(i => plan.Catalog.Models[i.Model].Name == "LogRoad").ToList();
            Assert.True(logs.Count > 20);
            float half = plan.Recipe.StreetWidth / 2;
            foreach (var i in logs)
                foreach (var corner in new Vector3[] { new(-half, 0, -1), new(half, 0, -1), new(half, 0, 1), new(-half, 0, 1), Vector3.Zero })
                {
                    var p = Vector3.Transform(corner * i.Scale, i.Rotation) + i.Position;
                    Assert.InRange(p.Y - ground.HeightAt(new Vector2(p.X, p.Z)), -0.12f, 0.12f);
                }
        }
    }

    [Fact]
    public void ModelsAreSoundAndGetCheaper()
    {
        foreach (var style in BuildingStyle.All)
        {
            var catalog = new Catalog(Grod(1) with { Style = style.Id }, style);
            foreach (var m in new[] { catalog.Rowhouse(), catalog.LogRoad(3), catalog.Breakwater() }.Select(i => catalog.Models[i]))
            {
                Assert.All(m.Lods, l => VillageTests.CheckMesh($"{style.Id} {m.Name}", l.Mesh));
                for (int i = 1; i < m.Lods.Count; i++) Assert.True(m.Lods[i].Mesh.TriangleCount < m.Lods[i - 1].Mesh.TriangleCount, m.Name);
            }
            Assert.InRange(catalog.Models[catalog["LogRoad"]].Lods[0].Mesh.TriangleCount, 20, 90);
        }
    }

    [Fact]
    public void PickingTheShapeBringsItsSettingsAndTakesThemAway()
    {
        var before = new VillageRecipe { Seed = 5, Homes = 22 };
        var grod = before.Shaped(VillageShape.Grod);
        Assert.Equal((CityWall.Timber, 3.5f, 22f), (grod.CityWall, grod.StreetWidth, grod.Homes));
        Assert.Equal(before, grod.Shaped(VillageShape.Street));
        Assert.Equal(CityWall.Brick, (before with { CityWall = CityWall.Brick }).Shaped(VillageShape.Grod).CityWall);
        // Somebody who starts to draw keeps the wall and everything else.
        Assert.Equal(grod with { Shape = VillageShape.Drawn }, grod.Shaped(VillageShape.Drawn));
        Assert.Equal(grod, VillageRecipe.FromJson(grod.ToJson()));
        Assert.Equal(StreetPaving.Usual, VillageRecipe.FromJson("""{"version":13,"seed":3}""").Paving);
    }

    [Fact]
    public void RowsCanBeDrawnIntoAnyVillage()
    {
        SketchShape road = new(SketchKind.Road, [new(-100, 0), new(0, 4), new(100, 0)]), rows = new(SketchKind.Rows, [new(-45, 10), new(45, 10), new(45, 66), new(-45, 66)]);
        var plan = Planner.Plan(new VillageRecipe { Seed = 3, Homes = 30, Shape = VillageShape.Drawn, Sketch = new Sketch([road, rows]) });
        Assert.InRange(plan.Plots.Count(p => p.Kind == PlotKind.Rowhouse), 12, 30);
        Assert.Contains(plan.Buildings, b => b.Plan.Kind == BuildingKind.Chapel);
        var tiny = Planner.Plan(new VillageRecipe { Seed = 3, Shape = VillageShape.Drawn, Sketch = new Sketch([road, new(SketchKind.Rows, [new(10, 20), new(20, 20), new(20, 30)])]) });
        Assert.Contains(tiny.Notes, n => n.Contains("too small", StringComparison.Ordinal));
        // Without any road the rows still have streets of their own.
        Assert.True(Planner.Plan(new VillageRecipe { Seed = 3, Shape = VillageShape.Drawn, Sketch = new Sketch([rows]) }).Homes > 5);
    }

    [Theory, InlineData(StreetPaving.Earth, false), InlineData(StreetPaving.Cobbles, true), InlineData(StreetPaving.Logs, false)]
    public void PavingIsWhatWasAskedFor(StreetPaving paving, bool cobbled)
    {
        foreach (var place in new[] { Settlement.Village, Settlement.Town })
            Assert.Equal(cobbled, Planner.Plan(new VillageRecipe { Seed = 2, Settlement = place, Paving = paving }).Paved);
    }
}
