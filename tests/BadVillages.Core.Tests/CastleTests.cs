using System.Numerics;
using BadVillages.Core;
using Xunit;

namespace BadVillages.Core.Tests;

public class CastleTests
{
    private static readonly CityWall[] Kinds = [.. Enum.GetValues<CityWall>().Where(k => k != CityWall.None)];
    private static VillageRecipe Town(ulong seed, Settlement place = Settlement.Village) => VillageRecipe.Usual(place, VillageShape.Castle) with { Seed = seed, CastleWall = Kinds[(int)seed % Kinds.Length] };
    private static IEnumerable<PlacedBuilding> Courtyard(VillagePlan plan) => plan.Buildings.Where(b => plan.Plots.Any(p => p.Id == b.Plot && p.Kind == PlotKind.Castle));

    [Theory, InlineData(Settlement.Hamlet), InlineData(Settlement.Village), InlineData(Settlement.Town)]
    public void EveryCastleHasAKeepBehindItsWalls(Settlement place)
    {
        for (ulong seed = 1; seed <= 15; seed++)
        {
            var plan = Planner.Plan(Town(seed, place) with { Style = BuildingStyle.All[(int)seed % BuildingStyle.All.Count].Id });
            string at = $"{place} {seed}: {string.Join(" ", plan.Notes)}";
            Assert.True(plan.Castle?.Wall is not null, at);
            var (castle, wall) = (plan.Castle, plan.Castle.Wall);
            Assert.Contains(wall.Gates, g => g.Kind == GateKind.Street);
            Assert.True(wall.Towers.Count >= 4, at);
            var inside = Courtyard(plan).ToList();
            Assert.True(inside.Count(b => b.Plan.Kind == BuildingKind.Keep) == 1, at);
            Assert.True(inside.Any(b => b.Plan.Kind == BuildingKind.Barn), at + " stable");
            Assert.True(plan.Homes >= plan.Recipe.Homes * 0.5f, $"{at} {plan.Homes} homes");
            var walk = new Walkability(plan);
            foreach (var b in inside)
            {
                Assert.True(walk.CanReach(b), $"{at} {b.Plan.Name}");
                Assert.All(b.Footprint.Corners(), c => Assert.True(castle.Area.Contains(c), at));
                Assert.DoesNotContain(wall.Solids(), s => s.Overlaps(b.Footprint));
                Assert.InRange(b.Floor, castle.Level - 0.1f, castle.Level + 0.6f);
            }
            // The town stays outside, and looks up.
            Assert.All(plan.Buildings.Except(inside), b => Assert.False(castle.Area.Contains(b.Footprint.Center), at));
        }
    }

    [Fact]
    public void AKeepCanBeClimbedToItsRoof()
    {
        foreach (var style in BuildingStyle.All)
            foreach (var place in Enum.GetValues<Settlement>())
                for (ulong seed = 1; seed <= 10; seed++)
                {
                    var building = BuildingPlan.Keep(style, Town(seed, place) with { Style = style.Id }, seed);
                    var plan = InteriorPlanner.Plan(building, seed);
                    string at = $"{style.Id} {place} {seed}";
                    var hall = plan.Hall;
                    Assert.Equal(Enumerable.Range(0, hall.Storeys), plan.Flights.Select(f => f.From));
                    for (int storey = 0; storey < hall.Storeys; storey++)
                    {
                        var arrive = storey == 0 ? plan.Door : plan.To(storey)!.Head;
                        var walk = new RoomWalk(plan, storey, arrive);
                        Assert.True(walk.Near(arrive, 0.1f), at);
                        Assert.True(walk.Near(plan.To(storey + 1)!.Foot), $"{at}: stair {storey} cannot be reached");
                        var things = plan.Furnishings.Where(f => f.Storey == storey).ToList();
                        Assert.True(things.Count >= 4, $"{at}: {things.Count} things on storey {storey}");
                        Assert.All(things, f => Assert.True(walk.Near(f.Use), $"{at}: {f.Model}"));
                        var solids = plan.Solids(storey).ToList();
                        for (int i = 0; i < solids.Count; i++) for (int j = i + 1; j < solids.Count; j++) Assert.False(solids[i].Overlaps(solids[j]), $"{at}: things stand in each other on storey {storey}");
                    }
                    foreach (var name in (string[])["LongTable", "HighSeat", "Bed"]) Assert.True(plan.Furnishings.Any(f => f.Model == name), $"{at}: no {name}");
                }
    }

