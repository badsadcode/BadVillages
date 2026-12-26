using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// Pieces of a ruined abbey, for putting together ruins by hand, and the abbey that the village puts together itself.
/// Walls run along X on a grid of 4 m, are 0.8 m thick, and stand on y = 0 with their middle at the origin. Steps go up towards -Z.
/// </summary>
public static class AbbeyKit
{
    private const float Thick = 0.8f, Deep = 2.2f;

    private static readonly (string Name, Action<Stonework> Make)[] Pieces =
    [
        ("WindowWall", s => Window(s, 0, 4, 1)),
        ("Arch", s => Walled(s, -2, 2, x => 4.6f - 0.35f * MathF.Abs(x), 11, new Arch(0, 1.05f, 0, 2.2f))),
        ("ArchWide", s => Walled(s, -2, 2, x => 4.5f + 0.2f * x, 12, new Arch(0, 1.35f, 0, 2.3f, 1))),
        ("ArchBroken", s => Walled(s, -2, 2, x => x < 0.35f ? 4.7f : 2.9f - 1.2f * (x - 0.35f), 13, new Arch(0, 1.05f, 0, 2.2f))),
        ("ArchBare", s => Walled(s, -1.65f, 1.65f, x => MathF.Abs(x) < 1.42f ? 4.45f : 3.5f, 14, new Arch(0, 1.15f, 0, 2.6f))),
        ("Doorway", s => Walled(s, -1.5f, 1.5f, x => 3.9f + 0.3f * x, 15, new Arch(0.1f, 0.7f, 0, 1.75f))),
        ("Lancet", s => Walled(s, -2, 2, x => 4.8f - 0.5f * MathF.Abs(x + 0.6f), 16, new Arch(0, 0.42f, 1.3f, 2.8f, 1.9f))),
        ("WallTall", s => Walled(s, -2, 2, x => 5 + 0.3f * x, 17)),
        ("WallBroken", s => Walled(s, -2, 2, x => 3.1f - 1.15f * x, 18)),
        ("WallLow", s => Walled(s, -2, 2, x => 1.05f + 0.4f * MathF.Sin(x * 1.7f), 19)),
        ("WallStub", s => Walled(s, -0.8f, 0.8f, x => 3.7f - 0.9f * x, 20)),
        ("Pier", s => s.Pier(0.42f, 3.6f, true, 21)),
        ("PierBroken", s => s.Pier(0.42f, 2.1f, false, 22)),
        ("Column", s => s.Column(0.34f, 4, true, 23)),
        ("ColumnBroken", s => s.Column(0.34f, 1.8f, false, 24)),
        ("ColumnFallen", s => { s.Fallen(0.36f, 2.9f, 25); s.Loose(new(-1.95f, 0, 0.35f), new(0.55f, 0.4f, 0.5f), 26); }),
        ("Pedestal", s => { s.Slab(new(-0.55f, 0, -0.55f), new(0.55f, 0.3f, 0.55f), 27); s.Slab(new(-0.4f, 0.3f, -0.4f), new(0.4f, 1.25f, 0.4f), 28); s.Slab(new(-0.52f, 1.25f, -0.52f), new(0.52f, 1.45f, 0.52f), 29); }),
        ("Steps", s => s.Stairs(1.5f, 4, 0.18f, 0.36f, 30)),
        ("Paving", s => { s.Paving(-2, 2, -2, 2, 0.12f, 0.12f, 31); Edge(s, 2, 2, 32); }),
        ("PavingBroken", s => { s.Paving(-2, 2, -2, 2, 0.05f, 0.52f, 33); s.Tuft(new(0.6f, 0.02f, 0.4f), 34); s.Tuft(new(-1, 0.02f, -0.7f), 35); }),
        ("Rubble", s => { s.Rubble(0.9f, 14, 36); s.Tuft(new(0.9f, 0, 0.6f), 37); }),
        ("RubbleLarge", s => { s.Wall(-0.8f, 0.7f, 0.9f, x => 1.5f - 0.5f * MathF.Abs(x), 38); s.Rubble(1.7f, 30, 39); }),
        ("Stone", s => s.Loose(default, new(0.8f, 0.45f, 0.55f), 40, 0)),
        ("StoneLong", s => s.Loose(default, new(1.4f, 0.4f, 0.5f), 41, 0)),
    ];

    /// <summary>The names of all pieces, without the "Abbey" that their models begin with.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. Pieces.Select(p => p.Name)];

    public static void Build(MeshBuilder b, string name, Vector3 leaf, int lod) => Pieces.First(p => p.Name == name).Make(new(b, leaf, lod));

