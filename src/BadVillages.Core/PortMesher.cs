using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>The quay and what belongs to it. y = 0 is the ground people walk on, and local +Z points to the water.</summary>
internal static class PortMesher
{
    /// <summary>How far masonry reaches down: below the deepest water a quay can stand in.</summary>
    private const float Deep = 5.6f;
    private static readonly Vector3 Rope = new(0.40f, 0.27f, 0.13f), Sack = new(0.50f, 0.38f, 0.20f), Wet = new(0.42f, 0.46f, 0.40f), Pale = new(1.12f, 1.10f, 1.04f);

    // ---------------------------------------------------------------- masonry

    /// <summary>Four metres of quay, its edge at z = 0. One kind has bollards and fenders, the other a ladder.</summary>
    public static void Piece(MeshBuilder b, int variant, int lod)
    {
        const float half = Quay.PieceLength / 2, depth = Quay.Width, kerb = 0.62f;
        Vector3 left = new(-half, 0, 0);
        Courses(b, new(-half, -Deep, 0), Vector3.UnitX, Quay.PieceLength, lod);
        using (b.Shade(0.8f)) b.Box(Atlas.Stone, new(-half, -Deep, -depth), new(half, 0, 0), Sides.Left | Sides.Right);
        if (lod == 2) { b.Panel(Atlas.Stone, new(-half, 0, 0), Vector3.UnitX, -Vector3.UnitZ, Quay.PieceLength, depth); return; }
        Slabs(b, new(-half, 0, -kerb), Quay.PieceLength, depth - kerb, lod, variant);
        // The coping: long pale stones that stand out a little over the water.
        int stones = lod == 0 ? 3 : 1;
        for (int i = 0; i < stones; i++)
        {
            float a = -half + Quay.PieceLength * i / stones, c = a + Quay.PieceLength / stones, gap = lod == 0 ? 0.012f : 0;
            using (b.Shade(Pale * (0.92f + 0.16f * Noise.Hash(i, variant, 91)))) b.Box(Atlas.Stone, new(a + gap, -0.34f, -kerb), new(c - gap, 0.035f, 0.07f), Sides.Front | Sides.Back | Sides.Top | Sides.Bottom);
        }
        if (variant == 0)
        {
            Bollard(b, new(0.9f, 0, -0.95f), lod);
            // Timber that takes the knocks of the ships.
            foreach (float x in (float[])[-1.45f, 0.1f]) b.Box(Atlas.Wood, new(x - 0.12f, -2.6f, 0.02f), new(x + 0.12f, -0.12f, 0.2f), Sides.Around | Sides.Top);
        }
        else
        {
            if (lod == 0) using (b.Push(Matrix4x4.CreateRotationX(MathF.PI / 2) * Place(-0.9f, -0.75f, 0.08f))) b.Lathe([new(0.15f, -0.02f), new(0.19f, 0), new(0.15f, 0.02f), new(0.11f, 0), new(0.15f, -0.02f)], 9, Atlas.Iron);
            foreach (int s in (int[])[1, -1]) b.Beam(new(1.1f + s * 0.22f, -2.4f, 0.13f), new(1.1f + s * 0.22f, 0.02f, 0.13f), Vector3.UnitX, 0.06f, 0.06f, lod == 0);
            if (lod == 0) for (float y = -2.2f; y < 0; y += 0.32f) b.Beam(new(0.88f, y, 0.13f), new(1.32f, y, 0.13f), Vector3.UnitY, 0.045f, 0.045f, false);
        }
    }

    /// <summary>A wall that is dark and green where the tide reaches it.</summary>
    private static void Courses(MeshBuilder b, Vector3 origin, Vector3 right, float width, int lod)
    {
        const float line = 1.5f; // from the top down to a little below the water
        using (b.Shade(Wet)) b.Panel(Atlas.Stone, origin, right, Vector3.UnitY, width, Deep - line);
        if (lod == 2) { b.Panel(Atlas.Stone, origin + Vector3.UnitY * (Deep - line), right, Vector3.UnitY, width, line); return; }
        using (b.Shade(new Vector3(0.62f, 0.70f, 0.56f))) b.Panel(Atlas.Stone, origin + Vector3.UnitY * (Deep - line), right, Vector3.UnitY, width, 0.55f, 0.7f);
        b.Panel(Atlas.Stone, origin + Vector3.UnitY * (Deep - line + 0.55f), right, Vector3.UnitY, width, line - 0.55f, 1.9f);
    }

