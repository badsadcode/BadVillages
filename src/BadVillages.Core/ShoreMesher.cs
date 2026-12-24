using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>Piers, and the gear that lies around on a beach. Local +Z is the front, y = 0 the ground.</summary>
public static class ShoreMesher
{
    private static readonly Vector3 Silver = new(0.46f, 0.52f, 0.56f), Dried = new(0.78f, 0.62f, 0.38f), Twine = new(0.20f, 0.13f, 0.07f), Cork = new(0.62f, 0.38f, 0.17f), Rope = new(0.62f, 0.47f, 0.27f);

    // ---------------------------------------------------------------- piers

    /// <summary>A jetty from -Z on the beach to +Z in deep water, its planks at y = 0.</summary>
    /// <param name="drop">How far the posts reach down.</param>
    /// <param name="head">With a wider platform beyond the far end.</param>
    public static void Pier(MeshBuilder b, float width, float length, float drop, bool head, int lod)
    {
        Deck(b, width, length, lod, 0);
        Posts(b, width, length, drop, lod, 0, !head);
        if (!head) { Ladder(b, 0, length / 2, drop, lod); return; }
        using (b.Push(Place(0, 0, length / 2 + 1.4f)))
        {
            using (b.Push(Matrix4x4.CreateRotationY(MathF.PI / 2))) { Deck(b, 2.8f, 8.4f, lod, 90); Posts(b, 2.8f, 8.4f, drop, lod, 90, true); }
            Ladder(b, 2.2f, 1.4f, drop, lod);
        }
    }

    private static void Deck(MeshBuilder b, float width, float length, int lod, int salt)
    {
        const float thick = 0.07f;
        float x = width / 2, z = length / 2;
        foreach (float at in lod == 2 ? (float[])[] : [-0.72f, 0.72f]) b.Beam(new(at * x, -thick - 0.1f, -z), new(at * x, -thick - 0.1f, z), Vector3.UnitX, 0.16f, 0.2f, lod == 0);
        if (lod > 0)
        {
            b.Panel(Atlas.Boards, new(-x, 0, -z), Vector3.UnitZ, Vector3.UnitX, length, width);
            b.Box(Atlas.PlainWood, new(-x, -thick * 2, -z), new(x, 0, z), Sides.Around);
            return;
        }
        // Plank by plank, none of them quite as long as the next.
        int n = (int)MathF.Round(length / 0.3f);
        float step = length / n;
        for (int i = 0; i < n; i++)
        {
            float a = -z + step * i + 0.012f, c = a + step - 0.024f, left = -x - 0.07f * Noise.Hash(i, 0, 71 + (ulong)salt), right = x + 0.07f * Noise.Hash(i, 1, 71 + (ulong)salt), up = 0.012f * (Noise.Hash(i, 2, 71) - 0.5f), u = Noise.Hash(i, 3, 71) * 6;
            using var _ = b.Shade(0.82f + 0.3f * Noise.Hash(i, 4, 71 + (ulong)salt));
            b.Quad(new(left, up, c), new(right, up, c), new(right, up, a), new(left, up, a), Atlas.Wood.Uv(u, 0), Atlas.Wood.Uv(u + width, 0), Atlas.Wood.Uv(u + width, 1), Atlas.Wood.Uv(u, 1));
            b.Box(Atlas.PlainWood, new(left, up - thick, a), new(right, up, c), Sides.Around);
        }
    }

