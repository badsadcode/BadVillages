using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// An area filled with rows of equal houses, wall to wall under what looks like one long roof. A street runs around it,
/// and a straight one passes in front of every row. All doors look the same way, as they did in Biskupin.
/// </summary>
/// <param name="Ring">The middle of the street around it.</param>
/// <param name="Lanes">The middle of the streets between the rows, from one side of the ring to the other.</param>
/// <param name="Plots">Room for one house each; local +Z is the side with the door and the street.</param>
/// <param name="Entry">Where people come in. A few plots are left out here, for a small yard with a well.</param>
public sealed record RowQuarter(Polygon Area, Polyline Ring, IReadOnlyList<Polyline> Lanes, IReadOnlyList<Obb> Plots, Vector2 Entry)
{
    /// <summary>From the edge of the street to a house, and from its back to whatever is behind it.</summary>
    public const float Verge = 0.35f, Front = 1.5f, Back = 0.15f, YardRadius = 9;

    /// <summary>Null if there is no room for a single house and the streets around it.</summary>
    /// <param name="house">Half the width and depth of a house.</param>
    /// <param name="entry">A place outside that people come from. Doors look towards it.</param>
    public static RowQuarter? Lay(Polygon area, float street, Vector2 house, Vector2 entry)
    {
        if (Inset(area, street / 2 + 0.3f) is not { } ring) return null;
        var inner = new Polygon(ring.Points[..^1]);
        // Rows run along the longer side.
        var centre = inner.Centre;
        float xx = 0, yy = 0, xy = 0;
        foreach (var p in inner.Points) { var d = p - centre; (xx, yy, xy) = (xx + d.X * d.X, yy + d.Y * d.Y, xy + d.X * d.Y); }
        float angle = MathF.Atan2(2 * xy, xx - yy) / 2;
        Vector2 along = new(MathF.Cos(angle), MathF.Sin(angle)), door = new(-along.Y, along.X);
        if (Vector2.Dot(entry - centre, door) < 0) door = -door;
        along = new(door.Y, -door.X); // local X of a plot whose front looks towards the doors
        entry = ring.At(ring.Closest(entry).Along).Position;

        float half = street / 2, width = house.X * 2 + 0.02f, depth = Front + house.Y * 2 + Back, pitch = street + Verge + depth + 0.3f, yaw = MathF.Atan2(door.X, door.Y);
        float reach = inner.Points.Max(p => Vector2.Distance(p, centre)) + 1;
        List<Polyline> lanes = [];
        List<Obb> plots = [];
        const int phases = 12;
        for (int phase = 0; phase < phases; phase++)
        {
            List<Polyline> ways = [];
            List<Obb> row = [];
            for (float y = -reach + pitch * phase / phases; y < reach; y += pitch)
            {
                // A house fits where its front and its back are both clear of the street around.
                float near = y - half - Verge, far = near - depth;
                var run = Longest(x => Clear(x, near) && Clear(x, far) && Clear(x, (near + far) / 2));
                var way = Longest(x => inner.Contains(At(x, y)));
                int count = (int)((run.To - run.From) / width);
                if (count < 1 || way.To - way.From < width) continue;
                float first = (run.From + run.To) / 2 - count * width / 2;
                var houses = Enumerable.Range(0, count).Select(i => new Obb(At(first + (i + 0.5f) * width, (near + far) / 2), new Vector2(width - 0.02f, depth) / 2, yaw)).Where(p => p.Distance(entry) > YardRadius).ToList();
                if (houses.Count == 0) continue;
                row.AddRange(houses);
                int steps = Math.Max(2, (int)((way.To - way.From) / 2));
                ways.Add(new Polyline([.. Enumerable.Range(0, steps + 1).Select(i => At(way.From + (way.To - way.From) * i / steps, y))]));
            }
            if (row.Count > plots.Count) (lanes, plots) = (ways, row);
        }
        return plots.Count == 0 ? null : new RowQuarter(area, ring, lanes, plots, entry);

        Vector2 At(float x, float y) => centre + along * x + door * y;
        bool Clear(float x, float y) => At(x, y) is var p && inner.Contains(p) && inner.Distance(p) < -half - 0.6f;

        (float From, float To) Longest(Func<float, bool> good)
        {
            (float, float) best = (0, 0);
            float? from = null;
            for (float x = -reach; x <= reach + 0.5f; x += 0.5f)
            {
                if (good(x)) { from ??= x; if (x - from > best.Item2 - best.Item1) best = (from.Value, x); }
                else from = null;
            }
            return best;
        }
    }

    /// <summary>A loop that keeps its distance from the edge, or null if nothing is left in the middle.</summary>
    private static Polyline? Inset(Polygon area, float by)
    {
        var edge = new Polyline([.. area.Points, area.Points[0]]);
        var kept = new List<Vector2>();
        for (float s = 0; s < edge.Length - 1; s += 2)
        {
            var (p, t) = edge.At(s);
            var side = new Vector2(-t.Y, t.X);
            var q = area.Contains(p + side * 0.05f) ? p + side * by : p - side * by;
            // In narrow corners the line would run into itself.
            if (area.Distance(q) < -by + 0.4f && (kept.Count == 0 || Vector2.Distance(kept[^1], q) > 1)) kept.Add(q);
        }
        if (kept.Count < 8) return null;
        for (int pass = 0; pass < 4; pass++)
        {
            var before = kept.ToArray();
            for (int i = 0; i < before.Length; i++) kept[i] = (before[(i + before.Length - 1) % before.Length] + 2 * before[i] + before[(i + 1) % before.Length]) / 4;
        }
        return Polyline.Through([.. kept, kept[0]], 2);
    }
}
