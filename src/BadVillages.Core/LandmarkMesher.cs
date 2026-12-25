using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>Towers of places of worship outside Europe, a battlemented one, and what stands on the hill where nobody mills with the wind.</summary>
internal static class LandmarkMesher
{
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;

    /// <summary>The top of a square tower whose middle is the Y axis. Returns how high it reaches.</summary>
    /// <param name="half">Half the tower's width.</param>
    /// <param name="nave">Height of the hall's walls; nothing may start lower.</param>
    public static float Steeple(MeshBuilder b, BuildingStyle style, Strip cover, float half, float height, float nave, int lod)
    {
        switch (style.Steeple)
        {
            case SteepleKind.Battlements:
            {
                float r = half + 0.14f;
                b.Box(Atlas.Stone, new(-r, height - 0.1f, -r), new(r, height + 0.35f, r), Sides.All);
                foreach (int sx in (int[])[-1, 0, 1])
                    foreach (int sz in (int[])[-1, 0, 1])
                    {
                        if (sx == 0 && sz == 0) continue;
                        float w = sx != 0 && sz != 0 ? 0.42f : 0.36f, x = sx * (r - 0.21f), z = sz * (r - 0.21f);
                        b.Box(Atlas.Stone, new(x - (sx == 0 ? w : 0.21f), height + 0.35f, z - (sz == 0 ? w : 0.21f)), new(x + (sx == 0 ? w : 0.21f), height + 0.9f, z + (sz == 0 ? w : 0.21f)));
                        // Pinnacles on the corners.
                        if (sx != 0 && sz != 0) using (b.Push(Matrix4x4.CreateTranslation(x, height + 0.9f, z))) b.Lathe([new(0.24f, 0), new(0, 1.15f)], 4, Atlas.Stone, MathF.PI / 4);
                    }
                if (lod < 2)
                {
                    b.Beam(new(0, height, 0), new(0, height + 3.2f, 0), X, 0.08f, 0.08f);
                    foreach (int s in (int[])[1, -1]) b.Picture(Atlas.Accent, new(s > 0 ? 0.05f : 1.15f, height + 2.45f, 0), X * s * 1.1f, Y * 0.65f);
                }
                return height + 2.05f;
            }

            case SteepleKind.Pagoda:
            case SteepleKind.Pavilion:
            {
                bool tall = style.Steeple == SteepleKind.Pagoda;
                float lift = tall ? 0.28f : 0.62f;
                // A first roof around the tower, clear of the entrance room below it.
                Tier(b, cover, half, half * 1.8f, nave + 0.55f, nave + 1.35f, lift, lod);
                float y = height - 0.12f, size = half;
                if (tall)
                    for (int i = 0; i < 2; i++)
                    {
                        float next = size * 0.76f;
                        Tier(b, cover, next, size * 1.75f, y, y + 0.95f, lift, lod);
                        b.Box(Atlas.Boards, new(-next, y + 0.8f, -next), new(next, y + 2.35f, next), Sides.Around);
                        if (lod == 0) Rail(b, next + 0.2f, y + 0.95f, 0.45f);
                        (y, size) = (y + 2.25f, next);
                    }
                float tip = y + size * 1.5f;
                Tier(b, cover, 0.06f, size * 1.85f, y, tip, lift, lod);
                if (lod < 2)
                {
                    b.Beam(new(0, tip - 0.2f, 0), new(0, tip + (tall ? 1.9f : 0.6f), 0), X, 0.07f, 0.07f);
                    if (tall) for (int i = 0; i < (lod == 0 ? 5 : 2); i++) using (b.Push(Matrix4x4.CreateTranslation(0, tip + 0.35f + i * 0.26f, 0))) b.Lathe([new(0, 0), new(0.2f - i * 0.02f, 0.05f), new(0, 0.1f)], 6, Atlas.Gold);
                    else using (b.Push(Matrix4x4.CreateTranslation(0, tip + 0.1f, 0))) b.Lathe([new(0.1f, 0), new(0.22f, 0.22f), new(0.08f, 0.45f), new(0, 0.7f)], 6, Atlas.Gold);
                }
                return tip;
            }

            case SteepleKind.Minaret:
            {
                int sides = lod == 2 ? 5 : 8;
                float r = half * 0.86f, y = height;
                b.Box(Atlas.Stone, new(-half - 0.12f, y - 0.12f, -half - 0.12f), new(half + 0.12f, y + 0.18f, half + 0.12f), Sides.All);
                b.Lathe([new(r, y + 0.18f), new(r * 0.92f, y + 3.6f)], sides, Atlas.Wall, MathF.PI / 8);
                Gallery(r * 0.92f, y + 3.6f);
                b.Lathe([new(r * 0.62f, y + 3.6f), new(r * 0.58f, y + 6)], sides, Atlas.Wall, MathF.PI / 8);
                if (lod < 2)
                    for (int i = 0; i < 4; i++)
                        using (b.Push(Matrix4x4.CreateRotationY(MathF.PI / 2 * i))) b.Picture(Atlas.Dark, new(-0.18f, y + 1.3f, r * 0.94f), X * 0.36f, Y * 1.1f);
                if (lod < 2) b.Lathe([new(r * 0.72f, y + 5.95f), new(r * 0.74f, y + 6.15f), new(r * 0.6f, y + 6.2f)], sides, Atlas.Stone, MathF.PI / 8);
                float dome = r * 0.62f;
                using (b.Round()) b.Lathe([new(dome * 0.9f, y + 6.15f), new(dome * 1.12f, y + 6.5f), new(dome * 0.95f, y + 7), new(dome * 0.4f, y + 7.5f), new(0, y + 7.95f)], lod == 0 ? 10 : 6, Atlas.Lime);
                if (lod < 2) using (b.Push(Matrix4x4.CreateTranslation(0, y + 7.85f, 0))) Crescent(b, 0.7f, lod);
                return y + 7.95f;

                void Gallery(float inner, float at)
                {
                    b.Lathe([new(inner, at - 0.5f), new(inner + 0.5f, at), new(inner + 0.5f, at + 0.75f)], sides, Atlas.Stone, MathF.PI / 8);
                    b.Lathe([new(inner + 0.5f, at + 0.75f), new(inner + 0.36f, at + 0.75f)], sides, Atlas.Stone, MathF.PI / 8);
                    b.Lathe([new(inner + 0.5f, at + 0.1f), new(0, at + 0.12f)], sides, Atlas.Stone, MathF.PI / 8);
                }
            }

            default: // Toron
            {
                BuildingMesher.Pyramid(b, Atlas.Wall, half * 1.3f, half * 0.62f, height - 0.1f, height + 2.4f);
                using (b.Round()) b.Lathe([new(half * 0.62f, height + 2.35f), new(half * 0.42f, height + 2.9f), new(0, height + 3.3f)], lod == 0 ? 8 : 5, Atlas.Wall);
                foreach (int sx in (int[])[1, -1])
                    foreach (int sz in (int[])[1, -1])
                        using (b.Push(Matrix4x4.CreateTranslation(sx * (half - 0.15f), 0, sz * (half - 0.15f))))
                            b.Lathe([new(0.36f, nave + 0.4f), new(0.32f, height + 0.3f), new(0.18f, height + 1), new(0, height + 1.35f)], lod == 0 ? 7 : 4, Atlas.Wall);
                if (lod == 2) return height + 3.3f;
                // Beams that stay in the walls as a ladder for whoever has to plaster them again.
                for (float y = nave + 0.7f; y < height + 2.1f; y += lod == 0 ? 0.95f : 1.9f)
                    foreach (var face in (Face[])[Face.Front, Face.Right, Face.Left])
                    {
                        float at = y < height ? half : half * (0.92f - 0.48f * (y - height + 0.1f) / 2.5f), side = y < height ? half * 0.52f : at * 0.5f;
                        var wall = BuildingMesher.WallOf(face, at * 2, at * 2, 0);
                        // The hatch of the tower is between them.
                        foreach (int s in (int[])[1, -1])
                            if (y > height || y < height - 1.9f || side > 0.75f) b.Beam(wall.At(s * side, y, -0.15f), wall.At(s * side, y, 0.5f), Y, 0.1f, 0.1f, lod == 0);
                    }
                return height + 3.3f;
            }
        }
    }

