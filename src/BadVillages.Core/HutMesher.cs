using System.Numerics;
using static BadVillages.Core.BuildingMesher;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>
/// Round huts. They have twelve flat sides that are only shaded round, so doors and windows sit in them like in any wall.
/// Their <see cref="HallPlan.Width"/> and Depth are both the distance between opposite sides.
/// </summary>
internal static class HutMesher
{
    public const int Sides = 12;
    private static readonly float Slant = MathF.Tan(MathF.PI / Sides);

    /// <summary>One side, counted from the front one towards +X.</summary>
    public static Wall Side(int i, float radius, float floor = 0)
    {
        float a = MathF.Tau * i / Sides;
        Vector3 out_ = new(MathF.Sin(a), 0, MathF.Cos(a));
        return new Wall(out_ * radius + Vector3.UnitY * floor, new Vector3(out_.Z, 0, -out_.X), out_, 2 * radius * Slant);
    }

    public static int Side(Face face) => face switch { Face.Front => 0, Face.Right => 3, Face.Back => 6, _ => 9 };

    public static void Hut(MeshBuilder b, HallPlan h, int lod)
    {
        Plinth(b, h, lod);
        for (int i = 0; i < Sides; i++)
        {
            var wall = Side(i, h.Width / 2);
            using (b.Shade(OuterTint(h, 0))) using (b.Round()) b.Panel(Atlas.For(h.Style.Walls), wall.At(-wall.Width / 2, 0), wall.Right, Vector3.UnitY, wall.Width, h.WallHeight, i * wall.Width);
        }
        foreach (var o in h.Openings) Opening(b, o, WallOf(o.Face, h.Width, h.Depth, 0), lod, h.Facade);
        Roof(b, h, lod);
    }

    public static void Plinth(MeshBuilder b, HallPlan h, int lod)
    {
        float r = h.Width / 2 + BuildingPlan.PlinthMargin;
        for (int i = 0; i < Sides; i++)
        {
            var wall = Side(i, r, -BuildingPlan.FoundationDepth);
            using (b.Round()) b.Panel(Atlas.Stone, wall.At(-wall.Width / 2, 0), wall.Right, Vector3.UnitY, wall.Width, BuildingPlan.FoundationDepth, i * wall.Width);
            if (lod < 2) Band(b, Atlas.Stone, i, new(r, 0), new(r - 0.3f, 0), 0, 0.2f);
        }
    }

    /// <summary>A cone of thatch or turf with a bound tip.</summary>
    public static void Roof(MeshBuilder b, HallPlan h, int lod)
    {
        float wall = h.Width / 2, eave = wall + h.Style.Overhang, thick = h.Style.RoofThickness, length = eave * MathF.Sqrt(1 + h.Pitch * h.Pitch);
        var strip = Atlas.Roof(h.Style.Roof);
        float[] cuts = lod == 0 ? [0, 0.4f, 0.72f, 1] : lod == 1 ? [0, 0.6f, 1] : [0, 1];
        float curl = h.Style.Flare, over = h.Style.Overhang / eave;
        // In a picture book the edge turns up a little.
        Vector2 At(float t, float lift) => new(eave * (1 - t), Under(h, eave * (1 - t)) + lift + (t < over ? curl * (1 - t / over) * (1 - t / over) : 0));
        float reach = MathF.Min(1, length / strip.Height);
        if (b.Detail is { } detail) Straw(b, h, strip, detail, At, thick, reach);
        if (curl > 0) cuts = [0, over, .. cuts.Where(c => c > over + 0.05f)];
        for (int i = 0; i < Sides; i++)
        {
            using (b.Shade(h.Facade.Roof)) using (b.Round())
                for (int k = 0; k < cuts.Length - 1; k++) Band(b, strip, i, At(cuts[k], thick), At(cuts[k + 1], thick), cuts[k] * reach, cuts[k + 1] * reach);
            if (lod == 2) continue;
            using (b.Shade(h.Facade.Roof * 0.72f)) using (b.Round()) Band(b, strip, i, At(0, 0), At(0, thick), 0, 0.07f);
            using (b.Shade(0.5f)) using (b.Round()) Band(b, Atlas.Boards, i, new(wall, h.WallHeight), At(0, 0), 0, 0.3f);
        }
        if (lod == 2) return;
        float tip = h.RidgeHeight + thick;
        using (b.Shade(h.Facade.Roof * 0.85f)) b.Lathe([new(0.5f, tip - 0.5f * h.Pitch + 0.03f), new(0.42f, tip - 0.42f * h.Pitch + 0.16f), new(0.12f, tip + 0.2f)], lod == 0 ? Sides : 6, strip);
        b.Lathe([new(0.14f, tip + 0.08f), new(0.14f, tip + 0.16f)], lod == 0 ? 8 : 5, Atlas.PlainWood);
        using (b.Shade(h.Facade.Roof)) b.Lathe([new(0.1f, tip + 0.12f), new(0.17f, tip + 0.36f), new(0, tip + 0.42f)], lod == 0 ? 8 : 5, strip);
    }

