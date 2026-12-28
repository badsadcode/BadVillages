using System.Numerics;
using static BadVillages.Core.BuildingMesher;

namespace BadVillages.Core;

/// <summary>
/// The outside of own houses: blocks that stand wall to wall. Walls are only drawn where nothing stands in front of them, and
/// eaves are left out where they would hang into another block.
/// </summary>
internal static class BlockMesher
{
    /// <summary>For the ends of a wall: neither is a corner outdoors.</summary>
    public const int NoCorner = 2;

    /// <summary>The main hall and then the others, with the way from their own coordinates to those of the main hall.</summary>
    public static List<(Rect Area, HallPlan Hall, Matrix4x4 ToMain)> Boxes(HallPlan main) =>
        [(Rect.Around(Vector2.Zero, new Vector2(main.Width, main.Depth) / 2), main, Matrix4x4.Identity), .. main.Wings.Select(w => (w.Area(main), w.Hall, w.ToMain(main)))];

    /// <summary>The stretches of a wall with nothing in front of them, rightwards seen from outside, and which of their ends are corners: 1 the right one, -1 the left one, 0 both, 2 none.</summary>
    /// <param name="deep">How far away the next block has to be.</param>
    public static List<(float From, float To, int Corners)> Free(HallPlan main, int box, Face face, float deep = 0.05f)
    {
        var boxes = Boxes(main);
        var h = boxes[box].Hall;
        var wall = WallOf(face, h.Width, h.Depth, 0);
        float half = wall.Width / 2;
        Matrix4x4.Invert(boxes[box].ToMain, out var back);
        // The others in this one's own coordinates.
        var others = boxes.Where((_, i) => i != box).Select(b => Own(b.Area, back)).ToList();
        (float From, float To) Along(Rect r)
        {
            float a = (r.MinX - wall.Origin.X) * wall.Right.X + (r.MinZ - wall.Origin.Z) * wall.Right.Z, b = (r.MaxX - wall.Origin.X) * wall.Right.X + (r.MaxZ - wall.Origin.Z) * wall.Right.Z;
            return (MathF.Min(a, b), MathF.Max(a, b));
        }
        bool Taken(float along, float out_) => wall.At(along, 0, out_) is var p && others.Any(o => o.Contains(new Vector2(p.X, p.Z)));
        Vector3 p0 = wall.At(-half + 0.01f, 0, 0.01f), p1 = wall.At(half - 0.01f, 0, deep);
        var strip = Pose.Around(new(p0.X, p0.Z), new(p1.X, p1.Z));
        return [.. OwnLayout.Without(-half, half, others.Where(o => o.Overlaps(strip)).Select(Along)).Select(s =>
        {
            bool left = s.From < -half + 0.01f && !Taken(-half - 0.05f, -0.05f), right = s.To > half - 0.01f && !Taken(half + 0.05f, -0.05f);
            return (s.From, s.To, left && right ? 0 : right ? 1 : left ? -1 : NoCorner);
        })];
    }

    private static Rect Own(Rect r, Matrix4x4 to)
    {
        Vector3 a = Vector3.Transform(new Vector3(r.MinX, 0, r.MinZ), to), b = Vector3.Transform(new Vector3(r.MaxX, 0, r.MaxZ), to);
        return Pose.Around(new(a.X, a.Z), new(b.X, b.Z));
    }

    /// <summary>A stretch of a wall as if it were a wall of its own, and a hall that knows only the openings in it.</summary>
    public static (Wall Wall, HallPlan Hall, int Bays) Part(HallPlan h, Face face, float from, float to)
    {
        var wall = WallOf(face, h.Width, h.Depth, 0);
        float middle = (from + to) / 2;
        int bays = Math.Max(1, (int)MathF.Round((to - from) / 1.85f));
        return (wall with { Origin = wall.Origin + wall.Right * middle, Width = to - from },
            h with { Wings = [], Openings = [.. h.Openings.Where(o => o.Face == face && o.Storey == 0 && o.Along > from && o.Along < to).Select(o => o with { Along = o.Along - middle })] }, bays);
    }

    /// <summary>Everything of the closed model but what stands on the ground floor of the main hall, which <paramref name="upper"/> draws.</summary>
    public static void Walls(MeshBuilder b, HallPlan main, int box, int lod)
    {
        var h = Boxes(main)[box].Hall;
        foreach (var face in Enum.GetValues<Face>())
            foreach (var (from, to, corners) in Free(main, box, face))
            {
                var (wall, part, bays) = Part(h, face, from, to);
                using (b.Shade(OuterTint(h, 0))) b.Panel(Atlas.For(h.WallsOf(0)), wall.At(-wall.Width / 2, 0), wall.Right, Vector3.UnitY, wall.Width, h.WallHeight, (int)face * 1.7f + from + box);
                if (h.WallsOf(0) is WallKind.Timber or WallKind.Boards) Frame(b, part, wall, face, 0, bays, lod);
                if (h.Style.Walls == WallKind.Logs && lod == 0) LogCorners(b, wall, h.WallHeight, corners);
                WallDetail.Dress(b, part, wall, face, 0, only: corners);
                foreach (var o in part.Openings) Opening(b, o, wall, lod, h.Facade);
            }
    }

