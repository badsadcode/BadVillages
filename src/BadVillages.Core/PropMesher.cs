using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>Everything small: fences, steps, yard clutter and stand-in trees. Local +Z is the front, y = 0 the ground.</summary>
public static class PropMesher
{
    public const float PanelLength = 2, FenceHeight = 1.1f, GateWidth = 1.7f;
    /// <summary>Posts and slabs continue this far into the ground, so slopes never show a gap.</summary>
    public const float Buried = 0.45f;

    public static MeshData Make(Action<MeshBuilder> build)
    {
        var b = new MeshBuilder();
        build(b);
        return b.Build();
    }

    // ---------------------------------------------------------------- ways up to a door

    public const float StepRise = 0.2f, StepRun = 0.32f;

    /// <summary>Steps down from a floor at y = 0, starting at z = 0. The first step is one rise below the floor.</summary>
    public static void Steps(MeshBuilder b, int count)
    {
        const float half = 0.75f;
        float bottom = -count * StepRise - 0.6f;
        for (int i = 0; i < count; i++)
        {
            float y = -(i + 1) * StepRise, z = i * StepRun;
            b.Box(Atlas.Stone, new(-half, i == count - 1 ? bottom : y - StepRise, z), new(half, y, z + StepRun), Sides.Front | Sides.Top);
            using (b.Shade(0.88f)) b.Box(Atlas.Stone, new(-half, bottom, z), new(half, y, z + StepRun), Sides.Left | Sides.Right);
        }
    }

    public const float RampSlope = 0.36f;

    /// <summary>An earth and stone ramp for barn doors, down from y = 0 at z = 0.</summary>
    public static void Ramp(MeshBuilder b, float rise)
    {
        const float half = 1.6f;
        float end = rise / RampSlope, low = -rise - 0.7f;
        Vector3 l0 = new(-half, 0, 0), r0 = new(half, 0, 0), l1 = new(-half, -rise, end), r1 = new(half, -rise, end), down = new(0, low, 0);
        b.Quad(l1, r1, r0, l0, Atlas.Soil.Uv(0, 0), Atlas.Soil.Uv(1, 0), Atlas.Soil.Uv(1, 1), Atlas.Soil.Uv(0, 1));
        var s = Atlas.Stone;
        Vector3 Low(Vector3 p) => p with { Y = down.Y };
        b.Quad(Low(l0), Low(l1), l1, l0, s.Uv(0, 0), s.Uv(end, 0), s.Uv(end, 0.4f), s.Uv(0, 0.9f));
        b.Quad(Low(r1), Low(r0), r0, r1, s.Uv(0, 0), s.Uv(end, 0), s.Uv(end, 0.9f), s.Uv(0, 0.4f));
        b.Quad(Low(l1), Low(r1), r1, l1, s.Uv(0, 0), s.Uv(half * 2, 0), s.Uv(half * 2, 0.4f), s.Uv(0, 0.4f));
    }

    // ---------------------------------------------------------------- fences

