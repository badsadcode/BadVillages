using System.Numerics;

namespace BadVillages.Core;

/// <summary>Trees from further away than <see cref="PropMesher.Tree"/> knows.</summary>
internal static class TreeMesher
{
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY;

    public static void Build(MeshBuilder b, TreeKind kind, Vector3 leaf, int lod)
    {
        int around = lod == 0 ? 8 : lod == 1 ? 6 : 4;
        switch (kind)
        {
            case TreeKind.Palm:
            {
                Vector3 At(float t) => new(1.1f * t * t, -0.5f + 6.6f * t, 0.3f * t * t);
                int parts = lod == 0 ? 7 : lod == 1 ? 3 : 2, fronds = lod == 0 ? 13 : lod == 1 ? 9 : 6;
                for (int i = 0; i < parts; i++)
                {
                    float t = i / (float)parts, wide = 0.42f - 0.2f * t;
                    using var _ = b.Shade(1 - 0.12f * (i % 2));
                    b.Beam(At(t), At((i + 1f) / parts) + (i < parts - 1 ? Y * 0.04f : default), X, wide, wide, false);
                }
                var head = At(1);
                for (int i = 0; i < fronds; i++)
                {
                    float a = MathF.Tau * (i + 0.4f * Noise.Hash(i, 1, 81)) / fronds, up = i % 3 == 0 ? 1 : i % 3 == 1 ? 0.35f : -0.35f, reach = 2.5f + 0.5f * Noise.Hash(i, 2, 81);
                    Vector3 d = new(MathF.Sin(a), 0, MathF.Cos(a)), side = new(d.Z, 0, -d.X);
                    using var _ = b.Shade(PropMesher.LeafTint(leaf, 0.75f + 0.35f * Noise.Hash(i, 3, 81), up < 0 ? 0.25f : 0.06f));
                    Vector3 Along(float t) => head + d * reach * t + Y * (0.05f + up * t - (1.1f + up * 0.8f) * t * t);
                    float[] cuts = lod == 0 ? [0, 0.35f, 0.7f, 1] : lod == 1 ? [0, 0.5f, 1] : [0, 1];
                    for (int k = 0; k < cuts.Length - 1; k++)
                    {
                        float w0 = Wide(cuts[k]), w1 = Wide(cuts[k + 1]);
                        Vector3 p = Along(cuts[k]), q = Along(cuts[k + 1]);
                        // Two halves that hang down from the rib.
                        foreach (int s in (int[])[1, -1])
                        {
                            Vector3 p1 = p + side * s * w0 - Y * w0 * 0.5f, q1 = q + side * s * w1 - Y * w1 * 0.5f;
                            Both(b, p, q, q1, p1, cuts[k], cuts[k + 1]);
                        }
                    }
                    float Wide(float t) => lod == 2 ? 0.32f : 0.08f + 0.42f * MathF.Sin(MathF.PI * MathF.Min(1, 0.12f + t * 0.88f));
                }
                if (lod == 0)
                    for (int i = 0; i < 4; i++)
                        using (b.Push(Matrix4x4.CreateTranslation(head + new Vector3(MathF.Sin(i * 1.6f) * 0.25f, -0.25f, MathF.Cos(i * 1.6f) * 0.25f)))) using (b.Shade(new Vector3(0.5f, 0.28f, 0.1f))) b.Lathe([new(0, -0.14f), new(0.13f, 0), new(0, 0.14f)], 5, Atlas.Lime);
                break;
            }

            case TreeKind.Acacia:
                Branch(new(0, -0.5f, 0), new(0.15f, 2, 0), 0.34f); Branch(new(0.1f, 1.8f, 0), new(1.5f, 4.3f, 0.5f), 0.2f); Branch(new(0.1f, 1.8f, 0), new(-1.4f, 4.4f, -0.3f), 0.2f);
                if (lod < 2) { Branch(new(0.1f, 1.9f, 0), new(0.1f, 4.4f, -1.3f), 0.16f); Branch(new(0.12f, 1.9f, 0), new(-0.2f, 4.3f, 1.3f), 0.16f); }
                Crown(0, 4.75f, 0, 3.1f, 0.62f, 0.95f, 0.08f);
                if (lod < 2) { Crown(1.5f, 5.15f, 0.6f, 1.7f, 0.42f, 1.05f, 0.1f); Crown(-1.3f, 5.1f, -0.6f, 1.6f, 0.4f, 1, 0.06f); }
                break;

            case TreeKind.Baobab:
                using (b.Shade(new Vector3(0.34f, 0.27f, 0.21f))) b.Lathe([new(1.25f, -0.5f), new(1.1f, 0.4f), new(1.02f, 2.4f), new(0.85f, 3.7f), new(0.35f, 4.4f)], lod == 0 ? 9 : lod == 1 ? 6 : 5, Atlas.Lime);
                int arms = lod == 0 ? 7 : lod == 1 ? 5 : 4;
                for (int i = 0; i < arms; i++)
                {
                    float a = MathF.Tau * i / arms + 0.4f, far = 1.5f + 0.7f * Noise.Hash(i, 1, 83), high = 5.3f + 0.9f * Noise.Hash(i, 2, 83);
                    Vector3 end = new(MathF.Sin(a) * far, high, MathF.Cos(a) * far);
                    Branch(new(MathF.Sin(a) * 0.45f, 3.5f, MathF.Cos(a) * 0.45f), end, 0.3f);
                    Crown(end.X, end.Y + 0.2f, end.Z, 0.95f, 0.5f, 0.9f + 0.15f * Noise.Hash(i, 3, 83), 0.05f);
                }
                break;

            case TreeKind.Cactus:
            {
                using var _ = b.Shade(new Vector3(0.20f, 0.30f, 0.13f));
                int ribs = lod == 0 ? 9 : lod == 1 ? 6 : 4;
                using (b.Round()) b.Lathe([new(0.24f, -0.3f), new(0.28f, 1.2f), new(0.26f, 2.9f), new(0.15f, 3.2f), new(0, 3.28f)], ribs, Atlas.Lime);
                foreach (var (s, y, high) in ((int, float, float)[])[(1, 1.25f, 2.5f), (-1, 1.7f, 2.75f)])
                {
                    b.Box(Atlas.Lime, new(s > 0 ? 0.15f : -0.72f, y - 0.1f, -0.13f), new(s > 0 ? 0.72f : -0.15f, y + 0.16f, 0.13f), Shapes.Sides.All);
                    using (b.Push(Matrix4x4.CreateTranslation(s * 0.7f, 0, 0))) using (b.Round()) b.Lathe([new(0, y - 0.1f), new(0.18f, y + 0.05f), new(0.17f, high), new(0, high + 0.2f)], ribs, Atlas.Lime);
                }
                break;
            }

            case TreeKind.Bamboo:
            {
                int canes = lod == 0 ? 10 : lod == 1 ? 6 : 3;
                for (int i = 0; i < canes; i++)
                {
                    float a = i * 2.4f, r = 0.16f * MathF.Sqrt(i), high = 5.2f + 1.8f * Noise.Hash(i, 1, 85), lean = 0.5f + r * 1.4f;
                    Vector3 foot = new(MathF.Sin(a) * r, -0.4f, MathF.Cos(a) * r), top = foot + new Vector3(MathF.Sin(a) * lean, high, MathF.Cos(a) * lean);
                    using (b.Shade(PropMesher.LeafTint(leaf, 1.05f, 0.25f)))
                    {
                        var middle = Vector3.Lerp(foot, top, 0.55f) - new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * lean * 0.18f;
                        Cane(foot, middle); Cane(middle, top);
                    }
                    if (lod == 0 || i % 2 == 0) Crown(top.X, top.Y - 0.5f, top.Z, lod == 2 ? 1 : 0.62f, lod == 2 ? 1.6f : 1.05f, 0.95f + 0.2f * Noise.Hash(i, 2, 85), 0.12f, true);
                }
                void Cane(Vector3 from, Vector3 to)
                {
                    float w = lod == 2 ? 0.12f : 0.075f;
                    Vector3 d = to - from;
                    foreach (var n in lod == 0 ? (Vector3[])[X, -X, Vector3.UnitZ, -Vector3.UnitZ] : [X, -X])
                    {
                        var side = Vector3.Cross(Y, n) * w / 2;
                        var o = n * w / 2;
                        b.Quad(from + o - side, from + o + side, to + o + side, to + o - side, Atlas.Leaf.Uv(0, 0.4f), Atlas.Leaf.Uv(w, 0.4f), Atlas.Leaf.Uv(w, 0.6f), Atlas.Leaf.Uv(0, 0.6f));
                    }
                }
                break;
            }

            case TreeKind.Blossom:
                Branch(new(0, -0.5f, 0), new(0.1f, 1.7f, 0.05f), 0.3f); Branch(new(0.1f, 1.5f, 0), new(1.1f, 3, 0.4f), 0.17f); Branch(new(0.1f, 1.5f, 0), new(-1, 3.1f, -0.3f), 0.17f);
                leaf = new Vector3(0.93f, 0.66f, 0.72f);
                Crown(0, 3.7f, 0, 1.8f, 1.15f, 0.78f, 0);
                if (lod < 2) { Crown(1.35f, 3.2f, 0.6f, 1.25f, 0.8f, 0.72f, 0.02f); Crown(-1.3f, 3.35f, -0.4f, 1.3f, 0.85f, 0.75f, -0.02f); Crown(0.1f, 3.15f, -1.2f, 1.15f, 0.75f, 0.7f, 0); Crown(-0.2f, 3.1f, 1.25f, 1.1f, 0.7f, 0.76f, 0.02f); }
                break;

            default: // Pine
                Branch(new(0, -0.5f, 0), new(0.5f, 1.9f, 0.1f), 0.36f); Branch(new(0.48f, 1.7f, 0.1f), new(-0.1f, 3.9f, -0.1f), 0.27f); Branch(new(-0.1f, 3.7f, -0.1f), new(0.25f, 5.5f, 0), 0.18f);
                if (lod < 2) { Branch(new(0.4f, 2, 0), new(1.9f, 2.9f, 0.3f), 0.14f); Branch(new(0.1f, 3.2f, 0), new(-1.6f, 3.9f, -0.3f), 0.14f); }
                Crown(0.25f, 5.6f, 0, 1.35f, 0.5f, 0.78f, -0.1f); Crown(-1.35f, 4.15f, -0.25f, 1.45f, 0.42f, 0.7f, -0.12f); Crown(1.75f, 3.15f, 0.3f, 1.4f, 0.4f, 0.66f, -0.1f);
                if (lod < 2) Crown(0.45f, 4.55f, 0.8f, 1.1f, 0.36f, 0.74f, -0.1f);
                break;
        }

        void Branch(Vector3 from, Vector3 to, float wide)
        {
            using var _ = b.Shade(kind == TreeKind.Acacia ? 1 : 0.8f);
            b.Beam(from, to, MathF.Abs(Vector3.Normalize(to - from).X) > 0.9f ? Y : X, wide, wide, false);
        }

        void Crown(float x, float y, float z, float r, float h, float bright, float yellow, bool few = false)
        {
            using var _ = b.Push(Matrix4x4.CreateTranslation(x, y, z));
            using var __ = b.Shade(PropMesher.LeafTint(leaf, bright, yellow));
            PropMesher.Foliage(b, r, h, few ? Math.Max(4, around - 3) : around, few ? 3 : lod == 0 ? 5 : lod == 1 ? 4 : 3, x * 7 + y);
        }
    }

    /// <summary>A leaf seen from both sides.</summary>
    private static void Both(MeshBuilder b, Vector3 p, Vector3 q, Vector3 r, Vector3 s, float t0, float t1)
    {
        Vector2 a = Atlas.Leaf.Uv(t0 * 2, 0.7f), c = Atlas.Leaf.Uv(t1 * 2, 0.7f), d = Atlas.Leaf.Uv(t1 * 2, 0.3f), e = Atlas.Leaf.Uv(t0 * 2, 0.3f);
        b.Triangle(p, q, r, a, c, d); b.Triangle(p, r, s, a, d, e);
        using (b.Shade(0.7f)) { b.Triangle(r, q, p, d, c, a); b.Triangle(s, r, p, e, d, a); }
    }
}