    /// <summary>A square roof whose corners sweep up.</summary>
    /// <param name="inner">Half its size at the top.</param>
    public static void Tier(MeshBuilder b, Strip s, float inner, float outer, float low, float high, float lift, int lod)
    {
        const float thick = 0.1f;
        int n = lod == 0 ? 6 : lod == 1 ? 3 : 2;
        float[] cuts = lod == 2 ? [0, 1] : [0, 0.45f, 1];
        float length = new Vector2(outer - inner, high - low).Length();
        for (int side = 0; side < 4; side++)
        {
            using var _ = b.Push(Matrix4x4.CreateRotationY(MathF.PI / 2 * side));
            // Hollow in the middle, and higher towards the corners.
            Vector3 P(float u, float t) { float half = outer + (inner - outer) * t; return new(u * half, low + (high - low) * (t * 0.72f + t * t * 0.28f) + lift * MathF.Pow(MathF.Abs(u), 3) * (1 - t) * (1 - t), half); }
            for (int i = 0; i < n; i++)
            {
                float u0 = -1 + 2f * i / n, u1 = -1 + 2f * (i + 1) / n;
                for (int k = 0; k < cuts.Length - 1; k++)
                {
                    float t0 = cuts[k], t1 = cuts[k + 1], v0 = MathF.Min(1, t0 * length / s.Height * 1.4f), v1 = MathF.Min(1, t1 * length / s.Height * 1.4f);
                    Vector3 a = P(u0, t0), c = P(u1, t0), d = P(u1, t1), e = P(u0, t1);
                    b.Triangle(a, c, d, s.Uv(a.X, v0), s.Uv(c.X, v0), s.Uv(d.X, v1));
                    b.Triangle(a, d, e, s.Uv(a.X, v0), s.Uv(d.X, v1), s.Uv(e.X, v1));
                }
                if (lod == 2) continue;
                Vector3 p = P(u0, 0), q = P(u1, 0), down = Y * thick, back = new(0, thick + 0.25f, -(outer - inner) * 0.8f);
                using (b.Shade(0.7f)) b.Quad(p - down, q - down, q, p, s.Uv(p.X, 0), s.Uv(q.X, 0), s.Uv(q.X, 0.05f), s.Uv(p.X, 0.05f));
                float share = (inner + (outer - inner) * 0.2f) / outer;
                Vector3 pi = new(p.X * share, low - thick + 0.05f, p.Z + back.Z), qi = new(q.X * share, low - thick + 0.05f, q.Z + back.Z);
                using (b.Shade(0.5f)) { b.Triangle(q - down, p - down, pi, Atlas.Boards.Uv(q.X, 0), Atlas.Boards.Uv(p.X, 0), Atlas.Boards.Uv(p.X, 0.4f)); b.Triangle(q - down, pi, qi, Atlas.Boards.Uv(q.X, 0), Atlas.Boards.Uv(p.X, 0.4f), Atlas.Boards.Uv(q.X, 0.4f)); }
            }
        }
    }

