using System.Numerics;
using static BadVillages.Core.BuildingMesher;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>What stands out from a wall when it is modelled in detail: timbers, logs, battens, stones, window frames and a crooked chimney.</summary>
internal static class WallDetail
{
    /// <summary>How far the timbers and frames stand out. Windows are drawn at 0.09, so frames have to go further.</summary>
    public const float Proud = 0.14f;

    private static float Random(float a, float b, int c) => Noise.Hash((int)MathF.Round(a * 100), (int)MathF.Round(b * 100), (ulong)(c + 900));

    /// <summary>Everything between the openings of one wall.</summary>
    /// <param name="holes">More openings: left, right, bottom, top.</param>
    /// <param name="only">Which end is a corner outdoors: 1 the right one, -1 the left one, 0 both, 2 none.</param>
    public static void Dress(MeshBuilder b, HallPlan h, Wall wall, Face face, int storey, IReadOnlyList<Vector4>? holes = null, int only = 0)
    {
        if (b.Detail is not { } detail) return;
        var kind = h.WallsOf(storey);
        var open = h.Openings.Where(o => o.Face == face && o.Storey == storey).Select(o => new Vector4(o.Along - o.Width / 2, o.Along + o.Width / 2, o.Sill, o.Sill + o.Height)).Concat(holes ?? []).ToList();
        // Nothing but the wall itself goes on behind a wing, where it would stick into a room.
        float along = face is Face.Front or Face.Left ? 1 : -1;
        var covered = h.Wings.Where(w => w.Side == face).Select(w => new Vector4(along * w.Along - w.Hall.Depth / 2, along * w.Along + w.Hall.Depth / 2, -1, h.WallHeight)).ToList();
        List<Vector4> outside = storey == 0 ? [.. open, .. covered] : open;
        using (b.Shade(OuterTint(h, storey)))
            switch (kind)
            {
                case WallKind.Logs: Logs(b, wall, h.WallHeight, open, only); break;
                case WallKind.Turf: Ledges(b, wall, h.WallHeight, open); break;
            }
        switch (kind)
        {
            case WallKind.Stone: Stones(b, wall, h.WallHeight, outside, only, detail); break;
            case WallKind.Plaster: Patches(b, wall, h.WallHeight, outside, only); break;
            case WallKind.Boards: Battens(b, wall, h.WallHeight, outside); break;
            case WallKind.Clay when face is Face.Front or Face.Back: Poles(b, wall, h.WallHeight, outside, only); break;
        }
        if (storey == 0) Foot(b, wall, outside, only);
        if (storey > 0 && h.Jetty > 0) Joists(b, wall, h.Jetty, covered, detail);
    }

    /// <summary>The parts of a line along a wall that no opening interrupts.</summary>
    private static IEnumerable<(float From, float To)> Free(float from, float to, float low, float high, List<Vector4> open, float margin)
    {
        foreach (var o in open.Where(o => o.Z - margin < high && o.W + margin > low).OrderBy(o => o.X))
        {
            if (o.X - margin - from > 0.05f) yield return (from, MathF.Min(to, o.X - margin));
            from = MathF.Max(from, o.Y + margin);
        }
        if (to - from > 0.05f) yield return (from, to);
    }

    private static bool Clear(float x0, float x1, float y0, float y1, List<Vector4> open, float margin) => !open.Any(o => o.X - margin < x1 && o.Y + margin > x0 && o.Z - margin < y1 && o.W + margin > y0);

    // ---------------------------------------------------------------- timber

