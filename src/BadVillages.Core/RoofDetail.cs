using System.Numerics;

namespace BadVillages.Core;

/// <summary>Roofs with real layers of straw, tiles, slates, shingles or sods. They lie on the smooth roof, which closes the gaps between them.</summary>
public readonly partial record struct RoofShape
{
    /// <summary>One slope, seen from outside: metres from left to right, 0 to 1 from the eaves to the ridge, and metres above the smooth roof.</summary>
    private sealed record Slope(Func<float, float, float, Vector3> At, Func<float, (float Left, float Right)> Ends, Func<float, float> Low, float[] Cuts, float From, int Seed);

    private float Height(float x, float t)
    {
        float l = HalfLength, bend = MathF.Max(0, 1 - x * x / (l * l));
        return EaveY + t * (RidgeY - EaveY) - Sag * bend * t + Curl(t) + Thickness;
    }

    private List<Slope> Slopes()
    {
        var roof = this;
        var slopes = new List<Slope>();
        foreach (int side in (int[])[1, -1])
        {
            float joined = Join is null ? 0 : 1;
            slopes.Add(new((a, t, lift) => new(a * side, roof.Height(a * side, t) + lift, side * roof.HalfSpan * (1 - t)), Ends, a => roof.Low(side, a * side, a * side),
                [.. (Gaps ?? []).Where(g => g.Side == side).SelectMany(g => new[] { g.From * side, g.To * side }).Order()], 0, side + 2));

            (float, float) Ends(float t)
            {
                float reach = roof.Hip > 0 ? roof.HalfLength - MathF.Max(0, t - 1 + roof.Hip) / roof.Hip * roof.Inset : roof.HalfLength + roof.Prow * t;
                float left = joined > 0 ? roof.X(-roof.HalfLength, t) : -reach;
                return side > 0 ? (left, reach) : (-reach, -left);
            }
        }
        if (Hip > 0)
            foreach (int g in (int[])[1, -1])
            {
                float X(float t) => roof.HalfLength - (t - 1 + roof.Hip) / roof.Hip * roof.Inset;
                slopes.Add(new((a, t, lift) => new(g * X(t), roof.Height(X(t), t) + lift, -a * g), t => (-roof.HalfSpan * (1 - t), roof.HalfSpan * (1 - t)), _ => 0, [], 1 - Hip, g + 6));
            }
        return slopes;
    }

    /// <param name="main">Dormers, porches and the like are too small for rafters.</param>
    private void Cover(MeshBuilder b, Strip strip, Detailing detail, bool main)
    {
        var kind = detail.KindOf(strip);
        if (kind == RoofKind.Clay) return;
        foreach (var slope in Slopes())
            switch (kind)
            {
                case RoofKind.Thatch: Straw(b, strip, slope, detail, main); break;
                case RoofKind.Turf: Sods(b, strip, slope, main); break;
                default: Tiles(b, strip, slope, kind, detail); break;
            }
        if (kind == RoofKind.Thatch) StrawRidge(b, strip, detail, main);
        else if (kind != RoofKind.Turf) RidgeTiles(b, strip, kind, detail);
        Timbers(b, kind, detail, main);
    }

    private static float Random(int a, int b, int c) => Noise.Hash(a, b, (ulong)(c + 700));

    /// <summary>A piece of one layer: its upper face and the step down to the layer below.</summary>
    private static void Piece(MeshBuilder b, Strip s, Slope p, float a0, float a1, float t0, float t1, (float T, float Lift) left, (float T, float Lift) right, float shade)
    {
        const float rest = 0.012f;
        var (l0, r0) = p.Ends(t0);
        var (l1, r1) = p.Ends(t1);
        float x0 = Math.Clamp(a0, l0, r0), x1 = Math.Clamp(a1, l0, r0), x2 = Math.Clamp(a1, l1, r1), x3 = Math.Clamp(a0, l1, r1);
        if (x1 - x0 < 0.01f && x2 - x3 < 0.01f) return;
        using (b.Shade(shade)) b.Quad(p.At(x0, left.T, left.Lift), p.At(x1, right.T, right.Lift), p.At(x2, t1, rest), p.At(x3, t1, rest), s.Uv(x0, t0), s.Uv(x1, t0), s.Uv(x2, t1), s.Uv(x3, t1));
        using (b.Shade(shade * 0.62f)) b.Quad(p.At(x0, left.T, -0.01f), p.At(x1, right.T, -0.01f), p.At(x1, right.T, right.Lift), p.At(x0, left.T, left.Lift), s.Uv(x0, t0), s.Uv(x1, t0), s.Uv(x1, t0 + 0.02f), s.Uv(x0, t0 + 0.02f));
    }

    /// <summary>The ends of a layer, seen from the gables.</summary>
    private static void End(MeshBuilder b, Strip s, Slope p, float t0, float t1, float lift)
    {
        var (l0, r0) = p.Ends(t0);
        var (l1, r1) = p.Ends(t1);
        using var _ = b.Shade(0.7f);
        b.Quad(p.At(r0, t0, -0.01f), p.At(r1, t1, -0.01f), p.At(r1, t1, 0.012f), p.At(r0, t0, lift), s.Uv(0, 0.02f), s.Uv(0.6f, 0.02f), s.Uv(0.6f, 0.03f), s.Uv(0, 0.05f));
        b.Quad(p.At(l1, t1, -0.01f), p.At(l0, t0, -0.01f), p.At(l0, t0, lift), p.At(l1, t1, 0.012f), s.Uv(0, 0.02f), s.Uv(0.6f, 0.02f), s.Uv(0.6f, 0.05f), s.Uv(0, 0.03f));
    }

    /// <summary>Where a layer is cut into pieces: about every <paramref name="step"/> metres, and where a wing begins or ends.</summary>
    private static List<float> Columns(Slope p, float t0, float t1, Func<int, float> at, float step)
    {
        var (l0, r0) = p.Ends(t0);
        var (l1, r1) = p.Ends(t1);
        float left = MathF.Min(l0, l1), right = MathF.Max(r0, r1);
        var all = new List<float> { left, right };
        for (int i = (int)MathF.Floor(left / step) - 1; at(i) < right; i++) if (at(i) > left) all.Add(at(i));
        all.AddRange(p.Cuts.Where(c => c > left && c < right));
        all.Sort();
        // Nothing narrower than a finger, but the cuts of the wings stay where they are.
        for (int i = all.Count - 2; i > 0; i--) if (!p.Cuts.Contains(all[i]) && (all[i + 1] - all[i] < 0.04f || all[i] - all[i - 1] < 0.04f)) all.RemoveAt(i);
        return all;
    }

    private void Straw(MeshBuilder b, Strip s, Slope p, Detailing detail, bool main)
    {
        // As many layers as the texture shows, or fewer and thicker ones.
        int layers = detail.Rich ? 6 : 5;
        int step = detail.Storybook ? 2 : 1;
        float thick = (detail.Storybook ? 0.13f : 0.075f) * MathF.Min(1, HalfSpan / 1.5f);
        for (int k = 0; k < layers; k += step)
        {
            float t0 = k / (float)layers, t1 = MathF.Min(1, (k + step) / (float)layers), wave = 0.045f;
            if (t1 <= p.From) continue;
            t0 = MathF.Max(t0, p.From);
            var columns = Columns(p, t0, t1, i => (i + 0.35f * Random(i, k, p.Seed)) * 0.34f, 0.34f);
            for (int i = 0; i < columns.Count - 1; i++)
            {
                float low = p.Low((columns[i] + columns[i + 1]) / 2), from = MathF.Max(t0, low);
                if (from >= t1) continue;
                (float, float) Edge(int n)
                {
                    bool end = n == 0 || n == columns.Count - 1;
                    float r = Random(n, k + 20, p.Seed);
                    return (from - (k == 0 || end || from > t0 ? 0 : wave * (n % 2 == 0 ? r : 0.35f * r)), thick * (end ? 1 : 0.75f + 0.5f * Random(n, k + 40, p.Seed)));
                }
                Piece(b, s, p, columns[i], columns[i + 1], from, t1, Edge(i), Edge(i + 1), 0.95f + 0.09f * Random(i, k + 60, p.Seed));
                // Straw hangs over the edge.
                if (k > 0 || low > 0 || p.From > 0 || !main) continue;
                if (columns[i] < p.Ends(0).Left - 0.01f || columns[i + 1] > p.Ends(0).Right + 0.01f) continue;
                float a = columns[i], c = columns[i + 1], tip = a + (c - a) * (0.3f + 0.4f * Random(i, 80, p.Seed));
                using (b.Shade(0.8f)) b.Triangle(p.At(tip, 0.002f, -Thickness - 0.05f - 0.07f * Random(i, 81, p.Seed)), p.At(c, -0.004f, -Thickness * 0.75f), p.At(a, -0.004f, -Thickness * 0.75f), s.Uv(tip, 0), s.Uv(c, 0.06f), s.Uv(a, 0.06f));
            }
            End(b, s, p, t0, t1, thick);
        }
    }

    /// <summary>A second layer over the ridge, cut into points.</summary>
    private void StrawRidge(MeshBuilder b, Strip s, Detailing detail, bool main)
    {
        float lift = (detail.Storybook ? 0.17f : 0.11f) * (main ? 1 : 0.7f), length = MathF.Sqrt(HalfSpan * HalfSpan + (RidgeY - EaveY) * (RidgeY - EaveY)), deep = MathF.Min(main ? 0.7f : 0.3f, length * 0.3f) / length;
        foreach (var p in Slopes().Take(2))
        {
            var (left, right) = p.Ends(1);
            int points = Math.Max(1, (int)MathF.Round((right - left) / 0.7f));
            for (int i = 0; i < points * 2; i++)
            {
                float a = left + (right - left) * i / (points * 2), c = left + (right - left) * (i + 1) / (points * 2);
                float low = 1 - deep * (i % 2 == 0 ? 0.68f : 1), high = 1 - deep * (i % 2 == 0 ? 1 : 0.68f);
                Piece(b, s, p with { Ends = _ => (left, right) }, a, c, 0.8f, 1, (low, lift * 0.85f), (high, lift * 0.85f), 0.86f);
                using (b.Shade(0.9f)) b.Quad(p.At(a, 1 - deep * 0.55f, lift * 0.4f), p.At(c, 1 - deep * 0.55f, lift * 0.4f), p.At(c, 1, lift), p.At(a, 1, lift), s.Uv(a, 0.86f), s.Uv(c, 0.86f), s.Uv(c, 0.97f), s.Uv(a, 0.97f));
            }
            if (Hip > 0) continue;
            using var __ = b.Shade(0.7f);
            b.Triangle(p.At(right, 1 - deep * 0.68f, 0), p.At(right, 1, 0), p.At(right, 1, lift), s.Uv(0, 0.02f), s.Uv(0.5f, 0.02f), s.Uv(0.5f, 0.06f));
            b.Triangle(p.At(left, 1, 0), p.At(left, 1 - deep * 0.68f, 0), p.At(left, 1, lift), s.Uv(0, 0.02f), s.Uv(0.5f, 0.02f), s.Uv(0, 0.06f));
        }
        if (!main) return;
        // Hazel rods hold it down.
        foreach (var p in Slopes().Take(2))
        {
            var (left, right) = p.Ends(1);
            for (int i = 0; i < 4; i++)
            {
                float a = left + (right - left) * i / 4, c = left + (right - left) * (i + 1) / 4, t = 1 - deep * 0.42f;
                b.Beam(p.At(a, t, lift * 0.75f), p.At(c, t, lift * 0.75f), Vector3.UnitY, 0.035f, 0.035f, false);
            }
        }
    }

    private void Tiles(MeshBuilder b, Strip s, Slope p, RoofKind kind, Detailing detail)
    {
        var (rows, columns) = kind switch { RoofKind.Tiles => (13, 30), RoofKind.Slate when detail.Rich => (15, 26), _ => (12, 38) };
        float lip = (kind switch { RoofKind.Tiles => 0.045f, RoofKind.Slate => 0.028f, _ => 0.036f }) * (detail.Storybook ? 1.6f : 1), one = s.Width / columns;
        // Small roofs get fewer rows, or theirs would be paper strips.
        float slope = MathF.Sqrt(HalfSpan * HalfSpan + (RidgeY - EaveY) * (RidgeY - EaveY));
        int step = slope / rows < 0.17f ? 2 : 1;
        if (slope / rows < 0.09f) step = 3;
        // The atlas keeps a few rows of pixels at the edges of a band.
        float Line(int row) => Math.Clamp((row / (float)rows * s.Rows - 4) / (s.Rows - 8), 0, 1);
        for (int row = 0; row < rows; row += step)
        {
            float t0 = Line(row), t1 = Line(Math.Min(rows, row + step));
            if (t1 <= p.From + 0.001f) continue;
            t0 = MathF.Max(t0, p.From);
            // Two or three hang together, which nobody can tell and saves half the triangles.
            int group = kind == RoofKind.Tiles ? 2 : 3, r = row;
            var cuts = Columns(p, t0, t1, i => (i * group + (Random(i, r, p.Seed) > 0.5f ? 1 : 0) - (r & 1) * 0.5f) * one, one * group);
            for (int i = 0; i < cuts.Count - 1; i++)
            {
                float from = MathF.Max(t0, p.Low((cuts[i] + cuts[i + 1]) / 2));
                if (from >= t1) continue;
                float random = Random(i, row + 100, p.Seed), other = Random(i, row + 200, p.Seed);
                // One in twelve has slipped.
                float slip = row > 0 && from == t0 ? (random > 0.92f ? 0.3f : 0.12f * other) * (t1 - t0) : 0, high = lip * (0.8f + 0.5f * other), tilt = random > 0.92f ? lip * 0.7f : 0;
                Piece(b, s, p, cuts[i], cuts[i + 1], from, t1, (from - slip, high + tilt), (from - slip, high), 0.95f + 0.1f * random);
            }
            End(b, s, p, t0, t1, lip);
        }
    }

    /// <summary>Round tiles along the ridge and the hips, or two boards on a roof of shingles.</summary>
    private void RidgeTiles(MeshBuilder b, Strip s, RoofKind kind, Detailing detail)
    {
        float wide = (detail.Storybook ? 0.2f : 0.16f) * MathF.Min(1, 0.4f + HalfSpan / 2);
        var p = Slopes()[0];
        var (left, right) = p.Ends(1);
        if (kind == RoofKind.Shingles)
        {
            foreach (var slope in Slopes().Take(2))
                for (int i = 0; i < 4; i++)
                {
                    var (l, r) = slope.Ends(1);
                    float a = l + (r - l) * i / 4, c = l + (r - l) * (i + 1) / 4, down = 1 - wide * 1.3f / HalfSpan;
                    Vector3 up = Vector3.UnitY * 0.05f;
                    Vector3 q0 = slope.At(a, down, 0.04f), q1 = slope.At(c, down, 0.04f), q2 = slope.At(c, 1, 0.04f), q3 = slope.At(a, 1, 0.04f);
                    b.Quad(q0 + up, q1 + up, q2 + up, q3 + up, Atlas.Wood.Uv(a, 0), Atlas.Wood.Uv(c, 0), Atlas.Wood.Uv(c, 1), Atlas.Wood.Uv(a, 1));
                    using (b.Shade(0.7f)) b.Quad(q0 - up, q1 - up, q1 + up, q0 + up, Atlas.Wood.Uv(a, 0), Atlas.Wood.Uv(c, 0), Atlas.Wood.Uv(c, 0.3f), Atlas.Wood.Uv(a, 0.3f));
                }
            return;
        }
        int count = Math.Max(1, (int)MathF.Round((right - left) / 0.42f));
        for (int i = 0; i < count; i++) Cap(p.At(left + (right - left) * i / count, 1, 0), p.At(left + (right - left) * (i + 1.08f) / count, 1, 0), i, Vector3.UnitZ, Pitch);
        if (Hip <= 0) return;
        var roof = this;
        foreach (int end in (int[])[1, -1])
            foreach (int side in (int[])[1, -1])
            {
                float low = 1 - Hip;
                Vector3 On(float t) => new(end * (roof.HalfLength - (t - low) / roof.Hip * roof.Inset), roof.Height(roof.HalfLength, t), side * roof.HalfSpan * (1 - t));
                Vector3 foot = On(low), top = On(1), along = Vector3.Normalize((top - foot) with { Y = 0 });
                int n = Math.Max(1, (int)MathF.Round(Vector3.Distance(foot, top) / 0.42f));
                for (int i = 0; i < n; i++) Cap(Vector3.Lerp(foot, top, i / (float)n), Vector3.Lerp(foot, top, (i + 1.08f) / n), i, new Vector3(-along.Z, 0, along.X), Pitch * 0.7f);
            }

        void Cap(Vector3 from, Vector3 to, int i, Vector3 across, float fall)
        {
            // Seen along the ridge: down one side, over the top, down the other.
            float lift = 0.02f + 0.02f * Random(i, 300, 1), v = 0.70f;
            Vector2[] arch = [new(wide, -wide * fall + 0.03f), new(wide * 0.45f, 0.05f), new(-wide * 0.45f, 0.05f), new(-wide, -wide * fall + 0.03f)];
            // The end that lies on its neighbour is higher.
            Vector3 P(Vector3 at, Vector2 q, float up) => at + across * q.X + Vector3.UnitY * (q.Y + up);
            var d = to - from;
            bool flip = Vector3.Dot(Vector3.Cross(d, -across), Vector3.UnitY) < 0;
            using var _ = b.Shade(0.86f + 0.12f * Random(i, 301, 1));
            for (int k = 0; k < 3; k++)
            {
                Vector3 q0 = P(from, arch[k], lift + 0.03f), q1 = P(to, arch[k], lift), q2 = P(to, arch[k + 1], lift), q3 = P(from, arch[k + 1], lift + 0.03f);
                Vector2 u0 = s.Uv(k * 0.1f, v), u1 = s.Uv(k * 0.1f + 0.2f, v), u2 = s.Uv(k * 0.1f + 0.2f, v + 0.05f), u3 = s.Uv(k * 0.1f, v + 0.05f);
                if (flip) b.Quad(q1, q0, q3, q2, u1, u0, u3, u2); else b.Quad(q0, q1, q2, q3, u0, u1, u2, u3);
            }
            Vector3[] mouth = [.. arch.Select(q => P(from, q, lift + 0.03f))];
            if (!flip) Array.Reverse(mouth);
            if (Vector3.Dot(Vector3.Cross(mouth[1] - mouth[0], mouth[2] - mouth[0]), d) > 0) Array.Reverse(mouth);
            using (b.Shade(0.6f)) b.Polygon(mouth, [s.Uv(0, v), s.Uv(0.1f, v), s.Uv(0.2f, v), s.Uv(0.3f, v)]);
        }
    }

    /// <summary>Uneven sods with grass in them, kept from sliding off by a log.</summary>
    private void Sods(MeshBuilder b, Strip s, Slope p, bool main)
    {
        const int rows = 5;
        for (int k = 0; k < rows; k++)
        {
            float t0 = MathF.Max(p.From, k / (float)rows), t1 = (k + 1f) / rows;
            if (t1 <= p.From) continue;
            var cuts = Columns(p, t0, t1, i => i * 0.62f, 0.62f);
            for (int i = 0; i < cuts.Count - 1; i++)
            {
                float from = MathF.Max(t0, p.Low((cuts[i] + cuts[i + 1]) / 2));
                if (from >= t1) continue;
                var (l0, r0) = p.Ends(from);
                var (l1, r1) = p.Ends(t1);
                float Lift(float a, float t, float l, float r) => 0.015f + (a <= l + 0.01f || a >= r - 0.01f || t <= p.From + 0.001f ? 0 : 0.10f * Random((int)MathF.Round(a * 50), (int)MathF.Round(t * 50), p.Seed));
                float x0 = Math.Clamp(cuts[i], l0, r0), x1 = Math.Clamp(cuts[i + 1], l0, r0), x2 = Math.Clamp(cuts[i + 1], l1, r1), x3 = Math.Clamp(cuts[i], l1, r1);
                if (x1 - x0 < 0.01f && x2 - x3 < 0.01f) continue;
                // The middle row is shared by both slopes of the ridge, so it must not depend on the side.
                float top = t1 > 0.999f ? 0.05f : -1;
                b.Quad(p.At(x0, from, Lift(x0, from, l0, r0)), p.At(x1, from, Lift(x1, from, l0, r0)), p.At(x2, t1, top > 0 ? top : Lift(x2, t1, l1, r1)), p.At(x3, t1, top > 0 ? top : Lift(x3, t1, l1, r1)),
                    s.Uv(x0, MathF.Max(from, 0.07f)), s.Uv(x1, MathF.Max(from, 0.07f)), s.Uv(x2, t1), s.Uv(x3, t1));
            }
        }
        // Grass: most of it at the edges, where it shows against the sky.
        int tufts = main ? (int)(HalfLength * 9) : 5;
        for (int i = 0; i < tufts; i++)
        {
            float t = (i % 3) switch { 0 => 0.02f, 1 => 0.985f, _ => 0.1f + 0.8f * Random(i, 400, p.Seed) };
            if (t < p.From) continue;
            var (left, right) = p.Ends(t);
            float a = left + (right - left) * Random(i, 401, p.Seed), high = 0.12f + 0.14f * Random(i, 402, p.Seed);
            if (p.Low(a) > t) continue;
            for (int k = 0; k < 2; k++)
            {
                float lean = (Random(i, 403 + k, p.Seed) - 0.5f) * 0.16f, w = 0.05f;
                Vector3 foot = p.At(a + k * 0.07f, t, 0.02f), side = (p.At(a + 0.1f, t, 0) - p.At(a, t, 0)) * (w / 0.1f), tip = foot + Vector3.UnitY * high + side * (lean / w);
                Vector2 u = s.Uv(a, 0.3f), v = s.Uv(a + 0.1f, 0.3f), n = s.Uv(a + 0.05f, 0.36f);
                using var _ = b.Shade(1.1f);
                b.Triangle(foot - side, foot + side, tip, u, v, n);
                b.Triangle(foot + side, foot - side, tip, v, u, n);
            }
        }
        if (!main || p.From > 0) return;
        foreach (var (from, to) in Stretches(p))
        {
            Vector3 up = Vector3.UnitY * 0.07f;
            b.Beam(p.At(from, 0.012f, 0) + up, p.At(to, 0.012f, 0) + up, Vector3.UnitY, 0.15f, 0.15f);
            int pegs = Math.Max(1, (int)((to - from) / 1.3f));
            for (int i = 0; i < pegs; i++) b.Beam(p.At(from + (to - from) * (i + 0.5f) / pegs, -0.012f, -Thickness * 0.7f), p.At(from + (to - from) * (i + 0.5f) / pegs, -0.012f, 0.24f), Vector3.UnitX, 0.06f, 0.06f);
        }
    }

    /// <summary>The parts of a slope that have eaves.</summary>
    private static IEnumerable<(float From, float To)> Stretches(Slope p)
    {
        var (left, right) = p.Ends(0);
        float[] at = [left, .. p.Cuts.Where(c => c > left && c < right), right];
        for (int i = 0; i < at.Length - 1; i++) if (at[i + 1] - at[i] > 0.2f && p.Low((at[i] + at[i + 1]) / 2) <= 0) yield return (at[i], at[i + 1]);
    }

    /// <summary>Rafters under the eaves, purlins under the gables, and boards along their edges.</summary>
    private void Timbers(MeshBuilder b, RoofKind kind, Detailing detail, bool main)
    {
        var slopes = Slopes();
        float size = detail.Storybook ? 0.14f : 0.1f, wall = Overhang / HalfSpan;
        if (main && Overhang > 0.18f)
            foreach (var p in slopes.Take(2))
                foreach (var (from, to) in Stretches(p))
                {
                    int n = Math.Max(1, (int)((to - from) / (detail.Storybook ? 0.95f : 0.75f)));
                    for (int i = 0; i < n; i++)
                    {
                        float a = from + (to - from) * (i + 0.5f) / n;
                        b.Beam(p.At(a, wall * 1.02f, -Thickness - size * 0.5f), p.At(a, wall * 0.12f, -Thickness - size * 0.35f), Vector3.UnitX, size, size * 1.1f);
                    }
                }
        if (Hip >= 1 || GableOverhang < 0.05f) return;
        // Straw and sods hang over the board, tiles end at it.
        bool soft = kind is RoofKind.Thatch or RoofKind.Turf;
        float width = (detail.Storybook ? 0.26f : 0.19f) * (main ? 1 : 0.6f), lift = soft ? -Thickness - width * 0.25f : -Thickness * 0.55f, thick = main ? 0.05f : 0.035f, end = 1 - Hip;
        foreach (var p in slopes.Take(2))
            foreach (int g in (int[])[1, -1])
            {
                bool joined = Join is not null && MathF.Sign(p.At(g, 0, 0).X) < 0;
                // Dormers and porches run into something bigger with their left end. Only the tiny roof over a smoke hole stands free.
                if (joined || !main && g != MathF.Sign(p.At(1, 0, 0).X) && Width > 1.3f) continue;
                float[] at = Curl(0) > 0 ? [0, wall * 0.5f, wall, end] : [0, end];
                for (int i = 0; i < at.Length - 1; i++)
                {
                    float A(float t) => (g > 0 ? p.Ends(t).Right : p.Ends(t).Left) + g * (soft ? -0.06f : 0.02f);
                    b.Beam(p.At(A(at[i]), at[i], lift), p.At(A(at[i + 1]), at[i + 1], lift), Vector3.UnitY, width, thick);
                }
                if (!main || GableOverhang < 0.18f) continue;
                foreach (float t in (float[])[0.5f, 0.98f])
                {
                    if (t > end || t > 0.9f && p.Seed != 3) continue;
                    float reach = g * (HalfLength - 0.05f), inner = g * (Width / 2 - 0.02f);
                    b.Beam(p.At(inner, t, -Thickness - 0.09f), p.At(reach, t, -Thickness - 0.09f), Vector3.UnitY, 0.16f, 0.14f);
                }
            }
    }
}