    /// <summary>One panel along X, centred, without posts.</summary>
    public static void FencePanel(MeshBuilder b, FenceKind kind, BuildingStyle style, int lod)
    {
        const float half = PanelLength / 2;
        switch (kind)
        {
            case FenceKind.Picket:
                foreach (float y in (float[])[0.32f, 0.82f]) Rail(y, 0.09f);
                int count = lod == 2 ? 4 : 8;
                float step = PanelLength / count, width = lod == 2 ? 0.26f : 0.13f;
                for (int i = 0; i < count; i++)
                {
                    float x = -half + step * (i + 0.5f), top = 1.0f + 0.07f * Noise.Hash(i, 0, 3);
                    using var _ = b.Shade(0.88f + 0.3f * Noise.Hash(i, 1, 3));
                    foreach (int s in (int[])[1, -1])
                    {
                        float z = lod == 2 ? 0.03f : s > 0 ? 0.055f : 0.03f;
                        Vector3 r = Vector3.UnitX * s, o = new(x - s * width / 2, 0.06f, z);
                        var (u0, u1) = (i * 0.37f, i * 0.37f + 0.9f);
                        b.Quad(o, o + r * width, o + r * width + Vector3.UnitY * (top - 0.12f), o + Vector3.UnitY * (top - 0.12f), Atlas.Wood.Uv(u0, 0.1f), Atlas.Wood.Uv(u0, 0.9f), Atlas.Wood.Uv(u1, 0.9f), Atlas.Wood.Uv(u1, 0.1f));
                        if (lod == 0) b.Triangle(o + Vector3.UnitY * (top - 0.12f), o + r * width + Vector3.UnitY * (top - 0.12f), o + r * width / 2 + Vector3.UnitY * (top - 0.02f), Atlas.Wood.Uv(u1, 0.1f), Atlas.Wood.Uv(u1, 0.9f), Atlas.Wood.Uv(u1 + 0.1f, 0.5f));
                    }
                }
                break;
            case FenceKind.Wattle:
                b.Box(Atlas.Wattle, new(-half, -Buried, -0.05f), new(half, FenceHeight - 0.12f, 0.05f), lod == 2 ? Sides.Front | Sides.Back : Sides.Front | Sides.Back | Sides.Top);
                if (lod == 0)
                    for (int i = 0; i < 4; i++)
                        b.Beam(new(-half + 0.25f + i * 0.5f, 0.3f, 0), new(-half + 0.25f + i * 0.5f, FenceHeight + 0.06f * (i % 2), 0), Vector3.UnitX, 0.06f, 0.14f, false);
                break;
            case FenceKind.Rail:
                foreach (float y in lod == 2 ? (float[])[0.6f] : [0.4f, 0.8f]) Rail(y, lod == 2 ? 0.2f : 0.11f);
                break;
            case FenceKind.StoneWall:
                b.Box(Atlas.Stone, new(-half, -Buried - 0.2f, -0.2f), new(half, 0.95f, 0.2f), Sides.Front | Sides.Back | Sides.Top);
                if (lod == 0) using (b.Shade(1.1f)) b.Box(Atlas.Stone, new(-half, 0.95f, -0.26f), new(half, 1.06f, 0.26f), Sides.Front | Sides.Back | Sides.Top);
                break;
            default: FenceMesher.Panel(b, kind, style, lod); break;
        }

        void Rail(float y, float width)
        {
            if (lod == 0) b.Beam(new(-half, y, 0), new(half, y, 0), Vector3.UnitY, width, 0.05f, false);
            else b.Box(Atlas.PlainWood, new(-half, y - width / 2, -0.02f), new(half, y + width / 2, 0.02f), Sides.Front | Sides.Back);
        }
    }

    public static void FencePost(MeshBuilder b, FenceKind kind, BuildingStyle style, int lod)
    {
        if (kind > FenceKind.StoneWall) FenceMesher.Post(b, kind, style, lod);
        else if (kind == FenceKind.StoneWall) b.Box(Atlas.Stone, new(-0.28f, -Buried - 0.2f, -0.28f), new(0.28f, 1.2f, 0.28f));
        else Post(b, kind == FenceKind.Wattle ? 0.11f : 0.14f, FenceHeight + 0.05f, lod);
    }

    internal static void Post(MeshBuilder b, float width, float height, int lod)
    {
        b.Beam(new(0, -Buried, 0), new(0, height, 0), Vector3.UnitX, width, width, false);
        if (lod == 0) b.Picture(Atlas.PlainWood, new(-width / 2, height, width / 2), Vector3.UnitX * width, -Vector3.UnitZ * width);
    }