    /// <summary>A hewn beam. No two are quite as wide or stand out quite as far.</summary>
    public static void Timber(MeshBuilder b, Wall wall, Vector2 from, Vector2 to, float width)
    {
        bool book = b.Detail!.Storybook;
        float random = Random(from.X + to.X * 3, from.Y + to.Y * 3, 1), other = Random(from.X - to.X * 2, from.Y + to.Y, 2);
        float out_ = (book ? 0.105f : 0.085f) + 0.02f * random, half = width / 2 * (book ? 1.12f + 0.25f * other : 0.95f + 0.12f * other), bevel = MathF.Min(0.025f, half * 0.3f);
        var d = Vector2.Normalize(to - from);
        var n = new Vector2(-d.Y, d.X);
        float length = Vector2.Distance(from, to);
        using var _ = b.Shade(0.9f + 0.18f * other);
        // Crooked wood only where it leans on nothing: posts and rails have to meet.
        float bow = book && length > 0.8f && MathF.Abs(d.X) > 0.2f && MathF.Abs(d.Y) > 0.2f ? 0.05f * (random > 0.5f ? 1 : -1) : 0;
        Vector2 middle = (from + to) / 2 + n * bow;
        if (bow == 0) Part(from, to, 0, length); else { Part(from, middle, 0, length / 2); Part(middle, to, length / 2, length); }

        void Part(Vector2 p, Vector2 q, float u0, float u1)
        {
            Vector3 P(Vector2 at, float side, float away) => wall.At(at.X + n.X * side, at.Y + n.Y * side, away);
            var s = Atlas.Wood;
            b.Quad(P(p, -half + bevel, out_), P(q, -half + bevel, out_), P(q, half - bevel, out_), P(p, half - bevel, out_), s.Uv(u0, 0.1f), s.Uv(u1, 0.1f), s.Uv(u1, 0.9f), s.Uv(u0, 0.9f));
            b.Quad(P(p, half - bevel, out_), P(q, half - bevel, out_), P(q, half, 0), P(p, half, 0), s.Uv(u0, 0.75f), s.Uv(u1, 0.75f), s.Uv(u1, 1), s.Uv(u0, 1));
            b.Quad(P(p, -half, 0), P(q, -half, 0), P(q, -half + bevel, out_), P(p, -half + bevel, out_), s.Uv(u0, 0), s.Uv(u1, 0), s.Uv(u1, 0.25f), s.Uv(u0, 0.25f));
            if (p == from) b.Quad(P(p, half, 0), P(p, -half, 0), P(p, -half + bevel, out_), P(p, half - bevel, out_), Atlas.PlainWood.Uv(0, 0), Atlas.PlainWood.Uv(1, 0), Atlas.PlainWood.Uv(1, 1), Atlas.PlainWood.Uv(0, 1));
            if (q == to) b.Quad(P(q, -half, 0), P(q, half, 0), P(q, half - bevel, out_), P(q, -half + bevel, out_), Atlas.PlainWood.Uv(0, 0), Atlas.PlainWood.Uv(1, 0), Atlas.PlainWood.Uv(1, 1), Atlas.PlainWood.Uv(0, 1));
        }
    }

    /// <summary>The ends of the floor beams that carry a wider storey.</summary>
    private static void Joists(MeshBuilder b, Wall wall, float jetty, List<Vector4> covered, Detailing detail)
    {
        float size = detail.Storybook ? 0.2f : 0.15f;
        int n = Math.Max(2, (int)(wall.Width / (detail.Storybook ? 0.85f : 0.65f)));
        for (int i = 0; i < n; i++)
        {
            float x = ((i + 0.5f) / n - 0.5f) * (wall.Width - 0.3f);
            if (!Clear(x - size / 2, x + size / 2, 0, 1, covered, 0)) continue;
            b.Beam(wall.At(x, -size / 2, -jetty - 0.02f), wall.At(x, -size / 2, 0.07f), wall.Right, size, size);
        }
    }

    // ---------------------------------------------------------------- logs, sods and boards

    private static readonly Vector2[] Half = [new(0.03f, 0), new(0.22f, 0.055f), new(0.5f, 0.08f), new(0.78f, 0.055f), new(0.97f, 0)];