    /// <summary>Layers of straw over the smooth cone, each with a ragged edge.</summary>
    private static void Straw(MeshBuilder b, HallPlan h, Strip strip, Detailing detail, Func<float, float, Vector2> at, float thick, float reach)
    {
        int layers = detail.Storybook ? 4 : 6, around = Sides * 3;
        float lip = detail.Storybook ? 0.15f : 0.09f;
        using var _ = b.Shade(h.Facade.Roof);
        for (int k = 0; k < layers; k++)
        {
            float t0 = k / (float)layers * 0.94f, t1 = (k + 1f) / layers * 0.94f;
            // Between the corners of the cone its sides are flat.
            Vector3 On(int i, float t, float lift)
            {
                var p = at(t, lift);
                float part = i % 3 / 3f, angle = MathF.Tau * (i / 3 - 0.5f) / Sides, next = angle + MathF.Tau / Sides, r = p.X / MathF.Cos(MathF.PI / Sides);
                var flat = Vector2.Lerp(new(MathF.Sin(angle), MathF.Cos(angle)), new(MathF.Sin(next), MathF.Cos(next)), part) * r;
                return new(flat.X, p.Y, flat.Y);
            }
            (float T, float Lift) Edge(int i) { i %= around; return (t0 - (k == 0 ? 0 : 0.03f * Noise.Hash(i, k, 951) * (i % 2 + 0.4f)), thick + lip * (0.7f + 0.6f * Noise.Hash(i, k, 952))); }
            float wide = MathF.Tau * at(t0, 0).X / around, v0 = t0 * reach, v1 = t1 * reach;
            for (int i = 0; i < around; i++)
            {
                var (l, r) = (Edge(i), Edge(i + 1));
                float u0 = i * wide, u1 = u0 + wide;
                using (b.Shade(0.94f + 0.1f * Noise.Hash(i, k, 953)))
                {
                    b.Quad(On(i, l.T, l.Lift), On(i + 1, r.T, r.Lift), On(i + 1, t1, thick + 0.012f), On(i, t1, thick + 0.012f), strip.Uv(u0, v0), strip.Uv(u1, v0), strip.Uv(u1, v1), strip.Uv(u0, v1));
                    using (b.Shade(0.62f)) b.Quad(On(i, l.T, thick - 0.01f), On(i + 1, r.T, thick - 0.01f), On(i + 1, r.T, r.Lift), On(i, l.T, l.Lift), strip.Uv(u0, v0), strip.Uv(u1, v0), strip.Uv(u1, v0 + 0.02f), strip.Uv(u0, v0 + 0.02f));
                }
                if (k > 0) continue;
                // Straw hangs over the edge, and is seen from both sides.
                Vector3 a = On(i, 0, thick * 0.3f), c = On(i + 1, 0, thick * 0.3f), tip = Vector3.Lerp(a, c, 0.3f + 0.4f * Noise.Hash(i, 0, 954)) - Vector3.UnitY * (thick * 0.3f + 0.06f + 0.08f * Noise.Hash(i, 0, 955));
                using (b.Shade(0.8f)) b.Triangle(tip, c, a, strip.Uv(u0, 0), strip.Uv(u1, 0.06f), strip.Uv(u0, 0.06f));
            }
        }
    }

    /// <summary>Height of the roof's underside at a distance from the middle.</summary>
    public static float Under(HallPlan h, float radius) => h.WallHeight + (h.Width / 2 - radius) * h.Pitch;

    /// <summary>One side's part of a ring between two (radius, height) pairs, seen from the right of the way from one to the other: outside going up, from above going in.</summary>
    public static void Band(MeshBuilder b, Strip s, int side, Vector2 from, Vector2 to, float v0, float v1)
    {
        // The texture narrows with the ring, so it runs on from side to side.
        Wall low = Side(side, from.X, from.Y), high = Side(side, to.X, to.Y);
        float width = MathF.Max(low.Width, high.Width), u0 = side * width, u1 = u0 + width;
        b.Quad(low.At(-low.Width / 2, 0), low.At(low.Width / 2, 0), high.At(high.Width / 2, 0), high.At(-high.Width / 2, 0), s.Uv(u0, v0), s.Uv(u1, v0), s.Uv(u1, v1), s.Uv(u0, v1));
    }
}