    /// <summary>Flagstones behind the coping, in rows that do not line up.</summary>
    private static void Slabs(MeshBuilder b, Vector3 near, float width, float depth, int lod, int salt)
    {
        if (lod > 0) { b.Panel(Atlas.Stone, near, Vector3.UnitX, -Vector3.UnitZ, width, depth); return; }
        const int rows = 3;
        for (int r = 0; r < rows; r++)
        {
            float z0 = near.Z - depth * r / rows, z1 = near.Z - depth * (r + 1) / rows;
            float[] cuts = [0, .. Enumerable.Range(1, 3).Select(i => (i + 0.32f * (Noise.Hash(i, r, 92 + (ulong)salt) - 0.5f) + (r % 2 - 0.5f) * 0.5f) / 4f), 1];
            for (int i = 1; i < cuts.Length; i++)
            {
                float a = near.X + width * cuts[i - 1], c = near.X + width * cuts[i], u = 6 * Noise.Hash(i, r, 93), v = 0.45f * Noise.Hash(i, r, 94);
                using var _ = b.Shade(0.86f + 0.3f * Noise.Hash(i, r, 95 + (ulong)salt));
                b.Quad(new(a, 0, z0), new(c, 0, z0), new(c, 0, z1), new(a, 0, z1), Atlas.Stone.Uv(u, v), Atlas.Stone.Uv(u + c - a, v), Atlas.Stone.Uv(u + c - a, v + 0.5f), Atlas.Stone.Uv(u, v + 0.5f));
            }
        }
    }

    private static void Bollard(MeshBuilder b, Vector3 at, int lod)
    {
        using var _ = b.Push(Matrix4x4.CreateTranslation(at));
        int sides = lod == 0 ? 9 : 5;
        b.Lathe([new(0.2f, -0.1f), new(0.16f, 0.42f), new(0.23f, 0.5f), new(0.21f, 0.62f), new(0, 0.66f)], sides, Atlas.Wood);
        if (lod == 0) using (b.Shade(Rope)) b.Lathe([new(0.18f, 0.1f), new(0.25f, 0.14f), new(0.25f, 0.27f), new(0.17f, 0.31f)], 9, Atlas.Lime);
    }

    /// <summary>A round bastion, large enough to hide the seam between two straight runs.</summary>
    public static void Corner(MeshBuilder b, int lod)
    {
        const float r = Quay.CornerRadius;
        Drum(b, r, lod);
    }

    private static void Drum(MeshBuilder b, float r, int lod)
    {
        int sides = lod == 0 ? 20 : lod == 1 ? 14 : 10;
        const float line = 1.5f;
        // One band of stones at a time, because a band shows them only once.
        for (float y = -Deep; y < -line - 0.01f; y += (Deep - line) / 3) using (b.Shade(Wet)) b.Lathe([new(r, y), new(r, y + (Deep - line) / 3)], sides, Atlas.Stone);
        using (b.Shade(new Vector3(0.62f, 0.70f, 0.56f))) b.Lathe([new(r, -line), new(r, -0.95f)], sides, Atlas.Stone, 0.3f);
        b.Lathe([new(r, -0.95f), new(r, -0.34f)], sides, Atlas.Stone);
        using (b.Shade(Pale)) b.Lathe([new(r, -0.34f), new(r + 0.07f, -0.34f), new(r + 0.07f, 0.035f), new(r - 0.55f, 0.035f), new(r - 0.55f, 0)], sides, Atlas.Stone);
        float middle = (r - 0.55f) * 0.52f;
        if (lod == 0) using (b.Shade(0.93f)) b.Lathe([new(r - 0.55f, 0), new(middle, 0)], sides, Atlas.Stone, 0.2f);
        b.Lathe([new(lod == 0 ? middle : r - 0.55f, 0), new(0, 0)], sides, Atlas.Stone);
    }

