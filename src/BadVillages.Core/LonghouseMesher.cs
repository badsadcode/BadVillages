using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>What makes a hall Norse: leaning props along the walls, shields, dragons on the ridge, a hole for the smoke and a long fire under it.</summary>
internal static class LonghouseMesher
{
    /// <summary>How far the props stand from the wall.</summary>
    public const float PropReach = 0.62f;
    private const float ShieldRadius = 0.36f;

    /// <summary>Posts that lean against the long walls and keep the roof from pushing them over.</summary>
    public static void Props(MeshBuilder b, HallPlan h, int lod)
    {
        if (!h.Style.Props || lod == 2) return;
        foreach (var (wall, x) in Free(h, 0.3f, [Face.Front, Face.Back]))
            b.Beam(wall.At(x, -0.9f, PropReach + 0.2f), wall.At(x, h.WallHeight * 0.84f, 0.02f), wall.Right, 0.16f, 0.15f, false);
    }

    /// <summary>Round shields hung up between the windows, in two colours each.</summary>
    public static void Shields(MeshBuilder b, HallPlan h, int lod)
    {
        if (!h.Facade.Shields || lod == 2) return;
        Vector3[] paints = [new(0.42f, 0.06f, 0.04f), new(0.05f, 0.12f, 0.20f), new(0.62f, 0.42f, 0.08f), new(0.07f, 0.15f, 0.07f)];
        Vector3 pale = new(0.70f, 0.64f, 0.50f), black = new(0.05f, 0.05f, 0.05f);
        int count = 0;
        foreach (var (wall, x) in Free(h, ShieldRadius + 0.1f, [Face.Front]))
        {
            // The props reach the wall higher up, so a shield hangs in front of one.
            float y = 1.35f, away = h.Style.Props ? PropReach * (1 - (y - ShieldRadius) / (h.WallHeight * 0.84f)) + 0.22f : 0.1f;
            var paint = paints[count % paints.Length];
            var other = count++ % 3 == 1 ? black : pale;
            Vector3 middle = wall.At(x, y, away + 0.07f);
            Vector3 Rim(int i) { float a = MathF.Tau * i / 8; return wall.At(x + MathF.Cos(a) * ShieldRadius, y + MathF.Sin(a) * ShieldRadius, away); }
            for (int i = 0; i < 8; i++)
                using (b.Shade(i / 2 % 2 == 0 ? paint : other))
                    b.Triangle(middle, Rim(i), Rim(i + 1), Atlas.Lime.Uv(0.5f, 0.5f), Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0));
            if (lod > 0) continue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 Boss(int k) { float a = MathF.PI / 2 * k; return wall.At(x + MathF.Cos(a) * 0.1f, y + MathF.Sin(a) * 0.1f, away + 0.05f); }
                b.Triangle(wall.At(x, y, away + 0.14f), Boss(i), Boss(i + 1), Atlas.Iron.Uv(0.5f, 1), Atlas.Iron.Uv(0, 0), Atlas.Iron.Uv(1, 0));
            }
        }
    }

    /// <summary>Spots between the bays that keep clear of doors and windows.</summary>
    private static IEnumerable<(BuildingMesher.Wall Wall, float X)> Free(HallPlan h, float margin, Face[] faces)
    {
        foreach (var face in faces)
        {
            var wall = BuildingMesher.WallOf(face, h.Width, h.Depth, 0);
            for (int i = 0; i <= h.BaysX; i++)
            {
                float x = Math.Clamp(((float)i / h.BaysX - 0.5f) * wall.Width, -wall.Width / 2 + 0.12f, wall.Width / 2 - 0.12f);
                if (h.Openings.All(o => o.Face != face || o.Storey > 0 || MathF.Abs(o.Along - x) > o.Width / 2 + margin + (o.Kind == OpeningKind.ShutteredWindow ? 0.42f : o.Sill == 0 ? 0.2f : 0))
                    && !h.Wings.Any(w => w.Side == face && MathF.Abs(w.Along - (face == Face.Front ? x : -x)) < w.Hall.Depth / 2 + margin + 0.3f)
                    && !(h.Porch && face == Face.Front && MathF.Abs(h.Openings[0].Along - x) < 1.2f + margin)) yield return (wall, x);
            }
        }
    }

    /// <summary>A carved head on a curved neck at the end of a ridge.</summary>
    /// <param name="end">1 at the right end, -1 at the left one.</param>
    public static void Dragon(MeshBuilder b, RoofShape roof, int end, int lod)
    {
        if (lod == 2) return;
        float x = end * (roof.HalfLength + (roof.Hip > 0 ? 0 : roof.Prow)), y = roof.RidgeY + roof.Thickness;
        Vector3 P(float u, float v) => new(x + end * u, y + v, 0);
        void Limb(Vector3 from, Vector3 to, float width, float thick) => b.Beam(from, to, Vector3.UnitZ, width, thick, lod == 0);
        Limb(P(-0.7f, 0.02f), P(0.14f, 0.1f), 0.2f, 0.2f);
        Limb(P(0.06f, 0.04f), P(0.4f, 0.48f), 0.17f, 0.2f);
        Limb(P(0.38f, 0.38f), P(0.34f, 0.95f), 0.15f, 0.18f);
        Limb(P(0.26f, 0.9f), P(0.88f, 1.04f), 0.15f, 0.17f);
        if (lod > 0) return;
        // An open jaw, a tongue the colour of the accents, and a crest.
        Limb(P(0.42f, 0.84f), P(0.8f, 0.78f), 0.11f, 0.06f);
        b.Box(Atlas.Accent, Vector3.Min(P(0.5f, 0.87f), P(0.82f, 0.9f)) - Vector3.UnitZ * 0.03f, Vector3.Max(P(0.5f, 0.87f), P(0.82f, 0.9f)) + Vector3.UnitZ * 0.03f, Sides.All);
        foreach (int side in (int[])[1, -1]) b.Beam(P(0.4f, 1.0f) + Vector3.UnitZ * side * 0.05f, P(0.16f, 1.28f) + Vector3.UnitZ * side * 0.1f, Vector3.UnitZ, 0.05f, 0.07f);
        foreach (var (u, v) in ((float, float)[])[(0.14f, 0.34f), (0.24f, 0.62f), (0.22f, 0.86f)]) b.Beam(P(u + 0.08f, v), P(u - 0.08f, v + 0.1f), Vector3.UnitZ, 0.05f, 0.09f);
    }

    /// <summary>A small raised roof over the hole the smoke leaves by.</summary>
    public static void SmokeHole(MeshBuilder b, HallPlan h, RoofShape roof, int lod)
    {
        if (h.ChimneyX is not null || !h.Style.OpenFire || lod == 2) return;
        float top = roof.RidgeY + roof.Thickness - h.Sag;
        b.Box(Atlas.Dark, new(-0.55f, top - 0.5f, -0.3f), new(0.55f, top + 0.24f, 0.3f), Sides.Around);
        if (lod == 0) foreach (float x in (float[])[-0.55f, 0.55f]) foreach (float z in (float[])[-0.3f, 0.3f]) b.Beam(new(x, top - 0.5f, z), new(x, top + 0.24f, z), Vector3.UnitX, 0.08f, 0.08f, false);
        using (b.Shade(h.Facade.Roof)) new RoofShape(1.2f, 0.7f, top + 0.22f, MathF.Min(h.Pitch, 1), 0.18f, 0.14f, 0.09f, 0, 0).Build(b, Atlas.Roof(h.Style.Roof), 1, false);
    }

    /// <summary>A long pit between stones in the middle of the floor, with a pot over it.</summary>
    public static void LongFire(MeshBuilder b, Rect a, float lift)
    {
        const float rim = 0.12f, high = 0.17f;
        var c = a.Center;
        foreach (int s in (int[])[1, -1])
        {
            b.Box(Atlas.Stone, new(a.MinX, lift, s > 0 ? a.MaxZ - rim : a.MinZ), new(a.MaxX, high, s > 0 ? a.MaxZ : a.MinZ + rim));
            b.Box(Atlas.Stone, new(s > 0 ? a.MaxX - rim : a.MinX, lift, a.MinZ + rim), new(s > 0 ? a.MaxX : a.MinX + rim, high, a.MaxZ - rim));
        }
        b.Picture(Atlas.Dark, new(a.MinX + rim, 0.06f, a.MaxZ - rim), new(a.Width - 2 * rim, 0, 0), new(0, 0, 2 * rim - a.Depth));
        foreach (int s in (int[])[1, -1])
        {
            Furniture.Fire(b, new(c.X + s * a.Width * 0.22f, 0.05f, c.Y), 0.8f);
            b.Beam(new(c.X + s * 0.42f, lift, c.Y - a.Depth / 2 - 0.02f), new(c.X + s * 0.42f, 1.3f, c.Y), Vector3.UnitX, 0.05f, 0.05f);
            b.Beam(new(c.X + s * 0.42f, lift, c.Y + a.Depth / 2 + 0.02f), new(c.X + s * 0.42f, 1.3f, c.Y), Vector3.UnitX, 0.05f, 0.05f);
        }
        b.Beam(new(c.X - 0.55f, 1.28f, c.Y), new(c.X + 0.55f, 1.28f, c.Y), Vector3.UnitZ, 0.05f, 0.05f);
        b.Beam(new(c.X, 0.8f, c.Y), new(c.X, 1.26f, c.Y), Vector3.UnitX, 0.015f, 0.015f, false);
        using (b.Push(Matrix4x4.CreateTranslation(c.X, 0, c.Y)))
        {
            b.Lathe([new(0.08f, 0.54f), new(0.16f, 0.62f), new(0.15f, 0.74f), new(0.17f, 0.8f)], 9, Atlas.Iron);
            b.Lathe([new(0.17f, 0.8f), new(0, 0.78f)], 9, Atlas.Dark);
        }
    }

    /// <summary>A standing stone with a painted serpent along its edge.</summary>
    public static void RuneStone(MeshBuilder b, int lod)
    {
        Vector2[] outline = [new(-0.5f, -0.5f), new(0.52f, -0.5f), new(0.58f, 0.7f), new(0.46f, 1.6f), new(0.12f, 2.1f), new(-0.3f, 1.86f), new(-0.56f, 0.95f)];
        const float half = 0.16f;
        // One slab, so a plain colour instead of the masonry.
        var s = Atlas.Lime;
        using var _ = b.Shade(new Vector3(0.24f, 0.25f, 0.26f));
        Vector2 middle = new(0, 0.8f);
        for (int i = 0; i < outline.Length; i++)
        {
            Vector2 p = outline[i], q = outline[(i + 1) % outline.Length];
            foreach (int side in (int[])[1, -1])
            {
                Vector3 a = new(p, side * half), c = new(q, side * half), m = new(middle, side * (half + 0.05f));
                if (side > 0) b.Triangle(m, a, c, s.Uv(0.5f, 0.5f), At(p), At(q));
                else b.Triangle(m, c, a, s.Uv(0.5f, 0.5f), At(q), At(p));
            }
            if (i > 0) b.Quad(new(p, half), new(p, -half), new(q, -half), new(q, half), s.Uv(0, 0), s.Uv(1, 0), s.Uv(1, 1), s.Uv(0, 1));
        }
        if (lod == 2) return;
        // The band follows the edge; short strokes across it are the runes.
        Vector2[] band = [new(-0.36f, 0.25f), new(-0.4f, 0.95f), new(-0.2f, 1.62f), new(0.1f, 1.8f), new(0.32f, 1.46f), new(0.4f, 0.7f), new(0.34f, 0.25f), new(0, 0.42f)];
        Vector3 On(Vector2 p) => new(p, half + 0.055f);
        using var paint = b.Shade(new Vector3(4));
        for (int i = 0; i < band.Length - 1; i++)
        {
            Vector2 p = band[i], q = band[i + 1], d = Vector2.Normalize(q - p), n = new(-d.Y, d.X);
            foreach (float off in lod == 0 ? (float[])[0.055f, -0.055f] : [0]) Stroke(p + n * off, q + n * off, lod == 0 ? 0.03f : 0.1f);
            if (lod > 0) continue;
            int runes = (int)(Vector2.Distance(p, q) / 0.13f);
            for (int k = 1; k < runes; k++) { var at = Vector2.Lerp(p, q, k / (float)runes); Stroke(at - n * 0.045f + d * (k % 2 * 0.03f), at + n * 0.045f, 0.02f); }
        }

        Vector2 At(Vector2 p) => s.Uv(p.X / 1.3f + 0.5f, (p.Y + 0.5f) / 2.7f);
        void Stroke(Vector2 from, Vector2 to, float width)
        {
            var d = Vector2.Normalize(to - from);
            var n = new Vector2(-d.Y, d.X) * width / 2;
            b.Quad(On(from - n), On(to - n), On(to + n), On(from + n), Atlas.Accent.Uv(0, 0), Atlas.Accent.Uv(1, 0), Atlas.Accent.Uv(1, 1), Atlas.Accent.Uv(0, 1));
        }
    }
}