    /// <summary>Two posts and a leaf standing open, turned into the yard (-Z).</summary>
    public static void Gate(MeshBuilder b, FenceKind kind, BuildingStyle style, int lod)
    {
        if (kind > FenceKind.StoneWall) { FenceMesher.Gate(b, kind, style, lod); return; }
        foreach (int s in (int[])[1, -1])
            using (b.Push(Place(s * GateWidth / 2, 0, 0)))
                if (kind == FenceKind.StoneWall) b.Box(Atlas.Stone, new(-0.3f, -Buried - 0.2f, -0.3f), new(0.3f, 1.7f, 0.3f)); else Post(b, 0.18f, 1.5f, lod);
        if (kind == FenceKind.StoneWall) return;
        using (b.Push(Matrix4x4.CreateScale(0.7f, 1, 1) * Place(-GateWidth / 2 - 0.02f, 0, -0.78f, MathF.PI / 2 - 0.12f)))
            FencePanel(b, kind == FenceKind.Wattle ? FenceKind.Picket : kind, style, Math.Max(lod, 1));
    }

    // ---------------------------------------------------------------- yard and green

    public static void Well(MeshBuilder b, BuildingStyle style, int lod)
    {
        int sides = lod == 0 ? 10 : lod == 1 ? 7 : 5;
        b.Lathe([new(0.95f, -0.6f), new(0.95f, 0.85f)], sides, Atlas.Stone);
        using (b.Shade(1.12f)) b.Lathe([new(0.95f, 0.85f), new(0.68f, 0.86f)], sides, Atlas.Stone);
        if (lod < 2)
        {
            using (b.Shade(0.4f)) Inside(b, 0.68f, 0.1f, 0.86f, sides);
            b.Lathe([new(0.68f, 0.3f), new(0, 0.301f)], sides, Atlas.Wood);
        }
        foreach (int s in (int[])[1, -1]) b.Beam(new(s * 1.05f, -Buried, 0), new(s * 1.05f, 2.25f, 0), Vector3.UnitX, 0.15f, 0.15f, false);
        if (lod < 2)
        {
            b.Beam(new(-1.2f, 1.5f, 0), new(1.2f, 1.5f, 0), Vector3.UnitY, 0.2f, 0.2f, lod == 0);
            using (b.Push(Place(0.15f, 1.02f, 0))) b.Lathe([new(0.13f, 0), new(0.18f, 0.28f)], lod == 0 ? 7 : 4, Atlas.Wood);
        }
        new RoofShape(2.2f, 1.5f, 2.15f, 0.85f, 0.2f, 0.2f, 0.09f, 0, 0).Build(b, Atlas.Roof(style.SmallRoof), Math.Max(lod, 1), false);
    }

    private static void Inside(MeshBuilder b, float r, float y0, float y1, int sides)
    {
        for (int i = 0; i < sides; i++)
        {
            Vector3 P(int k, float y) { float a = MathF.Tau * k / sides; return new(MathF.Sin(a) * r, y, MathF.Cos(a) * r); }
            b.Quad(P(i + 1, y0), P(i, y0), P(i, y1), P(i + 1, y1), Atlas.Stone.Uv(0, 0), Atlas.Stone.Uv(0.5f, 0), Atlas.Stone.Uv(0.5f, 0.5f), Atlas.Stone.Uv(0, 0.5f));
        }
    }