    /// <summary>Four metres of mole along Z. The parapet is on the side of -X, where the waves are.</summary>
    public static void MolePiece(MeshBuilder b, int lod)
    {
        const float half = Quay.PieceLength / 2, x = Quay.MoleWidth / 2, wall = 0.5f, high = 0.95f;
        Courses(b, new(x, -Deep, half), -Vector3.UnitZ, half * 2, lod);
        Courses(b, new(-x, -Deep, -half), Vector3.UnitZ, half * 2, lod);
        using (b.Shade(0.8f)) b.Box(Atlas.Stone, new(-x, -Deep, -half), new(x, 0, half), Sides.Front | Sides.Back);
        b.Box(Atlas.Stone, new(-x, 0, -half), new(-x + wall, high, half), Sides.Around);
        using (b.Shade(Pale)) b.Box(Atlas.Stone, new(-x - 0.06f, high, -half), new(-x + wall + 0.06f, high + 0.13f, half), Sides.All);
        using (b.Push(Matrix4x4.CreateRotationY(MathF.PI / 2) * Matrix4x4.CreateTranslation(x, 0, 0))) Slabs(b, new(-half, 0, 0), half * 2, x * 2 - wall, lod, 7);
        // Boulders against the open sea.
        if (lod < 2)
            for (int i = 0; i < (lod == 0 ? 6 : 3); i++)
            {
                float z = -half + half * 2 * (i + 0.5f) / (lod == 0 ? 6 : 3), r = 0.55f + 0.35f * Noise.Hash(i, 1, 96);
                using (b.Push(Matrix4x4.CreateScale(1, 0.75f, 1) * Place(-x - 0.35f - 0.5f * Noise.Hash(i, 2, 96), -1.55f + 0.3f * Noise.Hash(i, 3, 96), z, i))) using (b.Shade(0.55f + 0.2f * Noise.Hash(i, 4, 96)))
                    b.Lathe([new(r * 0.8f, -0.6f * r), new(r, 0), new(r * 0.7f, 0.65f * r), new(0, 0.85f * r)], lod == 0 ? 6 : 5, Atlas.Stone);
            }
    }

    /// <summary>The round end of a mole, with steps up to whatever stands on it.</summary>
    public static void MoleHead(MeshBuilder b, int lod)
    {
        Drum(b, Mole.HeadRadius, lod);
        // A parapet that is open towards the land.
        int parts = lod == 0 ? 15 : lod == 1 ? 9 : 6;
        const float open = 0.75f;
        float r = Mole.HeadRadius - 0.3f, step = (MathF.Tau - 2 * open) / parts;
        for (int i = 0; i < parts; i++)
        {
            float a = MathF.PI + open + step * (i + 0.5f), length = 2 * (r + 0.25f) * MathF.Tan(step / 2);
            using var _ = b.Push(Place(0, 0, r) * Matrix4x4.CreateRotationY(a));
            b.Box(Atlas.Stone, new(-length / 2, 0, -0.25f), new(length / 2, 0.95f, 0.25f), Sides.Front | Sides.Back | (i == 0 ? Sides.Left : 0) | (i == parts - 1 ? Sides.Right : 0));
            using (b.Shade(Pale)) b.Box(Atlas.Stone, new(-length / 2, 0.95f, -0.3f), new(length / 2, 1.08f, 0.3f), lod == 2 ? Sides.Top | Sides.Front | Sides.Back : Sides.All);
        }
    }

    // ---------------------------------------------------------------- lights