    /// <summary>Round posts in pairs. Every other pair stands up over the planks, for ropes.</summary>
    private static void Posts(MeshBuilder b, float width, float length, float drop, int lod, int salt, bool last)
    {
        int n = Math.Max(1, (int)MathF.Round(length / 2.9f)), sides = lod == 0 ? 7 : lod == 1 ? 5 : 3;
        for (int i = 0; i <= n; i++)
        {
            float z = -length / 2 + 0.25f + (length - 0.5f) * i / n;
            foreach (int s in (int[])[1, -1])
            {
                bool tall = (i % 2 == 0 || i == n && last) && i > 0;
                if (lod == 2 && !tall) continue;
                float top = tall ? 0.55f + 0.18f * Noise.Hash(i, s, 72 + (ulong)salt) : -0.02f, r = 0.13f;
                using var _ = b.Push(Place(s * (width / 2 + 0.06f), 0, z));
                b.Lathe([new(r * 1.1f, -drop), new(r, top)], sides, Atlas.Wood, i);
                if (lod == 2) continue;
                if (tall) using (b.Shade(1.15f)) b.Lathe([new(r, top), new(0, top + 0.02f)], sides, Atlas.PlainWood);
                // A turn of rope that somebody left.
                if (lod == 0 && tall && Noise.Hash(i, s + 5, 72) < 0.55f)
                    using (b.Shade(Rope)) b.Lathe([new(r + 0.005f, 0.2f), new(r + 0.05f, 0.24f), new(r + 0.05f, 0.33f), new(r + 0.005f, 0.37f)], 7, Atlas.Lime);
            }
            if (lod == 0) b.Beam(new(-width / 2 - 0.05f, -0.42f, z), new(width / 2 + 0.05f, -0.42f, z), Vector3.UnitY, 0.18f, 0.14f);
        }
    }

    private static void Ladder(MeshBuilder b, float x, float z, float drop, int lod)
    {
        if (lod == 2) return;
        foreach (int s in (int[])[1, -1]) b.Beam(new(x + s * 0.24f, -MathF.Min(drop, 1.7f), z + 0.12f), new(x + s * 0.24f, 0.42f, z + 0.1f), Vector3.UnitX, 0.07f, 0.06f, lod == 0);
        if (lod == 0) for (float y = -1.4f; y < 0; y += 0.32f) b.Beam(new(x - 0.24f, y, z + 0.11f), new(x + 0.24f, y, z + 0.11f), Vector3.UnitY, 0.05f, 0.05f, false);
    }

    // ---------------------------------------------------------------- gear

    /// <summary>A net hung up to dry between three posts.</summary>
    public static void NetRack(MeshBuilder b, int lod)
    {
        const float half = 2, high = 1.75f;
        foreach (float x in (float[])[-half, 0, half]) b.Beam(new(x, -PropMesher.Buried, 0), new(x + 0.04f, high + 0.1f, 0), Vector3.UnitX, 0.1f, 0.1f, lod == 0);
        b.Beam(new(-half - 0.2f, high, 0), new(half + 0.2f, high - 0.03f, 0), Vector3.UnitY, 0.08f, 0.08f, lod == 0);
        using var _ = b.Shade(Twine * 1.5f);
        // The lower edge hangs in bows between the places where it was thrown over the rail.
        float Low(float x) => 0.42f + 0.28f * MathF.Pow(MathF.Sin((x + half) * 1.9f), 2);
        float Bulge(float x, float y) => 0.06f + 0.10f * MathF.Sin(x * 3.1f) * (high - y);
        if (lod == 1)
        {
            // Too far away to see the meshes: a few wide threads stand for all of them.
            for (float x = -half; x <= half + 0.01f; x += 0.5f) Thread(new(x, high, 0.05f), new(x, Low(x), Bulge(x, Low(x))), 0.07f);
            foreach (float y in (float[])[0.85f, 1.25f]) Thread(new(-half, y, 0.06f), new(half, y, 0.06f), 0.07f);
            return;
        }
        const float mesh = 0.24f;
        // Two sets of slanting threads make the diamonds.
        for (int way = -1; way <= 1; way += 2)
            for (float start = -half - 1.6f; start < half + 1.6f; start += mesh)
            {
                Vector3? before = null;
                for (int k = 0; k <= 5; k++)
                {
                    float y = high - k * 0.27f, x = start + way * k * 0.27f;
                    if (x < -half || x > half || y < Low(x) - 0.05f) { before = null; continue; }
                    Vector3 p = new(x, y, Bulge(x, y));
                    if (before is { } q) Thread(q, p, 0.014f);
                    before = p;
                }
            }
        for (int i = 0; i < 16; i++)
        {
            float x0 = -half + i * 0.25f, x1 = x0 + 0.25f;
            Thread(new(x0, Low(x0), Bulge(x0, Low(x0))), new(x1, Low(x1), Bulge(x1, Low(x1))), 0.03f);
            if (i % 2 == 0) using (b.Push(Matrix4x4.CreateTranslation(x0, Low(x0), Bulge(x0, Low(x0))))) { var tint = b.Tint; b.Tint = Cork; b.Box(Atlas.Lime, new(-0.05f, -0.04f, -0.035f), new(0.05f, 0.04f, 0.035f)); b.Tint = tint; }
        }

        // Flat, but seen from both sides.
        void Thread(Vector3 from, Vector3 to, float width)
        {
            var side = Vector3.Normalize(Vector3.Cross(to - from, Vector3.UnitZ)) * width / 2;
            foreach (var s in (Vector3[])[side, -side]) b.Quad(from - s, from + s, to + s, to - s, Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(1, 1), Atlas.Lime.Uv(0, 1));
        }
    }