    public static void Woodpile(MeshBuilder b, int lod)
    {
        // Logs lie along Z, so their ends make the picture; only the front ends are modelled.
        const float r = 0.13f, depth = 0.8f;
        if (lod > 0)
        {
            b.Box(Atlas.PlainWood, new(-0.95f, -0.1f, -depth / 2), new(0.95f, 0.85f, depth / 2));
            return;
        }
        for (int row = 0; row < 4; row++)
            for (int i = 0; i < 7 - row % 2; i++)
            {
                float x = -0.95f + r + (i + row % 2 * 0.5f) * r * 2.08f, y = r * 0.9f + row * r * 1.75f, z = depth / 2 + 0.05f * (Noise.Hash(i, row, 4) - 0.5f);
                using var _ = b.Shade(0.8f + 0.35f * Noise.Hash(i, row, 5));
                b.Picture(Atlas.LogEnd, new(x - r, y - r, z), Vector3.UnitX * r * 2, Vector3.UnitY * r * 2);
            }
        using (b.Shade(0.55f)) b.Box(Atlas.PlainWood, new(-0.9f, -0.15f, -depth / 2), new(0.9f, 0.88f, depth / 2 - 0.05f));
        b.Beam(new(-1.02f, -Buried, 0.2f), new(-1.02f, 1.1f, 0.2f), Vector3.UnitX, 0.1f, 0.1f);
        b.Beam(new(1.02f, -Buried, 0.2f), new(1.02f, 1.1f, 0.2f), Vector3.UnitX, 0.1f, 0.1f);
    }

    public static void Barrel(MeshBuilder b, int lod)
    {
        int sides = lod == 0 ? 9 : 6;
        b.Lathe(lod == 0 ? [new(0.29f, -0.15f), new(0.37f, 0.42f), new(0.30f, 0.88f)] : [new(0.33f, -0.15f), new(0.33f, 0.88f)], sides, Atlas.Boards);
        b.Lathe([new(lod == 0 ? 0.3f : 0.33f, 0.88f), new(0, 0.881f)], sides, Atlas.Wood);
        if (lod == 0) foreach (float y in (float[])[0.16f, 0.62f]) b.Lathe([new(0.365f, y), new(0.375f, y + 0.07f)], sides, Atlas.Iron);
    }

    public static void Haystack(MeshBuilder b, Strip straw, int lod)
    {
        int sides = lod == 0 ? 11 : lod == 1 ? 7 : 5;
        Vector2[] shape = lod == 2 ? [new(1.45f, -0.3f), new(1.5f, 1.1f), new(0, 2.7f)] : [new(1.35f, -0.3f), new(1.6f, 0.7f), new(1.4f, 1.5f), new(0.8f, 2.25f), new(0, 2.7f)];
        using (b.Shade(new Vector3(1.12f, 1.06f, 0.85f))) b.Lathe(shape, sides, straw);
        if (lod < 2) b.Beam(new(0, 2.3f, 0), new(0, 3.1f, 0), Vector3.UnitX, 0.09f, 0.09f);
    }

    public static void Cart(MeshBuilder b, Strip straw, int lod)
    {
        const float bed = 0.72f;
        b.Box(Atlas.Wood, new(-0.62f, bed, -1.1f), new(0.62f, bed + 0.08f, 1.1f), Sides.All);
        foreach (int s in (int[])[1, -1])
        {
            b.Box(Atlas.Wood, new(s * 0.62f - 0.03f, bed + 0.08f, -1.1f), new(s * 0.62f + 0.03f, bed + 0.42f, 1.1f));
            b.Beam(new(s * 0.42f, bed, 0.9f), new(s * 0.36f, 0.12f, 2.5f), Vector3.UnitX, 0.08f, 0.08f, lod == 0);
            using (b.Push(Matrix4x4.CreateRotationZ(-MathF.PI / 2 * s) * Matrix4x4.CreateTranslation(s * 0.72f, 0.55f, -0.15f))) Wheel(b, 0.55f, lod);
        }
        b.Box(Atlas.Wood, new(-0.6f, bed + 0.08f, -1.12f), new(0.6f, bed + 0.36f, -1.06f));
        if (lod < 2) using (b.Push(Place(0, bed + 0.05f, -0.15f))) using (b.Push(Matrix4x4.CreateScale(0.36f, 0.24f, 0.62f))) b.Lathe([new(1.5f, 0), new(1.4f, 1.3f), new(0, 2.4f)], lod == 0 ? 8 : 5, straw);
    }