    /// <summary>A round tower of stone, whitewashed with a coloured band, a fire behind glass at its top. The door is at +Z.</summary>
    public static void StoneLighthouse(MeshBuilder b, Vector3 band, Strip roof, int lod)
    {
        int sides = lod == 0 ? 16 : lod == 1 ? 10 : 7;
        const float foot = 1.95f, neck = 1.32f, high = 8.6f;
        float R(float y) => foot + (neck - foot) * y / high;
        b.Lathe([new(foot + 0.18f, -0.3f), new(foot + 0.14f, 0.75f), new(R(0.75f), 0.82f)], sides, Atlas.Stone);
        const int bands = 5;
        for (int i = 0; i < bands; i++)
        {
            float y0 = 0.8f + (high - 0.8f) * i / bands, y1 = 0.8f + (high - 0.8f) * (i + 1) / bands;
            using (b.Shade(i is 1 or 3 ? band : new Vector3(1.0f, 0.98f, 0.93f))) b.Lathe([new(R(y0), y0), new(R(y1), y1)], sides, Atlas.Lime);
        }
        // The gallery.
        b.Lathe([new(neck, high), new(neck + 0.5f, high + 0.35f), new(neck + 0.5f, high + 0.52f), new(0, high + 0.53f)], sides, Atlas.Stone);
        float floor = high + 0.52f, rail = neck + 0.42f;
        if (lod < 2)
        {
            int posts = lod == 0 ? 12 : 6;
            for (int i = 0; i < posts; i++)
            {
                float a = MathF.Tau * i / posts, c = MathF.Tau * (i + 1) / posts;
                Vector3 p = new(MathF.Sin(a) * rail, floor, MathF.Cos(a) * rail), q = new(MathF.Sin(c) * rail, floor, MathF.Cos(c) * rail);
                b.Beam(p, p + Vector3.UnitY * 0.8f, Vector3.UnitX, 0.05f, 0.05f, false);
                foreach (float y in lod == 0 ? (float[])[0.42f, 0.8f] : [0.8f]) b.Beam(p + Vector3.UnitY * y, q + Vector3.UnitY * y, Vector3.UnitY, 0.05f, 0.05f, false);
            }
        }
        const float lamp = 0.86f, glass = 1.45f;
        int panes = lod == 2 ? 6 : 8;
        using (b.Shade(new Vector3(1, 0.68f, 0.24f))) b.Lathe([new(lamp, floor + 0.3f), new(lamp, floor + 0.3f + glass)], panes, Atlas.Lime);
        b.Lathe([new(lamp + 0.08f, floor), new(lamp + 0.08f, floor + 0.32f), new(lamp, floor + 0.34f)], panes, Atlas.Stone);
        if (lod < 2)
            for (int i = 0; i < panes; i++)
            {
                float a = MathF.Tau * i / panes;
                Vector3 p = new(MathF.Sin(a) * (lamp + 0.02f), floor + 0.3f, MathF.Cos(a) * (lamp + 0.02f));
                b.Beam(p, p + Vector3.UnitY * glass, new(MathF.Cos(a), 0, -MathF.Sin(a)), 0.09f, 0.07f, false);
            }
        float eaves = floor + 0.3f + glass;
        b.Lathe([new(lamp - 0.05f, eaves - 0.02f), new(lamp + 0.34f, eaves - 0.04f)], panes, Atlas.PlainWood);
        b.Lathe([new(lamp + 0.34f, eaves - 0.04f), new(0.5f, eaves + 0.55f), new(0, eaves + 1.35f)], panes, roof);
        if (lod < 2) b.Lathe([new(0.05f, eaves + 1.2f), new(0.05f, eaves + 1.75f), new(0.13f, eaves + 1.85f), new(0, eaves + 2f)], 5, Atlas.Iron);
        // Door and windows, one above the other.
        b.Box(Atlas.Stone, new(-0.62f, -0.2f, foot - 0.25f), new(0.62f, 2.15f, foot + 0.16f), Sides.Front | Sides.Left | Sides.Right | Sides.Top);
        b.Picture(Atlas.Door, new(-0.45f, 0.04f, foot + 0.17f), new(0.9f, 0, 0), new(0, 1.9f, 0));
        if (lod < 2)
            foreach (float y in (float[])[3.4f, 6.2f])
            {
                b.Box(Atlas.Stone, new(-0.36f, y - 0.1f, R(y) - 0.3f), new(0.36f, y + 0.95f, R(y) + 0.07f), Sides.Front | Sides.Left | Sides.Right | Sides.Top | Sides.Bottom);
                b.Picture(Atlas.Window, new(-0.26f, y, R(y) + 0.08f), new(0.52f, 0, 0), new(0, 0.8f, 0));
            }
    }

