using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// The sea beside a village, up to the border of the land. Its coast is one line: the sea lies on the smaller side of it,
/// or all around if the line closes, which makes an island.
/// </summary>
public sealed class Sea
{
    /// <summary>The ground at the coast line stands this much above the water, so the line itself is always dry.</summary>
    public const float Lip = 0.25f;
    /// <summary>Rise of the beach, and of the first metres under water.</summary>
    public const float BeachSlope = 0.09f;

    private readonly float[] _distance = new float[Terrain.Side * Terrain.Side];
    private readonly float _size;

    /// <summary>From border to border, or a loop around an island.</summary>
    public Polyline Coast { get; }
    /// <summary>All of the sea on this land. Around an island it has a seam from the border to the coast.</summary>
    public Polygon Area { get; }
    /// <summary>World height of the water, once the land is shaped.</summary>
    public float Level { get; internal set; }

    private Sea(Polyline coast, Polygon area, float size, Func<Vector2, bool> wet)
    {
        (Coast, Area, _size) = (coast, area, size);
        Parallel.For(0, Terrain.Side, z =>
        {
            for (int x = 0; x < Terrain.Side; x++)
            {
                var p = (new Vector2(x, z) / Terrain.Cells - new Vector2(0.5f)) * size;
                float distance = coast.Closest(p).Distance;
                _distance[z * Terrain.Side + x] = wet(p) ? -distance : distance;
            }
        });
    }

