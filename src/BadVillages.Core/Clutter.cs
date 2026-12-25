using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>Things only some styles have: gates over the street, and what a style lists as its <see cref="BuildingStyle.Clutter"/>.</summary>
internal static class Clutter
{
    /// <summary>Where a thing of that name belongs.</summary>
    /// <param name="Half">Free space it needs.</param>
    /// <param name="Chance">Per yard, times the recipe's props.</param>
    public sealed record Spot(Vector2 Half, float Chance, PlotKind[] Plots, float Reach);

    private static readonly PlotKind[] Homes = [PlotKind.Home, PlotKind.Farm], Busy = [PlotKind.Tavern, PlotKind.Smithy];

    public static readonly IReadOnlyDictionary<string, Spot> All = new Dictionary<string, Spot>
    {
        ["StoneLantern"] = new(new(0.45f, 0.45f), 0.6f, [PlotKind.Home, PlotKind.Farm, PlotKind.Chapel, PlotKind.Tavern], 6),
        ["HitchingRail"] = new(new(1.3f, 0.3f), 1.2f, [.. Busy, PlotKind.Farm], 6),
        ["WaterTower"] = new(new(1.5f, 1.5f), 0.35f, [PlotKind.Farm, PlotKind.Smithy], 13),
        ["WagonWheel"] = new(new(0.6f, 0.3f), 0.5f, [.. Homes, .. Busy], 7),
        ["Granary"] = new(new(1.35f, 1.35f), 0.75f, Homes, 12),
        ["ClayJars"] = new(new(0.6f, 0.5f), 0.9f, [.. Homes, .. Busy], 5),
        ["Mortar"] = new(new(0.35f, 0.35f), 0.7f, Homes, 6),
        ["DryingRack"] = new(new(1.2f, 0.5f), 0.55f, Homes, 9),
        ["Beehives"] = new(new(1.1f, 0.35f), 0.4f, Homes, 11),
        ["Awning"] = new(new(1.6f, 1.3f), 0.45f, [.. Homes, .. Busy], 9),
    };

    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;
    private const float Buried = PropMesher.Buried;