    /// <summary>Four leaning legs with a boarded room, and an open fire in an iron basket under a small roof.</summary>
    public static void TimberBeacon(MeshBuilder b, Strip roof, int lod)
    {
        const float foot = 1.75f, top = 1.05f, high = 6.4f;
        float R(float y) => foot + (top - foot) * y / high;
        Vector3 Leg(int i, float y) => new((i is 0 or 3 ? 1 : -1) * R(y), y, (i < 2 ? 1 : -1) * R(y));
        b.Box(Atlas.Stone, new(-foot - 0.25f, -0.3f, -foot - 0.25f), new(foot + 0.25f, 0.4f, foot + 0.25f));
        for (int i = 0; i < 4; i++) b.Beam(Leg(i, 0.2f), Leg(i, high), Vector3.UnitX, 0.28f, 0.28f, false);
        // Boards up to the shoulders, open framework above.
        const float wall = 3.1f;
        float r0 = R(0.4f) - 0.02f, r1 = R(wall) - 0.02f;
        for (int f = 0; f < 4; f++)
            using (b.Push(Matrix4x4.CreateRotationY(f * MathF.PI / 2)))
            {
                b.Quad(new(-r0, 0.4f, r0), new(r0, 0.4f, r0), new(r1, wall, r1), new(-r1, wall, r1), Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(r0 * 2, 0), Atlas.Boards.Uv(r0 + r1, 1), Atlas.Boards.Uv(r0 - r1, 1));
                if (lod == 2) continue;
                b.Beam(new(-R(wall), wall, R(wall)), new(R(wall), wall, R(wall)), Vector3.UnitY, 0.2f, 0.16f, false);
                b.Beam(new(-R(wall), wall, R(wall)), new(R(high), high, R(high)), Vector3.UnitY, 0.13f, 0.12f, false);
                b.Beam(new(R(wall), wall, R(wall) - 0.06f), new(-R(high), high, R(high) - 0.06f), Vector3.UnitY, 0.13f, 0.12f, false);
            }
        b.Picture(Atlas.Door, new(-0.45f, 0.42f, r0 + 0.02f), new(0.9f, 0, 0), new(0, 1.9f, (r1 - r0) / (wall - 0.4f) * 1.9f));
        // The platform with its rail.
        float deck = top + 0.75f;
        b.Box(Atlas.Wood, new(-deck, high, -deck), new(deck, high + 0.16f, deck), Sides.All);
        for (int f = 0; f < 4; f++)
            using (b.Push(Matrix4x4.CreateRotationY(f * MathF.PI / 2)))
            {
                b.Beam(new(-deck + 0.08f, high + 0.95f, deck - 0.08f), new(deck - 0.08f, high + 0.95f, deck - 0.08f), Vector3.UnitY, 0.1f, 0.1f, false);
                if (lod < 2) b.Beam(new(-deck + 0.08f, high + 0.55f, deck - 0.08f), new(deck - 0.08f, high + 0.55f, deck - 0.08f), Vector3.UnitY, 0.08f, 0.08f, false);
                b.Beam(new(deck - 0.12f, high + 0.1f, deck - 0.12f), new(deck - 0.12f, high + 2.75f, deck - 0.12f), Vector3.UnitX, 0.15f, 0.15f, false);
            }
        // Fire.
        using (b.Push(Place(0, high + 0.16f, 0)))
        {
            b.Lathe([new(0.2f, 0), new(0.16f, 0.45f), new(0.62f, 0.7f), new(0.7f, 1.05f), new(0.6f, 1.06f)], lod == 0 ? 9 : 6, Atlas.Iron);
            using (b.Shade(new Vector3(1, 0.27f, 0.03f))) b.Lathe([new(0.6f, 0.95f), new(0.42f, 1.35f), new(0, 1.95f)], lod == 0 ? 7 : 5, Atlas.Lime);
            if (lod == 0) using (b.Shade(new Vector3(1, 0.62f, 0.10f))) using (b.Push(Place(0.12f, 0, 0.15f))) b.Lathe([new(0.42f, 0.98f), new(0.25f, 1.3f), new(0, 1.62f)], 6, Atlas.Lime);
        }
        var strip = roof;
        float eaves = high + 2.7f, wide = deck + 0.35f;
        for (int f = 0; f < 4; f++)
            using (b.Push(Matrix4x4.CreateRotationY(f * MathF.PI / 2)))
            {
                b.Triangle(new(-wide, eaves, wide), new(wide, eaves, wide), new(0, eaves + 1.7f, 0), strip.Uv(0, 0), strip.Uv(wide * 2, 0), strip.Uv(wide, 0.75f));
                using (b.Shade(0.5f)) b.Triangle(new(wide, eaves, wide), new(-wide, eaves, wide), new(0, eaves + 1.55f, 0), Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(wide * 2, 0), Atlas.Boards.Uv(wide, 0.9f));
            }
    }

    // ---------------------------------------------------------------- crane