    /// <summary>Split fish hung over poles between two trestles.</summary>
    public static void FishRack(MeshBuilder b, int lod)
    {
        const float half = 1.7f, high = 1.7f;
        foreach (int s in (int[])[1, -1])
        {
            foreach (int t in (int[])[1, -1]) b.Beam(new(s * half, -0.3f, t * 0.75f), new(s * half, high + 0.15f, -t * 0.1f), Vector3.UnitX, 0.09f, 0.09f, lod == 0);
            if (lod < 2) b.Beam(new(s * half, 0.85f, -0.62f), new(s * half, 0.85f, 0.62f), Vector3.UnitY, 0.08f, 0.06f, lod == 0);
        }
        foreach (var (y, z) in ((float, float)[])[(high, 0), (0.92f, 0.42f), (0.92f, -0.42f)])
        {
            b.Beam(new(-half - 0.2f, y, z), new(half + 0.2f, y, z), Vector3.UnitY, 0.06f, 0.06f, lod == 0);
            int n = lod == 0 ? 12 : 6;
            for (int i = 0; i < n; i++)
            {
                if (Noise.Hash(i, (int)(y * 9 + z * 5), 73) < 0.12f) continue;
                float x = -half + 0.2f + (half * 2 - 0.4f) * i / (n - 1f), w = (lod == 0 ? 0.075f : 0.13f) * (0.85f + 0.3f * Noise.Hash(i, 1, 74)), l = 0.46f + 0.14f * Noise.Hash(i, 2, 74);
                using var _ = b.Shade(Vector3.Lerp(Dried, Silver, 0.45f * Noise.Hash(i, (int)(z * 9), 75)) * (0.8f + 0.3f * Noise.Hash(i, 3, 75)));
                // Two halves hang down on either side of the pole; seen from the front they make one fish.
                foreach (int f in (int[])[1, -1])
                {
                    Vector3 r = new(f * w, 0, 0), top = new(x, y - 0.02f, z + f * 0.045f), belly = top - new Vector3(0, l * 0.42f, -f * 0.03f), narrow = top - new Vector3(0, l * 0.86f, 0), tail = top - new Vector3(0, l, 0);
                    b.Quad(narrow - r * 0.2f, narrow + r * 0.2f, belly + r, belly - r, Uv(0, 0), Uv(1, 0), Uv(1, 0.5f), Uv(0, 0.5f));
                    b.Quad(belly - r, belly + r, top + r * 0.55f, top - r * 0.55f, Uv(0, 0.5f), Uv(1, 0.5f), Uv(1, 1), Uv(0, 1));
                    if (lod == 0) b.Quad(tail - r * 0.8f, tail + r * 0.8f, narrow + r * 0.2f, narrow - r * 0.2f, Uv(0, 0), Uv(1, 0), Uv(1, 1), Uv(0, 1));
                }
            }
        }

        static Vector2 Uv(float x, float y) => Atlas.Lime.Uv(x, y);
    }