    private static void Walled(Stonework s, float x0, float x1, Func<float, float> top, ulong seed, params Arch[] arches)
    {
        s.Wall(x0, x1, Thick, top, seed, arches);
        s.Vines(x0, x1, 1, 1.5f, seed + 100);
        s.Vines(x0, x1, -1, 0.8f, seed + 200);
        for (int i = 0; i < 4; i++)
        {
            float x = x0 + (x1 - x0) * (i + Noise.Hash(i, 1, seed)) / 4;
            if (!arches.Any(a => a.Sill < 0.1f && MathF.Abs(x - a.X) < a.Half)) s.Tuft(new(x, 0, Thick / 2 + 0.1f), seed + 300 + (ulong)i);
        }
    }

    /// <summary>The great window in its gable.</summary>
    private static void Window(Stonework s, float x, float half, ulong seed)
    {
        var arch = new Arch(x, 1.6f, 1.9f, 4.4f, 1.7f);
        s.Wall(x - half, x + half, 0.95f, at => 8.6f - 0.95f * MathF.Max(0, MathF.Abs(at - x) - 0.5f) + 0.5f * Noise.Value(at * 1.1f, 3, seed), seed, arch);
        s.Vines(x - half, x + half, 1, 1.5f, seed + 1);
        s.Vines(x - half, x + half, -1, 0.7f, seed + 2);
        s.Tracery(arch, seed + 3);
    }

    /// <summary>Kerbs around paving.</summary>
    private static void Edge(Stonework s, float x, float z, ulong seed)
    {
        for (int i = 0; i < 3; i++)
        {
            float a = -x + 2 * x * i / 3, c = a + 2 * x / 3;
            s.Slab(new(a, 0, z - 0.2f), new(c, 0.17f, z + 0.1f), seed + 40 + (ulong)i); s.Slab(new(a, 0, -z - 0.1f), new(c, 0.17f, -z + 0.2f), seed + 50 + (ulong)i);
        }
    }

    // ---------------------------------------------------------------- the abbey

    /// <summary>
    /// A church without a roof: the great window at the far end, an arcade on the left, the bell tower on the right and the porch in front.
    /// The origin is the ground at its highest side.
    /// </summary>
    internal static void Abbey(MeshBuilder b, Vector3 leaf, int lod)
    {
        const float floor = 0.36f, x = 4.4f, end = -8.8f;
        var s = new Stonework(b, leaf, lod);
        IDisposable At(float px, float pz, float yaw = 0, float py = floor) => b.Push(Matrix4x4.CreateRotationY(yaw * MathF.PI / 180) * Matrix4x4.CreateTranslation(px, py, pz));

        // The ground it stands on, deep enough for a slope.
        using (b.Shade(new Vector3(0.62f, 0.6f, 0.52f))) { b.Box(Atlas.Stone, new(-5.4f, -Deep, -9.8f), new(5.4f, floor - 0.06f, 7), Shapes.Sides.Around); b.Box(Atlas.Stone, new(5.4f, -Deep, -0.6f), new(7.9f, floor - 0.06f, 5.6f), Shapes.Sides.Around); }
        using (b.Shade(0.75f)) { b.Box(Atlas.Grass, new(-5.4f, 0, -9.8f), new(5.4f, floor - 0.07f, 7), Shapes.Sides.Top); b.Box(Atlas.Grass, new(5.4f, 0, -0.6f), new(7.9f, floor - 0.07f, 5.6f), Shapes.Sides.Top); }
        // A course of large stones around its edge.
        Kerb(-5.4f, 7, 5.4f, 7, 0); Kerb(5.4f, 7, 5.4f, 5.6f, 1); Kerb(5.4f, 5.6f, 7.9f, 5.6f, 2); Kerb(7.9f, 5.6f, 7.9f, -0.6f, 3); Kerb(7.9f, -0.6f, 5.4f, -0.6f, 4); Kerb(5.4f, -0.6f, 5.4f, -9.8f, 5); Kerb(5.4f, -9.8f, -5.4f, -9.8f, 6); Kerb(-5.4f, -9.8f, -5.4f, 7, 7);
        void Kerb(float ax, float az, float cx, float cz, int side)
        {
            Vector2 a = new(ax, az), way = new Vector2(cx, cz) - a;
            float length = way.Length();
            int n = Math.Max(1, (int)MathF.Round(length / (lod == 2 ? 3 : 1.3f)));
            way /= length;
            using (At(ax, az, MathF.Atan2(-way.Y, way.X) * 180 / MathF.PI, 0))
                for (int i = 0; i < n; i++) s.Slab(new(length * i / n, -0.32f, -0.42f), new(length * (i + 1) / n, floor - 0.02f, 0.07f), (ulong)(900 + side * 20 + i));
        }
        using (At(0, 0)) s.Paving(-3.9f, 3.9f, -8.2f, 6.7f, 0.02f, 0.4f, 801);

        using (At(0, end)) Window(s, 0, x + 0.4f, 802);
        foreach (int side in (int[])[1, -1]) using (At(side * (x + 0.2f), end + 0.9f)) s.Pier(0.5f, side > 0 ? 4.4f : 5.6f, side < 0, (ulong)(806 + side));

        // The arcade is lower the further it is from the window.
        using (At(-x, -1.4f, 90))
            Walled(s, -6.6f, 6.4f, z => 5.4f - 0.24f * (6.4f - z) + 0.9f * Noise.Value(z * 0.6f, 1, 811) - 2.8f * Curve.Smooth(-2.2f, -5.4f, z), 811,
                new Arch(4.1f, 1.05f, 0, 2.1f), new Arch(0.9f, 1.05f, 0, 2.1f), new Arch(-2.3f, 1.05f, 0, 2.1f));
        // On the other side only a window is left, and low walls up to the tower.
        using (At(x, -4.3f, -90)) Walled(s, -3.7f, 3.6f, z => 1.1f + 4.1f * Curve.Smooth(1.6f, 0.4f, MathF.Abs(z + 1.6f)) + 0.5f * Noise.Value(z * 0.9f, 2, 821), 821, new Arch(-1.6f, 0.45f, 1.3f, 2.9f, 1.9f));

        Tower(s, At);

        // The porch.
        using (At(-1.2f, 6.3f)) Walled(s, -3.6f, 2.1f, z => z < -2 ? 1.5f + 0.6f * (z + 3.6f) : 4.9f - 0.45f * MathF.Abs(z) - 1.3f * MathF.Max(0, z - 1.1f), 841, new Arch(0, 1.15f, 0, 2.3f));
        using (At(-1.2f, 8.1f, 0, 0)) s.Stairs(1.7f, 2, floor / 2, 0.42f, 846);
        b.Box(Atlas.Stone, new(-3, -Deep, 6.9f), new(0.6f, 0, 8.05f), Shapes.Sides.Around);

        // Pillars of the nave.
        foreach (int side in (int[])[1, -1])
            for (int i = 0; i < 4; i++)
            {
                float z = -6 + i * 2.8f, stands = Noise.Hash(i, side, 851);
                ulong seed = (ulong)(852 + i * 2 + side);
                if (side > 0 && i == 2) continue;
                using (At(side * 2.45f, z)) s.Column(0.3f, i == 0 ? 4.2f : 0.9f + 1.9f * stands, i == 0, seed);
            }
        using (At(1.7f, 0.2f, 24)) s.Fallen(0.31f, 2.8f, 861);
        using (At(0, -6.9f)) { s.Slab(new(-1.1f, 0, -0.5f), new(1.1f, 0.95f, 0.5f), 862); s.Slab(new(-1.3f, 0.95f, -0.62f), new(1.3f, 1.15f, 0.62f), 863); }
        using (At(3.1f, -2.6f)) s.Rubble(1.1f, 16, 871);
        using (At(-2.9f, 3.9f)) s.Rubble(1.2f, 18, 872);
        using (At(2.6f, 5.6f)) s.Rubble(0.9f, 11, 873);
        for (int i = 0; i < 26; i++) s.Tuft(new((Noise.Hash(i, 1, 881) - 0.5f) * 8.4f, floor - 0.05f, -8 + 14.5f * Noise.Hash(i, 2, 881)), (ulong)(890 + i));
    }