    [Fact]
    public void WallsAreThickAndOpeningsGoThroughThem()
    {
        foreach (var kind in Kinds)
        {
            var recipe = Town(1) with { CastleWall = kind };
            var style = BuildingStyle.Find(recipe.Style);
            var interior = Interior.Build(BuildingPlan.Keep(style, recipe, 5), style, 5);
            var hall = interior.Plan.Hall;
            var shell = interior.Parts.Select(p => p.Mesh).ToList();
            foreach (var part in interior.Parts) VillageTests.CheckMesh($"{kind} {part.Name}", part.Mesh);
            foreach (var o in hall.Openings)
            {
                var wall = BuildingMesher.WallOf(o.Face, hall.Width, hall.Depth, o.Storey * hall.WallHeight);
                float x = o.Kind == OpeningKind.Window ? 0.2f * o.Width : 0;
                Assert.False(InteriorTests.Blocked(shell, wall.At(o.Along + x, o.Sill + 0.3f * o.Height, 0.2f), wall.At(o.Along + x, o.Sill + 0.3f * o.Height, -hall.Thickness - 0.05f)), $"{kind}: a {o.Kind} on storey {o.Storey} is walled up");
                // Whoever stands on the sill sees the wall on both sides.
                Assert.True(InteriorTests.Blocked(shell, wall.At(o.Along, o.Sill + 0.3f * o.Height, -hall.Thickness / 2), wall.At(o.Along + o.Width / 2 + 0.05f, o.Sill + 0.3f * o.Height, -hall.Thickness / 2)), $"{kind}: a {o.Kind} shows the inside of the wall");
            }
            foreach (var stair in interior.Plan.Flights)
                for (int i = 1; i < 10; i++)
                {
                    float t = i / 10f;
                    var at = new Vector3(stair.Up > 0 ? stair.Area.MinX + stair.Area.Width * t : stair.Area.MaxX - stair.Area.Width * t, hall.WallHeight * (stair.From + t) + 0.3f, stair.Area.Center.Y);
                    Assert.False(InteriorTests.Blocked(shell, at, at + Vector3.UnitY * 1.5f), $"{kind}: somebody hits their head on stair {stair.From}, {t:0.0} of the way up");
                }
        }
    }

    [Fact]
    public void ModelsAreSoundInEveryStyleAndGetSimplerFurtherAway()
    {
        foreach (var style in BuildingStyle.All)
            foreach (var kind in Kinds)
            {
                var village = Village.Generate(Town(2) with { Style = style.Id, CastleWall = kind });
                foreach (var m in village.Models.Where(m => m.Name is "Keep" or "GuardHouse" or "Stable" || m.Name.StartsWith("Castle", StringComparison.Ordinal)))
                {
                    foreach (var l in m.Lods) VillageTests.CheckMesh($"{style.Id} {kind} {m.Name}", l.Mesh);
                    if (!m.Name.StartsWith("Castle", StringComparison.Ordinal)) for (int i = 1; i < m.Lods.Count; i++) Assert.True(m.Lods[i].Mesh.TriangleCount < m.Lods[i - 1].Mesh.TriangleCount, $"{style.Id} {kind} {m.Name}");
                }
            }
    }