    /// <summary>A heap of net with its floats.</summary>
    public static void NetPile(MeshBuilder b, int lod)
    {
        int sides = lod == 0 ? 10 : 6;
        Vector3 At(int ring, int i)
        {
            float a = MathF.Tau * (i % sides) / sides, lump = 0.85f + 0.3f * Noise.Hash(i % sides, ring, 76), r = ring switch { 0 => 0.78f, 1 => 0.62f, 2 => 0.3f, _ => 0 } * lump;
            return new(MathF.Sin(a) * r, ring switch { 0 => -0.08f, 1 => 0.2f, 2 => 0.36f, _ => 0.4f } * (ring == 0 ? 1 : 0.8f + 0.4f * Noise.Hash(i % sides, ring + 9, 76)) * (ring == 3 ? 0.95f : 1), MathF.Cos(a) * r * 0.75f);
        }
        using (b.Shade(new Vector3(0.42f, 0.30f, 0.20f)))
            for (int ring = 0; ring < 3; ring++)
                for (int i = 0; i < sides; i++)
                {
                    Vector3 p = At(ring, i), q = At(ring, i + 1), r = At(ring + 1, ring == 2 ? 0 : i + 1), s = At(ring + 1, ring == 2 ? 0 : i);
                    float u0 = i % 2 * 0.5f, v = ring / 3f;
                    b.Quad(p, q, r, s, Atlas.Hay.Uv(u0, v), Atlas.Hay.Uv(u0 + 0.5f, v), Atlas.Hay.Uv(u0 + 0.5f, v + 0.33f), Atlas.Hay.Uv(u0, v + 0.33f));
                }
        if (lod > 0) return;
        using (b.Shade(Cork))
            for (int i = 0; i < 7; i++)
            {
                var p = At(1 + i % 2, i * 3) + new Vector3(0, 0.03f, 0);
                using (b.Push(Matrix4x4.CreateRotationY(i * 1.7f) * Matrix4x4.CreateTranslation(p))) b.Box(Atlas.Lime, new(-0.075f, -0.03f, -0.045f), new(0.075f, 0.05f, 0.045f));
            }
    }

    /// <summary>Wicker traps with round tops, two of them and one on top.</summary>
    public static void LobsterPots(MeshBuilder b, int lod)
    {
        Pot(-0.27f, 0, 0.06f); Pot(0.27f, 0, -0.1f);
        if (lod == 0) Pot(0.02f, 0.36f, 0.35f);

        void Pot(float x, float y, float turn)
        {
            using var _ = b.Push(Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(x, y, 0));
            const float r = 0.23f, half = 0.36f;
            int n = lod == 0 ? 6 : 3;
            Vector3 P(int i, float z) { float a = MathF.PI * i / n; return new(MathF.Cos(a) * r, 0.02f + MathF.Sin(a) * r * 1.5f, z); }
            using var __ = b.Shade(new Vector3(1.05f, 0.9f, 0.7f));
            for (int i = 0; i < n; i++)
            {
                float v0 = i / (float)n, v1 = (i + 1f) / n;
                b.Quad(P(i, half), P(i, -half), P(i + 1, -half), P(i + 1, half), Atlas.Wattle.Uv(0, v0), Atlas.Wattle.Uv(1, v0), Atlas.Wattle.Uv(1, v1), Atlas.Wattle.Uv(0, v1));
                foreach (int s in (int[])[1, -1])
                {
                    Vector3 c = new(0, 0.02f, s * half), p = P(i, s * half), q = P(i + 1, s * half);
                    b.Triangle(c, s > 0 ? p : q, s > 0 ? q : p, Atlas.Wattle.Uv(0.5f, 0.2f), Atlas.Wattle.Uv(0.2f, 0.6f), Atlas.Wattle.Uv(0.8f, 0.6f));
                    // The way in.
                    if (lod == 0 && i == 0) using (b.Shade(0.25f)) b.Picture(Atlas.Dark, new(s * -0.07f, 0.08f, s * (half + 0.01f)), new(s * 0.14f, 0, 0), new(0, 0.14f, 0));
                }
            }
            b.Box(Atlas.PlainWood, new(-r - 0.02f, -0.04f, -half - 0.02f), new(r + 0.02f, 0.03f, half + 0.02f));
        }
    }

    /// <summary>A stack of crates, the top one full of fish.</summary>
    public static void FishCrates(MeshBuilder b, int lod)
    {
        using (b.Push(Place(0, 0, 0, 0.05f))) FishCrate(b, lod, false);
        using (b.Push(Place(0.03f, 0.3f, -0.02f, -0.1f))) FishCrate(b, lod);
    }

