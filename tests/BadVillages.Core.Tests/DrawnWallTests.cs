using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

public class DrawnWallTests
{
    private static SketchShape Around(float radius, int corners, Vector2 centre = default, float turn = 0.3f) =>
        new(SketchKind.Wall, Enumerable.Range(0, corners).Select(i => centre + radius * new Vector2(MathF.Cos(MathF.Tau * i / corners + turn), MathF.Sin(MathF.Tau * i / corners + turn))));

    private static readonly SketchShape Road = new(SketchKind.Road, [new(-100, -4), new(-30, 3), new(30, -3), new(100, 4)]);

    private static VillagePlan Plan(CityWall kind, params SketchShape[] shapes) =>
        Planner.Plan(new VillageRecipe { Seed = 5, Relief = 5, Style = "medieval", CityWall = kind }.Drawn(new Sketch(shapes)) with { CityWall = kind });

    public static IEnumerable<object[]> Walls() => Enum.GetValues<CityWall>().Where(w => w != CityWall.None).Select(w => new object[] { w });

    [Theory, MemberData(nameof(Walls))]
    public void ItStandsWhereItWasDrawn(CityWall kind)
    {
        var drawn = Around(58, 7);
        var plan = Plan(kind, Road, new(SketchKind.Track, [new(0, 0), new(5, 100)]), drawn);
        var wall = Assert.IsType<Rampart>(plan.Rampart);
        Assert.Equal(kind, wall.Kind);
        var line = drawn.ToLine();
        // Beside a gate the wall may cut a corner.
        Assert.All(wall.Runs, r => Assert.True(line.Closest((r.From + r.To) / 2).Distance < 3, $"{r} is off the line"));
        Assert.Equal(2, wall.Gates.Count(g => g.Kind == GateKind.Street));
        Assert.Equal(1, wall.Gates.Count(g => g.Kind == GateKind.Track));
        Assert.DoesNotContain(plan.Notes, n => n.Contains("wall", StringComparison.Ordinal));
        Sound(plan);
        Assert.True(plan.Plots.Count(p => wall.Ring.Contains(p.Area.Center)) >= 4);
    }

    [Fact]
    public void WaterAndSlantingRoadsLeaveGaps()
    {
        var pond = new SketchShape(SketchKind.Pond, [new(40, 40), new(62, 40), new(62, 62), new(40, 62)]);
        var plan = Plan(CityWall.Fieldstone, Road, pond, new(SketchKind.Wall, [new(-50, -50), new(50, -50), new(50, 52), new(-50, 52)]));
        Assert.NotNull(plan.Rampart);
        if (plan.Ponds.Count > 0) Assert.Contains(plan.Notes, n => n.Contains("gap", StringComparison.Ordinal));
        Sound(plan);
        // The wall runs along the road for a while.
        plan = Plan(CityWall.Brick, Road, new(SketchKind.Wall, [new(-60, -1), new(60, 1), new(50, 60), new(-50, 60)]));
        Assert.NotNull(plan.Rampart);
        Assert.Contains(plan.Notes, n => n.Contains("gap", StringComparison.Ordinal));
        Sound(plan);
    }

