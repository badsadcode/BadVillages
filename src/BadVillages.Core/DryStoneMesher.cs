using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>
/// Walls stacked without mortar, as between the fields of Scotland and northern England: wide at the foot, narrow at the top,
/// here and there a long stone that goes right through, and a row of stones on edge that holds it all down.
/// </summary>
internal static class DryStoneMesher
{
    private const float Half = PropMesher.PanelLength / 2, Low = -PropMesher.Buried - 0.2f, Top = 0.9f;
    /// <summary>The stones in the atlas are those of houses. Here they are this many times as low and as narrow, so that they look flat.</summary>
    private const float Flat = 2.2f, Small = 1.25f;
    /// <summary>Where the texture starts again from below: at a course, where nobody sees it.</summary>
    private static readonly float[] Courses = [Low, 0.02f, 0.46f, Top];

    /// <summary>How far a side of the wall is from its middle.</summary>
    private static float Side(float y) => 0.32f - 0.11f * MathF.Max(y, 0) / Top;

    private static Vector2 Uv(float along, float y, int row)
    {
        float rise = Courses[row + 1] - Courses[row], up = (y - Courses[row]) / rise;
        return Atlas.Stone.Uv(along * Small + row * 2.17f, 0.02f + up * 0.96f * MathF.Min(1, rise * Flat / Atlas.Stone.Height));
    }

    public static void Panel(MeshBuilder b, int lod)
    {
        int columns = lod == 0 ? 4 : 1;
        foreach (int s in (int[])[1, -1])
        {
            for (int row = 0; row < 3; row++)
            {
                // What is in the ground needs no bumps.
                int parts = row == 0 ? 1 : columns;
                for (int i = 0; i < parts; i++)
                {
                    using var _ = b.Shade(row == 0 || lod > 0 ? 0.95f : 0.88f + 0.16f * Noise.Hash(i + row * 7, s + 1, 31));
                    float left = s > 0 ? i : parts - i, right = s > 0 ? i + 1 : parts - i - 1;
                    Vector3 lo = Face(left, row), ro = Face(right, row), lu = Face(left, row + 1), ru = Face(right, row + 1);
                    b.Triangle(lo, ro, ru, U(lo), U(ro), U(ru));
                    b.Triangle(lo, ru, lu, U(lo), U(ru), U(lu));
                }

                // The ends stay as they are, so that the next panel fits.
                Vector3 Face(float along, int at) => new(-Half + 2 * Half * along / parts, Courses[at], s * (Side(Courses[at]) + (at > 1 && along > 0 && along < parts ? 0.06f * (Noise.Hash((int)along, at * 3 + s, 37) - 0.4f) : 0)));
                Vector2 U(Vector3 p) => Uv(s * p.X, p.Y, row);
            }
            if (lod == 0)
                for (int i = 0; i < 2; i++)
                {
                    float x = -0.62f + i * 0.95f + 0.35f * Noise.Hash(i, s + 3, 31), y = 0.3f + 0.24f * ((i + (s > 0 ? 0 : 1)) % 2) + 0.06f * Noise.Hash(i, s + 5, 31), z = Side(y);
                    using var _ = b.Push(Place(0, 0, 0, s > 0 ? 0 : MathF.PI));
                    Stone(b, new(x - 0.15f, y - 0.04f, z - 0.05f), new(x + 0.15f, y + 0.04f, z + 0.075f), 50 + i + s * 3, 0.1f, 0, Sides.Front | Sides.Left | Sides.Right | Sides.Top);
                }
        }
        if (lod == 2)
        {
            b.Box(Atlas.Stone, new(-Half, Top, -Side(Top)), new(Half, Top + 0.2f, Side(Top)), Sides.Front | Sides.Back | Sides.Top);
            return;
        }
        // Dark between the stones on top.
        using (b.Shade(0.5f)) b.Box(Atlas.Stone, new(-Half, Top, -Side(Top) - 0.03f), new(Half, Top + 0.02f, Side(Top) + 0.03f), Sides.Top);
        int count = lod == 0 ? 12 : 8;
        // Thick and thin ones, but together exactly as long as the panel.
        float[] thick = [.. Enumerable.Range(0, count).Select(i => 0.6f + 0.8f * Noise.Hash(i, 1, 41))];
        float unit = 2 * Half / thick.Sum(), x0 = -Half;
        for (int i = 0; i < count; i++)
        {
            float wide = thick[i] * unit;
            Cope(b, x0 + wide / 2, wide * (lod == 0 ? 0.92f : 1), i, lod == 0 ? Sides.NoBottom : Sides.Front | Sides.Back | Sides.Top);
            x0 += wide;
        }
    }

    /// <summary>A stone on edge across the top of the wall, leaning on the one before it.</summary>
    private static void Cope(MeshBuilder b, float x, float wide, int number, Sides sides)
    {
        float R(int k) => Noise.Hash(number, k, 43);
        float height = 0.17f + 0.12f * R(1), deep = Side(Top) + 0.02f + 0.05f * R(3), off = 0.03f * (R(5) - 0.5f);
        Stone(b, new(x - wide / 2, Top - 0.02f, off - deep), new(x + wide / 2, Top + height, off + deep), number, 0.14f + 0.22f * R(4), 0.03f + 0.02f * R(2), sides);
    }