    private static void Logs(MeshBuilder b, Wall wall, float height, List<Vector4> open, int only)
    {
        var s = Atlas.Wall;
        int bands = Math.Max(1, (int)MathF.Round(height / s.Height / 1.15f)), rows = bands * Atlas.LogRows;
        float thick = height / rows, half = wall.Width / 2, scale = thick / 0.28f;
        for (int i = 0; i < rows; i++)
        {
            int band = i / Atlas.LogRows, row = i % Atlas.LogRows;
            // Every other band is upside down, like in the flat wall behind.
            float V(float up) { float v = (row + up) / Atlas.LogRows; return Math.Clamp(((band % 2 == 0 ? v : 1 - v) * s.Rows - 4) / (s.Rows - 8), 0, 1); }
            float y = i * thick, fat = scale * (0.9f + 0.25f * Random(wall.Origin.X + wall.Origin.Z, i, 3));
            foreach (var (from, to) in Free(-half, half, y + 0.03f, y + thick - 0.03f, open, 0))
                for (int k = 0; k < Half.Length - 1; k++)
                {
                    Vector2 p = Half[k], q = Half[k + 1];
                    b.Quad(wall.At(from, y + p.X * thick, p.Y * fat), wall.At(to, y + p.X * thick, p.Y * fat), wall.At(to, y + q.X * thick, q.Y * fat), wall.At(from, y + q.X * thick, q.Y * fat),
                        s.Uv(from + i, V(p.X)), s.Uv(to + i, V(p.X)), s.Uv(to + i, V(q.X)), s.Uv(from + i, V(q.X)));
                }
            foreach (int side in (int[])[1, -1])
            {
                if (only == -side || only == BlockMesher.NoCorner) continue;
                float reach = 0.2f + 0.12f * Random(i, side * 3 + wall.Origin.X, 4), r = thick * 0.52f, x0 = side * (half - 0.02f), x1 = side * (half + reach);
                Vector3 P(int k, float x) { float a = MathF.Tau * k / 6 + MathF.PI / 6; return wall.At(x, y + thick / 2 + MathF.Sin(a) * r, -0.06f + MathF.Cos(a) * r); }
                for (int k = 0; k < 6; k++)
                {
                    // Around the log: up in front, down behind.
                    var (a, c) = side > 0 ? (x0, x1) : (x1, x0);
                    b.Quad(P(k, a), P(k, c), P(k + 1, c), P(k + 1, a), s.Uv(a + i, V(0.3f)), s.Uv(c + i, V(0.3f)), s.Uv(c + i, V(0.7f)), s.Uv(a + i, V(0.7f)));
                }
                Vector3[] cap = [.. Enumerable.Range(0, 6).Select(k => P(side > 0 ? -k : k, x1))];
                b.Polygon(cap, [.. Enumerable.Range(0, 6).Select(k => { float a = MathF.Tau * k / 6; return Atlas.LogEnds.Uv(0.5f + 0.4f * MathF.Cos(a), (row + 0.5f + 0.4f * MathF.Sin(a)) / Atlas.LogRows); })]);
            }
        }
    }

    /// <summary>Layers of sods, each a little further out than the one above it.</summary>
    private static void Ledges(MeshBuilder b, Wall wall, float height, List<Vector4> open)
    {
        const int rows = 5;
        var s = Atlas.Wall;
        float thick = height / rows, half = wall.Width / 2;
        for (int i = 0; i < rows; i++)
            foreach (var (from, to) in Free(-half, half, i * thick + 0.02f, (i + 1) * thick - 0.02f, open, 0.04f))
            {
                int n = Math.Max(1, (int)((to - from) / 0.8f));
                float Out(int k) => k == 0 || k == n ? 0.03f : 0.05f + 0.08f * Random(i * 7 + wall.Origin.Z, k, 5);
                for (int k = 0; k < n; k++)
                {
                    float x0 = from + (to - from) * k / n, x1 = from + (to - from) * (k + 1) / n, y0 = i * thick, y1 = y0 + thick * 0.82f, y2 = y0 + thick;
                    b.Quad(wall.At(x0, y0, 0.01f), wall.At(x1, y0, 0.01f), wall.At(x1, y1, Out(k + 1)), wall.At(x0, y1, Out(k)), s.Uv(x0, y0 / height), s.Uv(x1, y0 / height), s.Uv(x1, y1 / height), s.Uv(x0, y1 / height));
                    using (b.Shade(1.12f)) b.Quad(wall.At(x0, y1, Out(k)), wall.At(x1, y1, Out(k + 1)), wall.At(x1, y2, 0.01f), wall.At(x0, y2, 0.01f), s.Uv(x0, y1 / height), s.Uv(x1, y1 / height), s.Uv(x1, y2 / height), s.Uv(x0, y2 / height));
                }
            }
    }