    /// <summary>A treadwheel crane: people walk inside its wheels, and the load goes up. Its arm reaches out over the water at +Z.</summary>
    public static void Crane(MeshBuilder b, Strip roof, int lod)
    {
        const float post = 5.6f, wheel = 1.55f, axle = 2.05f;
        b.Box(Atlas.Stone, new(-1.95f, -0.2f, -2.1f), new(1.95f, 0.22f, 2.1f));
        // The frame.
        foreach (int s in (int[])[1, -1])
        {
            b.Beam(new(s * 0.62f, 0.2f, 0.2f), new(s * 0.62f, post, 0.2f), Vector3.UnitX, 0.26f, 0.3f, lod == 0);
            b.Beam(new(s * 0.62f, 0.2f, -1.9f), new(s * 0.62f, 4.3f, -1.5f), Vector3.UnitX, 0.2f, 0.22f, lod == 0);
            if (lod == 2) continue;
            b.Beam(new(s * 0.62f, 0.35f, 1.85f), new(s * 0.62f, 3.3f, 0.3f), Vector3.UnitX, 0.18f, 0.2f, false);
            b.Beam(new(s * 0.62f, 0.45f, -1.9f), new(s * 0.62f, 0.45f, 1.9f), Vector3.UnitX, 0.22f, 0.2f, lod == 0);
        }
        // The arm, with the wheel its rope runs over.
        Vector3 back = new(0, 4.2f, -1.7f), tip = new(0, 8.5f, 5.4f);
        foreach (int s in lod == 2 ? (int[])[0] : [1, -1]) b.Beam(back + new Vector3(s * 0.2f, 0, 0), tip + new Vector3(s * 0.16f, 0, 0), Vector3.UnitX, lod == 2 ? 0.45f : 0.17f, 0.3f, lod < 2);
        if (lod < 2)
        {
            foreach (int s in (int[])[1, -1]) b.Beam(new(s * 0.55f, 3.2f, 0.4f), new(s * 0.2f, 6.5f, 2.2f), Vector3.UnitX, 0.15f, 0.16f, false);
            using (b.Push(Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateTranslation(tip - new Vector3(0, 0.05f, 0.1f)))) Disc(b, 0.32f, 0.12f, lod == 0 ? 10 : 6);
        }
        // Rope from the axle over the tip and down to the load.
        var end = tip + new Vector3(0, 0.05f, 0.24f);
        using (b.Shade(Rope))
        {
            Cord(b, new(0, axle + 0.12f, -0.55f), new(0, 4.6f + 0.45f, -0.75f), lod);
            Cord(b, new(0, 5.05f, -0.75f), tip + new Vector3(0, 0.3f, -0.1f), lod);
            Cord(b, end, new(0, 2.15f, end.Z), lod);
        }
        using (b.Push(Matrix4x4.CreateRotationY(0.4f) * Matrix4x4.CreateTranslation(0, 1.05f, end.Z)))
        {
            Crate(b, 0.55f, 0.7f, 0.5f, lod);
            if (lod == 0) using (b.Shade(Rope)) foreach (int sx in (int[])[1, -1]) foreach (int sz in (int[])[1, -1]) Cord(b, new(sx * 0.55f, 0.7f, sz * 0.5f), new(0, 1.12f, 0), 0);
        }
        // The wheels stand on both sides of the frame.
        foreach (int s in (int[])[1, -1])
            using (b.Push(Matrix4x4.CreateRotationZ(-s * MathF.PI / 2) * Place(s * 0.8f, axle, -0.55f))) Tread(b, wheel, 0.95f, lod);
        if (lod < 2) using (b.Push(Matrix4x4.CreateRotationZ(MathF.PI / 2) * Place(0, axle, -0.55f))) b.Lathe([new(0.14f, -0.85f), new(0.14f, 0.85f)], lod == 0 ? 8 : 5, Atlas.Wood);
        // A roof keeps the people in the wheels dry.
        using (b.Push(Matrix4x4.CreateTranslation(0, 0, -0.75f)))
        {
            var strip = roof;
            const float eaves = 3.75f, ridge = 5.05f, x = 2.1f, z = 1.75f;
            foreach (int s in (int[])[1, -1])
                using (b.Push(Matrix4x4.CreateRotationY(s > 0 ? 0 : MathF.PI)))
                {
                    float slope = MathF.Sqrt(z * z + (ridge - eaves) * (ridge - eaves)) / strip.Height;
                    b.Quad(new(-x, eaves, z), new(x, eaves, z), new(x, ridge, 0), new(-x, ridge, 0), strip.Uv(0, 0), strip.Uv(x * 2, 0), strip.Uv(x * 2, slope), strip.Uv(0, slope));
                    using (b.Shade(0.5f)) b.Quad(new(x, eaves - 0.06f, z), new(-x, eaves - 0.06f, z), new(-x, ridge - 0.08f, 0), new(x, ridge - 0.08f, 0), Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(x * 2, 0), Atlas.Boards.Uv(x * 2, 0.8f), Atlas.Boards.Uv(0, 0.8f));
                    if (lod == 2) continue;
                    b.Triangle(new(x - 0.05f, eaves, z - 0.05f), new(x - 0.05f, eaves, -z + 0.05f), new(x - 0.05f, ridge - 0.05f, 0), Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(z * 2, 0), Atlas.Boards.Uv(z, 0.5f));
                    foreach (int e in (int[])[1, -1]) b.Beam(new(e * (x - 0.15f), 0.2f, z - 0.25f), new(e * (x - 0.15f), eaves + 0.08f, z - 0.25f), Vector3.UnitX, 0.15f, 0.15f, false);
                }
        }
    }

