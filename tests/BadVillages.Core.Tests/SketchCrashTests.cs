using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

/// <summary>Whatever somebody draws, they get a village or a note, never an exception.</summary>
public class SketchCrashTests
{
    [Fact]
    public void ACastleCanStandAtAnyDistanceFromARoad()
    {
        // Twelve metres is where the street to the gate would start and end at the same spot.
        for (float gap = 2; gap <= 18; gap += 0.5f)
        {
            SketchShape road = new(SketchKind.Road, [new(-90, 40), new(0, 40), new(90, 40)]);
            float front = 40 - gap;
            var plan = Planner.Plan(new VillageRecipe { Seed = 3, Shape = VillageShape.Drawn, Sketch = new Sketch([road, new(SketchKind.Castle, [new(-28, front - 44), new(28, front - 44), new(28, front), new(-28, front)])]) });
            Assert.NotNull(plan.Castle);
            Assert.All(plan.Streets, s => Assert.All(s.Points, p => Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y), $"gap {gap}")));
            if (gap >= 10) Assert.NotEmpty(plan.Castle.Wall!.Gates);
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void ScribblesNeverThrow(int seed)
    {
        var random = new Random(seed);
        float Size() => 40 + random.NextSingle() * 60;
        Vector2 At(float reach) => new((random.NextSingle() * 2 - 1) * reach, (random.NextSingle() * 2 - 1) * reach);
        var kinds = Enum.GetValues<SketchKind>();
        var shapes = new List<SketchShape>();
        for (int n = random.Next(1, 7); n > 0; n--)
        {
            var kind = n == 1 && seed % 2 == 0 ? SketchKind.Castle : kinds[random.Next(kinds.Length)];
            if (kind is SketchKind.Wall or SketchKind.Coast or SketchKind.Quay or SketchKind.Castle && shapes.Any(s => s.Kind == kind)) continue;
            Vector2 centre = At(80);
            float size = Size() * (random.Next(4) == 0 ? 0.05f : 0.7f);
            var points = Enumerable.Range(0, random.Next(3, 9)).Select(_ => centre + At(size)).ToList();
            // A click in the same place twice.
            if (random.Next(5) == 0) points.Add(points[^1]);
            // The editor refuses these with a message.
            try { shapes.Add(new SketchShape(kind, points)); }
            catch (FormatException) { }
        }
        var recipe = new VillageRecipe { Seed = (ulong)seed + 1, Shape = VillageShape.Drawn, Sketch = new Sketch(shapes) };
        Assert.NotNull(Planner.Plan(recipe));
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 400)];
}