    private static void Battens(MeshBuilder b, Wall wall, float height, List<Vector4> open)
    {
        int n = Math.Max(2, (int)(wall.Width / 0.42f));
        for (int i = 1; i < n; i++)
        {
            float x = ((float)i / n - 0.5f) * wall.Width, from = 0.18f;
            foreach (var o in open.Where(o => o.X - 0.12f < x && o.Y + 0.12f > x).OrderBy(o => o.Z)) { Strip(from, o.Z - 0.1f); from = o.W + 0.12f; }
            Strip(from, height - 0.18f);
            void Strip(float y0, float y1)
            {
                if (y1 - y0 < 0.15f) return;
                const float half = 0.032f, out_ = 0.035f;
                var s = Atlas.Wood;
                b.Quad(wall.At(x - half, y0, out_), wall.At(x + half, y0, out_), wall.At(x + half, y1, out_), wall.At(x - half, y1, out_), s.Uv(y0, 0.3f), s.Uv(y0, 0.6f), s.Uv(y1, 0.6f), s.Uv(y1, 0.3f));
                b.Quad(wall.At(x + half, y0, out_), wall.At(x + half, y0), wall.At(x + half, y1), wall.At(x + half, y1, out_), s.Uv(y0, 0.6f), s.Uv(y0, 0.7f), s.Uv(y1, 0.7f), s.Uv(y1, 0.6f));
                b.Quad(wall.At(x - half, y0), wall.At(x - half, y0, out_), wall.At(x - half, y1, out_), wall.At(x - half, y1), s.Uv(y0, 0.2f), s.Uv(y0, 0.3f), s.Uv(y1, 0.3f), s.Uv(y1, 0.2f));
            }
        }
    }

    /// <summary>The ends of the poles that carry the ceiling of a mud house.</summary>
    private static void Poles(MeshBuilder b, Wall wall, float height, List<Vector4> open, int only)
    {
        float half = wall.Width / 2;
        int n = Math.Max(2, (int)(wall.Width / 0.9f));
        for (int i = 0; i < n; i++)
        {
            float x = ((i + 0.5f) / n - 0.5f) * (wall.Width - 0.2f);
            if (only != 0 && x * only < -half + 0.3f || !Clear(x - 0.06f, x + 0.06f, height - 0.26f, height - 0.14f, open, 0)) continue;
            b.Beam(wall.At(x, height - 0.2f, -0.05f), wall.At(x, height - 0.2f, 0.2f + 0.1f * Random(x, wall.Origin.Z, 6)), wall.Right, 0.11f, 0.11f);
        }
    }

    // ---------------------------------------------------------------- stone

