using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

public class WallTests
{
    public static IEnumerable<object[]> Places()
    {
        foreach (var wall in Enum.GetValues<CityWall>().Where(w => w != CityWall.None))
            foreach (var place in Enum.GetValues<Settlement>())
                foreach (var shape in new[] { VillageShape.Street, VillageShape.Crossroads, VillageShape.Ring, VillageShape.LongGreen, VillageShape.Market })
                    yield return [wall, place, shape];
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<VillageRecipe, VillagePlan> Plans = new();

    /// <summary>Two seeds, with and without a stream, and only places that found room for their wall.</summary>
    private static IEnumerable<(string Name, VillagePlan Plan, Rampart Wall)> Walled(CityWall wall, Settlement place, VillageShape shape)
    {
        for (ulong seed = 1; seed <= 2; seed++)
            foreach (bool stream in new[] { false, true })
            {
                var plan = Plans.GetOrAdd(VillageRecipe.Usual(place) with { CityWall = wall, Shape = shape, Seed = seed, Stream = stream, Style = "medieval" }, r => Planner.Plan(r));
                if (plan.Rampart is { } found) yield return ($"seed {seed}{(stream ? " with a stream" : "")}", plan, found);
            }
    }

    [Theory, MemberData(nameof(Places))]
    public void NearlyEveryPlaceGetsItsWall(CityWall wall, Settlement place, VillageShape shape) => Assert.InRange(Walled(wall, place, shape).Count(), 3, 4);

    [Theory, MemberData(nameof(Places))]
    public void ItGoesAroundEverybodyAndThroughNothing(CityWall wall, Settlement place, VillageShape shape)
    {
        foreach (var (name, plan, found) in Walled(wall, place, shape))
        {
            foreach (var plot in plan.Plots.Where(p => p.Kind is not (PlotKind.Windmill or PlotKind.Watermill)))
                Assert.All(plot.Area.Corners(), p => Assert.True(found.Ring.Contains(p), $"{name}: a {plot.Kind} is left outside"));
            foreach (var solid in found.Solids())
            {
                Assert.All(solid.Corners(), p => Assert.True(plan.Terrain.Inside(p, 0), $"{name}: the wall leaves the land"));
                Assert.DoesNotContain(plan.Buildings, b => b.Footprint.Overlaps(solid));
                Assert.DoesNotContain(plan.Bridges, b => b.Area.Overlaps(solid));
            }
            foreach (var (from, to) in found.Runs)
                for (float t = 0; t <= 1; t += 0.05f) Assert.False(plan.IsWet(Vector2.Lerp(from, to, t)), $"{name}: the wall stands in the water");
        }
    }

    [Theory, MemberData(nameof(Places))]
    public void ItHasNoHolesExceptGates(CityWall wall, Settlement place, VillageShape shape)
    {
        foreach (var (name, _, found) in Walled(wall, place, shape))
        {
            // Every stretch ends where another one or a gate begins.
            var ends = found.Runs.SelectMany(r => new[] { r.From, r.To }).Concat(found.Gates.SelectMany(g => new[] { g.Left, g.Right })).ToList();
            for (int i = 0; i < ends.Count; i++) Assert.True(ends.Where((_, j) => j != i).Any(e => Vector2.Distance(e, ends[i]) < 0.1f), $"{name}: a loose end at {ends[i]}");
        }
    }

    [Theory, MemberData(nameof(Places))]
    public void RoadsAndStreamsPassThroughGates(CityWall wall, Settlement place, VillageShape shape)
    {
        foreach (var (name, plan, found) in Walled(wall, place, shape))
        {
            Check(plan.Streets, GateKind.Street);
            Check(plan.Tracks, GateKind.Track);
            Check(plan.Watercourses.Select(w => w.Line), GateKind.Water);

            void Check(IEnumerable<Polyline> lines, GateKind kind)
            {
                foreach (var line in lines)
                    for (float s = 0.5f; s <= line.Length; s += 0.5f)
                    {
                        Vector2 a = line.At(s - 0.5f).Position, b = line.At(s).Position;
                        if (found.Ring.Contains(a) == found.Ring.Contains(b)) continue;
                        Assert.True(found.Gates.Any(g => g.Kind == kind && Vector2.Distance(g.Area.Center, b) < g.Passage / 2 + 1), $"{name}: no {kind} gate at {b}");
                    }
            }
        }
    }

    [Theory, MemberData(nameof(Places))]
    public void EveryDoorCanStillBeReached(CityWall wall, Settlement place, VillageShape shape)
    {
        foreach (var (name, plan, _) in Walled(wall, place, shape))
        {
            var walk = new Walkability(plan);
            Assert.All(plan.Buildings, b => Assert.True(walk.CanReach(b), $"{name}: nobody gets to {b.Plan.Name}"));
        }
    }

    [Theory, MemberData(nameof(Places))]
    public void NothingFloatsAndNothingGrowsInGates(CityWall wall, Settlement place, VillageShape shape)
    {
        foreach (var (name, plan, found) in Walled(wall, place, shape))
        {
            var ground = new VillageTests.GroundMesh(plan.Terrain.BuildMesh(0.05f), plan.Terrain.Size);
            foreach (var i in plan.Instances.Where(i => plan.Catalog.Models[i.Model].Kind == ModelKind.Wall))
            {
                var model = plan.Catalog.Models[i.Model];
                if (!model.Name.StartsWith("WallPanel", StringComparison.Ordinal) && !model.Name.StartsWith("WallTower", StringComparison.Ordinal)) continue;
                float deep = model.Lods[0].Mesh.Vertices.Min(v => v.Position.Y);
                foreach (var v in model.Lods[0].Mesh.Vertices.Where(v => v.Position.Y < deep + 0.05f))
                {
                    var p = Vector3.Transform(v.Position * i.Scale, i.Rotation) + i.Position;
                    Assert.True(p.Y < ground.HeightAt(new Vector2(p.X, p.Z)), $"{name}: {model.Name} hangs in the air at {p}");
                }
            }
            foreach (var gate in found.Gates.Where(g => g.Kind != GateKind.Water))
                Assert.DoesNotContain(plan.Instances, i => plan.Catalog.Models[i.Model].Kind is ModelKind.Nature or ModelKind.Prop && Vector2.Distance(new(i.Position.X, i.Position.Z), gate.Area.Center) < gate.Passage / 2);
        }
    }

    [Fact]
    public void ModelsAreSoundAndGetCheaper()
    {
        foreach (var wall in Enum.GetValues<CityWall>().Where(w => w != CityWall.None))
            foreach (float height in new[] { 0.7f, 1, 1.5f })
            {
                var catalog = new Catalog(new VillageRecipe { CityWall = wall, WallHeight = height }.Checked(), BuildingStyle.All.First(s => s.Id == "medieval"));
                int[] ids = [catalog.WallPanel(0), catalog.WallPanel(1), catalog.WallJoint(), catalog.WallTower(), catalog.WallGate(GateKind.Street, 5.1f), catalog.WallGate(GateKind.Track, 2.8f), catalog.WaterGate(4, 1.5f), catalog.WaterGate(12, 0.75f)];
                foreach (var m in ids.Select(i => catalog.Models[i]))
                {
                    Assert.All(m.Lods, l => VillageTests.CheckMesh($"{wall} {height} {m.Name}", l.Mesh));
                    for (int i = 1; i < m.Lods.Count; i++) Assert.True(m.Lods[i].Mesh.TriangleCount <= m.Lods[i - 1].Mesh.TriangleCount, $"{wall} {m.Name}: {string.Join(", ", m.Lods.Select(l => l.Mesh.TriangleCount))}");
                    Assert.True(m.Lods[2].Mesh.TriangleCount <= m.Lods[0].Mesh.TriangleCount * 0.7f, $"{wall} {m.Name} stays expensive far away");
                }
                Assert.InRange(catalog.Models[ids[0]].Lods[0].Mesh.TriangleCount, 20, (int)(260 * MathF.Max(height, 1))); // a higher wall takes more logs
                Assert.InRange(catalog.Models[ids[0]].Lods[2].Mesh.TriangleCount, 4, 80);
                Assert.InRange(catalog.Models[ids[4]].Lods[0].Mesh.TriangleCount, 200, 2200);
            }
    }

    [Fact]
    public void AWallAddsFewDrawCalls()
    {
        var town = VillageRecipe.Usual(Settlement.Town) with { Style = "medieval", Seed = 2 };
        foreach (var wall in Enum.GetValues<CityWall>().Where(w => w != CityWall.None))
        {
            VillageCost(Village.Generate(town, 512), out int before, out _);
            VillageCost(Village.Generate(town with { CityWall = wall }, 512), out int after, out int walls);
            Assert.InRange(after - before, 1, 9);
            Assert.InRange(walls, 5_000, 90_000);
        }

        static void VillageCost(Village v, out int models, out int triangles)
        {
            var used = v.Plan.Instances.Select(i => i.Model).Distinct().ToList();
            models = used.Count;
            triangles = v.Plan.Instances.Where(i => v.Models[i.Model].Kind == ModelKind.Wall).Sum(i => v.Models[i.Model].Lods[0].Mesh.TriangleCount);
        }
    }

    [Fact]
    public void WithoutOneNothingChanges()
    {
        Assert.Equal(CityWall.None, VillageRecipe.FromJson("""{"version":7,"seed":3}""").CityWall);
        Assert.Null(Planner.Plan(new VillageRecipe { Seed = 3 }).Rampart);
        Assert.Equal(CityWall.Brick, VillageRecipe.FromJson(new VillageRecipe { CityWall = CityWall.Brick }.ToJson()).CityWall);
        Assert.Throws<FormatException>(() => new VillageRecipe { CityWall = (CityWall)9 }.Checked());
        var recipe = new VillageRecipe { Homes = 4 };
        Image plain = Village.Generate(recipe, 512).Atlas, logs = Village.Generate(recipe with { CityWall = CityWall.Palisade }, 512).Atlas, bricks = Village.Generate(recipe with { CityWall = CityWall.Brick }, 512).Atlas;
        int Differs(Image a, Image b) => Enumerable.Range(0, a.Width * a.Height).Count(i => a.Get(i % a.Width, i / a.Width) != b.Get(i % a.Width, i / a.Width));
        Assert.Equal(0, Differs(plain, logs));
        // Its own corner of the atlas, and nothing else.
        Assert.InRange(Differs(plain, bricks), 1000, (int)(Atlas.Masonry.W * Atlas.Masonry.H / 4) + 1);
    }
}