    /// <summary>
    /// One rough stone. Each of its faces shows the middle of a single stone from the atlas, so that no joints run across it.
    /// </summary>
    /// <param name="taper">How much shorter it is at the top.</param>
    /// <param name="lean">How far its top is moved along X.</param>
    private static void Stone(MeshBuilder b, Vector3 min, Vector3 max, int number, float taper, float lean, Sides sides)
    {
        float R(int k) => Noise.Hash(number, k, 53);
        Vector3 middle = (min + max) / 2, half = (max - min) / 2;
        // A corner of the box, a little off.
        Vector3 P(int x, int y, int z) => new(middle.X + x * half.X * (y > 0 ? 0.88f : 1) + (y > 0 ? lean : 0), middle.Y + y * half.Y - (y > 0 ? half.Y * 0.3f * R(x + z * 3 + 5) : 0), middle.Z + z * half.Z * (y > 0 ? 1 - taper : 1));
        void Face(Vector3 p, Vector3 q, Vector3 r, Vector3 t, int side)
        {
            var at = RichAtlas.Middle((int)(R(20 + side) * RichAtlas.StonesAcross), 1 + (int)(R(30 + side) * 0.999f * (RichAtlas.StonesUp - 2)));
            float w = MathF.Min(0.1f, Vector3.Distance(p, q) / 2), h = MathF.Min(0.055f, Vector3.Distance(q, r) / 2), v = Atlas.Stone.Height;
            b.Quad(p, q, r, t, Atlas.Stone.Uv(at.X - w, (at.Y - h) / v), Atlas.Stone.Uv(at.X + w, (at.Y - h) / v), Atlas.Stone.Uv(at.X + w, (at.Y + h) / v), Atlas.Stone.Uv(at.X - w, (at.Y + h) / v));
        }
        using var _ = b.Shade(0.86f + 0.3f * R(1));
        if (sides.HasFlag(Sides.Front)) Face(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), 0);
        if (sides.HasFlag(Sides.Back)) Face(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), 1);
        if (sides.HasFlag(Sides.Top)) Face(P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), 2);
        using var dark = b.Shade(0.85f);
        if (sides.HasFlag(Sides.Right)) Face(P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), 3);
        if (sides.HasFlag(Sides.Left)) Face(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), 4);
    }

    /// <summary>Hides where panels meet, as part of the wall and not as a pillar.</summary>
    public static void Post(MeshBuilder b, int lod)
    {
        const float more = 0.012f;
        using (b.Shade(0.95f))
            for (int i = 0; i < 4; i++)
                using (b.Push(Place(0, 0, 0, i * MathF.PI / 2)))
                    for (int row = 0; row < 3; row++)
                    {
                        float y0 = Courses[row], y1 = Courses[row + 1], lo = Side(y0) + more, up = Side(y1) + more, u = i * 1.4f + 0.7f;
                        b.Quad(new(-lo, y0, lo), new(lo, y0, lo), new(up, y1, up), new(-up, y1, up), Uv(u - lo, y0, row), Uv(u + lo, y0, row), Uv(u + up, y1, row), Uv(u - up, y1, row));
                    }
        if (lod < 2) foreach (int i in (int[])[0, 1]) Cope(b, -0.1f + 0.2f * i, 0.18f, 20 + i, Sides.NoBottom);
        else b.Box(Atlas.Stone, new(-Side(Top), Top, -Side(Top)), new(Side(Top), Top + 0.2f, Side(Top)));
    }

    /// <summary>One of the two piers at a gate: big stones, wide and deep ones in turn, under a slab.</summary>
    public static void Pier(MeshBuilder b, int lod)
    {
        const float height = 1.3f;
        const int courses = 5;
        // Up close only a dark core, so that nobody looks through between the stones.
        float core = lod == 0 ? 0.265f : 0.3f;
        using (b.Shade(lod == 0 ? 0.4f : 1)) b.Box(Atlas.Stone, new(-core, Low, -core), new(core, height, core), Sides.Around);
        if (lod == 0)
            for (int i = 0; i < courses; i++)
            {
                float more = i % 2 == 0 ? 0.025f : -0.015f, off = 0.025f * (Noise.Hash(i, 1, 47) - 0.5f);
                // Two stones side by side, and the next two across them.
                using var _ = b.Push(Place(off, 0, 0, i % 2 * MathF.PI / 2));
                foreach (int s in (int[])[1, -1])
                    Stone(b, new(s > 0 ? 0.01f : -0.3f - more, i == 0 ? Low : height * i / courses, -0.3f), new(s > 0 ? 0.3f + more : -0.01f, height * (i + 1) / courses + 0.03f, 0.3f), 70 + i * 2 + s, 0.03f, 0, Sides.Front | Sides.Back | (s > 0 ? Sides.Right : Sides.Left));
            }
        Stone(b, new(-0.37f, height, -0.36f), new(0.37f, height + 0.12f, 0.36f), 90, 0.05f, 0, lod == 0 ? Sides.All : Sides.NoBottom);
    }
}
