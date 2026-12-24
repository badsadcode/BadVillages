using System.Numerics;
using BadVillages.Core;
using Xunit;

namespace BadVillages.Core.Tests;

public class PortTests
{
    private static VillageRecipe Port(ulong seed, Settlement place = Settlement.Village) => VillageRecipe.Usual(place, VillageShape.Port) with { Seed = seed };
    private static int Count(VillagePlan plan, string model) => plan.Instances.Count(i => plan.Catalog.Models[i.Model].Name.StartsWith(model, StringComparison.Ordinal));

    [Theory, InlineData(Settlement.Hamlet), InlineData(Settlement.Village), InlineData(Settlement.Town)]
    public void EveryPortHasWhatShipsNeed(Settlement place)
    {
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var plan = Planner.Plan(Port(seed, place) with { Style = BuildingStyle.All[(int)seed % BuildingStyle.All.Count].Id });
            string at = $"{place} {seed}";
            Assert.True(plan.Quay is not null, at);
            var quay = plan.Quay;
            Assert.True(quay.Mole is not null, at + " mole");
            Assert.Equal(1, Count(plan, "Lighthouse"));
            Assert.Equal((int)plan.Recipe.Cranes, Count(plan, "Crane"));
            Assert.Contains(plan.Piers, p => p.Quay);
            Assert.True(plan.Homes >= plan.Recipe.Homes * 0.6f, $"{at}: {plan.Homes} homes");
            var stores = plan.Plots.Where(p => p.Kind == PlotKind.Warehouse).ToList();
            Assert.True(stores.Count >= plan.Recipe.Warehouses * 0.6f, $"{at}: {stores.Count} warehouses");
            Assert.All(stores, p => Assert.InRange(quay.Distance(p.Area.Center), Quay.Apron, 75));
            Assert.All(plan.Plots, p => Assert.All(p.Area.Corners(), c => Assert.True(quay.Distance(c) > Quay.Apron - 0.5f, at)));
            if (plan.Plots.FirstOrDefault(p => p.Kind == PlotKind.Tavern) is { } tavern) Assert.InRange(quay.Distance(tavern.Area.Center), Quay.Apron, 80);

            // Everybody gets from the street to the edge and out to the light.
            var walk = new Walkability(plan);
            Assert.All(quay.Pieces, p => Assert.True(walk.CanReach(p.ToWorld(0, 1.4f)), at + " quay"));
            Assert.True(walk.CanReach(quay.Mole!.Area.ToWorld(quay.Mole.Shelter * 0.8f, quay.Mole.Area.Half.Y - 1)), at + " mole");
            Assert.All(plan.Piers.Where(p => p.Quay), p => Assert.True(walk.CanReach(p.Area.ToWorld(0, p.Area.Half.Y - 1)), at + " jetty"));
        }
    }

    [Fact]
    public void MasonryHasNoHolesAndNoGroundInFrontOfIt()
    {
        foreach (var place in Enum.GetValues<Settlement>())
            for (ulong seed = 1; seed <= 6; seed++)
            {
                var plan = Planner.Plan(Port(seed, place));
                var quay = plan.Quay!;
                var ground = new VillageTests.GroundMesh(plan.Terrain.BuildMesh(0.05f), plan.Terrain.Size);
                for (float s = 1; s < quay.Length - 1; s += 0.5f)
                {
                    var (p, _) = quay.Edge.At(s);
                    var land = plan.Sea!.Inland(p);
                    // Every step from the edge to the street is on stones or on ground at the same height.
                    for (float back = 0.3f; back < Quay.Apron - 1; back += 0.35f)
                    {
                        var at = p + land * back;
                        if (plan.Watercourses.Any(w => w.Distance(at) < 4)) continue;
                        if (!quay.Holds(at)) Assert.InRange(ground.HeightAt(at), quay.Top - 0.3f, quay.Top + 0.05f);
                        else Assert.True(ground.HeightAt(at) < quay.Top + 0.01f, $"{place} {seed}: ground above the stones at {at}");
                    }
                    if (s > 5 && s < quay.Length - 5) Assert.True(ground.HeightAt(p - land * 1.5f) < plan.Sea.Level - 0.5f, $"{place} {seed}: no water at {s}");
                }
                // Jetties and the mole start on the stones, all across, and there is something to stand on every step of the way out.
                foreach (var way in plan.Piers.Where(p => p.Quay).Select(p => p.Area).Append(quay.Mole!.Area))
                    foreach (float x in new[] { -0.9f, 0, 0.9f })
                    {
                        float z = -way.Half.Y;
                        Vector2 a = way.ToWorld(way.Half.X * x, z), b = way.ToWorld(way.Half.X * x, -z);
                        Assert.True(quay.Edge.Closest(a).Distance < 0.5f || quay.Edge.Closest(b).Distance < 0.5f || quay.Holds(a) || quay.Holds(b), $"{place} {seed}: a gap beside the quay at {a}");
                    }
                // Neighbours touch, along the quay and along the mole.
                foreach (var (a, b) in quay.Pieces.Zip(quay.Pieces.Skip(1))) if (a.Yaw == b.Yaw) Assert.InRange(Vector2.Distance(a.Center, b.Center), 0, a.Half.X + b.Half.X + 0.01f);
            }
    }

    [Fact]
    public void ShipsFloatBesideEachOther()
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var plan = Planner.Plan(Port(seed, Settlement.Town) with { Boats = 1 });
            var ships = plan.Instances.Where(i => plan.Catalog.Models[i.Model].Name.StartsWith("CargoShip", StringComparison.Ordinal)).ToList();
            Assert.True(ships.Count >= 2, $"seed {seed}: {ships.Count}");
            foreach (var ship in ships)
                foreach (float z in new[] { -6f, 0, 6 })
                {
                    var p = Vector3.Transform(new Vector3(0, 0, z), ship.Rotation) + ship.Position;
                    Assert.True(plan.Terrain.HeightAt(new Vector2(p.X, p.Z)) < plan.Sea!.Level - 1.2f);
                    Assert.False(plan.Quay!.Holds(new Vector2(p.X, p.Z)));
                }
            foreach (var (a, b) in from a in ships from b in ships where a != b select (a, b)) Assert.True(Vector3.Distance(a.Position, b.Position) > 6);
        }
    }

    [Fact]
    public void NoSliderSinksThePort()
    {
        foreach (float size in new[] { 120f, 160, 320 })
            foreach (float homes in new[] { 3f, 26, 90 })
                foreach (float beach in new[] { VillageParameters.All.First(p => p.Key == "beach").Min, VillageParameters.All.First(p => p.Key == "beach").Max })
                    foreach (float share in new[] { VillageParameters.All.First(p => p.Key == "seashare").Min, VillageParameters.All.First(p => p.Key == "seashare").Max })
                    {
                        var plan = Planner.Plan(Port(3) with { Size = size, Homes = homes, Beach = beach, SeaShare = share, Relief = 30, Stream = size > 150, CityWall = CityWall.Palisade });
                        Assert.True(plan.Quay is not null, $"{size} m, {homes} homes, beach {beach}, sea {share}");
                    }
    }

    [Fact]
    public void ModelsAreSoundAndGetCheaper()
    {
        foreach (var style in BuildingStyle.All)
        {
            var catalog = new Catalog(Port(1) with { Style = style.Id }, style);
            catalog.NeedShore();
            catalog.NeedPort();
            int[] ids = [catalog.QuayPiece(0), catalog.QuayPiece(1), catalog.QuayCorner(), catalog.MolePiece(), catalog.MoleHead(), catalog.Lighthouse(), catalog.CargoShip(0), catalog.CargoShip(1), .. new[] { "Crane", "CargoCrates", "CargoBarrels", "CargoSacks", "CargoTimber" }.Select(catalog.Cargo), .. catalog.Warehouses];
            foreach (var m in ids.Select(i => catalog.Models[i]))
            {
                Assert.All(m.Lods, l => VillageTests.CheckMesh($"{style.Id} {m.Name}", l.Mesh));
                for (int i = 1; i < m.Lods.Count; i++) Assert.True(m.Lods[i].Mesh.TriangleCount < m.Lods[i - 1].Mesh.TriangleCount, $"{style.Id} {m.Name}");
            }
        }
    }

    [Fact]
    public void WarehousesCanBeEntered()
    {
        foreach (var style in BuildingStyle.All)
            for (ulong seed = 1; seed <= 25; seed++)
            {
                var building = BuildingPlan.Warehouse(style, Port(seed) with { Style = style.Id }, "WarehouseA", seed);
                var inside = InteriorPlanner.Plan(building, seed);
                Assert.Equal(building.Hall.Storeys, inside.Rooms.Count);
                Assert.All(inside.Rooms, r => Assert.Equal(RoomUse.Store, r.Use));
                Assert.Equal(building.Hall.Storeys > 1, inside.Stair is not null);
                Assert.True(inside.Furnishings.Count >= 4, $"{style.Id} {seed}: {inside.Furnishings.Count}");
            }
    }

    [Fact]
    public void AQuayCanBeDrawnAlongAnyCoast()
    {
        SketchShape road = new(SketchKind.Road, [new(-100, -20), new(0, -16), new(100, -20)]), coast = new(SketchKind.Coast, [new(-100, 22), new(-40, 18), new(40, 20), new(100, 24)]), quay = new(SketchKind.Quay, [new(-35, 14), new(5, 10), new(38, 15)]);
        VillagePlan Draw(params SketchShape[] shapes) => Planner.Plan(new VillageRecipe { Seed = 3, Shape = VillageShape.Drawn, Sketch = new Sketch(shapes) });
        var plan = Draw(road, coast, quay);
        Assert.NotNull(plan.Quay);
        Assert.Equal(0, plan.Sea!.Distance(new Vector2(5, 10)), 0.6f);
        Assert.True(Count(plan, "Warehouse") + plan.Plots.Count(p => p.Kind == PlotKind.Warehouse) > 0);
        // Either way round, and around an island.
        Assert.NotNull(Draw(road, coast, new(SketchKind.Quay, quay.Points.Reverse())).Quay);
        var circle = Enumerable.Range(0, 13).Select(i => new Vector2(MathF.Cos(i * MathF.Tau / 12), MathF.Sin(i * MathF.Tau / 12)) * 60).ToList();
        circle[^1] = circle[0];
        var island = Draw(new(SketchKind.Road, [new(-45, 0), new(45, 0)]), new(SketchKind.Coast, circle), new(SketchKind.Quay, [new(-20, 54), new(20, 54)]));
        Assert.NotNull(island.Quay);
        Assert.True(island.Sea!.Distance(Vector2.Zero) > 0);
        // What cannot work says so, and leaves a village behind.
        Assert.Contains(Draw(road, quay).Notes, n => n.Contains("needs a coast", StringComparison.Ordinal));
        Assert.Contains(Draw(road, coast, new(SketchKind.Quay, [new(0, 18), new(6, 18)])).Notes, n => n.Contains("too short", StringComparison.Ordinal));
        Assert.Throws<FormatException>(() => new Sketch([coast, quay, quay]));
        Assert.Single(new Sketch([coast, quay]).With(new SketchShape(SketchKind.Quay, [new(0, 0), new(30, 0)])).Of(SketchKind.Quay));
    }

    [Fact]
    public void SettingsAreKeptAndCanBeSwitchedOff()
    {
        var port = Port(4);
        Assert.Equal(port, VillageRecipe.FromJson(port.ToJson()));
        var before = new VillageRecipe { Seed = 5, Homes = 22 };
        Assert.Equal(before, before.Shaped(VillageShape.Port).Shaped(VillageShape.Street));
        var bare = Planner.Plan(port with { Lighthouse = false, Cranes = 0, Warehouses = 0, Boats = 0, Piers = 0, Props = 0 });
        Assert.NotNull(bare.Quay);
        Assert.Null(bare.Quay.Mole);
        Assert.All(new[] { "Crane", "Lighthouse", "CargoShip", "Mole", "CargoCrates" }, m => Assert.Equal(0, Count(bare, m)));
        // Without a quay these settings do nothing.
        var shore = VillageRecipe.Usual(Settlement.Village, VillageShape.Shore);
        Assert.Equal(Planner.Plan(shore).Instances, Planner.Plan(shore with { Lighthouse = false, Cranes = 4, Warehouses = 9 }).Instances);
    }
}
