using System.Numerics;

namespace BadVillages.Core;

public static class PathFinder
{
    private static readonly (int X, int Z)[] Steps =
        [.. from x in Enumerable.Range(-2, 5) from z in Enumerable.Range(-2, 5) where (x, z) != (0, 0) && (Math.Abs(x) != Math.Abs(z) || Math.Abs(x) < 2) && !(x == 0 && Math.Abs(z) == 2) && !(z == 0 && Math.Abs(x) == 2) select (x, z)];

    /// <summary>
    /// The cheapest way over the ground, where climbing costs extra, so routes bend around hills like real village streets.
    /// <paramref name="penalty"/> returns the extra cost per metre at a point, or infinity where the route must not go.
    /// Null if there is no way, and a single point if both ends lie in the same cell.
    /// </summary>
    public static List<Vector2>? Route(Terrain terrain, Vector2 from, Vector2 to, float cell, float slopeAversion, Func<Vector2, float> penalty)
    {
        int n = (int)(terrain.Size / cell) + 1;
        float origin = -(n - 1) * cell / 2;
        Vector2 Point(int i) => new(origin + i % n * cell, origin + i / n * cell);
        int Index(Vector2 p) => Math.Clamp((int)MathF.Round((p.Y - origin) / cell), 0, n - 1) * n + Math.Clamp((int)MathF.Round((p.X - origin) / cell), 0, n - 1);

        int start = Index(from), goal = Index(to);
        var cost = new float[n * n];
        var parent = new int[n * n];
        Array.Fill(cost, float.PositiveInfinity);
        cost[start] = 0;
        parent[start] = -1;
        var open = new PriorityQueue<int, (float, int)>();
        open.Enqueue(start, (0, start));
        while (open.TryDequeue(out int i, out var priority))
        {
            if (i == goal) break;
            var p = Point(i);
            if (priority.Item1 > cost[i] + Vector2.Distance(p, Point(goal)) + 1e-3f) continue;
            float h = terrain.HeightAt(p);
            foreach (var (dx, dz) in Steps)
            {
                int x = i % n + dx, z = i / n + dz;
                if (x < 0 || z < 0 || x >= n || z >= n) continue;
                int j = z * n + x;
                var q = Point(j);
                float extra = j == goal ? 0 : penalty(q);
                if (float.IsInfinity(extra)) continue;
                float length = Vector2.Distance(p, q), slope = (terrain.HeightAt(q) - h) / length;
                float next = cost[i] + length * (1 + slopeAversion * slope * slope + extra);
                if (next >= cost[j]) continue;
                cost[j] = next;
                parent[j] = i;
                open.Enqueue(j, (next + Vector2.Distance(q, Point(goal)), j));
            }
        }
        if (float.IsInfinity(cost[goal])) return null;
        var path = new List<Vector2>();
        for (int i = goal; i >= 0; i = parent[i]) path.Add(Point(i));
        path.Reverse();
        path[0] = from;
        path[^1] = to;
        return path;
    }

    /// <summary>Keeps about one point per <paramref name="spacing"/> metres and rounds the corners off.</summary>
    public static Polyline Soften(List<Vector2> path, float spacing, float resample)
    {
        var line = new Polyline(path);
        int n = Math.Max(2, (int)MathF.Round(line.Length / spacing));
        return Polyline.Smooth([.. Enumerable.Range(0, n + 1).Select(i => line.At(line.Length * i / n).Position)], resample);
    }
}