    private static void Tower(Stonework s, Func<float, float, float, float, IDisposable> at)
    {
        const float cx = 5.7f, cz = 2.5f, half = 1.95f, t = 0.7f;
        // One corner still stands to its full height.
        float Top(float px, float pz) => 8.8f - 1.35f * MathF.Max(0, (cx + half - px) * 0.75f + (pz - cz + half) * 0.85f - 0.8f) + 0.6f * Noise.Value(px * 0.9f, pz * 0.9f, 831);
        void Side(float yaw, float wide, ulong seed, params Arch[] arches)
        {
            float a = yaw * MathF.PI / 180;
            Vector2 out_ = new(MathF.Sin(a), MathF.Cos(a)), right = new(MathF.Cos(a), -MathF.Sin(a)), middle = new Vector2(cx, cz) + out_ * (half - t / 2);
            using (at(middle.X, middle.Y, yaw, 0.36f))
            {
                s.Wall(-wide, wide, t, x => MathF.Max(1.2f, Top(middle.X + right.X * x, middle.Y + right.Y * x)), seed, arches);
                s.Vines(-wide, wide, 1, 1.5f, seed + 10);
                s.Vines(-wide, wide, -1, 0.6f, seed + 20);
            }
        }
        Side(0, half, 832, new Arch(0, 0.62f, 0, 1.7f));
        Side(180, half, 833, new Arch(0, 0.36f, 4.6f, 5.6f, 1.8f));
        Side(90, half - t, 834, new Arch(0, 0.36f, 4.6f, 5.6f, 1.8f));
        Side(270, half - t, 835, new Arch(0, 0.6f, 0, 1.7f));
        using (at(cx, cz, 0, 0.36f)) { s.Rubble(1, 12, 836); }
        // A stair that led to a floor above.
        using (at(cx, cz + half + 0.75f, 0, 0)) s.Stairs(1.1f, 2, 0.18f, 0.38f, 837);
    }
}