    private static void Rail(MeshBuilder b, float half, float y, float high)
    {
        for (int side = 0; side < 4; side++)
            using (b.Push(Matrix4x4.CreateRotationY(MathF.PI / 2 * side)))
            {
                b.Beam(new(-half - 0.06f, y + high, half), new(half + 0.06f, y + high, half), Y, 0.06f, 0.06f);
                for (int i = 0; i < 4; i++) b.Beam(new(-half + half * 2 * i / 3, y, half), new(-half + half * 2 * i / 3, y + high, half), X, 0.05f, 0.05f, false);
            }
    }

    /// <summary>On a rod with a ball, open to the top.</summary>
    public static void Crescent(MeshBuilder b, float size, int lod)
    {
        b.Beam(new(0, -0.1f, 0), new(0, size, 0), X, 0.06f, 0.06f);
        using (b.Push(Matrix4x4.CreateTranslation(0, size * 0.35f, 0))) b.Lathe([new(0, 0), new(0.13f, 0.12f), new(0, 0.24f)], 6, Atlas.Gold);
        int n = lod == 0 ? 7 : 4;
        float r = size * 0.36f;
        for (int i = 0; i < n; i++)
        {
            Vector2 At(int k) { float a = -MathF.PI / 2 + (k / (float)n - 0.5f) * MathF.Tau * 0.74f; return new(MathF.Cos(a) * r, size + r * 0.95f + MathF.Sin(a) * r); }
            var (p, q) = (At(i), At(i + 1));
            float thick = 0.03f + 0.07f * MathF.Sin(MathF.PI * (i + 0.5f) / n);
            var d = Vector2.Normalize(q - p);
            var out_ = new Vector3(-d.Y, d.X, 0) * thick / 2;
            foreach (int s in (int[])[1, -1])
            {
                Vector3 a = new(p.X, p.Y, s * 0.03f), c = new(q.X, q.Y, s * 0.03f);
                if (s < 0) (a, c) = (c, a);
                var side = s > 0 ? out_ : out_;
                b.Quad(a - side, c - side, c + side, a + side, Atlas.Gold.Uv(0, 0), Atlas.Gold.Uv(1, 0), Atlas.Gold.Uv(1, 1), Atlas.Gold.Uv(0, 1));
            }
        }
    }