    /// <summary>A rough block with bevelled edges.</summary>
    private static void Block(MeshBuilder b, Wall wall, float x0, float x1, float y0, float y1, float out_)
    {
        var s = Atlas.Stone;
        float bevel = MathF.Min(0.035f, MathF.Min(x1 - x0, y1 - y0) * 0.25f), r = Random(x0 * 3 + wall.Origin.X, y0 * 5 + wall.Origin.Z, 7), u = r * 5;
        // A corner or two knocked off.
        float Cut(int i) => bevel * (0.7f + 1.1f * Random(x0 + i, y1 + wall.Origin.X, 8));
        Vector2[] foot = [new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1)];
        Vector2[] face = [new(x0 + Cut(0), y0 + Cut(1)), new(x1 - Cut(2), y0 + Cut(3)), new(x1 - Cut(4), y1 - Cut(5)), new(x0 + Cut(6), y1 - Cut(7))];
        Vector2 Uv(Vector2 p) => s.Uv(u + (p.X - x0) * 0.45f, 0.2f + 0.5f * r + (p.Y - y0) * 0.3f);
        using var _ = b.Shade(0.86f + 0.32f * Random(y0 + wall.Origin.X, x1, 9));
        b.Quad(wall.At(face[0].X, face[0].Y, out_), wall.At(face[1].X, face[1].Y, out_), wall.At(face[2].X, face[2].Y, out_), wall.At(face[3].X, face[3].Y, out_), Uv(face[0]), Uv(face[1]), Uv(face[2]), Uv(face[3]));
        for (int i = 0; i < 4; i++)
        {
            Vector2 p = foot[i], q = foot[(i + 1) % 4], r0 = face[i], r1 = face[(i + 1) % 4];
            b.Quad(wall.At(p.X, p.Y), wall.At(q.X, q.Y), wall.At(r1.X, r1.Y, out_), wall.At(r0.X, r0.Y, out_), Uv(p), Uv(q), Uv(r1), Uv(r0));
        }
    }

    private static void Quoins(MeshBuilder b, Wall wall, float height, List<Vector4> open, int only, float size)
    {
        int rows = (int)MathF.Round(height / 0.34f);
        float half = wall.Width / 2;
        // Long and short ones take turns, and around the corner the other way round.
        int turn = MathF.Abs(wall.Out.Z) > 0.5f ? 0 : 1;
        for (int i = 0; i < rows; i++)
            foreach (int side in (int[])[1, -1])
            {
                if (only == -side || only == BlockMesher.NoCorner) continue;
                float length = ((i + turn) % 2 == 0 ? 0.52f : 0.3f) * size, y0 = height * i / rows + 0.012f, y1 = height * (i + 1) / rows - 0.012f, out_ = 0.05f;
                var (x0, x1) = side > 0 ? (half - length, half + out_) : (-half - out_, -half + length);
                if (Clear(x0, x1, y0, y1, open, 0.1f)) Block(b, wall, x0, x1, y0, y1, out_);
            }
    }

    private static void Stones(MeshBuilder b, Wall wall, float height, List<Vector4> open, int only, Detailing detail)
    {
        float size = detail.Storybook ? 1.25f : 1, half = wall.Width / 2;
        Quoins(b, wall, height, open, only, size);
        // Some of the stones between the corners stand out further than the rest.
        var done = new List<Vector4>(open);
        int n = (int)(wall.Width * height * 1.1f);
        for (int i = 0; i < n; i++)
        {
            float w = (0.24f + 0.26f * Random(i, wall.Origin.X, 11)) * size, t = (0.15f + 0.13f * Random(i, wall.Origin.Z, 12)) * size;
            float x = -half + 0.65f + (wall.Width - 1.3f - w) * Random(i, wall.Origin.X + wall.Origin.Z * 2, 13), y = 0.1f + (height - 0.25f - t) * Random(i, wall.Origin.Z - wall.Origin.X, 14);
            if (!Clear(x, x + w, y, y + t, open, 0.28f) || !Clear(x, x + w, y, y + t, done, 0.02f)) continue;
            done.Add(new(x, x + w, y, y + t));
            Block(b, wall, x, x + w, y, y + t, 0.03f + 0.035f * Random(i, y, 15));
        }
    }

    /// <summary>Plaster has come off here and there, and shows the stones behind it.</summary>
    private static void Patches(MeshBuilder b, Wall wall, float height, List<Vector4> open, int only)
    {
        float half = wall.Width / 2;
        int found = 0;
        for (int i = 0; i < 12 && found < Math.Max(1, (int)(wall.Width / 4)); i++)
        {
            float w = 0.5f + 0.5f * Random(i, wall.Origin.X, 21), t = 0.35f + 0.3f * Random(i, wall.Origin.Z, 22);
            float x = -half + 0.1f + (wall.Width - 0.2f - w) * Random(i, wall.Origin.X * 2 + wall.Origin.Z, 23), y = Random(i, wall.Origin.Z * 3, 24) * (height - t - 0.2f) + 0.02f;
            if (!Clear(x, x + w, y, y + t, open, 0.55f)) continue;
            found++;
            for (int row = 0; row < 3; row++)
            {
                float inset = (row == 1 ? 0 : 0.12f) * w, from = x + inset, to = x + w - inset;
                int n = row == 1 ? 3 : 2;
                for (int k = 0; k < n; k++) Block(b, wall, from + (to - from) * k / n + 0.008f, from + (to - from) * (k + 1) / n - 0.008f, y + t * row / 3 + 0.006f, y + t * (row + 1) / 3 - 0.006f, 0.022f);
            }
        }
        if (only == 0) Quoins(b, wall, MathF.Min(height, 1.05f), open, only, 0.8f);
    }

    /// <summary>A row of boulders along the top of the foundation.</summary>
    private static void Foot(MeshBuilder b, Wall wall, List<Vector4> open, int only)
    {
        const float margin = BuildingPlan.PlinthMargin;
        var plinth = wall with { Origin = wall.Origin + wall.Out * margin };
        float x = -wall.Width / 2 - (only is 1 or BlockMesher.NoCorner ? 0 : margin), end = wall.Width / 2 + (only is -1 or BlockMesher.NoCorner ? 0 : margin);
        var doors = open.Where(o => o.Z <= 0).ToList();
        for (int i = 0; x < end - 0.05f; i++)
        {
            float w = MathF.Min(0.34f + 0.36f * Random(i, wall.Origin.X + wall.Origin.Z * 3, 31), end - x);
            if (end - x - w < 0.2f) w = end - x;
            if (!doors.Any(o => o.X - 0.35f < x + w && o.Y + 0.35f > x)) Block(b, plinth, x + 0.008f, x + w - 0.008f, -0.3f - 0.1f * Random(i, wall.Origin.Z, 32), -0.004f, 0.035f + 0.05f * Random(i, wall.Origin.X, 33));
            x += w;
        }
    }

    // ---------------------------------------------------------------- openings and chimneys

    /// <summary>A frame of real wood, or of stone in a stone wall.</summary>
    public static void Surround(MeshBuilder b, Opening o, Wall wall)
    {
        if (b.Detail is not { } detail) return;
        float left = o.Along - o.Width / 2, right = left + o.Width, top = o.Sill + o.Height, wide = detail.Storybook ? 0.12f : 0.08f, over = detail.Storybook ? 0.2f : 0.14f;
        switch (o.Kind)
        {
            case OpeningKind.ChapelWindow:
                Bar(left - 0.1f, right + 0.1f, o.Sill - 0.13f, o.Sill, Proud + 0.03f, true);
                return;
            case OpeningKind.ChapelDoor: return;
            case OpeningKind.Window or OpeningKind.ShutteredWindow or OpeningKind.Loft:
                Bar(left - wide + 0.02f, left + 0.02f, o.Sill, top, Proud);
                Bar(right - 0.02f, right + wide - 0.02f, o.Sill, top, Proud);
                Bar(left - wide - 0.05f, right + wide + 0.05f, top - 0.01f, top + over * 0.75f, Proud + 0.03f);
                Bar(left - wide - 0.03f, right + wide + 0.03f, o.Sill - 0.08f, o.Sill + 0.01f, Proud + 0.05f);
                return;
            default:
                // The way in stays as wide as it was.
                Bar(left - 0.12f, left, 0, top, Proud);
                Bar(right, right + 0.12f, 0, top, Proud);
                Bar(left - 0.22f, right + 0.22f, top, top + over + 0.04f, Proud + 0.05f);
                return;
        }

        void Bar(float x0, float x1, float y0, float y1, float out_, bool stone = false)
        {
            if (stone) { Block(b, wall, x0, x1, y0, y1, out_); return; }
            using var _ = b.Shade(0.88f + 0.2f * Random(x0, y0, 41));
            bool lying = x1 - x0 > y1 - y0;
            var s = Atlas.Wood;
            Vector2 Uv(float x, float y) => lying ? s.Uv(x, 0.2f + 0.6f * (y - y0) / (y1 - y0)) : s.Uv(y, 0.2f + 0.6f * (x - x0) / (x1 - x0));
            b.Quad(wall.At(x0, y0, out_), wall.At(x1, y0, out_), wall.At(x1, y1, out_), wall.At(x0, y1, out_), Uv(x0, y0), Uv(x1, y0), Uv(x1, y1), Uv(x0, y1));
            Edges(b, wall, x0, x1, y0, y1, 0, out_, null);
        }
    }

    /// <summary>The four narrow sides of a board on a wall.</summary>
    public static void Edges(MeshBuilder b, Wall wall, float x0, float x1, float y0, float y1, float in_, float out_, Vector3? paint)
    {
        var t = paint is null ? Atlas.PlainWood : Atlas.Lime;
        using var _ = b.Shade((paint ?? Vector3.One) * 0.8f);
        Vector3 deep = wall.Out * (out_ - in_), up = Vector3.UnitY * (y1 - y0), across = wall.Right * (x1 - x0);
        b.Picture(t, wall.At(x1, y0, out_), -deep, up);
        b.Picture(t, wall.At(x0, y0, in_), deep, up);
        b.Picture(t, wall.At(x0, y1, out_), across, -deep);
        b.Picture(t, wall.At(x0, y0, in_), across, deep);
    }

    /// <summary>Stones with a waist, a collar and a pot. In a picture book it leans.</summary>
    public static void Chimney(MeshBuilder b, HallPlan h, float x)
    {
        bool book = b.Detail!.Storybook;
        float low = h.TopHeight + h.RoofDepth * 0.25f * h.Pitch, ridge = h.RidgeHeight + h.Style.RoofThickness, top = ridge + (h.Style.ChimneyTop ?? (book ? 1.15f : 0.75f)), lean = book ? 0.16f : 0;
        (float Y, float Half, float X)[] rings = [(low, 0.42f, 0), (ridge - 0.25f, 0.41f, 0), (ridge + 0.05f, 0.35f, lean * 0.3f), (top, book ? 0.31f : 0.34f, lean)];
        for (int i = 0; i < rings.Length - 1; i++)
            for (int k = 0; k < 4; k++)
            {
                var (p, q) = (rings[i], rings[i + 1]);
                Vector3 a = Corner(p, k), c = Corner(p, k + 1);
                float v = MathF.Min(1, (q.Y - p.Y) / 1.6f);
                b.Quad(a, c, Corner(q, k + 1), Corner(q, k), Atlas.Stone.Uv(k * 0.8f, 0), Atlas.Stone.Uv(k * 0.8f + p.Half * 2, 0), Atlas.Stone.Uv(k * 0.8f + p.Half * 2, v), Atlas.Stone.Uv(k * 0.8f, v));
            }
        // A few stones stand out.
        for (int k = 0; k < 4; k++)
        {
            float a = MathF.PI / 2 * k;
            Vector3 out_ = new(MathF.Sin(a), 0, MathF.Cos(a));
            for (int i = 0; i < 3; i++)
            {
                float y = ridge + 0.1f + (top - ridge - 0.3f) * i / 3, share = (y - ridge) / (top - ridge), half = 0.35f + (rings[3].Half - 0.35f) * share, middle = lean * (0.3f + 0.7f * share);
                var face = new Wall(new Vector3(x + middle, 0, 0) + out_ * (half - 0.03f), new(out_.Z, 0, -out_.X), out_, half * 2);
                float at = (Random(k, i + x, 51) - 0.5f) * 0.36f;
                Block(b, face, at - 0.13f, at + 0.13f, y, y + 0.17f, 0.065f);
            }
        }
        float cap = rings[3].Half + 0.09f, cx = x + lean;
        b.Box(Atlas.Stone, new(cx - cap, top, -cap), new(cx + cap, top + 0.14f, cap), Sides.All);
        using (b.Push(Matrix4x4.CreateTranslation(cx, top + 0.14f, 0)))
        {
            using (b.Shade(new Vector3(0.42f, 0.17f, 0.09f))) b.Lathe([new(0.2f, 0), new(0.15f, 0.2f), new(0.19f, 0.32f), new(0.13f, 0.33f)], 8, Atlas.Lime);
            b.Lathe([new(0.14f, 0.3f), new(0, 0.29f)], 8, Atlas.Dark);
        }

        Vector3 Corner((float Y, float Half, float X) r, int k) { float a = MathF.PI / 2 * k - MathF.PI / 4; return new(x + r.X + MathF.Sign(MathF.Sin(a)) * r.Half, r.Y, MathF.Sign(MathF.Cos(a)) * r.Half); }
    }
}