    /// <summary>Null if the line does not divide the land, and why.</summary>
    /// <param name="quay">Straight lines that take the place of the coast between their two ends.</param>
    public static Sea? From(SketchShape shape, float size, out string? problem, IReadOnlyList<Vector2>? quay = null)
    {
        problem = null;
        float half = size / 2;
        var line = shape.ToLine().Points.Select(p => Vector2.Clamp(p, new Vector2(-half), new Vector2(half))).ToList();
        for (int i = line.Count - 1; i > 0; i--) if (Vector2.Distance(line[i], line[i - 1]) < 0.05f) line.RemoveAt(i);
        if (line.Count < 2) { problem = "The coast is too short."; return null; }
        if (!shape.IsLoop)
        {
            // What runs along the border before the coast sets off across the land does not count.
            bool Border(Vector2 p) => MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y)) > half - 1e-3f;
            while (line.Count > 2 && Border(line[0]) && Border(line[1])) line.RemoveAt(0);
            while (line.Count > 2 && Border(line[^1]) && Border(line[^2])) line.RemoveAt(line.Count - 1);
            // A line that stops on the land goes on the way it was going.
            Extend(0, 1);
            Extend(line.Count - 1, line.Count - 2);
        }
        if (quay is not null) line = Joined(line, quay, shape.IsLoop);
        for (int i = 1; i < line.Count; i++)
            for (int j = i + 2; j < line.Count; j++)
                if (!(shape.IsLoop && i == 1 && j == line.Count - 1) && Cross(line[i - 1], line[i], line[j - 1], line[j])) { problem = "The coast crosses itself. Pull its points apart."; return null; }

        Vector2[] corners = [new(-half, -half), new(half, -half), new(half, half), new(-half, half)];
        if (shape.IsLoop)
        {
            line[^1] = line[0];
            var island = new Polygon(line[..^1]);
            if (island.Area < 600) { problem = "The island is too small."; return null; }
            // Around the land one way, in along a seam, around the island the other way and back out.
            bool same = Turn(line) > 0 == Turn([.. corners, corners[0]]) > 0;
            var around = same ? Enumerable.Reverse(line).ToList() : line;
            int near = Enumerable.Range(0, around.Count - 1).MinBy(i => Vector2.Distance(around[i], corners[0]));
            around = [.. around[near..^1], .. around[..near], around[near]];
            return new Sea(new Polyline(line), new Polygon([.. corners, corners[0], .. around]), size, p => !island.Contains(p));
        }

        float from = Along(line[^1]), to = Along(line[0]);
        var one = Closed(true);
        var other = Closed(false);
        var area = one.Area <= other.Area ? one : other;
        if (area.Area < 250) { problem = "The coast cuts off too little of the land for a sea."; return null; }
        return new Sea(new Polyline(line), area, size, area.Contains);

        // Back to the start along the border, one way or the other.
        Polygon Closed(bool forward)
        {
            float way = forward ? (to - from + 4 * size) % (4 * size) : (from - to + 4 * size) % (4 * size);
            var between = Enumerable.Range(0, 4).Select(k => (Corner: corners[k], At: forward ? (k * size - from + 8 * size) % (4 * size) : (from - k * size + 8 * size) % (4 * size))).Where(c => c.At > 0.01f && c.At < way - 0.01f).OrderBy(c => c.At);
            return new Polygon([.. line, .. between.Select(c => c.Corner)]);
        }

        // Metres along the border from the first corner.
        float Along(Vector2 p) => p.Y <= -half ? p.X + half : p.X >= half ? size + p.Y + half : p.Y >= half ? 2 * size + half - p.X : 3 * size + half - p.Y;

        void Extend(int end, int before)
        {
            Vector2 p = line[end], way = Vector2.Normalize(p - line[before]);
            if (MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y)) > half - 1e-3f) return;
            float reach = float.MaxValue;
            if (MathF.Abs(way.X) > 1e-4f) reach = MathF.Min(reach, (MathF.CopySign(half, way.X) - p.X) / way.X);
            if (MathF.Abs(way.Y) > 1e-4f) reach = MathF.Min(reach, (MathF.CopySign(half, way.Y) - p.Y) / way.Y);
            var border = Vector2.Clamp(p + way * reach, new Vector2(-half), new Vector2(half));
            // Exactly on the border, whatever the rounding.
            if (half - MathF.Abs(border.X) < half - MathF.Abs(border.Y)) border.X = MathF.CopySign(half, border.X); else border.Y = MathF.CopySign(half, border.Y);
            int steps = Math.Max(1, (int)(reach / 2));
            var added = Enumerable.Range(1, steps).Select(i => i == steps ? border : Vector2.Lerp(p, border, i / (float)steps)).ToList();
            if (end == 0) { added.Reverse(); line.InsertRange(0, added); } else line.AddRange(added);
        }

        // Down the coast to where the quay begins, along the quay, and on from where it ends.
        static List<Vector2> Joined(List<Vector2> line, IReadOnlyList<Vector2> quay, bool loop)
        {
            if (loop)
            {
                // The seam must not lie beside the quay.
                var middle = new Polyline([.. quay]) is var whole ? whole.At(whole.Length / 2).Position : default;
                int far = Enumerable.Range(0, line.Count - 1).MaxBy(i => Vector2.Distance(line[i], middle));
                line = [.. line[far..^1], .. line[..far], line[far]];
            }
            var coast = new Polyline(line);
            float from = coast.Closest(quay[0]).Along, to = coast.Closest(quay[^1]).Along;
            var edge = from <= to ? quay : [.. quay.Reverse()];
            (from, to) = (MathF.Min(from, to), MathF.Max(from, to));
            var result = new List<Vector2>();
            // Where the coast wanders back and forth across the edge, it would cross the quay.
            var wall = new Polyline([.. quay]);
            bool Clear(Vector2 p) => wall.Closest(p).Distance > 3;
            float along = 0;
            for (int i = 0; i < line.Count; i++)
            {
                if (i > 0) along += Vector2.Distance(line[i - 1], line[i]);
                if (i == 0 || along < from - 1 && Clear(line[i])) result.Add(line[i]);
            }
            for (int i = 1; i < edge.Count; i++)
            {
                int steps = Math.Max(1, (int)(Vector2.Distance(edge[i - 1], edge[i]) / 2));
                for (int k = i == 1 ? 0 : 1; k <= steps; k++) result.Add(Vector2.Lerp(edge[i - 1], edge[i], k / (float)steps));
            }
            along = 0;
            for (int i = 1; i < line.Count; i++)
            {
                along += Vector2.Distance(line[i - 1], line[i]);
                if (i == line.Count - 1 || along > to + 1 && Clear(line[i])) result.Add(line[i]);
            }
            return result;
        }

        static float Turn(IReadOnlyList<Vector2> loop) => Enumerable.Range(1, loop.Count - 1).Sum(i => (loop[i].X - loop[i - 1].X) * (loop[i].Y + loop[i - 1].Y));
        static bool Side(Vector2 a, Vector2 b, Vector2 p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X) > 0;
        // Along a straight quay all points lie on one line, where rounding alone decides about sides. Pieces that are too far apart to touch do not cross.
        static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d) => Vector2.Distance(a + b, c + d) <= Vector2.Distance(a, b) + Vector2.Distance(c, d) + 1e-3f && Side(a, b, c) != Side(a, b, d) && Side(c, d, a) != Side(c, d, b);
    }

    /// <summary>Metres to the coast, negative in the sea.</summary>
    public float Distance(Vector2 p)
    {
        float x = Math.Clamp((p.X / _size + 0.5f) * Terrain.Cells, 0, Terrain.Cells - 0.001f), z = Math.Clamp((p.Y / _size + 0.5f) * Terrain.Cells, 0, Terrain.Cells - 0.001f);
        int xi = (int)x, zi = (int)z, i = zi * Terrain.Side + xi;
        float fx = x - xi, fz = z - zi;
        return (_distance[i] * (1 - fx) + _distance[i + 1] * fx) * (1 - fz) + (_distance[i + Terrain.Side] * (1 - fx) + _distance[i + Terrain.Side + 1] * fx) * fz;
    }

    /// <summary>The way from the water to the land.</summary>
    public Vector2 Inland(Vector2 p)
    {
        const float e = 2;
        var way = new Vector2(Distance(p + new Vector2(e, 0)) - Distance(p - new Vector2(e, 0)), Distance(p + new Vector2(0, e)) - Distance(p - new Vector2(0, e)));
        return way.LengthSquared() > 1e-6f ? Vector2.Normalize(way) : Vector2.UnitY;
    }

    /// <summary>Whether a rectangle comes closer than <paramref name="margin"/> metres.</summary>
    public bool Touches(in Obb area, float margin)
    {
        if (Distance(area.Center) > area.Radius + margin + 2) return false;
        foreach (var p in area.Samples(2)) if (Distance(p) < margin) return true;
        return false;
    }

    /// <summary>The parts of a road that stay on land, at least <paramref name="margin"/> metres from the coast.</summary>
    public IEnumerable<Polyline> OnLand(Polyline road, float margin, float least = 14)
    {
        if (road.Points.All(p => Distance(p) >= margin)) { yield return road; yield break; }
        var points = road.Points.ToList();
        if (road.IsLoop)
        {
            int wet = points.FindIndex(p => Distance(p) < margin);
            points = [.. points[wet..^1], .. points[..(wet + 1)]];
        }
        var piece = new List<Vector2>();
        for (int i = 0; i <= points.Count; i++)
        {
            bool dry = i < points.Count && Distance(points[i]) >= margin;
            if (dry && piece.Count == 0 && i > 0) piece.Add(Edge(points[i], points[i - 1]));
            if (dry) { if (piece.Count == 0 || Vector2.Distance(piece[^1], points[i]) > 0.05f) piece.Add(points[i]); continue; }
            if (piece.Count > 0 && i < points.Count && Edge(points[i - 1], points[i]) is var end && Vector2.Distance(piece[^1], end) > 0.05f) piece.Add(end);
            if (piece.Count > 1 && new Polyline(piece) is var whole && whole.Length > least) yield return whole;
            piece = [];
        }

        Vector2 Edge(Vector2 dry, Vector2 wet)
        {
            float low = 0, high = 1;
            for (int k = 0; k < 10; k++) { float t = (low + high) / 2; if (Distance(Vector2.Lerp(dry, wet, t)) >= margin) low = t; else high = t; }
            return Vector2.Lerp(dry, wet, low);
        }
    }
}

/// <summary>A jetty on posts. It starts on the beach; local +Z points out to sea.</summary>
/// <param name="Head">A wider platform across the far end, or null.</param>
/// <param name="Deck">World height of the planks.</param>
public sealed record Pier(Obb Area, Obb? Head, float Deck)
{
    /// <summary>Index into the catalog, once the ground under it is final.</summary>
    public int Model { get; init; } = -1;
    /// <summary>Whether it starts at the edge of a quay instead of on the beach.</summary>
    public bool Quay { get; init; }
    public bool Holds(Vector2 p) => Area.Contains(p) || Head?.Contains(p) == true;
    /// <summary>Where one steps onto it.</summary>
    public Vector2 Root => Area.ToWorld(0, -Area.Half.Y);
}