    /// <summary>A wheel to walk in, around Y, from y = 0 to its width.</summary>
    private static void Tread(MeshBuilder b, float radius, float width, int lod)
    {
        int sides = lod == 0 ? 16 : lod == 1 ? 10 : 8;
        b.Lathe([new(radius, 0), new(radius, width)], sides, Atlas.Boards);
        using (b.Shade(0.6f)) b.Lathe([new(radius - 0.08f, width), new(radius - 0.08f, 0)], sides, Atlas.Boards);
        foreach (float y in (float[])[0, width])
        {
            b.Lathe([new(radius, y), new(radius - 0.2f, y + 0.001f)], sides, Atlas.Wood);
            if (lod < 2) b.Lathe([new(radius - 0.2f, y), new(radius, y - 0.001f)], sides, Atlas.Wood);
            int spokes = lod == 0 ? 4 : 2;
            for (int i = 0; i < spokes; i++)
            {
                float a = MathF.PI * i / spokes;
                Vector3 d = new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * (radius - 0.1f);
                b.Beam(new Vector3(0, y, 0) - d, new Vector3(0, y, 0) + d, Vector3.UnitY, 0.07f, 0.13f, false);
            }
        }
    }

    private static void Disc(MeshBuilder b, float radius, float width, int sides) => b.Lathe([new(0, -width / 2), new(radius, -width / 2), new(radius, width / 2), new(0, width / 2)], sides, Atlas.Wood);
    private static void Cord(MeshBuilder b, Vector3 from, Vector3 to, int lod)
    {
        float w = lod == 0 ? 0.045f : 0.07f;
        var side = MathF.Abs(Vector3.Normalize(to - from).X) > 0.9f ? Vector3.UnitZ : Vector3.UnitX;
        var d = Vector3.Normalize(to - from);
        side = Vector3.Normalize(side - d * Vector3.Dot(side, d)) * w / 2;
        var other = Vector3.Cross(d, side);
        foreach (var (s, o) in ((Vector3, Vector3)[])[(side, other), (-side, -other), (other, -side), (-other, side)])
            b.Quad(from + o - s, from + o + s, to + o + s, to + o - s, Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(1, 1), Atlas.Lime.Uv(0, 1));
    }

    // ---------------------------------------------------------------- goods