    [Fact]
    public void AnyScribbleGivesAVillage()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var random = new Random(seed);
            Vector2 Any() => new(random.NextSingle() * 240 - 120, random.NextSingle() * 240 - 120);
            var wall = random.Next(2) == 0 ? new SketchShape(SketchKind.Wall, Enumerable.Range(0, random.Next(3, 9)).Select(_ => Any())) : Around(random.Next(4, 95), random.Next(3, 20), Any() / 4);
            Sound(Plan((CityWall)(1 + seed % 4), Road, new(SketchKind.Track, [Any(), Any()]), new(SketchKind.Stream, [Any(), Any()]), wall));
        }
        Assert.Contains(Plan(CityWall.Brick, Road, Around(5, 4)).Notes, n => n.Contains("too small", StringComparison.Ordinal));
        Assert.Contains(Plan(CityWall.Brick, Road, new SketchShape(SketchKind.Wall, [new(-50, -50), new(50, 50), new(50, -50), new(-50, 50)])).Notes, n => n.Contains("crosses itself", StringComparison.Ordinal));
        Assert.Contains(Plan(CityWall.None, Road, Around(50, 6)).Notes, n => n.Contains("not built", StringComparison.Ordinal));
    }

    private static void Sound(VillagePlan plan)
    {
        var walk = new Walkability(plan);
        Assert.All(plan.Buildings, b => Assert.True(walk.CanReach(b), $"nobody gets to {b.Plan.Name}"));
        if (plan.Rampart is not { } wall) return;
        foreach (var solid in wall.Solids())
        {
            Assert.All(solid.Corners(), p => Assert.True(plan.Terrain.Inside(p, 0)));
            Assert.DoesNotContain(plan.Buildings, b => b.Footprint.Overlaps(solid));
            Assert.DoesNotContain(plan.Bridges, b => b.Area.Overlaps(solid));
        }
        foreach (var (from, to) in wall.Runs)
            for (float t = 0; t <= 1; t += 0.05f)
            {
                var p = Vector2.Lerp(from, to, t);
                Assert.False(plan.IsWet(p), $"in the water at {p}");
                Assert.True(plan.Streets.All(s => s.Closest(p).Distance > plan.Recipe.StreetWidth / 2), $"on the road at {p}");
            }
    }

    [Fact]
    public void DrawingOneTurnsItOnAndDeletingItTurnsItOff()
    {
        var bare = new Sketch([Road]);
        var with = new VillageRecipe().Drawn(bare.With(Around(50, 6)));
        Assert.NotEqual(CityWall.None, with.CityWall);
        Assert.Equal(CityWall.None, with.Drawn(bare).CityWall);
        Assert.Equal(CityWall.Brick, (with with { CityWall = CityWall.Brick }).Drawn(with.Sketch!.With(0, Road)).CityWall);
        // One that was switched off stays off while its drawing changes, and one around the village has nothing to do with drawings.
        Assert.Equal(CityWall.None, (with with { CityWall = CityWall.None }).Drawn(bare.With(Around(40, 6))).CityWall);
        Assert.Equal(CityWall.Brick, new VillageRecipe { CityWall = CityWall.Brick }.Drawn(bare).CityWall);
        Assert.Equal(with, VillageRecipe.FromJson(with.ToJson()));
        Assert.Single(with.Sketch!.With(Around(30, 5)).Of(SketchKind.Wall));
        Assert.Throws<FormatException>(() => new Sketch([Around(30, 5), Around(50, 5)]));
    }

    [Theory, MemberData(nameof(Walls))]
    public void AWallAroundTheVillageCanBeTraced(CityWall kind)
    {
        for (ulong seed = 1; seed <= 3; seed++)
        {
            var recipe = new VillageRecipe { Seed = seed, Shape = VillageShape.Crossroads, CityWall = kind, Style = "medieval" };
            var plan = Planner.Plan(recipe);
            if (plan.Rampart is not { } before) continue;
            var drawn = Planner.Plan(recipe.Drawn(plan.Sketch.With(before.ToShape())));
            var after = Assert.IsType<Rampart>(drawn.Rampart);
            Assert.InRange(after.Ring.Area / before.Ring.Area, 0.95f, 1.05f);
            Assert.Equal(before.Gates.Count(g => g.Kind == GateKind.Street), after.Gates.Count(g => g.Kind == GateKind.Street));
            Sound(drawn);
        }
    }

    [Fact]
    public void AStrokeOfTheHandBecomesAFewStraightWalls()
    {
        var circle = Enumerable.Range(0, 200).Select(i => 60 * new Vector2(MathF.Cos(i * MathF.Tau / 200), MathF.Sin(i * MathF.Tau / 200))).ToList();
        var wall = SketchShape.Freehand(SketchKind.Wall, circle);
        Assert.InRange(wall.Points.Count, 6, 24);
        Assert.InRange(wall.ToArea().Area, 9500, 11400);
    }
}
