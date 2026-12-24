using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>Open wooden boats. The bow points along +Z and y = 0 is the water they float on.</summary>
public static class BoatMesher
{
    /// <summary>How deep a rowing boat reaches below the water, and how high its sides stand above it.</summary>
    public const float RowboatKeel = 0.2f, RowboatSide = 0.42f;

    /// <summary>The lines of a hull. Heights are relative to the water.</summary>
    /// <param name="Floor">Where the boards inside lie, and <paramref name="Wider"/> the height at which their width is measured.</param>
    /// <param name="Prow">How far stem and stern rise above the sides. Boats without a prow have a flat stern.</param>
    private sealed record Hull(float Half, float Beam, float Keel, float Side, float Prow, float Floor = 0.06f, float Wider = 0.07f)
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

    /// <summary>A ship for goods: a round-bellied cog with a castle at its stern, or in the north an open knarr with a hold full of cargo.</summary>
    public static void CargoShip(MeshBuilder b, Vector3 paint, Vector3 sail, bool prow, int lod)
    {
        var hull = prow ? new Hull(6.6f, 1.95f, 0.75f, 1.15f, 1.35f, 0.45f, 0.46f) : new Hull(6.3f, 2.1f, 1.1f, 1.85f, 0, 1.2f, 1.21f);
        Planks(b, hull, paint, prow, lod);
        float mast = prow ? 9 : 10.5f, yard = mast - 1.6f, floor = hull.Floor, foot = 0.4f;
        int sides = lod == 0 ? 9 : lod == 1 ? 6 : 4;
        using (b.Push(Place(0, floor, foot))) b.Lathe([new(0.2f, 0), new(0.11f, mast - floor), new(0, mast - floor + 0.06f)], sides, Atlas.Wood);
        // The square sail is rolled up, and its yard turned out of the way of the cranes.
        const float reach = 3.9f;
        using (b.Push(Matrix4x4.CreateRotationY(1.15f) * Place(0, yard, foot + 0.24f)))
        {
            b.Beam(new(-reach - 0.25f, 0.2f, 0), new(reach + 0.25f, 0.2f, 0), Vector3.UnitY, 0.14f, 0.14f, lod == 0);
            using (b.Push(Matrix4x4.CreateRotationZ(MathF.PI / 2)))
            using (b.Shade(sail))
                b.Lathe(lod == 2 ? [new(0.06f, -reach), new(0.26f, 0), new(0.06f, reach)] : [new(0, -reach), new(0.16f, -reach + 0.15f), new(0.26f, -reach * 0.5f), new(0.21f, 0), new(0.27f, reach * 0.5f), new(0.16f, reach - 0.15f), new(0, reach)], sides, Atlas.Lime);
            if (lod == 0) for (float x = -reach + 0.5f; x < reach; x += 0.78f) b.Box(Atlas.PlainWood, new(x - 0.03f, -0.29f, -0.29f), new(x + 0.03f, 0.3f, 0.29f), Sides.All);
        }
        if (lod < 2)
        {
            float rail = hull.At(0, 1).Y;
            foreach (var end in (Vector3[])[hull.At(0.97f, 1), hull.At(-0.95f, 1) with { X = 0 }, .. new[] { 1, -1 }.SelectMany(s => new[] { -0.9f, 0.15f }.Select(z => new Vector3(s * (hull.At(z / hull.Half, 1).X - 0.02f), rail, z)))])
                b.Beam(end with { X = MathF.Abs(end.Z) > 4 ? 0 : end.X }, new(0, mast - 0.5f, foot), Vector3.UnitX, lod == 0 ? 0.03f : 0.05f, lod == 0 ? 0.03f : 0.05f, false);
            // The hatch, and what did not fit below.
            if (!prow) { b.Box(Atlas.Boards, new(-0.75f, floor, 1.1f), new(0.75f, floor + 0.24f, 2.9f)); if (lod == 0) foreach (float z in (float[])[1.5f, 2.0f, 2.5f]) b.Box(Atlas.PlainWood, new(-0.8f, floor + 0.24f, z - 0.05f), new(0.8f, floor + 0.28f, z + 0.05f)); }
            using (b.Push(Place(prow ? -0.35f : 0.75f, floor, prow ? 2.4f : -0.9f, 1.4f))) PortMesher.Crates(b, 1);
            using (b.Push(Matrix4x4.CreateScale(0.9f) * Place(prow ? 0.2f : -0.85f, floor, prow ? -1.6f : -1.2f, 1.6f))) PortMesher.Sacks(b, 1);
            foreach (var (x, z) in ((float, float)[])[(-0.7f, 3.5f), (0.25f, 3.9f), (-1.1f, 0.2f)]) using (b.Push(Place(x, floor + 0.15f, z))) PropMesher.Barrel(b, lod);
        }
        if (prow)
        {
            // A steering oar on the right side.
            if (lod < 2) { b.Beam(new(1.05f, 1.75f, -4.9f), new(1.35f, -0.9f, -5.4f), Vector3.UnitZ, 0.12f, 0.08f, lod == 0); b.Box(Atlas.PlainWood, new(1.24f, -1.1f, -5.6f), new(1.34f, 0.2f, -5.1f), Sides.All); }
            return;
        }
        // Castles at both ends, with room to stand under the larger one.
        Castle(-6.55f, -3.9f, floor + 1.95f, 1.62f);
        if (lod < 2) Castle(4.35f, 5.7f, floor + 1.55f, 0.95f);
        b.Box(Atlas.PlainWood, new(-0.06f, -1.0f, -6.95f), new(0.06f, 1.9f, -6.25f), Sides.All);

        void Castle(float z0, float z1, float y, float half)
        {
            b.Box(Atlas.Wood, new(-half, y - 0.14f, z0), new(half, y, z1), Sides.All);
            if (lod == 2) { b.Box(Atlas.Boards, new(-half, y, z0), new(half, y + 0.75f, z1), Sides.Around); return; }
            foreach (int s in (int[])[1, -1])
            {
                foreach (float z in (float[])[z0 + 0.1f, z1 - 0.1f])
                {
                    // The hull is narrower than its castles, so the posts lean out.
                    b.Beam(new(s * MathF.Max(0.12f, MathF.Min(half - 0.1f, hull.Inside(z / hull.Half, floor) - 0.12f)), floor, z), new(s * (half - 0.1f), y + 0.85f, z), Vector3.UnitX, 0.13f, 0.13f, false);
                }
                // Boards like battlements.
                int n = lod == 0 ? Math.Max(2, (int)((z1 - z0) / 0.5f)) : 1;
                for (int i = 0; i < n; i++) b.Box(Atlas.Wood, new(s * half - 0.03f, y + 0.1f, z0 + (z1 - z0) * (i + 0.12f) / n), new(s * half + 0.03f, y + 0.82f, z0 + (z1 - z0) * (i + 0.88f) / n), Sides.All);
                b.Box(Atlas.PlainWood, new(s * half - 0.05f, y + 0.36f, z0), new(s * half + 0.05f, y + 0.5f, z1), Sides.All);
            }
            foreach (float z in (float[])[z0, z1])
            {
                using (b.Shade(paint)) b.Box(Atlas.Lime, new(-half, y + 0.12f, z - 0.03f), new(half, y + 0.72f, z + 0.03f), Sides.All);
                b.Box(Atlas.PlainWood, new(-half - 0.03f, y + 0.72f, z - 0.05f), new(half + 0.03f, y + 0.82f, z + 0.05f), Sides.All);
            }
        }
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
                    // On a large ship people see the undersides of the planks.
                    if (under > 0 && hull.Floor > 0.1f && a.X != 0) Face(b, side > 0, P(t0, s0, 0), P(t1, s0, 0), c, a, (x, y) => Atlas.Wood.Uv(x, y * 0.1f), u0, u1);
                    if (d.Y < hull.Floor - 0.06f) continue; // under the floor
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
            float t0 = T(i), t1 = T(i + 1), w0 = hull.Inside(t0, hull.Wider) + 0.03f, w1 = hull.Inside(t1, hull.Wider) + 0.03f, z0 = hull.At(t0, 0.5f).Z, z1 = hull.At(t1, 0.5f).Z;
            if (w0 < 0.05f && w1 < 0.05f) continue;
            using (b.Shade(0.72f)) b.Quad(new(-w0, hull.Floor, z0), new(-w1, hull.Floor, z1), new(w1, hull.Floor, z1), new(w0, hull.Floor, z0), Atlas.Wood.Uv(z0, 0.2f), Atlas.Wood.Uv(z1, 0.2f), Atlas.Wood.Uv(z1, 0.5f), Atlas.Wood.Uv(z0, 0.5f));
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
