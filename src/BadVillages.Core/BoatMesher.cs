using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>Open wooden boats. The bow points along +Z and y = 0 is the water they float on.</summary>
public static class BoatMesher
{
    /// <summary>How deep a rowing boat reaches below the water, and how high its sides stand above it.</summary>
    public const float RowboatKeel = 0.2f, RowboatSide = 0.42f;

    /// <summary>The lines of a hull. Heights are relative to the water.</summary>
    /// <param name="Prow">How far stem and stern rise above the sides. Boats without a prow have a flat stern.</param>
    private sealed record Hull(float Half, float Beam, float Keel, float Side, float Prow)
    {
        private bool Pointed => Prow > 0;
        /// <summary>Half its width at the rail, for t from -1 at the stern to 1 at the bow.</summary>
        private float Wide(float t) => Beam * (t > 0 || Pointed ? MathF.Pow(MathF.Max(0, 1 - MathF.Pow(MathF.Abs(t), 2.4f)), 0.8f) : 1 - 0.32f * t * t);
        private float Rail(float t) => Side + (Pointed ? Prow * MathF.Pow(MathF.Abs(t), 5) : 0) + 0.22f * t * t * (t > 0 ? 1 : 0.35f);
        private float Bottom(float t) => -Keel + (Keel + Rail(t) * 0.55f) * MathF.Pow(MathF.Abs(t), t > 0 || Pointed ? 5 : 9) * (t > 0 || Pointed ? 1 : 0.4f);

        /// <summary>A spot on the right side: s runs from 0 at the keel to 1 at the rail.</summary>
        public Vector3 At(float t, float s)
        {
            // Full below, almost upright above.
            float out_ = MathF.Pow(s, 0.55f), low = Bottom(t), top = Rail(t);
            return new(Wide(t) * out_, low + (top - low) * (0.12f * s + 0.88f * s * s), t * Half * (1 + 0.05f * s * MathF.Sign(t) * (MathF.Abs(t) > 0.98f ? 1 : 0)));
        }

        /// <summary>Half the width inside at some height.</summary>
        public float Inside(float t, float y)
        {
            float low = 0, high = 1;
            for (int i = 0; i < 10; i++) { float s = (low + high) / 2; if (At(t, s).Y < y) low = s; else high = s; }
            return MathF.Max(0, At(t, low).X - 0.05f);
        }
    }

    /// <param name="paint">Colour of the uppermost plank.</param>
    /// <param name="prow">Pointed at both ends, the way it was done in the north.</param>
    public static void Rowboat(MeshBuilder b, Vector3 paint, bool prow, int lod)
    {
        var hull = new Hull(2.15f, 0.72f, RowboatKeel, RowboatSide, prow ? 0.45f : 0);
        Planks(b, hull, paint, prow, lod);
        if (lod == 2) return;
        foreach (float z in (float[])[-0.95f, 0.15f, 1.1f])
        {
            float half = hull.Inside(z / 2.15f, 0.24f);
            b.Box(Atlas.Wood, new(-half, 0.2f, z - 0.13f), new(half, 0.25f, z + 0.13f), lod == 0 ? Sides.Front | Sides.Back | Sides.Top | Sides.Bottom : Sides.Top);
        }
        if (lod > 0) return;
        // Oars, laid down inside.
        foreach (int s in (int[])[1, -1])
        {
            Vector3 from = new(s * 0.2f, 0.29f, -1.35f), to = new(s * 0.32f, 0.31f, 1.25f);
            b.Beam(from, to, Vector3.UnitX, 0.05f, 0.05f);
            using (b.Shade(1.2f)) b.Beam(from - Vector3.Normalize(to - from) * 0.1f, from + Vector3.Normalize(to - from) * 0.6f, Vector3.UnitX, 0.15f, 0.025f);
        }
    }