    public static void Build(MeshBuilder b, string name, BuildingStyle style, int lod)
    {
        int round = lod == 0 ? 9 : lod == 1 ? 6 : 4;
        switch (name)
        {
            case "StoneLantern":
                b.Lathe([new(0.36f, -0.3f), new(0.34f, 0.14f), new(0.13f, 0.2f), new(0.11f, 0.95f), new(0.27f, 1.08f), new(0.27f, 1.16f)], 6, Atlas.Stone);
                b.Box(Atlas.Stone, new(-0.17f, 1.16f, -0.17f), new(0.17f, 1.5f, 0.17f), Sides.Around);
                if (lod < 2) for (int i = 0; i < 4; i++) using (b.Push(Matrix4x4.CreateRotationY(MathF.PI / 2 * i))) b.Picture(Atlas.Gold, new(-0.09f, 1.22f, 0.175f), X * 0.18f, Y * 0.2f);
                b.Lathe([new(0.12f, 1.47f), new(0.42f, 1.48f), new(0.36f, 1.56f), new(0.08f, 1.74f), new(0.1f, 1.82f), new(0, 1.95f)], 6, Atlas.Stone);
                break;

            case "HitchingRail":
                foreach (int s in (int[])[1, -1]) b.Beam(new(s * 1.05f, -Buried, 0), new(s * 1.05f, 1.05f, 0), X, 0.14f, 0.14f);
                b.Beam(new(-1.25f, 0.92f, 0), new(1.25f, 0.92f, 0), Y, 0.11f, 0.11f);
                break;

            case "WaterTower":
                foreach (int s in (int[])[1, -1]) foreach (int t in (int[])[1, -1]) b.Beam(new(s * 1.15f, -Buried, t * 1.15f), new(s * 0.95f, 3.1f, t * 0.95f), X, 0.18f, 0.18f, false);
                if (lod < 2)
                    for (int i = 0; i < 4; i++)
                        using (b.Push(Matrix4x4.CreateRotationY(MathF.PI / 2 * i)))
                        {
                            b.Beam(new(-1.12f, 0.35f, 1.12f), new(0.97f, 2.95f, 0.98f), Y, 0.1f, 0.07f, false);
                            b.Beam(new(1.12f, 0.35f, 1.12f), new(-0.97f, 2.95f, 0.98f), Y, 0.1f, 0.07f, false);
                        }
                b.Box(Atlas.PlainWood, new(-1.3f, 3.1f, -1.3f), new(1.3f, 3.25f, 1.3f), Sides.All);
                b.Lathe([new(1.18f, 3.25f), new(1.12f, 5.05f)], round + 3, Atlas.Boards);
                if (lod == 0) foreach (float y in (float[])[3.55f, 4.15f, 4.75f]) b.Lathe([new(1.21f, y), new(1.2f, y + 0.08f)], round + 3, Atlas.Iron);
                b.Lathe([new(1.32f, 5), new(0, 5.75f)], round + 3, Atlas.Roof(1));
                break;

            case "WagonWheel":
                // Leans against nothing in particular; a peg holds it.
                using (b.Push(Matrix4x4.CreateRotationX(-0.22f) * Matrix4x4.CreateTranslation(0, 0.52f, 0)))
                {
                    int n = lod == 0 ? 12 : 8;
                    Vector3 At(int k, float r) { float a = MathF.Tau * k / n; return new(MathF.Sin(a) * r, MathF.Cos(a) * r, 0); }
                    for (int i = 0; i < n; i++) b.Beam(At(i, 0.5f), At(i + 1, 0.5f), Z, 0.08f, 0.07f, false);
                    if (lod < 2) for (int i = 0; i < n; i += 2) b.Beam(At(i, 0.06f), At(i, 0.48f), Z, 0.045f, 0.045f, false);
                    b.Box(Atlas.PlainWood, new(-0.09f, -0.09f, -0.1f), new(0.09f, 0.09f, 0.1f), Sides.All);
                }
                break;

            case "Granary":
                foreach (int s in (int[])[1, -1]) foreach (int t in (int[])[1, -1]) b.Beam(new(s * 0.62f, -Buried, t * 0.62f), new(s * 0.62f, 0.75f, t * 0.62f), X, 0.17f, 0.17f, false);
                b.Lathe([new(0, 0.72f), new(0.85f, 0.74f), new(1.02f, 1.1f), new(1.02f, 2.1f), new(0.92f, 2.45f)], round, Atlas.Wall);
                b.Lathe([new(0.9f, 2.32f), new(1.38f, 2.22f)], round, Atlas.Roof(0));
                b.Lathe([new(1.38f, 2.22f), new(0.75f, 2.95f), new(0, 3.65f)], round, Atlas.Roof(0));
                if (lod < 2) b.Box(Atlas.PlainWood, new(-0.24f, 1.45f, 0.9f), new(0.24f, 1.95f, 1.06f));
                break;

            case "ClayJars":
                foreach (var (x, z, size) in ((float, float, float)[])[(-0.28f, 0, 1), (0.3f, 0.12f, 0.74f), (0.1f, -0.3f, 0.56f)])
                    using (b.Push(Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(x, -0.04f, z)))
                    using (b.Shade(new Vector3(0.45f, 0.18f, 0.08f) * (0.7f + 0.3f * size)))
                    using (b.Round())
                    {
                        b.Lathe([new(0.17f, 0), new(0.31f, 0.32f), new(0.27f, 0.6f), new(0.14f, 0.74f), new(0.19f, 0.84f)], round, Atlas.Lime);
                        if (lod < 2) b.Lathe([new(0.19f, 0.84f), new(0, 0.7f)], round, Atlas.Dark);
                    }
                break;

            case "Mortar":
                b.Lathe([new(0.2f, -0.05f), new(0.14f, 0.2f), new(0.27f, 0.62f), new(0.22f, 0.64f)], round, Atlas.PlainWood);
                b.Lathe([new(0.22f, 0.62f), new(0, 0.5f)], round, Atlas.Dark);
                b.Beam(new(0.02f, 0.5f, 0), new(0.24f, 1.5f, 0.08f), X, 0.08f, 0.08f);
                break;

            case "DryingRack":
                foreach (int s in (int[])[1, -1])
                    foreach (int t in (int[])[1, -1]) b.Beam(new(s * 1.05f, -Buried, t * 0.42f), new(s * 1.05f, 1.55f, 0), X, 0.07f, 0.07f, false);
                b.Beam(new(-1.2f, 1.5f, 0), new(1.2f, 1.5f, 0), Y, 0.07f, 0.07f);
                // Sheaves, hung over the pole.
                int bundles = lod == 0 ? 8 : lod == 1 ? 5 : 1;
                for (int i = 0; i < bundles; i++)
                {
                    float wide = 1.9f / bundles, x = -0.95f + wide * (i + 0.5f), low = 0.55f + 0.12f * Noise.Hash(i, 1, 91);
                    using var _ = b.Shade(0.8f + 0.2f * Noise.Hash(i, 2, 91));
                    b.Box(Atlas.Hay, new(x - wide * 0.42f, low, -0.17f), new(x + wide * 0.42f, 1.58f, 0.17f), Sides.All);
                }
                break;

            case "Beehives":
                b.Beam(new(-1, 0.42f, 0), new(1, 0.42f, 0), Z, 0.42f, 0.08f);
                foreach (int s in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * 0.75f - 0.06f, -0.25f, -0.17f), new(s * 0.75f + 0.06f, 0.38f, 0.17f), Sides.Around);
                for (int i = 0; i < 3; i++)
                    using (b.Push(Matrix4x4.CreateTranslation((i - 1) * 0.62f, 0.46f, 0)))
                    {
                        using (b.Shade(0.9f)) b.Lathe([new(0.23f, 0), new(0.25f, 0.14f), new(0.2f, 0.32f), new(0.1f, 0.44f), new(0, 0.48f)], round, Atlas.Hay);
                        if (lod == 0) b.Box(Atlas.Dark, new(-0.04f, 0.03f, 0.2f), new(0.04f, 0.09f, 0.25f), Sides.Front);
                    }
                break;

            case "Awning":
                foreach (int s in (int[])[1, -1]) foreach (int t in (int[])[1, -1]) b.Beam(new(s * 1.45f, -Buried, t * 1.1f), new(s * 1.45f, t > 0 ? 2.05f : 2.35f, t * 1.1f), X, 0.08f, 0.08f, false);
                int stripes = lod == 0 ? 6 : lod == 1 ? 3 : 1;
                var paints = new[] { new Vector3(0.50f, 0.12f, 0.06f), new Vector3(0.78f, 0.70f, 0.52f) };
                for (int i = 0; i < stripes; i++)
                {
                    // The cloth hangs a little in the middle.
                    float x0 = -1.55f + 3.1f * i / stripes, x1 = -1.55f + 3.1f * (i + 1) / stripes;
                    float Hang(float x) => -0.2f * (1 - x * x / 2.4f);
                    using var _ = b.Shade(paints[i % 2]);
                    Vector3 a = new(x0, 2.05f + Hang(x0), 1.25f), c = new(x1, 2.05f + Hang(x1), 1.25f), d = new(x1, 2.35f + Hang(x1), -1.25f), e = new(x0, 2.35f + Hang(x0), -1.25f);
                    b.Quad(a, c, d, e, Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(1, 1), Atlas.Lime.Uv(0, 1));
                    using (b.Shade(0.6f)) b.Quad(c, a, e, d, Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(0, 1), Atlas.Lime.Uv(1, 1));
                }
                if (lod < 2) using (b.Shade(new Vector3(0.42f, 0.09f, 0.07f))) b.Box(Atlas.Lime, new(-1.1f, -0.1f, -0.75f), new(1.1f, 0.05f, 0.75f), Sides.NoBottom);
                break;

            default: throw new ArgumentException($"No style can have a '{name}'.", nameof(name));
        }
    }

    // ---------------------------------------------------------------- gates over the street

    /// <summary>Half the space a gate's foot takes, and how far its middle is from the edge of the street.</summary>
    public const float Foot = 0.4f, Beside = 1.6f;
    private const float Deep = 1.1f;

    /// <summary>Across X, over a street that runs along Z at y = 0.</summary>
    public static void Gate(MeshBuilder b, BuildingStyle style, float street, int lod)
    {
        float x = street / 2 + Beside;
        int round = lod == 0 ? 10 : lod == 1 ? 6 : 4;
        switch (style.StreetGate)
        {
            case StreetGateKind.Torii:
            {
                var red = new Vector3(0.62f, 0.10f, 0.04f);
                float high = 4.4f + street * 0.12f, reach = x + 0.95f;
                foreach (int s in (int[])[1, -1])
                {
                    using (b.Push(Matrix4x4.CreateTranslation(s * x, 0, 0)))
                    {
                        b.Lathe([new(0.38f, -Deep), new(0.36f, 0.3f), new(0.25f, 0.32f)], round, Atlas.Stone);
                        using (b.Shade(red)) b.Lathe([new(0.23f, 0.3f), new(0.19f, high - 0.2f)], round, Atlas.Lime);
                    }
                }
                using (b.Shade(red))
                {
                    b.Box(Atlas.Lime, new(-x - 0.5f, high - 1.25f, -0.1f), new(x + 0.5f, high - 0.95f, 0.1f), Sides.All);
                    Sweep(high - 0.22f, 0.24f, 0.17f, reach - 0.1f);
                    if (lod < 2) b.Box(Atlas.Lime, new(-0.16f, high - 0.95f, -0.08f), new(0.16f, high - 0.1f, 0.08f), Sides.Around);
                }
                using (b.Shade(new Vector3(0.07f, 0.06f, 0.06f))) Sweep(high + 0.02f, 0.2f, 0.27f, reach);
                break;

                // The upper beams rise towards their ends.
                void Sweep(float y, float thick, float deep, float half)
                {
                    int n = lod == 0 ? 8 : 4;
                    float Up(float at) => y + 0.38f * MathF.Pow(MathF.Abs(at) / half, 2.6f);
                    for (int i = 0; i < n; i++)
                    {
                        float x0 = -half + 2 * half * i / n, x1 = -half + 2 * half * (i + 1) / n;
                        Slab(new(x0, Up(x0), 0), new(x1, Up(x1), 0), thick, deep, i == 0, i == n - 1);
                    }
                }
            }

            case StreetGateKind.Temple:
            {
                const float high = 3.7f;
                foreach (int s in (int[])[1, -1])
                {
                    using var _ = b.Push(Matrix4x4.CreateTranslation(s * x, 0, 0));
                    b.Box(Atlas.Stone, new(-0.42f, -Deep, -0.42f), new(0.42f, 0.4f, 0.42f));
                    b.Box(Atlas.Wall, new(-0.34f, 0.4f, -0.34f), new(0.34f, high, 0.34f), Sides.Around);
                    using (b.Push(Matrix4x4.CreateTranslation(0, high, 0))) { LandmarkMesher.Tier(b, Atlas.Roof(0), 0.05f, 0.85f, -0.05f, 0.62f, 0.25f, lod); if (lod < 2) b.Lathe([new(0.08f, 0.55f), new(0.15f, 0.75f), new(0, 1.05f)], 6, Atlas.Gold); }
                    if (lod < 2) b.Picture(Atlas.Accent, new(-0.2f, 1.1f, 0.35f), X * 0.4f, Y * 1.9f);
                }
                b.Box(Atlas.Boards, new(-x, high - 0.75f, -0.14f), new(x, high - 0.1f, 0.14f), Sides.All);
                if (lod < 2) foreach (int s in (int[])[1, -1]) b.Picture(Atlas.Accent, new(-s * 0.9f, high - 0.66f, s * 0.15f), X * s * 1.8f, Y * 0.46f);
                // A long little roof over the way.
                using (b.Push(Matrix4x4.CreateTranslation(0, high + 0.1f, 0)))
                    new RoofShape(street * 0.8f, 0.6f, 0, 0.75f, 0.42f, 0.3f, 0.1f, 0, 0) { Flare = 0.2f }.Build(b, Atlas.Roof(0), Math.Max(lod, 1), false);
                foreach (int s in (int[])[1, -1]) b.Beam(new(s * street * 0.33f, high - 0.15f, 0), new(s * street * 0.33f, high + 0.25f, 0), X, 0.16f, 0.16f, false);
                break;
            }

            case StreetGateKind.Ranch:
            {
                const float high = 4.5f;
                foreach (int s in (int[])[1, -1])
                {
                    b.Beam(new(s * x, -Deep, 0), new(s * x, high + 0.35f, 0), X, 0.3f, 0.3f);
                    if (lod < 2) b.Beam(new(s * x, high - 0.95f, 0), new(s * (x - 0.9f), high - 0.1f, 0), Z, 0.14f, 0.14f, false);
                }
                b.Beam(new(-x - 0.55f, high, 0), new(x + 0.55f, high, 0), Y, 0.27f, 0.27f);
                if (lod == 2) break;
                b.Box(Atlas.Boards, new(-1.35f, high - 1.02f, -0.05f), new(1.35f, high - 0.36f, 0.05f), Sides.All);
                foreach (int s in (int[])[1, -1]) b.Beam(new(s * 1.1f, high - 0.4f, 0), new(s * 1.1f, high - 0.1f, 0), X, 0.05f, 0.05f, false);
                // A cow's skull.
                foreach (int s in (int[])[1, -1])
                {
                    using var _ = b.Push(Matrix4x4.CreateRotationY(s > 0 ? 0 : MathF.PI) * Matrix4x4.CreateTranslation(0, high - 0.02f, s * 0.16f));
                    b.Box(Atlas.Lime, new(-0.13f, -0.05f, 0), new(0.13f, 0.2f, 0.12f), Sides.All);
                    b.Box(Atlas.Lime, new(-0.075f, -0.32f, 0), new(0.075f, -0.05f, 0.1f), Sides.All);
                    foreach (int t in (int[])[1, -1])
                    {
                        b.Box(Atlas.Dark, new(t * 0.075f - 0.03f, 0.02f, 0.12f), new(t * 0.075f + 0.03f, 0.09f, 0.125f), Sides.Front);
                        b.Box(Atlas.Lime, new(t > 0 ? 0.13f : -0.42f, 0.12f, 0.03f), new(t > 0 ? 0.42f : -0.13f, 0.18f, 0.09f), Sides.All);
                        b.Box(Atlas.Lime, new(t > 0 ? 0.37f : -0.42f, 0.18f, 0.03f), new(t > 0 ? 0.42f : -0.37f, 0.36f, 0.09f), Sides.All);
                    }
                }
                break;
            }

            case StreetGateKind.Arch:
            {
                // Two piers and a pointed arch between them, in clay.
                const float spring = 2.6f, half = 0.42f;
                float span = x - Foot, rise = span * 0.85f, top = spring + rise + 0.6f;
                int n = lod == 0 ? 7 : lod == 1 ? 5 : 3;
                foreach (int s in (int[])[1, -1])
                {
                    b.Box(Atlas.Stone, new(s * x - 0.45f, -Deep, -half - 0.05f), new(s * x + 0.45f, 0.35f, half + 0.05f));
                    b.Box(Atlas.Wall, new(s * x - Foot, 0.35f, -half), new(s * x + Foot, top, half));
                    using (b.Push(Matrix4x4.CreateTranslation(s * x, top, 0))) b.Lathe([new(0.5f, 0), new(0.36f, 0.35f), new(0, 0.8f)], 4, Atlas.Wall, MathF.PI / 4);
                    Vector2 At(int k) { float t = k / (float)n; return new(span * (1 - t), spring + rise * MathF.Sin(MathF.PI / 2 * MathF.Pow(t, 0.85f)) * (0.85f + 0.15f * t)); }
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 p = At(i), q = At(i + 1);
                        foreach (int f in (int[])[1, -1])
                        {
                            Vector3 a = new(s * p.X, p.Y, f * half), c = new(s * q.X, q.Y, f * half), d = c with { Y = top }, e = a with { Y = top };
                            var w = Atlas.Wall;
                            Vector2 Uv(Vector3 v) => w.Uv(v.X, Math.Clamp(0.4f + (v.Y - spring) / 5, 0, 1));
                            if (s * f < 0) b.Quad(a, c, d, e, Uv(a), Uv(c), Uv(d), Uv(e)); else b.Quad(c, a, e, d, Uv(c), Uv(a), Uv(e), Uv(d));
                        }
                        Vector3 g = new(s * p.X, p.Y, half), h = new(s * q.X, q.Y, half), back = Z * half * 2;
                        using (b.Shade(0.7f)) if (s > 0) b.Quad(g, g - back, h - back, h, Atlas.Wall.Uv(0, 0.5f), Atlas.Wall.Uv(0.8f, 0.5f), Atlas.Wall.Uv(0.8f, 0.8f), Atlas.Wall.Uv(0, 0.8f));
                            else b.Quad(g - back, g, h, h - back, Atlas.Wall.Uv(0.8f, 0.5f), Atlas.Wall.Uv(0, 0.5f), Atlas.Wall.Uv(0, 0.8f), Atlas.Wall.Uv(0.8f, 0.8f));
                    }
                }
                b.Box(Atlas.Wall, new(-span, top, -half), new(span, top + 0.3f, half), Sides.All);
                if (lod == 0) for (float at = -span + 0.4f; at < span; at += 0.8f) b.Box(Atlas.Wall, new(at - 0.2f, top + 0.3f, -half), new(at + 0.2f, top + 0.62f, half));
                break;
            }
        }

        void Slab(Vector3 from, Vector3 to, float thick, float deep, bool first, bool last)
        {
            Vector3 up = Y * thick, z = Z * deep;
            void Face(Vector3 p, Vector3 q, Vector3 r, Vector3 s) => b.Quad(p, q, r, s, Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(1, 1), Atlas.Lime.Uv(0, 1));
            Face(from + z, to + z, to + z + up, from + z + up); Face(to - z, from - z, from - z + up, to - z + up);
            Face(from + z + up, to + z + up, to - z + up, from - z + up); Face(from - z, to - z, to + z, from + z);
            if (first) Face(from - z, from + z, from + z + up, from - z + up);
            if (last) Face(to + z, to - z, to - z + up, to + z + up);
        }
    }
}
