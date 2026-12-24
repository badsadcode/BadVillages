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
        Vector2 At(float t, float lift) => new(eave * (1 - t), Under(h, eave * (1 - t)) + lift);
        float reach = MathF.Min(1, length / strip.Height);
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