    public static void FishingBoat(MeshBuilder b, Vector3 paint, Vector3 sail, bool prow, int lod)
    {
        var hull = new Hull(3.75f, 1.2f, 0.45f, 0.72f, prow ? 0.95f : 0);
        Planks(b, hull, paint, prow, lod);
        const float mast = 5.4f, yard = 4.5f, foot = 0.7f;
        if (lod == 2) b.Beam(new(0, 0, foot), new(0, mast, foot), Vector3.UnitX, 0.16f, 0.16f, false);
        else using (b.Push(Place(0, 0, foot))) b.Lathe([new(0.1f, 0), new(0.06f, mast), new(0, mast + 0.05f)], lod == 0 ? 7 : 4, Atlas.Wood);
        // The sail is rolled up under its yard, which hangs a little askew.
        using (b.Push(Matrix4x4.CreateRotationX(-0.1f) * Place(0.13f, yard, foot)))
        {
            using (b.Push(Matrix4x4.CreateRotationX(MathF.PI / 2)))
            using (b.Shade(sail))
                b.Lathe(lod == 0 ? [new(0, -1.9f), new(0.1f, -1.8f), new(0.17f, -0.9f), new(0.14f, 0), new(0.18f, 0.9f), new(0.1f, 1.8f), new(0, 1.9f)] : [new(0.05f, -1.85f), new(0.17f, 0), new(0.05f, 1.85f)], lod == 0 ? 7 : 4, Atlas.Lime);
            if (lod < 2) b.Beam(new(0, 0.18f, -2.15f), new(0, 0.18f, 2.15f), Vector3.UnitY, 0.09f, 0.09f, lod == 0);
            if (lod == 0) foreach (float z in (float[])[-1.45f, -0.5f, 0.45f, 1.4f]) b.Box(Atlas.PlainWood, new(-0.19f, -0.19f, z - 0.03f), new(0.19f, 0.2f, z + 0.03f), Sides.All);
        }
        if (lod == 2) return;
        // Stays to the bow, the stern and both sides.
        foreach (var end in (Vector3[])[new(0, 0.95f + (prow ? 0.6f : 0), 3.55f), new(0, 0.8f + (prow ? 0.6f : 0), -3.5f), new(1.1f, 0.72f, 0.1f), new(-1.1f, 0.72f, 0.1f)])
            if (lod == 0) b.Beam(end, new(0, mast - 0.25f, foot), Vector3.UnitX, 0.025f, 0.025f, false);
        foreach (float z in (float[])[-2.3f, -0.9f])
        {
            float half = hull.Inside(z / 3.75f, 0.45f);
            b.Box(Atlas.Wood, new(-half, 0.4f, z - 0.17f), new(half, 0.46f, z + 0.17f), Sides.Front | Sides.Back | Sides.Top | Sides.Bottom);
        }
        // A short deck over the bow, with the net on it.
        float[] deck = [1.75f, 2.4f, 3f, 3.45f];
        for (int i = 1; i < deck.Length; i++)
        {
            float w0 = hull.Inside(deck[i - 1] / 3.75f, 0.62f), w1 = hull.Inside(deck[i] / 3.75f, 0.62f);
            b.Quad(new(-w0, 0.62f, deck[i - 1]), new(-w1, 0.62f, deck[i]), new(w1, 0.62f, deck[i]), new(w0, 0.62f, deck[i - 1]), Atlas.Wood.Uv(0, 0), Atlas.Wood.Uv(deck[i] - deck[i - 1], 0), Atlas.Wood.Uv(deck[i] - deck[i - 1], w1), Atlas.Wood.Uv(0, w0));
        }
        float front = hull.Inside(deck[0] / 3.75f, 0.62f);
        b.Panel(Atlas.Wood, new(front, 0.06f, deck[0]), -Vector3.UnitX, Vector3.UnitY, front * 2, 0.56f);
        using (b.Push(Matrix4x4.CreateScale(0.62f) * Place(0, 0.6f, 2.35f))) ShoreMesher.NetPile(b, lod);
        using (b.Push(Matrix4x4.CreateScale(0.7f) * Place(0.35f, 0.1f, -1.6f))) PropMesher.Barrel(b, 1);
        if (lod == 0) using (b.Push(Matrix4x4.CreateScale(0.8f) * Place(-0.3f, 0.06f, 0.1f, 0.2f))) ShoreMesher.FishCrate(b, 0);
        // The rudder hangs behind, its tiller reaches in.
        b.Box(Atlas.PlainWood, new(-0.035f, -0.4f, -4.05f), new(0.035f, 0.95f, prow ? -3.55f : -3.72f), Sides.All);
        b.Beam(new(0, 0.9f, -3.9f), new(0.12f, 1.0f, -2.75f), Vector3.UnitX, 0.06f, 0.05f);
    }