    /// <summary>A closed crate, nailed together from boards.</summary>
    public static void Crate(MeshBuilder b, float x, float high, float z, int lod)
    {
        b.Box(Atlas.Boards, new(-x, 0, -z), new(x, high, z), Sides.All);
        if (lod > 0) return;
        const float t = 0.03f, w = 0.1f;
        foreach (int s in (int[])[1, -1])
        {
            foreach (float y in (float[])[0, high - w])
            {
                b.Box(Atlas.PlainWood, new(-x - t, y, s > 0 ? z : -z - t), new(x + t, y + w, s > 0 ? z + t : -z), Sides.All);
                b.Box(Atlas.PlainWood, new(s > 0 ? x : -x - t, y, -z), new(s > 0 ? x + t : -x, y + w, z), Sides.All);
            }
            b.Beam(new(-x + 0.05f, w, s * (z + t / 2)), new(x - 0.05f, high - w, s * (z + t / 2)), Vector3.UnitY, w, t, false);
        }
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * x * 0.7f - w / 2, high, -z), new(s * x * 0.7f + w / 2, high + t, z), Sides.NoBottom);
    }

    public static void Crates(MeshBuilder b, int lod)
    {
        foreach (var (x, y, z, w, h, d, turn) in ((float, float, float, float, float, float, float)[])[(-0.6f, 0, -0.12f, 0.5f, 0.72f, 0.45f, 0.04f), (0.56f, 0, 0.02f, 0.46f, 0.6f, 0.5f, -0.1f), (-0.45f, 0.75f, -0.1f, 0.38f, 0.5f, 0.36f, 0.35f), (0.05f, 0, 0.58f, 0.26f, 0.36f, 0.2f, 0.5f)])
            using (b.Push(Place(x, y, z, turn))) using (b.Shade(0.85f + 0.25f * Noise.Hash((int)(x * 10), 0, 97))) Crate(b, w, h, d, lod);
    }

    /// <summary>Barrels on their sides, two below and one on top, with wedges against rolling.</summary>
    public static void Barrels(MeshBuilder b, int lod)
    {
        foreach (var (x, y) in ((float, float)[])[(-0.4f, 0.37f), (0.4f, 0.37f), (0, 1.0f)])
            using (b.Push(Matrix4x4.CreateTranslation(0, -0.42f, 0) * Matrix4x4.CreateRotationX(MathF.PI / 2) * Place(x, y, 0.05f * x))) { PropMesher.Barrel(b, lod); b.Lathe([new(0, -0.15f), new(0.29f, -0.149f)], lod == 0 ? 9 : 6, Atlas.Wood); }
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * 0.86f - 0.1f, 0, -0.35f), new(s * 0.86f + 0.1f, 0.12f, 0.35f));
    }

    public static void Sacks(MeshBuilder b, int lod)
    {
        int sides = lod == 0 ? 8 : 5;
        for (int i = 0; i < 9; i++)
        {
            int layer = i < 4 ? 0 : i < 7 ? 1 : 2, at = layer == 0 ? i : layer == 1 ? i - 4 : i - 7;
            float x = layer == 0 ? -0.36f + at % 2 * 0.76f : layer == 1 ? -0.5f + at * 0.5f : -0.2f + at * 0.4f, z = layer == 0 ? at / 2 * 0.52f - 0.27f : layer == 1 ? 0.05f * (at - 1) : 0.02f;
            if (lod == 1 && i > 6) break;
            using (b.Push(Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateScale(1, 0.62f, 1) * Matrix4x4.CreateRotationY(layer == 0 ? MathF.PI / 2 : 0.15f * at) * Matrix4x4.CreateTranslation(x, 0.15f + layer * 0.26f, z)))
            using (b.Shade(Sack * (0.85f + 0.3f * Noise.Hash(i, 1, 98))))
                b.Lathe([new(0, -0.4f), new(0.18f, -0.36f), new(0.25f, -0.1f), new(0.24f, 0.18f), new(0.06f, 0.37f), new(0.09f, 0.43f), new(0, 0.42f)], sides, Atlas.Lime);
        }
    }

    /// <summary>Squared beams, stacked for loading.</summary>
    public static void Timber(MeshBuilder b, int lod)
    {
        foreach (float x in (float[])[-1.2f, 1.2f]) b.Box(Atlas.PlainWood, new(x - 0.08f, 0, -0.55f), new(x + 0.08f, 0.12f, 0.55f));
        if (lod > 0)
        {
            for (int row = 0; row < 3; row++) b.Box(Atlas.Wood, new(-1.95f, 0.12f + row * 0.245f, -(4 - row) * 0.135f), new(1.95f, 0.36f + row * 0.245f, (4 - row) * 0.135f), Sides.NoBottom);
            return;
        }
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 4 - row; i++)
            {
                float z = (i - (3 - row) / 2f) * 0.27f, shift = 0.25f * (Noise.Hash(i, row, 99) - 0.5f);
                using (b.Shade(0.85f + 0.35f * Noise.Hash(i, row, 98))) b.Beam(new(-1.95f + shift, 0.24f + row * 0.245f, z), new(1.95f + shift, 0.24f + row * 0.245f, z), Vector3.UnitZ, 0.23f, 0.23f);
            }
    }

    // ---------------------------------------------------------------- warehouses

    /// <summary>A beam with a pulley out of the gable, and a load on its way up.</summary>
    public static void Hoist(MeshBuilder b, BuildingPlan plan, int lod)
    {
        var h = plan.Hall;
        bool gable = h.FrontGable > 0;
        float z = h.RoofDepth / 2 + h.Lean, y = gable ? h.TopHeight + h.FrontGable / 2 * h.Pitch * 0.68f : h.TopHeight - 0.18f, x = gable ? 0 : plan.DoorX, reach = MathF.Max(1.15f, h.Style.Overhang + 0.75f);
        b.Beam(new(x, y, z - 0.3f), new(x, y, z + reach), Vector3.UnitX, 0.17f, 0.2f);
        if (lod == 2) return;
        if (gable) b.Beam(new(x, y - 0.55f, z), new(x, y - 0.06f, z + reach * 0.62f), Vector3.UnitX, 0.11f, 0.12f, false);
        float at = z + reach - 0.16f, low = MathF.Max(2.75f, h.WallHeight + 0.2f);
        using (b.Push(Matrix4x4.CreateRotationZ(MathF.PI / 2) * Place(x, y - 0.24f, at))) Disc(b, 0.14f, 0.09f, lod == 0 ? 8 : 5);
        if (y - low < 1.6f) low = y - 0.9f;
        using (b.Shade(Rope)) Cord(b, new(x, y - 0.36f, at), new(x, low, at), lod);
        if (y - low < 1.2f) return;
        using (b.Push(Matrix4x4.CreateScale(1.25f) * Place(x, low - 0.5f, at, 0.5f))) using (b.Shade(Sack))
            b.Lathe([new(0.02f, -0.01f), new(0.17f, 0), new(0.22f, 0.12f), new(0.2f, 0.34f), new(0.05f, 0.48f), new(0, 0.5f)], lod == 0 ? 8 : 5, Atlas.Lime);
    }
}