    internal static void FishCrate(MeshBuilder b, int lod, bool full = true)
    {
        const float x = 0.4f, z = 0.27f, high = 0.28f;
        if (lod > 0) b.Box(Atlas.Wood, new(-x, 0, -z), new(x, high, z));
        else
        {
            foreach (int s in (int[])[1, -1])
                foreach (float y in (float[])[0.01f, 0.15f])
                {
                    b.Box(Atlas.Wood, new(-x, y, s * z - 0.015f), new(x, y + 0.12f, s * z + 0.015f), Sides.All);
                    b.Box(Atlas.Wood, new(s * x - 0.015f, y, -z), new(s * x + 0.015f, y + 0.12f, z), Sides.All);
                }
            foreach (int s in (int[])[1, -1]) foreach (int t in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * (x - 0.03f) - 0.025f, 0, t * (z - 0.03f) - 0.025f), new(s * (x - 0.03f) + 0.025f, high + 0.01f, t * (z - 0.03f) + 0.025f));
            using (b.Shade(0.5f)) b.Picture(Atlas.PlainWood, new(-x, 0.05f, z), new(2 * x, 0, 0), new(0, 0, -2 * z));
        }
        if (!full) return;
        if (lod > 0) { using (b.Shade(Silver)) b.Picture(Atlas.Lime, new(-x + 0.03f, high + 0.01f, z - 0.03f), new(2 * x - 0.06f, 0, 0), new(0, 0, -2 * z + 0.06f)); return; }
        using (b.Shade(Silver * 0.75f)) b.Picture(Atlas.Lime, new(-x + 0.02f, 0.2f, z - 0.02f), new(2 * x - 0.04f, 0, 0), new(0, 0, -2 * z + 0.04f));
        for (int i = 0; i < 9; i++)
            using (b.Push(Matrix4x4.CreateRotationZ(0.12f * (Noise.Hash(i, 1, 77) - 0.5f)) * Place(-0.29f + i * 0.072f, 0.24f + 0.03f * Noise.Hash(i, 2, 77), 0.05f * (Noise.Hash(i, 3, 77) - 0.5f), (i % 2) * MathF.PI + 0.5f * (Noise.Hash(i, 4, 77) - 0.5f)))) Fish(b, 0.21f, 0.9f + 0.4f * Noise.Hash(i, 5, 77));
    }

    /// <summary>Lying on its side along Z, head first.</summary>
    private static void Fish(MeshBuilder b, float half, float bright)
    {
        using var _ = b.Shade(Silver * bright);
        float w = half * 0.3f, up = half * 0.16f;
        Vector3 nose = new(0, 0, half), tail = new(0, 0, -half * 0.62f), back = new(w, 0, half * 0.25f), belly = new(-w, 0, half * 0.25f), top = new(0, up, half * 0.25f), f0 = new(w * 0.8f, 0.01f, -half), f1 = new(-w * 0.8f, 0.01f, -half);
        void Tri(Vector3 p, Vector3 q, Vector3 r) => b.Triangle(p, q, r, Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(0.5f, 1));
        Tri(nose, back, top); Tri(belly, nose, top); Tri(back, tail, top); Tri(tail, belly, top); Tri(f1, tail, f0);
    }

    public static void Anchor(MeshBuilder b, int lod)
    {
        // Leaning on one arm, the way they lie when nobody holds them.
        using var _ = b.Push(Matrix4x4.CreateRotationZ(-1.05f) * Place(0.35f, 0.42f, 0));
        void Bar(Vector3 p, Vector3 q, float w)
        {
            var d = Vector3.Normalize(q - p);
            var s = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.Z) > 0.8f ? Vector3.UnitY : Vector3.UnitZ)) * w / 2;
            var t = Vector3.Cross(d, s);
            foreach (var (n, u) in ((Vector3, Vector3)[])[(t, s), (-t, -s), (s, -t), (-s, t)]) b.Quad(p + n - u, q + n - u, q + n + u, p + n + u, Atlas.Iron.Uv(0, 0), Atlas.Iron.Uv(1, 0), Atlas.Iron.Uv(1, 1), Atlas.Iron.Uv(0, 1));
        }
        Bar(new(0, -0.55f, 0), new(0, 0.62f, 0), 0.075f);
        Vector3[] arms = [new(-0.46f, -0.18f, 0), new(-0.32f, -0.46f, 0), new(0, -0.6f, 0), new(0.32f, -0.46f, 0), new(0.46f, -0.18f, 0)];
        for (int i = 1; i < arms.Length; i++) Bar(arms[i - 1], arms[i], 0.07f);
        foreach (int s in (int[])[1, -1]) Bar(new(s * 0.52f, -0.16f, 0), new(s * 0.36f, -0.24f, 0), 0.14f);
        b.Beam(new(0, 0.45f, -0.45f), new(0, 0.45f, 0.45f), Vector3.UnitX, 0.1f, 0.1f, lod == 0);
        if (lod > 0) return;
        for (int i = 0; i < 6; i++)
        {
            Vector3 P(int k) { float a = MathF.Tau * k / 6; return new(MathF.Cos(a) * 0.09f, 0.71f + MathF.Sin(a) * 0.09f, 0); }
            Bar(P(i), P(i + 1), 0.03f);
        }
    }

    /// <summary>Lives off what falls out of the crates, and has just helped himself.</summary>
    public static void PortDog(MeshBuilder b, int lod)
    {
        Vector3 fur = new(0.42f, 0.24f, 0.11f), pale = new(0.72f, 0.58f, 0.40f);
        void Limb(Vector3 p, Vector3 q, float w0, float w1, Vector3 color)
        {
            // A tapering bar, square in section and soft in colour.
            var d = Vector3.Normalize(q - p);
            var s = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.Y) > 0.8f ? Vector3.UnitZ : Vector3.UnitY));
            var t = Vector3.Cross(s, d);
            Vector3[] around = [s + t, t - s, -s - t, s - t];
            using var _ = b.Shade(color);
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = around[i] * 0.5f, c = around[(i + 1) % 4] * 0.5f;
                b.Quad(p + a * w0, p + c * w0, q + c * w1, q + a * w1, Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(1, 1), Atlas.Lime.Uv(0, 1));
            }
            Cap(p, w0, false); Cap(q, w1, true);
            void Cap(Vector3 c, float w, bool end)
            {
                Vector3 At(int i) => c + around[end ? i : 3 - i] * 0.5f * w;
                b.Quad(At(0), At(1), At(2), At(3), Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(1, 1), Atlas.Lime.Uv(0, 1));
            }
        }
        Limb(new(0, 0.42f, -0.28f), new(0, 0.44f, 0.08f), 0.17f, 0.21f, fur);
        Limb(new(0, 0.44f, 0.08f), new(0, 0.49f, 0.26f), 0.21f, 0.17f, fur);
        Limb(new(0, 0.48f, 0.2f), new(0, 0.64f, 0.36f), 0.14f, 0.12f, fur);
        Limb(new(0, 0.66f, 0.3f), new(0, 0.66f, 0.47f), 0.17f, 0.14f, fur);
        Limb(new(0, 0.635f, 0.46f), new(0, 0.62f, 0.6f), 0.09f, 0.065f, pale);
        foreach (int s in (int[])[1, -1])
        {
            Limb(new(s * 0.065f, 0.4f, 0.18f), new(s * 0.07f, -0.02f, 0.2f), 0.075f, 0.05f, pale);
            Limb(new(s * 0.06f, 0.42f, -0.24f), new(s * 0.075f, 0.2f, -0.2f), 0.1f, 0.06f, fur);
            Limb(new(s * 0.075f, 0.21f, -0.2f), new(s * 0.075f, -0.02f, -0.27f), 0.06f, 0.05f, pale);
            Limb(new(s * 0.065f, 0.74f, 0.35f), new(s * 0.1f, 0.65f, 0.37f), 0.055f, 0.03f, fur * 0.6f);
            if (lod == 0) using (b.Shade(0.05f)) b.Box(Atlas.Lime, new(s * 0.045f - 0.012f, 0.685f, 0.465f), new(s * 0.045f + 0.012f, 0.71f, 0.478f), Sides.All);
        }
        Limb(new(0, 0.47f, -0.34f), new(0.03f, 0.68f, -0.5f), 0.06f, 0.025f, pale);
        if (lod > 0) return;
        using (b.Shade(0.05f)) b.Box(Atlas.Lime, new(-0.018f, 0.635f, 0.59f), new(0.018f, 0.665f, 0.612f), Sides.All);
        // Crosswise in the mouth; two halves, so that it can be seen from below as well.
        foreach (float turn in (float[])[0, MathF.PI])
            using (b.Push(Matrix4x4.CreateRotationZ(turn) * Matrix4x4.CreateRotationY(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 0.585f, 0.56f))) Fish(b, 0.17f, turn == 0 ? 1.25f : 0.9f);
    }
}