    // ---------------------------------------------------------------- on the hill

    /// <summary>The wheel of a wind pump turns here.</summary>
    public static readonly Vector3 PumpHub = new(0, 9.3f, -0.75f);

    private static void Legs(MeshBuilder b, float foot, float head, float top, int stages, int lod)
    {
        Vector3 At(int k, float t) { float r = foot + (head - foot) * t; var (sx, sz) = k switch { 0 => (1, 1), 1 => (1, -1), 2 => (-1, -1), _ => (-1, 1) }; return new(sx * r, top * t, sz * r); }
        for (int k = 0; k < 4; k++)
        {
            b.Beam(At(k, 0), At(k, 1), X, 0.18f, 0.18f, false);
            for (int i = 0; i < stages; i++)
            {
                float t0 = i / (float)stages, t1 = (i + 1f) / stages;
                // The way in stays open.
                bool door = k == 3 && i == 0;
                if (i > 0) b.Beam(At(k, t0), At((k + 1) % 4, t0), Y, 0.13f, 0.08f, false);
                if (lod == 2 || door) continue;
                b.Beam(At(k, t0), At((k + 1) % 4, t1), Y, 0.1f, 0.06f, false);
                if (lod == 0) b.Beam(At((k + 1) % 4, t0), At(k, t1), Y, 0.1f, 0.06f, false);
            }
        }
    }

    public static void WindPump(MeshBuilder b, int lod)
    {
        BuildingMesher.Plinth(b, new Vector2(1.9f), lod);
        Legs(b, 1.5f, 0.32f, 8.9f, lod == 2 ? 2 : 4, lod);
        b.Box(Atlas.PlainWood, new(-0.45f, 8.85f, -0.45f), new(0.45f, 9, 0.45f), Sides.All);
        b.Box(Atlas.Iron, new(-0.16f, 9, -0.6f), new(0.16f, 9.5f, 0.35f), Sides.All);
        // The vane keeps the wheel in the wind.
        b.Beam(new(0, 9.3f, 0.3f), new(0, 9.3f, 2), X, 0.07f, 0.07f, false);
        foreach (int s in (int[])[1, -1])
        {
            Vector3 a = new(0.02f * s, 8.85f, 1.9f), along = Z * 1.25f, up = Y * 0.9f;
            if (s > 0) b.Picture(Atlas.Accent, a + along, -along, up); else b.Picture(Atlas.Accent, a, along, up);
        }
        // The rod down to the pump, and a tank for the water.
        b.Beam(new(0, 0, 0), new(0, 8.9f, 0), X, 0.05f, 0.05f, false);
        if (lod == 2) return;
        using (b.Push(Matrix4x4.CreateTranslation(0.85f, 0, -0.85f)))
        {
            int sides = lod == 0 ? 10 : 6;
            b.Lathe([new(0.72f, 0), new(0.72f, 0.75f)], sides, Atlas.Wood);
            b.Lathe([new(0.72f, 0.75f), new(0.62f, 0.75f)], sides, Atlas.PlainWood);
            b.Lathe([new(0.62f, 0.68f), new(0, 0.69f)], sides, Atlas.Water);
        }
        if (lod == 0) for (int i = 0; i < 16; i++) { float t = (i + 0.6f) / 17, r = 1.5f - 1.18f * t; b.Beam(new(-0.22f, 8.9f * t, r + 0.12f), new(0.22f, 8.9f * t, r + 0.12f), Y, 0.05f, 0.05f); }
    }