    public static void Plinths(MeshBuilder b, HallPlan main, int lod)
    {
        foreach (var (area, _, _) in Boxes(main)) using (b.Push(Matrix4x4.CreateTranslation(area.Center.X, 0, area.Center.Y))) Plinth(b, new Vector2(area.Width, area.Depth) / 2 + new Vector2(BuildingPlan.PlinthMargin), lod);
    }

    /// <summary>Stretches of the eaves that would hang into other blocks. An upper floor has its eaves above them all.</summary>
    public static List<(int Side, float From, float To)> Gaps(HallPlan main, int box)
    {
        var boxes = Boxes(main);
        var h = boxes[box].Hall;
        if (h.Storeys > 1) return [];
        Matrix4x4.Invert(boxes[box].ToMain, out var back);
        float end = h.Width / 2 + h.Style.GableOverhang, z = h.Depth / 2;
        var gaps = new List<(int, float, float)>();
        foreach (int side in (int[])[1, -1])
        {
            var eaves = side > 0 ? new Rect(-end, z + 0.01f, end, z + h.Style.Overhang) : new Rect(-end, -z - h.Style.Overhang, end, -z - 0.01f);
            float done = -end;
            foreach (var o in boxes.Where((_, i) => i != box).Select(o => Own(o.Area, back)).Where(o => o.Overlaps(eaves)).OrderBy(o => o.MinX))
            {
                float from = MathF.Max(done, o.MinX), to = MathF.Min(end, o.MaxX);
                if (to - from > 0.01f) { gaps.Add((side, from, to)); done = to; }
            }
        }
        return gaps;
    }

    /// <summary>The roof of a smaller block. Where its end meets the slope of another roof, it runs on into that; everywhere else it ends in a gable.</summary>
    public static (RoofShape Roof, bool Joined) RoofOf(HallPlan main, int box, int lod)
    {
        var boxes = Boxes(main);
        var wing = main.Wings[box - 1];
        var own = BuildingMesher.RoofOf(wing.Hall) with { Gaps = Gaps(main, box) is { Count: > 0 } gaps ? gaps : null };
        if (wing.Joins < 0) return (own, false);
        var (area, h, to) = boxes[wing.Joins];
        Matrix4x4.Invert(to, out var back);
        var here = Own(boxes[box].Area, back);
        bool atSlope = MathF.Abs(here.MinZ - h.Depth / 2) < 0.02f || MathF.Abs(here.MaxZ + h.Depth / 2) < 0.02f, within = atSlope ? here.MinX > -h.Width / 2 - 0.01f && here.MaxX < h.Width / 2 + 0.01f : here.MinZ > -h.Depth / 2 - 0.01f && here.MaxZ < h.Depth / 2 + 0.01f;
        if (within && h.Storeys > 1) return (own with { Join = Vector2.Zero, GableOverhang = own.GableOverhang }, true);
        if (!within || !atSlope) return (own, false);
        var other = BuildingMesher.RoofOf(h);
        if (own.RidgeY > other.RidgeY - other.Sag - 0.15f) return (own, false);
        float along = here.Center.X, sag = lod == 0 || lod == 1 && MathF.Abs(h.Sag) > 0.12f ? h.Sag * (1 - along * along / (other.HalfLength * other.HalfLength)) : 0;
        float slope = h.Pitch - sag / other.HalfSpan, rise = own.Thickness - other.Thickness;
        return (own with { Join = new((own.EaveY + rise - other.EaveY) / slope - other.Overhang, (own.RidgeY - own.EaveY) / slope + 0.04f) }, true);
    }

    public static void Roof(MeshBuilder b, HallPlan main, int box, int lod)
    {
        var h = main.Wings[box - 1].Hall;
        if (h.Style.Flat) { FrontMesher.FlatRoof(b, h, lod, covered: Covered(main, box)); return; }
        var (roof, joined) = RoofOf(main, box, lod);
        int mark = b.Mark;
        Gable(b, h, roof, Face.Right, lod);
        if (!joined) Gable(b, h, roof, Face.Left, lod);
        LeanOut(b, mark, h);
        using (b.Shade(h.Facade.Roof)) roof.Build(b, Atlas.Roof(h.Style.Roof), lod, true);
    }

    /// <summary>Whether another block stands in front of a place on a wall.</summary>
    public static Func<Face, float, bool> Covered(HallPlan main, int box)
    {
        var free = Enum.GetValues<Face>().ToDictionary(f => f, f => Free(main, box, f, 0.35f));
        return (face, along) => !free[face].Any(s => along > s.From + 0.05f && along < s.To - 0.05f);
    }
}