    /// <summary>A disc around Y with spokes, outer face up.</summary>
    private static void Wheel(MeshBuilder b, float r, int lod)
    {
        int sides = lod == 0 ? 12 : 8;
        b.Lathe([new(r, -0.05f), new(r, 0.05f)], sides, Atlas.Wood);
        b.Lathe([new(r, 0.05f), new(r * 0.82f, 0.05f)], sides, Atlas.Wood);
        b.Lathe([new(r * 0.82f, -0.05f), new(r, -0.05f)], sides, Atlas.Wood);
        for (int i = 0; i < (lod == 0 ? 3 : 2); i++)
        {
            float a = MathF.PI * i / (lod == 0 ? 3 : 2);
            Vector3 d = new(MathF.Sin(a) * r * 0.9f, 0, MathF.Cos(a) * r * 0.9f);
            b.Beam(-d, d, Vector3.Cross(d, Vector3.UnitY), 0.08f, 0.05f, false);
        }
        if (lod == 0) b.Box(Atlas.Iron, new(-0.08f, -0.1f, -0.08f), new(0.08f, 0.12f, 0.08f));
    }

    public static void Trough(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.9f, -0.15f, -0.3f), new(0.9f, 0.5f, 0.3f), Sides.Around);
        b.Box(Atlas.Wood, new(-0.9f, 0.4f, 0.22f), new(0.9f, 0.5f, 0.3f), Sides.Top | Sides.Back);
        b.Box(Atlas.Wood, new(-0.9f, 0.4f, -0.3f), new(0.9f, 0.5f, -0.22f), Sides.Top | Sides.Front);
        b.Picture(Atlas.Water, new(-0.85f, 0.42f, 0.25f), Vector3.UnitX * 1.7f, -Vector3.UnitZ * 0.5f);
    }

    public static void Bench(MeshBuilder b)
    {
        b.Beam(new(-0.8f, 0.45f, 0), new(0.8f, 0.45f, 0), Vector3.UnitZ, 0.36f, 0.09f);
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * 0.6f - 0.07f, -0.2f, -0.14f), new(s * 0.6f + 0.07f, 0.42f, 0.14f), Sides.Around);
    }

    /// <summary>A table under a striped cloth on four posts, open to the front.</summary>
    public static void Stall(MeshBuilder b, int color, int lod)
    {
        const float half = 1.25f, back = -0.75f, front = 0.85f, high = 2.45f, low = 2.0f;
        Vector3 cloth = (color % 3) switch { 0 => new(0.52f, 0.08f, 0.06f), 1 => new(0.08f, 0.22f, 0.36f), _ => new(0.62f, 0.38f, 0.07f) }, linen = new(0.80f, 0.76f, 0.64f);
        foreach (int s in (int[])[1, -1])
            foreach (var (z, top) in ((float, float)[])[(back, high), (front - 0.1f, low)])
                b.Beam(new(s * (half - 0.06f), -Buried, z), new(s * (half - 0.06f), top, z), Vector3.UnitX, 0.08f, 0.08f, false);
        b.Box(Atlas.Wood, new(-half + 0.08f, 0.76f, -0.35f), new(half - 0.08f, 0.84f, 0.5f), Sides.All);
        if (lod < 2) using (b.Shade(linen * 0.8f)) b.Picture(Atlas.Lime, new(-half + 0.08f, 0.22f, 0.51f), Vector3.UnitX * (half * 2 - 0.16f), Vector3.UnitY * 0.56f);
        int stripes = lod == 0 ? 6 : lod == 1 ? 3 : 1;
        for (int i = 0; i < stripes; i++)
        {
            float x0 = -half - 0.1f + (half * 2 + 0.2f) * i / stripes, x1 = -half - 0.1f + (half * 2 + 0.2f) * (i + 1) / stripes;
            using var _ = b.Shade(i % 2 == 0 ? cloth : linen);
            Vector3 a = new(x0, low, front + 0.15f), c = new(x1, low, front + 0.15f), d = new(x1, high, back - 0.1f), e = new(x0, high, back - 0.1f);
            Quad(a, c, d, e);
            using (b.Shade(0.55f)) Quad(c, a, e, d);
            if (lod < 2) { Vector3 hem = new(0, 0.2f, 0); Quad(a - hem, c - hem, c, a); Quad(c - hem, a - hem, a, c); }
        }
        if (lod == 2) return;
        // Baskets with something to sell.
        Vector3[] goods = [new(0.55f, 0.12f, 0.06f), new(0.62f, 0.42f, 0.10f), new(0.16f, 0.32f, 0.08f)];
        for (int i = 0; i < 3; i++)
        {
            using var _ = b.Push(Place((i - 1) * 0.72f, 0.84f, 0.12f, i * 0.3f));
            b.Box(Atlas.Wattle, new(-0.24f, 0, -0.2f), new(0.24f, 0.17f, 0.2f), Sides.Around);
            using (b.Shade(goods[(i + color) % 3])) b.Lathe([new(0.25f, 0.13f), new(0.17f, 0.25f), new(0, 0.29f)], lod == 0 ? 6 : 4, Atlas.Lime);
        }

        void Quad(Vector3 p, Vector3 q, Vector3 r, Vector3 s) => b.Quad(p, q, r, s, Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(1, 1), Atlas.Lime.Uv(0, 1));
    }

    /// <summary>A wayside shrine: a carved post with a small roofed box and a cross.</summary>
    public static void Shrine(MeshBuilder b, BuildingStyle style, int lod)
    {
        if (style.RuneStone) { LonghouseMesher.RuneStone(b, lod); return; }
        b.Box(Atlas.Stone, new(-0.45f, -0.4f, -0.45f), new(0.45f, 0.35f, 0.45f));
        b.Box(Atlas.Lime, new(-0.3f, 0.35f, -0.3f), new(0.3f, 1.5f, 0.3f), Sides.Around);
        b.Box(Atlas.Lime, new(-0.4f, 1.5f, -0.38f), new(0.4f, 2.3f, 0.38f), Sides.Around);
        b.Picture(Atlas.Accent, new(-0.27f, 1.62f, 0.4f), Vector3.UnitX * 0.54f, Vector3.UnitY * 0.56f);
        if (lod == 0) b.Box(Atlas.Gold, new(-0.08f, 1.66f, 0.4f), new(0.08f, 2.04f, 0.45f));
        using (b.Push(Matrix4x4.CreateRotationY(-MathF.PI / 2))) new RoofShape(0.8f, 0.86f, 2.3f, 1, 0.12f, 0.12f, 0.07f, 0, 0).Build(b, Atlas.Roof(style.SmallRoof), Math.Max(lod, 1), false);
        foreach (float z in (float[])[0.37f, -0.37f])
        {
            float s = MathF.Sign(z);
            b.Triangle(new(-0.4f * s, 2.3f, z), new(0.4f * s, 2.3f, z), new(0, 2.7f, z), Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(0.5f, 1));
        }
        if (!style.Crosses) return;
        b.Beam(new(0, 2.7f, 0), new(0, 3.35f, 0), Vector3.UnitX, 0.06f, 0.06f, lod == 0);
        b.Beam(new(-0.18f, 3.12f, 0), new(0.18f, 3.12f, 0), Vector3.UnitY, 0.06f, 0.06f, lod == 0);
    }

    public static void Grave(MeshBuilder b, BuildingStyle style, int lod)
    {
        if (style.Chapel.Walls == WallKind.Stone || !style.Crosses) { b.Box(Atlas.Stone, new(-0.28f, -0.3f, -0.08f), new(0.28f, 0.72f, 0.08f)); return; }
        b.Beam(new(0, -0.3f, 0), new(0, 1.1f, 0), Vector3.UnitX, 0.09f, 0.08f, lod == 0);
        b.Beam(new(-0.28f, 0.78f, 0), new(0.28f, 0.78f, 0), Vector3.UnitY, 0.09f, 0.08f, lod == 0);
    }

    /// <summary>Two metres of vegetables along X.</summary>
    public static void Crops(MeshBuilder b, Vector3 leaf, int lod)
    {
        b.Box(Atlas.Soil, new(-1, -0.15f, -0.2f), new(1, 0.05f, 0.2f), Sides.Front | Sides.Back | Sides.Top);
        for (int i = 0; i < 5; i++)
        {
            float x = -0.8f + i * 0.4f, r = 0.15f + 0.05f * Noise.Hash(i, 1, 9);
            using var _ = b.Shade(LeafTint(leaf, 0.9f + 0.3f * Noise.Hash(i, 2, 9), 0.1f));
            using var __ = b.Push(Place(x, -0.05f, 0));
            b.Lathe([new(r, 0), new(r * 0.9f, r * 1.3f), new(0, r * 2)], lod == 0 ? 6 : 4, Atlas.Leaf);
        }
    }

    // ---------------------------------------------------------------- stand-in trees

    /// <summary>The style's leaf colour (sRGB), varied. The leaf band in the atlas is grey, so one band serves every plant.</summary>
    internal static Vector3 LeafTint(Vector3 leaf, float brightness, float yellow) =>
        new Vector3(MathF.Pow(leaf.X, 2.2f) * (1 + yellow), MathF.Pow(leaf.Y, 2.2f), MathF.Pow(leaf.Z, 2.2f) * (1 - yellow)) * brightness * 1.5f;

    public static void Tree(MeshBuilder b, TreeKind kind, Vector3 leaf, int lod)
    {
        int sides = lod == 0 ? 8 : lod == 1 ? 6 : 4;
        if (kind >= TreeKind.Palm) { TreeMesher.Build(b, kind, leaf, lod); return; }
        switch (kind)
        {
            case TreeKind.Conifer:
                Trunk(0.2f, 1.6f, 0.65f);
                int tiers = lod == 0 ? 4 : lod == 1 ? 3 : 2;
                for (int i = 0; i < tiers; i++)
                {
                    float t = i / (float)tiers, y = 1 + t * 6.2f, r = 2.1f * (1 - t * 0.78f), h = 6.2f / tiers * 1.7f;
                    using var _ = b.Shade(LeafTint(leaf, 0.5f + 0.18f * t, -0.12f));
                    b.Lathe([new(r * 0.35f, y + 0.25f), new(r, y)], sides, Atlas.Leaf, i);
                    b.Lathe([new(r, y), new(0, y + h)], sides, Atlas.Leaf, i);
                }
                break;
            case TreeKind.Poplar:
                Trunk(0.2f, 1.6f, 0.8f);
                Blob(0, 5.1f, 0, 1.25f, 4.2f, 0.85f, 0.02f);
                break;
            case TreeKind.Birch:
                Trunk(0.13f, 4.2f, 2.6f);
                Blob(0, 4.3f, 0, 1.45f, 2.1f, 0.98f, 0.12f);
                if (lod < 2) { Blob(0.75f, 3.4f, 0.4f, 0.95f, 1.1f, 0.88f, 0.12f); Blob(-0.65f, 3.6f, -0.45f, 0.95f, 1.15f, 0.92f, 0.12f); }
                break;
            case TreeKind.Fruit:
                Trunk(0.16f, 1.8f, 0.75f);
                Blob(0, 2.5f, 0, 1.35f, 1.1f, 1, 0.04f);
                if (lod < 2) { Blob(0.8f, 2.2f, 0.4f, 0.8f, 0.65f, 0.9f, 0.04f); Blob(-0.6f, 2.35f, -0.6f, 0.85f, 0.7f, 0.94f, 0.04f); }
                break;
            default:
                Trunk(0.32f, 3, 0.8f);
                Blob(0, 4.9f, 0, 2.2f, 2.0f, 0.9f, 0);
                if (lod < 2) { Blob(1.5f, 4.1f, 0.7f, 1.4f, 1.15f, 0.78f, 0); Blob(-1.3f, 4.3f, 0.6f, 1.45f, 1.2f, 0.84f, 0); Blob(0.1f, 4.0f, -1.5f, 1.45f, 1.15f, 0.8f, 0); }
                break;
        }

        void Trunk(float r, float height, float bright)
        {
            using var _ = b.Shade(kind == TreeKind.Birch ? 1 : bright);
            if (kind == TreeKind.Birch) b.Lathe([new(r * 1.25f, -0.5f), new(r * 0.75f, height)], lod == 0 ? 6 : 4, Atlas.Lime);
            else b.Lathe([new(r * 1.25f, -0.5f), new(r * 0.75f, height)], lod == 0 ? 6 : 4, Atlas.Wood);
        }

        void Blob(float x, float y, float z, float r, float h, float bright, float yellow)
        {
            using var _ = b.Push(Matrix4x4.CreateTranslation(x, y, z));
            using var __ = b.Shade(LeafTint(leaf, bright, yellow));
            b.Foliage(r, h, lod == 0 ? 8 : lod == 1 ? 6 : 5, lod == 0 ? 5 : lod == 1 ? 4 : 3, x * 7 + y);
        }
    }

    /// <summary>A lumpy ball of leaves, softly shaded and darker underneath.</summary>
    internal static void Foliage(this MeshBuilder b, float r, float h, int sides, int rings, float salt)
    {
        ulong seed = (ulong)(long)MathF.Round(salt * 100 + 5000);
        Vector3 At(int ring, int side)
        {
            float up = MathF.PI * ring / rings, a = MathF.Tau * (side + ring % 2 * 0.5f) / sides;
            float lump = ring == 0 || ring == rings ? 1 : 0.86f + 0.3f * Noise.Hash(side % sides, ring, seed);
            return new Vector3(MathF.Sin(up) * MathF.Sin(a) * r, -MathF.Cos(up) * h, MathF.Sin(up) * MathF.Cos(a) * r) * lump;
        }
        Vector2 Uv(int ring, int side) => Atlas.Leaf.Uv(MathF.Round(MathF.Max(1, r * MathF.Tau / 6)) * 6 * (side + ring % 2 * 0.5f) / sides, ring / (float)rings);
        for (int ring = 0; ring < rings; ring++)
            for (int side = 0; side < sides; side++)
            {
                int shift = ring % 2; // alternate rings are turned half a step, which hides the grid
                Leaf((ring, side), (ring, side + 1), (ring + 1, side + shift));
                Leaf((ring, side + 1 - shift), (ring + 1, side + 1), (ring + 1, side));
            }

        void Leaf((int Ring, int Side) p, (int Ring, int Side) q, (int Ring, int Side) s)
        {
            Vector3 a = At(p.Ring, p.Side), c = At(q.Ring, q.Side), d = At(s.Ring, s.Side);
            b.Soft(a, c, d, Uv(p.Ring, p.Side), Uv(q.Ring, q.Side), Uv(s.Ring, s.Side), new Vector3(r, h, r), 0.6f);
        }
    }

    public static void Bush(MeshBuilder b, Vector3 leaf, int lod)
    {
        using (b.Push(Place(0, 0.35f, 0))) using (b.Shade(LeafTint(leaf, 0.75f, 0))) b.Foliage(0.85f, 0.7f, lod == 0 ? 7 : 5, lod == 0 ? 4 : 3, 1);
        if (lod == 0) using (b.Push(Place(0.65f, 0.2f, 0.25f))) using (b.Shade(LeafTint(leaf, 0.85f, 0.05f))) b.Foliage(0.5f, 0.5f, 5, 3, 2);
    }
}