    /// <summary>Overlapping planks from stem to stern, inside and outside, with a floor just above the water.</summary>
    private static void Planks(MeshBuilder b, Hull hull, Vector3 paint, bool prow, int lod)
    {
        int stations = lod == 0 ? 12 : lod == 1 ? 7 : 4, strakes = lod == 0 ? 5 : lod == 1 ? 3 : 2;
        const float lap = 0.025f;
        float T(int i) => MathF.Sin((i / (float)stations - 0.5f) * MathF.PI) * 0.35f + (i * 2f / stations - 1) * 0.65f; // closer together at the ends
        for (int k = 0; k < strakes; k++)
        {
            float s0 = k / (float)strakes, s1 = (k + 1f) / strakes;
            bool top = k == strakes - 1;
            for (int i = 0; i < stations; i++)
                foreach (int side in (int[])[1, -1])
                {
                    float t0 = T(i), t1 = T(i + 1), u0 = t0 * hull.Half + k * 1.3f, u1 = t1 * hull.Half + k * 1.3f;
                    Vector3 P(float t, float s, float out_) { var p = hull.At(t, s); return new(side * MathF.Max(0, p.X + (p.X > 0.02f ? out_ : 0)), p.Y, p.Z); }
                    // The lower edge of every plank stands out over the one below.
                    float under = lod == 0 && k > 0 ? lap : 0;
                    Vector3 a = P(t0, s0, under), c = P(t1, s0, under), d = P(t1, s1, 0), e = P(t0, s1, 0);
                    if (top && paint != Vector3.One) using (b.Shade(paint)) Face(b, side > 0, a, c, d, e, (x, y) => Atlas.Lime.Uv(x, y), 0, 1);
                    else using (b.Shade(0.85f + 0.08f * (k % 2) + 0.03f * k)) Face(b, side > 0, a, c, d, e, (x, y) => Atlas.Wood.Uv(x, y), u0, u1);
                    if (d.Y < 0) continue; // under the floor
                    using (b.Shade(0.62f)) Face(b, side < 0, P(t0, s0, -0.03f), P(t1, s0, -0.03f), P(t1, s1, -0.03f), P(t0, s1, -0.03f), (x, y) => Atlas.Wood.Uv(x, y), u0, u1);
                }
        }
        // The rail closes the gap between outside and inside.
        for (int i = 0; i < stations; i++)
            foreach (int side in (int[])[1, -1])
            {
                Vector3 p = hull.At(T(i), 1), q = hull.At(T(i + 1), 1);
                (p.X, q.X) = (p.X * side, q.X * side);
                if (lod == 0) b.Beam(p + Vector3.UnitY * 0.015f, q + Vector3.UnitY * 0.015f, Vector3.UnitX, 0.09f, 0.05f, false);
                else
                {
                    Vector3 r = new(0.045f, 0.01f, 0), l = new(-0.045f, 0.01f, 0);
                    b.Quad(p + l, q + l, q + r, p + r, Atlas.Wood.Uv(0, 0), Atlas.Wood.Uv(1, 0), Atlas.Wood.Uv(1, 1), Atlas.Wood.Uv(0, 1));
                }
            }
        // The floor hides the water that would otherwise show inside.
        for (int i = 0; i < stations; i++)
        {
            float t0 = T(i), t1 = T(i + 1), w0 = hull.Inside(t0, 0.07f) + 0.03f, w1 = hull.Inside(t1, 0.07f) + 0.03f, z0 = hull.At(t0, 0.5f).Z, z1 = hull.At(t1, 0.5f).Z;
            if (w0 < 0.05f && w1 < 0.05f) continue;
            using (b.Shade(0.72f)) b.Quad(new(-w0, 0.06f, z0), new(-w1, 0.06f, z1), new(w1, 0.06f, z1), new(w0, 0.06f, z0), Atlas.Wood.Uv(z0, 0.2f), Atlas.Wood.Uv(z1, 0.2f), Atlas.Wood.Uv(z1, 0.5f), Atlas.Wood.Uv(z0, 0.5f));
        }
        if (!prow)
        {
            // A flat stern.
            var rim = Enumerable.Range(0, strakes + 1).Select(k => hull.At(-1, k / (float)strakes)).ToList();
            for (int k = 0; k < strakes; k++)
            {
                Vector3 p = rim[k], q = rim[k + 1], l = p with { X = -p.X }, m = q with { X = -q.X };
                using (b.Shade(0.95f)) b.Quad(p, l, m, q, Atlas.Wood.Uv(p.X, 0.1f * k), Atlas.Wood.Uv(-p.X, 0.1f * k), Atlas.Wood.Uv(-q.X, 0.1f * k + 0.1f), Atlas.Wood.Uv(q.X, 0.1f * k + 0.1f));
                Vector3 in_ = new(0, 0, 0.04f);
                if (q.Y > 0) using (b.Shade(0.62f)) b.Quad(l + in_, p + in_, q + in_, m + in_, Atlas.Wood.Uv(-p.X, 0), Atlas.Wood.Uv(p.X, 0), Atlas.Wood.Uv(q.X, 0.1f), Atlas.Wood.Uv(-q.X, 0.1f));
            }
            b.Beam(rim[^1], rim[^1] with { X = -rim[^1].X }, Vector3.UnitZ, 0.09f, 0.05f, false);
        }
        if (lod == 2) return;
        // Stem and stern posts, and the keel between them.
        foreach (int end in prow ? (int[])[1, -1] : [1])
        {
            Vector3 low = hull.At(end * 0.93f, 0), top = hull.At(end, 1);
            b.Beam(low, top + new Vector3(0, prow ? 0.16f : 0.07f, end * (prow ? 0.03f : 0.02f)), Vector3.UnitX, 0.08f, 0.11f, lod == 0);
        }
        if (lod == 0) b.Beam(hull.At(-0.85f, 0) - Vector3.UnitY * 0.02f, hull.At(0.85f, 0) - Vector3.UnitY * 0.02f, Vector3.UnitX, 0.07f, 0.08f);
    }

    /// <summary>a and c lie at the bottom, from stern to bow; e and d above them.</summary>
    private static void Face(MeshBuilder b, bool right, Vector3 a, Vector3 c, Vector3 d, Vector3 e, Func<float, float, Vector2> uv, float u0, float u1)
    {
        // Planks twist towards the bow, so each half gets a direction of its own.
        void Half(Vector3 p, Vector3 q, Vector3 r, Vector2 up, Vector2 uq, Vector2 ur) { if (right) b.Triangle(q, p, r, uq, up, ur); else b.Triangle(p, q, r, up, uq, ur); }
        Half(a, c, d, uv(u0, 0), uv(u1, 0), uv(u1, 1));
        Half(a, d, e, uv(u0, 0), uv(u1, 1), uv(u0, 1));
    }
}