    [Fact]
    public void ACityWallTakesTheCastleIn()
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var plan = Planner.Plan(Town(seed, seed % 2 == 0 ? Settlement.Town : Settlement.Village) with { CityWall = Kinds[(int)(seed / 2) % Kinds.Length] });
            string at = $"{seed}: {string.Join(" ", plan.Notes)}";
            Assert.True(plan.Rampart is not null && plan.Castle?.Wall is not null, at);
            Assert.True(plan.Rampart.Ring.Contains(plan.Castle.Area.Centre), at);
            var walk = new Walkability(plan);
            Assert.All(Courtyard(plan), b => Assert.True(walk.CanReach(b), at));
        }
    }

    [Fact]
    public void ButtressesStandClearAgainstTheWalls()
    {
        foreach (var kind in Kinds)
            foreach (var city in (CityWall[])[CityWall.None, kind])
            {
                string at = $"{kind}, city wall {city}";
                var recipe = Town(3) with { CastleWall = kind, CityWall = city, Buttresses = 2 };
                var plan = Village.Generate(recipe).Plan;
                var wall = plan.Castle!.Wall!;
                Assert.True(wall.Buttresses.Count > 4, at);
                Assert.Equal(wall.Buttresses.Count, plan.Instances.Count(i => i.Model == plan.Catalog.Find("CastleButtress")));
                foreach (var buttress in wall.Buttresses)
                {
                    Assert.False(plan.Castle.Area.Contains(buttress.Center), at);
                    Assert.DoesNotContain(wall.Towers.Concat(wall.Gates.Select(g => g.Area)), o => o.Overlaps(buttress));
                    Assert.DoesNotContain(wall.Buttresses, o => o != buttress && o.Overlaps(buttress));
                    Assert.True(plan.ToWater(buttress.Center) > 0, at);
                    Assert.True(wall.Runs.Min(r => Rampart.Box(r.From, r.To, Rampart.Thickness(kind) / 2).Distance(buttress.ToWorld(0, -buttress.Half.Y))) < 0.05f, at);
                }
                Assert.Empty(Village.Generate(recipe with { Buttresses = 0 }).Plan.Castle!.Wall!.Buttresses);
            }
        // Castles saved before there were buttresses stay as they were.
        Assert.Equal(0, VillageRecipe.FromJson("""{ "version": 16, "shape": "castle" }""").Buttresses);
        Assert.True(VillageRecipe.FromJson("""{ "shape": "castle" }""").Buttresses > 0);
    }

    [Fact]
    public void ACastleCanBeDrawn()
    {
        SketchShape road = new(SketchKind.Road, [new(-90, 40), new(0, 35), new(90, 40)]), castle = new(SketchKind.Castle, [new(-28, -50), new(28, -50), new(28, -6), new(-28, -6)]);
        VillagePlan Draw(params SketchShape[] shapes) => Planner.Plan(new VillageRecipe { Seed = 3, Shape = VillageShape.Drawn, Sketch = new Sketch(shapes) });
        var plan = Draw(road, castle);
        Assert.Equal(4, plan.Castle!.Area.Points.Length);
        Assert.Contains(plan.Buildings, b => b.Plan.Kind == BuildingKind.Keep);
        // A street that somebody led through it is the one that gets the gates.
        var through = Draw(road, castle, new(SketchKind.Road, [new(0, 35), new(0, -28), new(0, -80)]));
        Assert.Equal(2, through.Castle!.Wall!.Gates.Count);
        // A stream around it is a moat, with a bridge to the gate.
        var moat = Draw(road, castle, new(SketchKind.Stream, [new(0, -62), new(40, -62), new(40, -28), new(40, 6), new(0, 6), new(-40, 6), new(-40, -28), new(-40, -62), new(0, -62)]));
        Assert.Single(moat.Bridges);
        Assert.True(new Walkability(moat).CanReach(moat.Buildings.Single(b => b.Plan.Kind == BuildingKind.Keep)));
        // What cannot work says so, and leaves a village behind.
        Assert.Contains(Draw(road, new SketchShape(SketchKind.Castle, [new(-8, -30), new(8, -30), new(0, -15)])).Notes, n => n.Contains("too small", StringComparison.Ordinal));
        Assert.Contains(Draw(road, new SketchShape(SketchKind.Castle, [new(-30, -50), new(30, -6), new(30, -50), new(-30, -6)])).Notes, n => n.Contains("cross", StringComparison.Ordinal));
        Assert.Throws<FormatException>(() => new Sketch([castle, castle]));
        Assert.Throws<FormatException>(() => new VillageRecipe { CastleWall = CityWall.None }.Checked());
    }
}
