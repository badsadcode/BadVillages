using System.Numerics;

namespace BadVillages.Core;

/// <summary>Gabled, half-hipped and hipped roofs with thickness and a sagging ridge. The ridge runs along X.</summary>
public readonly partial record struct RoofShape(float Width, float Depth, float WallTop, float Pitch, float Overhang, float GableOverhang, float Thickness, float Sag, float Hip)
{
    /// <summary>For the roof of a wing: how far its left end runs on beyond its walls, at the eaves and how much more at the ridge. It has no gable there.</summary>
    public Vector2? Join { get; init; }
    /// <summary>Stretches of X where the eaves are left out, because a wing joins there: side (1 is +Z), from and to.</summary>
    public IReadOnlyList<(int Side, float From, float To)>? Gaps { get; init; }

    /// <summary>How far the eaves curl up, and how much further the roof reaches at the ridge than at the eaves.</summary>
    public float Flare { get; init; }
    public float Prow { get; init; }

    /// <summary>How far the slope is above a straight one.</summary>
    private float Curl(float t) => Flare <= 0 || Hip > 0 || t * HalfSpan >= Overhang ? 0 : Flare * (1 - t * HalfSpan / Overhang) * (1 - t * HalfSpan / Overhang);
    private bool Curls => Flare > 0 && Hip <= 0;

    public float HalfLength => Width / 2 + GableOverhang;
    public float HalfSpan => Depth / 2 + Overhang;
    public float EaveY => WallTop - Overhang * Pitch;
    public float RidgeY => WallTop + Depth / 2 * Pitch;
    /// <summary>How far the ridge starts from the end of the roof.</summary>
    private float Inset => Hip * HalfSpan;

    /// <summary>Underside of the roof above a point on a gable wall; walls stop here.</summary>
    public float UnderAt(float x, float z)
    {
        float y = WallTop + (Depth / 2 - MathF.Abs(z)) * Pitch;
        if (Hip <= 0) return y;
        float start = EaveY + (1 - Hip) * (RidgeY - EaveY);
        return MathF.Min(y, start + (HalfLength - MathF.Abs(x)) / Inset * (RidgeY - start));
    }

    /// <summary>Where the slopes are cut, so the ridge can sag between.</summary>
    private float[] Columns(int cuts)
    {
        float l = HalfLength, inner = l - Inset;
        var columns = new SortedSet<float> { -l, l };
        if (Hip > 0) { columns.Add(-l + Inset); columns.Add(l - Inset); }
        foreach (var (_, from, to) in Gaps ?? []) { columns.Add(from); columns.Add(to); }
        for (int i = 1; i < cuts; i++) columns.Add(-inner + 2 * inner * i / cuts);
        return [.. columns];
    }

    /// <summary>How far up the slope reaches at x, 1 being the ridge.</summary>
    private float Top(float x) => Hip > 0 ? MathF.Min(1, 1 - Hip + (1 - (1 - Hip)) * (HalfLength - MathF.Abs(x)) / Inset) : 1;

    /// <summary>Where a column is at a height; only the end that joins another roof is not upright.</summary>
    private float X(float x, float t) => Join is { } join && x <= -HalfLength + 1e-4f
        // Beside the wing it stops at the wall, under the eaves of the main roof; further in it would be seen in the room.
        ? Curls && t * HalfSpan < Overhang * 0.99f ? MathF.Max(-Width / 2 - join.X - join.Y * t, -Width / 2) : -Width / 2 - join.X - join.Y * t
        : Prow > 0 && Hip <= 0 && MathF.Abs(x) >= HalfLength - 1e-4f ? x + MathF.Sign(x) * Prow * t : x;

    /// <summary>How far up the slope the roof begins between two columns.</summary>
    private float Low(int side, float x0, float x1)
    {
        if (Gaps is null) return 0;
        float middle = (x0 + x1) / 2;
        foreach (var (at, from, to) in Gaps) if (at == side && middle > from && middle < to) return Overhang / HalfSpan;
        return 0;
    }

    /// <summary>The stretches with eaves, from -X to +X.</summary>
    private IEnumerable<(float From, float To)> Eaves(int side)
    {
        float from = -HalfLength;
        foreach (var gap in (Gaps ?? []).Where(g => g.Side == side).OrderBy(g => g.From)) { if (gap.From - from > 0.01f) yield return (from, gap.From); from = gap.To; }
        if (HalfLength - from > 0.01f) yield return (from, HalfLength);
    }

    /// <summary>A point of the roof: <paramref name="t"/> runs from the eaves to the ridge, and <paramref name="lift"/> 0 is its underside.</summary>
    internal Vector3 Place(float x, float t, int side, float lift) => At(x, t, side, lift);
    /// <summary>How far up there is a slope at x, 1 being the ridge.</summary>
    internal float UpTo(float x) => MathF.Max(0, Top(x));

    private Vector3 At(float x, float t, int side, float lift)
    {
        float l = HalfLength, bend = 1 - x * x / (l * l);
        return new Vector3(X(x, t), EaveY + t * (RidgeY - EaveY) - Sag * bend * t * MathF.Min(1, lift * 100) + lift + Curl(t), side * HalfSpan * (1 - t));
    }

    /// <summary>The boards somebody inside sees when there is no ceiling. <see cref="Build"/> leaves them out.</summary>
    public void Underside(MeshBuilder b)
    {
        var xs = Columns(MathF.Abs(Sag) > 0.03f ? 4 : 1);
        float low = Overhang / HalfSpan * 0.9f;
        var s = Atlas.Boards;
        using var _ = b.Shade(0.6f);
        foreach (int side in (int[])[1, -1])
            for (int i = 0; i < xs.Length - 1; i++)
            {
                float x0 = side > 0 ? xs[i] : xs[^(i + 1)], x1 = side > 0 ? xs[i + 1] : xs[^(i + 2)];
                b.Quad(At(x1, low, side, 0.012f), At(x0, low, side, 0.012f), At(x0, Top(x0), side, 0.012f), At(x1, Top(x1), side, 0.012f),
                    s.Uv(x1 * side, 0), s.Uv(x0 * side, 0), s.Uv(x0 * side, Top(x0)), s.Uv(x1 * side, Top(x1)));
            }
    }

    private int[] Ends => Join is null ? [1, -1] : [1];

    public void Build(MeshBuilder b, Strip strip, int lod, bool ridgeCap)
    {
        float l = HalfLength, hipAt = 1 - Hip, inner = l - Inset, foot = Overhang / HalfSpan;
        var xs = Columns(lod == 0 && MathF.Abs(Sag) > 0.03f ? Sag < -0.2f ? 6 : 4 : lod == 1 && MathF.Abs(Sag) > 0.12f ? 2 : 1);

        foreach (int side in (int[])[1, -1])
        {
            for (int i = 0; i < xs.Length - 1; i++)
            {
                // Seen from outside, "left" is -X on the front and +X on the back.
                float x0 = side > 0 ? xs[i] : xs[^(i + 1)], x1 = side > 0 ? xs[i + 1] : xs[^(i + 2)];
                float t0 = Top(x0), t1 = Top(x1), low = Low(side, x0, x1);
                if (Curls && low < foot)
                {
                    // Up to the wall in two steps, or in one from far away.
                    foreach (var (p, q) in lod == 2 ? ((float, float)[])[(0, foot)] : [(0, foot * 0.5f), (foot * 0.5f, foot)])
                        b.Quad(At(x0, p, side, Thickness), At(x1, p, side, Thickness), At(x1, q, side, Thickness), At(x0, q, side, Thickness),
                            strip.Uv(X(x0, p) * side, p), strip.Uv(X(x1, p) * side, p), strip.Uv(X(x1, q) * side, q), strip.Uv(X(x0, q) * side, q));
                    low = foot;
                }
                b.Quad(At(x0, low, side, Thickness), At(x1, low, side, Thickness), At(x1, t1, side, Thickness), At(x0, t0, side, Thickness),
                    strip.Uv(X(x0, low) * side, low), strip.Uv(X(x1, low) * side, low), strip.Uv(X(x1, t1) * side, t1), strip.Uv(X(x0, t0) * side, t0));
            }
            if (lod < 2)
                using (b.Shade(0.72f)) foreach (var (from, to) in Eaves(side))
                {
                    var (a, e) = side > 0 ? (from, to) : (to, from);
                    b.Quad(At(a, 0, side, 0), At(e, 0, side, 0), At(e, 0, side, Thickness), At(a, 0, side, Thickness), strip.Uv(a, 0), strip.Uv(e, 0), strip.Uv(e, 0.07f), strip.Uv(a, 0.07f));
                }
            if (lod < 2)
                using (b.Shade(0.5f))
                {
                    // Only the part outside the walls can be seen from below.
                    float inside = Overhang / HalfSpan * 1.1f, end = MathF.Min(1, hipAt);
                    foreach (var (from, to) in Eaves(side))
                    {
                        var (a, e) = side > 0 ? (from, to) : (to, from);
                        b.Quad(At(e, 0, side, 0), At(a, 0, side, 0), At(a, inside, side, 0), At(e, inside, side, 0),
                            Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(to - from, 0), Atlas.Boards.Uv(to - from, 0.4f), Atlas.Boards.Uv(0, 0.4f));
                    }
                    if (GableOverhang > 0.05f && end > inside)
                        foreach (int g in Ends)
                        {
                            float outer = l * g, wall = (l - GableOverhang) * g;
                            var (p, q) = g * side > 0 ? (outer, wall) : (wall, outer);
                            b.Quad(At(p, inside, side, 0), At(q, inside, side, 0), At(q, end, side, 0), At(p, end, side, 0),
                                Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(0.4f, 0), Atlas.Boards.Uv(0.4f, 1), Atlas.Boards.Uv(0, 1));
                            if (Hip <= 0) continue;
                            // The sliver between the slope and the hip, up to where the wall meets it.
                            Vector3 rim = At(outer, end, side, 0), low = At(wall, end, side, 0), high = At(wall, Top(wall), side, 0);
                            var (r, s) = g * side > 0 ? (rim, low) : (low, rim);
                            b.Triangle(r, s, high, Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(0.4f, 0), Atlas.Boards.Uv(0.4f, 0.3f));
                        }
                }
            // The cut edge at the gables.
            if (hipAt > 0.01f && lod < 2)
                using (b.Shade(0.8f))
                    foreach (int g in Ends)
                    {
                        float x = l * g;
                        foreach (var (from, to) in Curls ? ((float, float)[])[(0, foot * 0.5f), (foot * 0.5f, foot), (foot, hipAt)] : [(0f, hipAt)])
                        {
                        var (t0, t1) = g * side > 0 ? (from, to) : (to, from);
                        b.Quad(At(x, t0, side, 0), At(x, t1, side, 0), At(x, t1, side, Thickness), At(x, t0, side, Thickness),
                            strip.Uv(0, 0.02f), strip.Uv(HalfSpan * 1.4f, 0.02f), strip.Uv(HalfSpan * 1.4f, 0.09f), strip.Uv(0, 0.09f));
                        }
                    }
        }

        if (Hip > 0)
            foreach (int g in (int[])[1, -1])
            {
                float z = HalfSpan * (1 - hipAt);
                Vector3 p = At(l * g, hipAt, g, Thickness), q = At(l * g, hipAt, -g, Thickness), top = At((l - Inset) * g, 1, 1, Thickness), down = new(0, -Thickness, 0);
                b.Triangle(p, q, top, strip.Uv(-z, hipAt * 0.9f), strip.Uv(z, hipAt * 0.9f), strip.Uv(0, 1));
                if (lod < 2)
                    using (b.Shade(0.72f)) b.Quad(p + down, q + down, q, p, strip.Uv(-z, 0), strip.Uv(z, 0), strip.Uv(z, 0.07f), strip.Uv(-z, 0.07f));
                if (lod == 0)
                    using (b.Shade(0.5f)) b.Triangle(q + down, p + down, top + down, Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(2 * z, 0), Atlas.Boards.Uv(z, 1));
            }

        if (b.Detail is { } detail) { Cover(b, strip, detail, ridgeCap); return; }
        if (ridgeCap && lod == 0)
            using (b.Shade(0.82f))
            {
                float w = 0.32f, drop = w * Pitch + 0.05f;
                var ridge = xs.Where(x => MathF.Abs(x) <= inner + 1e-4f).ToArray();
                for (int i = 0; i < ridge.Length - 1; i++)
                {
                    Vector3 p = At(ridge[i], 1, 1, Thickness) + new Vector3(i == 0 ? -0.04f : 0, 0.08f, 0), q = At(ridge[i + 1], 1, 1, Thickness) + new Vector3(i == ridge.Length - 2 ? 0.04f : 0, 0.08f, 0);
                    Vector3 f = new(0, -drop, w), k = new(0, -drop, -w);
                    b.Quad(p + f, q + f, q, p, strip.Uv(ridge[i], 0.72f), strip.Uv(ridge[i + 1], 0.72f), strip.Uv(ridge[i + 1], 0.84f), strip.Uv(ridge[i], 0.84f));
                    b.Quad(q + k, p + k, p, q, strip.Uv(ridge[i + 1], 0.72f), strip.Uv(ridge[i], 0.72f), strip.Uv(ridge[i], 0.84f), strip.Uv(ridge[i + 1], 0.84f));
                }
            }
    }
}