    /// <summary>Many narrow blades in a ring, turning around Z at the origin.</summary>
    public static MeshData PumpWheel(int lod)
    {
        var b = new MeshBuilder();
        int blades = lod == 0 ? 18 : lod == 1 ? 12 : 8;
        const float r0 = 0.55f, r1 = 1.75f;
        for (int i = 0; i < blades; i++)
            using (b.Push(Matrix4x4.CreateRotationZ(MathF.Tau * i / blades)))
            {
                float w0 = r0 * MathF.PI / blades * 0.8f, w1 = r1 * MathF.PI / blades * 0.8f;
                Vector3 a = new(-w0, r0, 0.05f), c = new(w0, r0, -0.05f), d = new(w1, r1, -0.09f), e = new(-w1, r1, 0.09f);
                using var _ = b.Shade(i % 3 == 0 ? 0.85f : 1);
                b.Quad(a, c, d, e, Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(1, 1), Atlas.Lime.Uv(0, 1));
                b.Quad(c, a, e, d, Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(0, 1), Atlas.Lime.Uv(1, 1));
                if (lod == 0) b.Beam(new(0, 0, 0), new(0, r0, 0), X, 0.03f, 0.03f, false);
            }
        if (lod == 2) return b.Build();
        foreach (float r in (float[])[r0 + 0.1f, r1 - 0.2f])
            for (int i = 0; i < blades; i++)
            {
                Vector3 At(int k) { float a = MathF.Tau * k / blades; return new(MathF.Sin(a) * r, MathF.Cos(a) * r, 0); }
                b.Beam(At(i), At(i + 1), Z, 0.04f, 0.04f, false);
            }
        b.Box(Atlas.Iron, new(-0.12f, -0.12f, -0.15f), new(0.12f, 0.12f, 0.2f), Sides.All);
        return b.Build();
    }

    /// <summary>A platform on four legs with a roof, a ladder and a bell.</summary>
    public static void Lookout(MeshBuilder b, BuildingPlan plan, int lod)
    {
        const float deck = 6.2f, r = 1.25f, roof = deck + 2.35f;
        BuildingMesher.Plinth(b, plan.Half, lod);
        Legs(b, 1.55f, 1.05f, deck, lod == 2 ? 1 : 2, lod);
        b.Box(Atlas.Boards, new(-r, deck, -r), new(r, deck + 0.14f, r), Sides.All);
        foreach (int s in (int[])[1, -1])
            foreach (int t in (int[])[1, -1]) b.Beam(new(s * (r - 0.12f), deck, t * (r - 0.12f)), new(s * (r - 0.12f), roof + 0.1f, t * (r - 0.12f)), X, 0.13f, 0.13f, false);
        for (int side = 0; side < 4; side++)
            using (b.Push(Matrix4x4.CreateRotationY(MathF.PI / 2 * side)))
            {
                // The ladder arrives at the front.
                float from = side == 0 ? 0.3f : -r;
                b.Box(Atlas.Boards, new(from, deck + 0.14f, r - 0.1f), new(r, deck + 1, r - 0.04f), Sides.Front | Sides.Back);
                if (lod == 0) b.Beam(new(from, deck + 1.03f, r - 0.07f), new(r, deck + 1.03f, r - 0.07f), Y, 0.09f, 0.1f);
            }
        Tier(b, Atlas.Roof(plan.Hall.Style.Roof), 0.05f, r * 1.5f, roof, roof + 1.45f, plan.Hall.Style.Flare > 0 ? 0.35f : 0, lod);
        if (lod == 2) return;
        foreach (int s in (int[])[1, -1]) b.Beam(new(-0.4f + s * 0.25f, 0, 1.8f), new(-0.4f + s * 0.25f, deck + 0.95f, r + 0.05f), X, 0.07f, 0.07f, false);
        int rungs = lod == 0 ? 17 : 6;
        for (int i = 1; i <= rungs; i++) { float t = i / (rungs + 1f); b.Beam(new(-0.65f, (deck + 0.95f) * t, 1.8f + (r - 1.75f) * t), new(-0.15f, (deck + 0.95f) * t, 1.8f + (r - 1.75f) * t), Y, 0.05f, 0.05f, false); }
        b.Beam(new(0, roof + 0.3f, 0), new(0, roof - 0.3f, 0), X, 0.03f, 0.03f, false);
        using (b.Push(Matrix4x4.CreateTranslation(0, roof - 0.85f, 0))) b.Lathe([new(0.3f, 0), new(0.22f, 0.18f), new(0.17f, 0.45f), new(0, 0.58f)], lod == 0 ? 9 : 5, Atlas.Gold);
    }
}
