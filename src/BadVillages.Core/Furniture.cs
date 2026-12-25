using System.Collections.Concurrent;
using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <param name="Half">Half its width along X and depth along Z. The back is at -Z.</param>
/// <param name="Height">Anything above 0.95 m is kept away from windows.</param>
/// <param name="For">The common piece that it stands in for in some styles.</param>
public sealed record FurnitureKind(string Name, Vector2 Half, float Height, Action<MeshBuilder> Make, string? For = null)
{
    /// <summary>Whether it is some common piece, or one like it.</summary>
    public bool Is(string common) => Name == common || For == common;
}

/// <summary>
/// Everything that stands in a room, centred, with the floor at y = 0. It uses the village's atlas: cloth, clay and bread are
/// plain swatches with a tint. A new row in <see cref="All"/> is a new piece; <see cref="InteriorPlanner"/> decides where it goes.
/// </summary>
public static partial class Furniture
{
    private static readonly Vector3 Linen = new(0.95f, 0.90f, 0.78f), Red = new(0.62f, 0.22f, 0.18f), Blue = new(0.30f, 0.42f, 0.55f), Clay = new(0.66f, 0.40f, 0.26f),
        Bread = new(0.78f, 0.55f, 0.30f), Wax = new(0.98f, 0.92f, 0.70f), Sack = new(0.74f, 0.64f, 0.46f), Flour = new(0.97f, 0.95f, 0.90f);

    public static IReadOnlyList<FurnitureKind> All { get; } =
    [
        new("Bed", new(0.55f, 1.0f), 0.9f, Bed), new("Cradle", new(0.32f, 0.42f), 0.6f, Cradle), new("Chest", new(0.5f, 0.28f), 0.55f, Chest),
        new("Table", new(0.7f, 0.42f), 0.9f, b => Table(b, 0.7f, 0.42f)), new("TableSet", new(0.8f, 0.86f), 0.9f, b => TableSet(b)), new("Bench", new(0.75f, 0.17f), 0.45f, b => Seat(b, 0.75f, 0)),
        new("Stool", new(0.2f, 0.2f), 0.45f, Stool), new("Cupboard", new(0.55f, 0.26f), 1.9f, Cupboard), new("Shelf", new(0.5f, 0.17f), 1.8f, Shelf),
        new("SpinningWheel", new(0.45f, 0.25f), 0.9f, SpinningWheel), new("Bucket", new(0.2f, 0.2f), 0.5f, Bucket), new("Barrel", new(0.38f, 0.38f), 0.9f, b => { using (b.Push(Matrix4x4.CreateTranslation(0, 0.15f, 0))) PropMesher.Barrel(b, 0); }),
        new("Sacks", new(0.5f, 0.35f), 0.75f, Sacks), new("Crate", new(0.35f, 0.3f), 0.55f, Crate), new("HayPile", new(1.2f, 1.0f), 1.5f, HayPile), new("Manger", new(0.8f, 0.4f), 0.9f, Manger),
        new("Ladder", new(0.25f, 0.45f), 2.6f, Ladder), new("ToolRack", new(0.6f, 0.14f), 1.8f, ToolRack), new("Workbench", new(0.8f, 0.35f), 0.95f, Workbench),
        new("Pew", new(0.85f, 0.26f), 0.95f, b => Seat(b, 0.85f, 0.95f)), new("Altar", new(0.8f, 0.45f), 0.94f, Altar), new("CandleStand", new(0.2f, 0.2f), 0.94f, CandleStand), new("Font", new(0.33f, 0.33f), 0.94f, Font),
        new("Bar", new(1.15f, 0.85f), 1.7f, Bar), new("Anvil", new(0.42f, 0.26f), 0.9f, Anvil), new("Bellows", new(0.3f, 0.62f), 0.9f, Bellows), new("Trough", new(0.6f, 0.26f), 0.6f, WaterTrough),
        new("Grindstone", new(0.45f, 0.28f), 0.9f, Grindstone), new("SmithRack", new(0.65f, 0.12f), 1.9f, SmithRack), new("Millworks", new(0.95f, 0.8f), 0.94f, Millworks), new("GrainBin", new(0.7f, 0.4f), 0.9f, GrainBin),
        new("Nets", new(0.75f, 0.6f), 0.5f, b => { using (b.Push(System.Numerics.Matrix4x4.CreateScale(0.9f) * Shapes.Place(0, 0.05f, 0.02f))) ShoreMesher.NetPile(b, 0); }),
        new("WallFire", new(0.95f, 0.38f), 2.4f, WallFire), new("LongTable", new(1.8f, 0.88f), 0.9f, LongTable), new("HighSeat", new(0.5f, 0.42f), 2.1f, HighSeat), new("WeaponRack", new(0.75f, 0.16f), 1.9f, WeaponRack),
        new("Offerings", new(0.8f, 0.45f), 0.94f, Offerings), new("Mat", new(0.85f, 0.26f), 0.1f, Mat),
        .. OfStyles,
    ];

    private static readonly Dictionary<string, FurnitureKind> ByName = All.ToDictionary(k => k.Name);
    private static readonly ConcurrentDictionary<string, MeshData> Meshes = new();

    public static FurnitureKind Get(string name) => ByName[name];
    public static bool Knows(string? name) => name is not null && ByName.ContainsKey(name);
    /// <summary>The name in plain words, like "spinning wheel".</summary>
    public static string Label(string name) => name == "TableSet" ? "table and benches" : name == "ChairTable" ? "table and chairs" : name == "FoodMat" ? "meal on a mat" : string.Concat(name.Select((c, i) => char.IsUpper(c) && i > 0 ? " " + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
    public static MeshData Mesh(string name) => Meshes.GetOrAdd(name, n => PropMesher.Make(ByName[n].Make));

    // ---------------------------------------------------------------- pieces

    private static void Bed(MeshBuilder b)
    {
        // The head is at the back.
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.Wood, new(s * 0.52f - 0.03f, 0.18f, -0.97f), new(s * 0.52f + 0.03f, 0.45f, 0.97f));
        b.Box(Atlas.Wood, new(-0.55f, 0, -1), new(0.55f, 0.9f, -0.94f));
        b.Box(Atlas.Wood, new(-0.55f, 0, 0.94f), new(0.55f, 0.6f, 1));
        Cloth(b, Sack, new(-0.49f, 0.3f, -0.94f), new(0.49f, 0.5f, 0.94f));
        Cloth(b, Red, new(-0.5f, 0.35f, -0.35f), new(0.5f, 0.56f, 0.94f));
        Cloth(b, Linen, new(-0.5f, 0.35f, -0.5f), new(0.5f, 0.565f, -0.34f));
        Cloth(b, Linen, new(-0.36f, 0.5f, -0.9f), new(0.36f, 0.64f, -0.56f));
    }

    private static void Cradle(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1])
        {
            b.Box(Atlas.Wood, new(s * 0.26f - 0.02f, 0.12f, -0.38f), new(s * 0.26f + 0.02f, 0.42f, 0.38f));
            b.Box(Atlas.PlainWood, new(-0.3f, 0, s * 0.3f - 0.03f), new(0.3f, 0.08f, s * 0.3f + 0.03f));
        }
        b.Box(Atlas.Wood, new(-0.28f, 0.08f, -0.42f), new(0.28f, 0.6f, -0.38f));
        b.Box(Atlas.Wood, new(-0.28f, 0.08f, 0.38f), new(0.28f, 0.46f, 0.42f));
        Cloth(b, Blue, new(-0.24f, 0.14f, -0.2f), new(0.24f, 0.34f, 0.38f));
        Cloth(b, Linen, new(-0.24f, 0.14f, -0.38f), new(0.24f, 0.36f, -0.2f));
    }

    private static void Chest(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.48f, 0, -0.26f), new(0.48f, 0.38f, 0.24f));
        b.Box(Atlas.PlainWood, new(-0.5f, 0.38f, -0.28f), new(0.5f, 0.52f, 0.26f));
        foreach (float x in (float[])[-0.32f, 0.32f]) b.Box(Atlas.Iron, new(x - 0.03f, 0, -0.27f), new(x + 0.03f, 0.535f, 0.27f));
        b.Box(Atlas.Iron, new(-0.05f, 0.3f, 0.24f), new(0.05f, 0.42f, 0.28f));
    }

    private static void Table(MeshBuilder b, float x, float z, bool laid = true)
    {
        b.Box(Atlas.Wood, new(-x, 0.7f, -z), new(x, 0.76f, z), Sides.All);
        foreach (int s in (int[])[1, -1])
        {
            foreach (int t in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * (x - 0.12f) - 0.04f, 0, t * (z - 0.1f) - 0.04f), new(s * (x - 0.12f) + 0.04f, 0.7f, t * (z - 0.1f) + 0.04f), Sides.Around);
            b.Box(Atlas.PlainWood, new(s * (x - 0.12f) - 0.025f, 0.18f, -z + 0.12f), new(s * (x - 0.12f) + 0.025f, 0.26f, z - 0.12f));
        }
        if (!laid) return;
        Jug(b, new(0.25f * x, 0.76f, -0.08f), 1);
        foreach (var (px, pz) in ((float, float)[])[(-0.55f, 0.55f), (0.5f, 0.6f), (-0.5f, -0.6f)]) Bowl(b, new(px * x, 0.76f, pz * z));
        using (b.Shade(Bread)) using (b.Push(Matrix4x4.CreateScale(1.5f, 1, 1) * Place(-0.12f, 0.76f, 0, 0.4f))) b.Lathe([new(0.1f, 0), new(0.09f, 0.06f), new(0, 0.1f)], 7, Atlas.Lime);
    }

    /// <summary>A table between two benches, one against the wall.</summary>
    internal static void TableSet(MeshBuilder b, bool laid = true)
    {
        Table(b, 0.8f, 0.4f, laid);
        foreach (int s in (int[])[1, -1]) using (b.Push(Place(0, 0, s * 0.68f))) Seat(b, 0.72f, 0);
    }

    /// <summary>A bench along X, with a back if <paramref name="back"/> is above 0.</summary>
    private static void Seat(MeshBuilder b, float x, float back)
    {
        float z = back > 0 ? 0.24f : 0.16f;
        b.Box(Atlas.Wood, new(-x, 0.4f, -z), new(x, 0.45f, z), Sides.All);
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * (x - 0.12f) - 0.04f, 0, -z + 0.03f), new(s * (x - 0.12f) + 0.04f, 0.4f, z - 0.03f), Sides.Around);
        if (back <= 0) return;
        b.Box(Atlas.Wood, new(-x, 0.55f, -z), new(x, back, -z + 0.05f), Sides.All);
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * (x - 0.03f) - 0.03f, 0, -z - 0.01f), new(s * (x - 0.03f) + 0.03f, back + 0.03f, -z + 0.06f));
    }

    private static void Stool(MeshBuilder b)
    {
        b.Lathe([new(0.16f, 0.39f), new(0.18f, 0.4f), new(0.18f, 0.45f), new(0, 0.451f)], 8, Atlas.Wood);
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.Tau * i / 3;
            Vector3 d = new(MathF.Sin(a), 0, MathF.Cos(a));
            b.Beam(d * 0.17f, d * 0.1f + Vector3.UnitY * 0.4f, Vector3.Cross(d, Vector3.UnitY), 0.05f, 0.05f, false);
        }
    }

    private static void Cupboard(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.52f, 0.08f, -0.25f), new(0.52f, 0.86f, 0.22f));
        b.Box(Atlas.PlainWood, new(-0.55f, 0.86f, -0.26f), new(0.55f, 0.9f, 0.26f), Sides.All);
        foreach (int s in (int[])[1, -1])
        {
            using (b.Shade(1.2f)) b.Box(Atlas.PlainWood, new(s * 0.25f - 0.21f, 0.14f, 0.2f), new(s * 0.25f + 0.21f, 0.8f, 0.24f));
            b.Box(Atlas.Iron, new(s * 0.08f - 0.015f, 0.44f, 0.24f), new(s * 0.08f + 0.015f, 0.52f, 0.265f));
            b.Box(Atlas.PlainWood, new(s * 0.5f - 0.025f, 0.9f, -0.25f), new(s * 0.5f + 0.025f, 1.9f, 0.02f));
        }
        b.Box(Atlas.Wood, new(-0.5f, 0.9f, -0.26f), new(0.5f, 1.9f, -0.23f), Sides.Front | Sides.Top);
        foreach (float y in (float[])[1.28f, 1.62f]) b.Box(Atlas.PlainWood, new(-0.48f, y, -0.24f), new(0.48f, y + 0.03f, 0), Sides.All);
        b.Box(Atlas.PlainWood, new(-0.54f, 1.86f, -0.26f), new(0.54f, 1.9f, 0.05f), Sides.All);
        Dishes(b, 1.31f, -0.12f, 0.36f);
        Jug(b, new(-0.3f, 0.9f, -0.05f), 1.1f);
        Bowl(b, new(0.2f, 0.9f, -0.02f));
    }

    private static void Shelf(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * 0.47f - 0.025f, 0, -0.16f), new(s * 0.47f + 0.025f, 1.8f, 0.14f));
        foreach (float y in (float[])[0.2f, 0.72f, 1.22f, 1.66f]) b.Box(Atlas.Wood, new(-0.45f, y, -0.16f), new(0.45f, y + 0.035f, 0.14f), Sides.All);
        Dishes(b, 1.255f, 0, 0.32f);
        foreach (var (x, size) in ((float, float)[])[(-0.28f, 1.2f), (0.02f, 0.9f), (0.28f, 1.25f)]) Jug(b, new(x, 0.755f, 0), size);
        foreach (float x in (float[])[-0.22f, 0.2f]) Cloth(b, Sack, new(x - 0.16f, 0.235f, -0.12f), new(x + 0.16f, 0.5f, 0.1f));
    }

    private static void SpinningWheel(MeshBuilder b)
    {
        b.Beam(new(-0.42f, 0.38f, 0), new(0.42f, 0.5f, 0), Vector3.UnitZ, 0.14f, 0.05f);
        foreach (var (x, z, y) in ((float, float, float)[])[(-0.36f, 0, 0.38f), (0.34f, 0.18f, 0.48f), (0.34f, -0.18f, 0.48f)]) b.Beam(new(x, 0, z), new(x * 0.9f, y, z * 0.3f), Vector3.UnitZ, 0.045f, 0.045f, false);
        using (b.Push(Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0.16f, 0.66f, 0)))
        {
            b.Lathe([new(0.24f, -0.02f), new(0.24f, 0.02f)], 12, Atlas.Wood);
            b.Lathe([new(0.24f, 0.02f), new(0.2f, 0.02f), new(0.2f, -0.02f), new(0.24f, -0.02f)], 12, Atlas.Wood);
            for (int i = 0; i < 3; i++)
            {
                float a = MathF.PI * i / 3;
                Vector3 d = new(MathF.Sin(a) * 0.21f, 0, MathF.Cos(a) * 0.21f);
                b.Beam(-d, d, Vector3.UnitY, 0.02f, 0.02f, false);
            }
        }
        foreach (int s in (int[])[1, -1]) b.Beam(new(0.16f, 0.44f, s * 0.06f), new(0.16f, 0.7f, s * 0.06f), Vector3.UnitX, 0.03f, 0.03f);
        b.Beam(new(-0.3f, 0.4f, 0), new(-0.3f, 0.86f, 0), Vector3.UnitX, 0.03f, 0.03f);
        using (b.Shade(Linen)) using (b.Push(Matrix4x4.CreateTranslation(-0.3f, 0.7f, 0))) b.Lathe([new(0.03f, 0), new(0.09f, 0.08f), new(0, 0.24f)], 6, Atlas.Lime);
    }

    private static void Bucket(MeshBuilder b)
    {
        b.Lathe([new(0.14f, 0), new(0.18f, 0.32f)], 9, Atlas.Boards);
        b.Lathe([new(0.16f, 0.27f), new(0, 0.271f)], 9, Atlas.Water);
        b.Lathe([new(0.165f, 0.32f), new(0.155f, 0.26f)], 9, Atlas.PlainWood);
        b.Lathe([new(0.18f, 0.32f), new(0.165f, 0.32f)], 9, Atlas.PlainWood);
        foreach (float y in (float[])[0.06f, 0.24f]) b.Lathe([new(0.145f + y * 0.125f, y), new(0.15f + y * 0.125f, y + 0.03f)], 9, Atlas.Iron);
    }

    private static void Sacks(MeshBuilder b)
    {
        foreach (var (x, z, size, turn) in ((float, float, float, float)[])[(-0.26f, -0.08f, 1, 0), (0.24f, -0.06f, 1.08f, 1), (0.02f, 0.14f, 0.8f, 2)])
            using (b.Push(Matrix4x4.CreateScale(size) * Place(x, 0, z, turn)))
            {
                using (b.Shade(Sack)) b.Lathe([new(0.17f, 0), new(0.22f, 0.12f), new(0.2f, 0.42f), new(0.06f, 0.58f)], 7, Atlas.Lime);
                using (b.Shade(Sack * 0.9f)) b.Lathe([new(0.06f, 0.58f), new(0.11f, 0.68f), new(0, 0.66f)], 7, Atlas.Lime);
            }
    }

    private static void Crate(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.33f, 0, -0.28f), new(0.33f, 0.42f, 0.28f), Sides.Around);
        b.Box(Atlas.Dark, new(-0.33f, 0, -0.28f), new(0.33f, 0.3f, 0.28f), Sides.Top);
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * 0.33f - 0.02f, 0, -0.3f), new(s * 0.33f + 0.02f, 0.44f, 0.3f));
        for (int i = 0; i < 6; i++)
            using (b.Push(Place(-0.2f + i % 3 * 0.2f, 0.3f, i < 3 ? -0.13f : 0.12f, i)))
            using (b.Shade(i % 2 == 0 ? new Vector3(0.72f, 0.22f, 0.14f) : new Vector3(0.62f, 0.66f, 0.24f))) b.Lathe([new(0.06f, 0), new(0.095f, 0.07f), new(0, 0.15f)], 6, Atlas.Lime);
    }

    private static void HayPile(MeshBuilder b)
    {
        using (b.Push(Matrix4x4.CreateScale(1.2f, 1, 1))) b.Lathe([new(0.97f, 0), new(0.92f, 0.5f), new(0.66f, 1.05f), new(0.3f, 1.38f), new(0, 1.45f)], 10, Atlas.Hay);
    }

    private static void Manger(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.78f, 0.35f, -0.38f), new(0.78f, 0.72f, 0.3f), Sides.Around | Sides.Bottom);
        b.Box(Atlas.Hay, new(-0.74f, 0.3f, -0.34f), new(0.74f, 0.78f, 0.26f));
        foreach (int s in (int[])[1, -1]) foreach (float z in (float[])[-0.3f, 0.26f]) b.Box(Atlas.PlainWood, new(s * 0.72f - 0.05f, 0, z - 0.05f), new(s * 0.72f + 0.05f, 0.88f, z + 0.05f));
    }

    private static void Ladder(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1]) b.Beam(new(s * 0.2f, 0, 0.42f), new(s * 0.2f, 2.6f, -0.4f), Vector3.UnitX, 0.05f, 0.07f);
        for (int i = 1; i < 9; i++) { float t = i / 9f; b.Beam(new(-0.2f, 2.6f * t, 0.42f - 0.82f * t), new(0.2f, 2.6f * t, 0.42f - 0.82f * t), Vector3.UnitY, 0.04f, 0.04f, false); }
    }

    private static void ToolRack(MeshBuilder b)
    {
        foreach (float y in (float[])[0.5f, 1.5f]) b.Box(Atlas.Wood, new(-0.58f, y, -0.13f), new(0.58f, y + 0.08f, -0.08f), Sides.All);
        // Rake, fork and shovel, handles up.
        foreach (var (x, i) in ((float, int)[])[(-0.4f, 0), (0, 1), (0.38f, 2)])
        {
            b.Beam(new(x, 0.05f, 0.04f), new(x, 1.72f, -0.05f), Vector3.UnitX, 0.04f, 0.04f);
            if (i == 2) b.Box(Atlas.Iron, new(x - 0.12f, 0, 0.02f), new(x + 0.12f, 0.3f, 0.05f), Sides.All);
            else
            {
                b.Box(i == 0 ? Atlas.PlainWood : Atlas.Iron, new(x - 0.17f, 0.2f, 0.02f), new(x + 0.17f, 0.24f, 0.06f), Sides.All);
                for (int k = 0; k < 4; k++) b.Box(i == 0 ? Atlas.PlainWood : Atlas.Iron, new(x - 0.16f + k * 0.1f, 0.02f, 0.03f), new(x - 0.14f + k * 0.1f, 0.2f, 0.05f), Sides.Around);
            }
        }
    }

    private static void Workbench(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.8f, 0.76f, -0.35f), new(0.8f, 0.86f, 0.33f), Sides.All);
        foreach (int s in (int[])[1, -1]) foreach (int t in (int[])[1, -1]) b.Box(Atlas.Wood, new(s * 0.68f - 0.06f, 0, t * 0.25f - 0.06f), new(s * 0.68f + 0.06f, 0.76f, t * 0.25f + 0.06f), Sides.Around);
        b.Box(Atlas.PlainWood, new(-0.7f, 0.2f, -0.28f), new(0.7f, 0.25f, 0.28f), Sides.All);
        // A hammer, a chisel and a wedge of wood.
        b.Beam(new(-0.45f, 0.88f, 0.05f), new(-0.12f, 0.88f, 0.12f), Vector3.UnitY, 0.035f, 0.035f);
        b.Box(Atlas.Iron, new(-0.5f, 0.86f, -0.03f), new(-0.42f, 0.93f, 0.13f));
        b.Box(Atlas.Iron, new(0.1f, 0.86f, 0.05f), new(0.34f, 0.885f, 0.08f));
        b.Box(Atlas.PlainWood, new(0.4f, 0.86f, -0.24f), new(0.66f, 0.95f, -0.04f));
    }

    private static void Altar(MeshBuilder b)
    {
        b.Box(Atlas.Stone, new(-0.7f, 0, -0.4f), new(0.7f, 0.85f, 0.36f));
        Cloth(b, Linen, new(-0.8f, 0.84f, -0.45f), new(0.8f, 0.9f, 0.42f));
        Cloth(b, Red, new(-0.25f, 0.42f, 0.36f), new(0.25f, 0.905f, 0.43f));
        b.Box(Atlas.Gold, new(-0.1f, 0.9f, -0.3f), new(0.1f, 0.96f, -0.14f));
        b.Beam(new(0, 0.94f, -0.22f), new(0, 1.55f, -0.22f), Vector3.UnitX, 0.05f, 0.05f);
        b.Beam(new(-0.16f, 1.36f, -0.22f), new(0.16f, 1.36f, -0.22f), Vector3.UnitY, 0.05f, 0.05f);
        foreach (int s in (int[])[1, -1]) Candle(b, new(s * 0.5f, 0.9f, -0.2f), 0.28f);
    }

    /// <summary>A low table with bowls, fruit and flowers.</summary>
    private static void Offerings(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.78f, 0.5f, -0.4f), new(0.78f, 0.58f, 0.38f), Sides.All);
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.Wood, new(s * 0.66f - 0.05f, 0, -0.36f), new(s * 0.66f + 0.05f, 0.5f, 0.34f), Sides.Around);
        Cloth(b, Red, new(-0.35f, 0.3f, -0.41f), new(0.35f, 0.6f, 0.4f));
        using (b.Push(Matrix4x4.CreateTranslation(0, 0.6f, -0.1f))) b.Lathe([new(0.1f, 0), new(0.07f, 0.05f), new(0.22f, 0.16f), new(0.2f, 0.17f), new(0, 0.1f)], 8, Atlas.Gold);
        foreach (int s in (int[])[1, -1])
        {
            using (b.Push(Matrix4x4.CreateTranslation(s * 0.52f, 0.58f, -0.18f)))
            {
                using (b.Shade(Blue)) b.Lathe([new(0.06f, 0), new(0.1f, 0.14f), new(0.05f, 0.24f), new(0.07f, 0.28f)], 7, Atlas.Lime);
                using (b.Shade(new Vector3(0.88f, 0.45f, 0.52f))) b.Lathe([new(0, 0.24f), new(0.14f, 0.34f), new(0, 0.46f)], 6, Atlas.Lime);
            }
            Candle(b, new(s * 0.28f, 0.6f, 0.12f), 0.16f);
        }
    }

    private static void Mat(MeshBuilder b)
    {
        Cloth(b, Sack, new(-0.82f, 0, -0.25f), new(0.82f, 0.03f, 0.25f));
        foreach (int s in (int[])[1, -1]) Cloth(b, Red, new(s * 0.72f - 0.04f, 0, -0.252f), new(s * 0.72f + 0.04f, 0.034f, 0.252f));
        Cloth(b, Blue, new(-0.2f, 0.03f, -0.17f), new(0.2f, 0.1f, 0.17f));
    }

    /// <summary>A fireplace in the wall, under a stone hood that ends at the ceiling of nearly every storey.</summary>
    private static void WallFire(MeshBuilder b)
    {
        const float x = 0.95f, cheek = 0.2f, open = 1.25f;
        b.Box(Atlas.Stone, new(-x, 0, -0.38f), new(x, 0.16f, 0.38f), Sides.NoBottom);
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.Stone, new(s > 0 ? x - cheek : -x, 0.16f, -0.38f), new(s > 0 ? x : -x + cheek, open, 0.26f), Sides.Around);
        using (b.Shade(0.4f)) b.Box(Atlas.Stone, new(-x + cheek, 0.16f, -0.38f), new(x - cheek, open, -0.34f), Sides.Front);
        b.Box(Atlas.Stone, new(-x, open, -0.38f), new(x, open + 0.24f, 0.36f), Sides.All);
        // The hood.
        const float low = open + 0.24f, high = 2.6f, top = 0.55f;
        Vector3[] foot = [new(-x, low, 0.36f), new(x, low, 0.36f), new(x, low, -0.38f), new(-x, low, -0.38f)], head = [new(-top, high, -0.1f), new(top, high, -0.1f), new(top, high, -0.38f), new(-top, high, -0.38f)];
        for (int i = 0; i < 4; i++)
            if (i != 2) using (b.Shade(0.45f)) b.Quad(foot[i], foot[(i + 1) % 4], head[(i + 1) % 4], head[i], Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(0.8f, 1), Atlas.Lime.Uv(0.2f, 1));
        b.Box(Atlas.Accent, new(-0.22f, 1.75f, 0.12f), new(0.22f, 2.2f, 0.2f));
        Fire(b, new(0, 0.16f, -0.02f), 1.1f);
    }

    private static void LongTable(MeshBuilder b)
    {
        Table(b, 1.8f, 0.42f);
        foreach (int s in (int[])[1, -1]) using (b.Push(Place(0, 0, s * 0.7f))) Seat(b, 1.7f, 0);
        foreach (float x in (float[])[-1.4f, -0.5f, 0.95f]) { Candle(b, new(x, 0.76f, 0.02f), 0.14f); Cloth(b, Bread, new(x + 0.14f, 0.76f, 0.14f), new(x + 0.3f, 0.83f, 0.24f)); }
    }

    /// <summary>A chair with arms and a tall back, on a step.</summary>
    private static void HighSeat(MeshBuilder b)
    {
        b.Box(Atlas.PlainWood, new(-0.5f, 0, -0.42f), new(0.5f, 0.12f, 0.42f));
        b.Box(Atlas.Wood, new(-0.34f, 0.12f, -0.36f), new(0.34f, 0.56f, 0.2f));
        Cloth(b, Red, new(-0.3f, 0.56f, -0.3f), new(0.3f, 0.63f, 0.18f));
        b.Box(Atlas.Wood, new(-0.36f, 0.12f, -0.42f), new(0.36f, 1.9f, -0.34f));
        Cloth(b, Red, new(-0.25f, 0.72f, -0.345f), new(0.25f, 1.65f, -0.32f));
        foreach (int s in (int[])[1, -1])
        {
            b.Box(Atlas.Wood, new(s * 0.36f - 0.045f, 0.84f, -0.36f), new(s * 0.36f + 0.045f, 0.9f, 0.22f), Sides.All);
            b.Box(Atlas.Wood, new(s * 0.36f - 0.04f, 0.12f, 0.12f), new(s * 0.36f + 0.04f, 0.84f, 0.2f), Sides.Around);
            using (b.Push(Place(s * 0.32f, 0, -0.38f))) b.Lathe([new(0.05f, 1.9f), new(0.07f, 1.97f), new(0, 2.06f)], 6, Atlas.Gold);
        }
    }

    /// <summary>Spears and shields against a wall.</summary>
    private static void WeaponRack(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.Wood, new(s * 0.68f - 0.04f, 0, -0.14f), new(s * 0.68f + 0.04f, 1.35f, -0.06f));
        foreach (float y in (float[])[0.12f, 1.15f]) b.Box(Atlas.PlainWood, new(-0.72f, y, -0.13f), new(0.72f, y + 0.07f, 0.02f), Sides.All);
        for (int i = 0; i < 5; i++)
        {
            float x = -0.52f + i * 0.26f;
            b.Beam(new(x, 0.19f, 0.04f), new(x, 1.7f, -0.05f), Vector3.UnitX, 0.035f, 0.035f, false);
            b.Beam(new(x, 1.68f, -0.05f), new(x, 1.9f, -0.062f), Vector3.UnitX, 0.07f, 0.02f);
        }
        foreach (var (x, tint) in ((float, Vector3)[])[(-0.3f, Red), (0.3f, Blue)]) Cloth(b, tint, new(x - 0.21f, 0.45f, 0.06f), new(x + 0.21f, 0.98f, 0.12f));
    }

    private static void CandleStand(MeshBuilder b)
    {
        b.Lathe([new(0.18f, 0), new(0.16f, 0.05f), new(0.03f, 0.09f), new(0.03f, 1.05f), new(0.13f, 1.12f), new(0, 1.13f)], 8, Atlas.Iron);
        Candle(b, new(0, 1.13f, 0), 0.24f);
    }

    private static void Font(MeshBuilder b)
    {
        b.Lathe([new(0.27f, 0), new(0.26f, 0.12f), new(0.13f, 0.2f), new(0.13f, 0.55f), new(0.32f, 0.72f), new(0.33f, 0.92f), new(0.26f, 0.93f), new(0.25f, 0.86f)], 8, Atlas.Stone);
        b.Lathe([new(0.26f, 0.87f), new(0, 0.871f)], 8, Atlas.Water);
    }

    /// <summary>The cased gears a water wheel turns, with the stones, a hopper and the flour spout on top.</summary>
    private static void Millworks(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1]) foreach (float z in (float[])[-0.72f, 0.68f]) b.Box(Atlas.Wood, new(s * 0.87f - 0.08f, 0, z - 0.08f), new(s * 0.87f + 0.08f, 1.12f, z + 0.08f), Sides.Around);
        b.Box(Atlas.Boards, new(-0.84f, 0, -0.7f), new(0.84f, 1.1f, 0.64f), Sides.Around);
        b.Box(Atlas.Wood, new(-0.95f, 1.1f, -0.8f), new(0.95f, 1.22f, 0.76f), Sides.All);
        using (b.Push(Matrix4x4.CreateTranslation(0, 1.22f, -0.05f)))
        {
            b.Lathe([new(0.62f, 0), new(0.62f, 0.36f)], 12, Atlas.Boards);
            b.Lathe([new(0.62f, 0.36f), new(0.56f, 0.37f), new(0, 0.38f)], 12, Atlas.Stone);
            foreach (float y in (float[])[0.05f, 0.27f]) b.Lathe([new(0.625f, y), new(0.63f, y + 0.04f)], 12, Atlas.Iron);
            foreach (int s in (int[])[1, -1]) b.Beam(new(s * 0.42f, 0.36f, 0), new(s * 0.36f, 0.86f, 0), Vector3.UnitZ, 0.07f, 0.07f, false);
            Vector3 P(int k, float r, float y) { float a = MathF.PI / 2 * k - MathF.PI / 4; return new(MathF.Sin(a) * r, y, MathF.Cos(a) * r); }
            for (int i = 0; i < 4; i++)
            {
                b.Quad(P(i, 0.12f, 0.5f), P(i + 1, 0.12f, 0.5f), P(i + 1, 0.56f, 0.95f), P(i, 0.56f, 0.95f), Atlas.Wood.Uv(0, 0), Atlas.Wood.Uv(0.2f, 0), Atlas.Wood.Uv(0.8f, 1), Atlas.Wood.Uv(0, 1));
                b.Quad(P(i + 1, 0.12f, 0.5f), P(i, 0.12f, 0.5f), P(i, 0.56f, 0.95f), P(i + 1, 0.56f, 0.95f), Atlas.Wood.Uv(0.2f, 0), Atlas.Wood.Uv(0, 0), Atlas.Wood.Uv(0, 1), Atlas.Wood.Uv(0.8f, 1));
            }
            b.Box(Atlas.Hay, new(-0.3f, 0.7f, -0.3f), new(0.3f, 0.86f, 0.3f), Sides.Top);
        }
        // Flour runs out in front.
        b.Beam(new(0.35f, 1.2f, 0.6f), new(0.35f, 0.62f, 0.78f), Vector3.UnitX, 0.16f, 0.05f);
    }

    /// <summary>A counter in front and kegs on a rack behind, with room for whoever pours.</summary>
    private static void Bar(MeshBuilder b)
    {
        b.Box(Atlas.Boards, new(-1.05f, 0, 0.42f), new(1.05f, 0.96f, 0.78f), Sides.Around);
        b.Box(Atlas.Wood, new(-1.15f, 0.96f, 0.34f), new(1.15f, 1.03f, 0.85f), Sides.All);
        foreach (var (x, z) in ((float, float)[])[(-0.8f, 0.6f), (-0.55f, 0.68f), (0.35f, 0.62f), (0.85f, 0.58f)]) Mug(b, new(x, 1.03f, z));
        Jug(b, new(0f, 1.03f, 0.56f), 1.2f);
        // The rack: three kegs below, two above, taps to the front.
        foreach (int s in (int[])[1, -1]) foreach (float z in (float[])[-0.78f, -0.26f]) b.Box(Atlas.PlainWood, new(s * 1.06f - 0.04f, 0, z - 0.04f), new(s * 1.06f + 0.04f, 1.6f, z + 0.04f), Sides.Around | Sides.Top);
        foreach (float y in (float[])[0.3f, 0.98f]) foreach (float z in (float[])[-0.7f, -0.32f]) b.Beam(new(-1.06f, y, z), new(1.06f, y, z), Vector3.UnitZ, 0.07f, 0.08f, false);
        foreach (var (x, y) in ((float, float)[])[(-0.68f, 0.62f), (0, 0.62f), (0.68f, 0.62f), (-0.36f, 1.3f), (0.36f, 1.3f)])
        {
            using (b.Push(Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(x, y, -0.52f)))
            {
                b.Lathe([new(0.23f, -0.3f), new(0.29f, 0), new(0.23f, 0.3f)], 8, Atlas.Boards);
                b.Lathe([new(0.22f, 0.28f), new(0, 0.281f)], 8, Atlas.PlainWood);
                b.Lathe([new(0, -0.281f), new(0.22f, -0.28f)], 8, Atlas.PlainWood);
                foreach (float r in (float[])[-0.17f, 0.13f]) b.Lathe([new(0.265f, r), new(0.265f, r + 0.04f)], 8, Atlas.Iron);
            }
            b.Beam(new(x, y - 0.13f, -0.24f), new(x, y - 0.13f, -0.12f), Vector3.UnitX, 0.04f, 0.04f);
        }
    }

    /// <summary>On a stump, with the hammer lying on it.</summary>
    internal static void Anvil(MeshBuilder b)
    {
        b.Lathe([new(0.27f, 0), new(0.25f, 0.46f)], 8, Atlas.Boards);
        b.Lathe([new(0.25f, 0.46f), new(0, 0.461f)], 8, Atlas.PlainWood);
        b.Box(Atlas.Iron, new(-0.17f, 0.46f, -0.13f), new(0.17f, 0.53f, 0.13f));
        b.Box(Atlas.Iron, new(-0.1f, 0.53f, -0.07f), new(0.1f, 0.66f, 0.07f), Sides.Around);
        b.Box(Atlas.Iron, new(-0.22f, 0.66f, -0.1f), new(0.2f, 0.8f, 0.1f), Sides.All);
        // The horn.
        Vector3 tip = new(0.42f, 0.77f, 0);
        Vector3[] root = [new(0.2f, 0.68f, 0.08f), new(0.2f, 0.68f, -0.08f), new(0.2f, 0.8f, -0.08f), new(0.2f, 0.8f, 0.08f)];
        for (int i = 0; i < 4; i++) b.Triangle(root[i], root[(i + 1) % 4], tip, Atlas.Iron.Uv(0, 0), Atlas.Iron.Uv(1, 0), Atlas.Iron.Uv(0.5f, 1));
        b.Beam(new(-0.16f, 0.82f, -0.08f), new(0.1f, 0.82f, 0.1f), Vector3.UnitY, 0.03f, 0.03f);
        b.Box(Atlas.Iron, new(-0.21f, 0.8f, -0.12f), new(-0.12f, 0.87f, 0));
    }

    /// <summary>The nozzle points to the back, where the fire is.</summary>
    private static void Bellows(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1]) foreach (float z in (float[])[-0.1f, 0.5f]) b.Box(Atlas.PlainWood, new(s * 0.26f - 0.035f, 0, z - 0.035f), new(s * 0.26f + 0.035f, 0.66f, z + 0.035f), Sides.Around);
        // Two boards, wide at the handle, with pleated leather between.
        foreach (var (y, lift) in ((float, float)[])[(0.6f, 0), (0.66f, 0.24f)])
        {
            Vector3 A(float x, float z, float up) => new(x, y + up + lift * (z + 0.35f), z);
            foreach (bool top in (bool[])[true, false])
            {
                float t = top ? 0.04f : 0;
                Vector3 p = A(-0.27f, 0.45f, t), q = A(0.27f, 0.45f, t), r = A(0.07f, -0.35f, t), s = A(-0.07f, -0.35f, t);
                if (top) b.Quad(p, q, r, s, Atlas.PlainWood.Uv(0, 0), Atlas.PlainWood.Uv(1, 0), Atlas.PlainWood.Uv(0.7f, 1), Atlas.PlainWood.Uv(0.3f, 1));
                else b.Quad(q, p, s, r, Atlas.PlainWood.Uv(1, 0), Atlas.PlainWood.Uv(0, 0), Atlas.PlainWood.Uv(0.3f, 1), Atlas.PlainWood.Uv(0.7f, 1));
            }
            Vector3 f0 = A(-0.27f, 0.45f, 0), f1 = A(0.27f, 0.45f, 0), up = new(0, 0.04f, 0);
            b.Quad(f0, f1, f1 + up, f0 + up, Atlas.PlainWood.Uv(0, 0), Atlas.PlainWood.Uv(1, 0), Atlas.PlainWood.Uv(1, 1), Atlas.PlainWood.Uv(0, 1));
        }
        using (b.Shade(new Vector3(0.20f, 0.11f, 0.06f)))
        {
            Vector3 L(int s, float z, float y) => new(s * (0.06f + 0.19f * (z + 0.35f) / 0.8f), y, z);
            foreach (int s in (int[])[1, -1])
            {
                Vector3 p = L(s, 0.43f, 0.64f), q = L(s, -0.35f, 0.64f), r = L(s, -0.35f, 0.67f), t = L(s, 0.43f, 0.85f);
                if (s < 0) (p, q, r, t) = (q, p, t, r);
                b.Quad(p, q, r, t, Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(1, 1), Atlas.Lime.Uv(0, 1));
            }
            b.Picture(Atlas.Lime, L(-1, 0.43f, 0.64f), new(0.49f, 0, 0), new(0, 0.21f, 0));
        }
        b.Beam(new(0, 0.66f, -0.34f), new(0, 0.7f, -0.62f), Vector3.UnitX, 0.06f, 0.06f);
        b.Beam(new(0, 0.86f, 0.42f), new(0, 0.9f, 0.62f), Vector3.UnitX, 0.05f, 0.05f);
    }

    private static void WaterTrough(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.6f, 0.06f, -0.26f), new(0.6f, 0.55f, 0.26f), Sides.Around);
        b.Box(Atlas.Water, new(-0.55f, 0.1f, -0.21f), new(0.55f, 0.47f, 0.21f), Sides.Top);
        foreach (int s in (int[])[1, -1])
        {
            b.Box(Atlas.PlainWood, new(-0.6f, 0.47f, s * 0.235f - 0.025f), new(0.6f, 0.56f, s * 0.235f + 0.025f));
            b.Box(Atlas.PlainWood, new(s * 0.575f - 0.025f, 0.47f, -0.26f), new(s * 0.575f + 0.025f, 0.56f, 0.26f));
            b.Box(Atlas.PlainWood, new(s * 0.42f - 0.06f, 0, -0.24f), new(s * 0.42f + 0.06f, 0.08f, 0.24f));
        }
    }

    private static void Grindstone(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1])
            foreach (int e in (int[])[1, -1]) b.Beam(new(e * 0.38f, 0, s * 0.17f), new(e * 0.06f, 0.62f, s * 0.13f), Vector3.UnitZ, 0.05f, 0.06f, false);
        b.Box(Atlas.PlainWood, new(-0.34f, 0.26f, -0.2f), new(0.34f, 0.3f, 0.2f), Sides.All);
        using (b.Push(Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 0.62f, 0)))
        {
            b.Lathe([new(0, -0.05f), new(0.28f, -0.05f)], 12, Atlas.Stone); b.Lathe([new(0.28f, -0.05f), new(0.28f, 0.05f)], 12, Atlas.Stone); b.Lathe([new(0.28f, 0.05f), new(0, 0.05f)], 12, Atlas.Stone);
        }
        b.Beam(new(0, 0.62f, -0.18f), new(0, 0.62f, 0.24f), Vector3.UnitX, 0.04f, 0.04f);
        b.Beam(new(0, 0.62f, 0.24f), new(0.12f, 0.5f, 0.24f), Vector3.UnitZ, 0.03f, 0.03f);
    }

    /// <summary>Tongs, hammers and horseshoes on a board.</summary>
    private static void SmithRack(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.65f, 0.95f, -0.12f), new(0.65f, 1.85f, -0.07f), Sides.All);
        foreach (float y in (float[])[1.76f, 1.3f]) b.Box(Atlas.PlainWood, new(-0.62f, y, -0.07f), new(0.62f, y + 0.05f, -0.01f), Sides.All);
        foreach (float x in (float[])[-0.48f, -0.24f])
        {
            b.Beam(new(x, 1.8f, 0.01f), new(x + 0.03f, 1.36f, 0.01f), Vector3.UnitZ, 0.02f, 0.03f);
            b.Beam(new(x + 0.08f, 1.8f, 0.03f), new(x + 0.03f, 1.36f, 0.03f), Vector3.UnitZ, 0.02f, 0.03f);
        }
        foreach (var (x, size) in ((float, float)[])[(0.08f, 1), (0.32f, 0.8f), (0.52f, 0.65f)])
        {
            b.Beam(new(x, 1.42f, 0.02f), new(x, 1.82f, 0.02f), Vector3.UnitX, 0.03f, 0.03f);
            b.Box(Atlas.Iron, new(x - 0.09f * size, 1.8f, -0.02f), new(x + 0.09f * size, 1.8f + 0.09f * size, 0.06f), Sides.All);
        }
        for (int i = 0; i < 4; i++)
        {
            float x = -0.45f + i * 0.3f;
            Vector2[] shoe = [new(-0.055f, -0.09f), new(-0.075f, 0.01f), new(0, 0.08f), new(0.075f, 0.01f), new(0.055f, -0.09f)];
            for (int k = 0; k < 4; k++) b.Beam(new(x + shoe[k].X, 1.2f + shoe[k].Y, -0.055f), new(x + shoe[k + 1].X, 1.2f + shoe[k + 1].Y, -0.055f), Vector3.UnitZ, 0.02f, 0.03f, false);
        }
    }

    private static void GrainBin(MeshBuilder b)
    {
        b.Box(Atlas.Boards, new(-0.7f, 0, -0.4f), new(0.7f, 0.85f, 0.4f), Sides.Around);
        b.Box(Atlas.Hay, new(-0.66f, 0.5f, -0.36f), new(0.66f, 0.74f, 0.36f), Sides.Top);
        foreach (int s in (int[])[1, -1])
        {
            b.Box(Atlas.PlainWood, new(-0.7f, 0.74f, s * 0.38f - 0.02f), new(0.7f, 0.88f, s * 0.38f + 0.02f));
            b.Box(Atlas.PlainWood, new(s * 0.68f - 0.02f, 0.74f, -0.4f), new(s * 0.68f + 0.02f, 0.88f, 0.4f));
        }
    }

    // ---------------------------------------------------------------- small things

    private static void Cloth(MeshBuilder b, Vector3 color, Vector3 min, Vector3 max)
    {
        using var _ = b.Shade(color);
        b.Box(Atlas.Lime, min, max);
    }

    private static void Jug(MeshBuilder b, Vector3 at, float size)
    {
        using var _ = b.Push(Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(at));
        using (b.Shade(Clay)) b.Lathe([new(0.05f, 0), new(0.085f, 0.07f), new(0.07f, 0.15f), new(0.04f, 0.19f), new(0.055f, 0.23f)], 7, Atlas.Lime);
        b.Lathe([new(0.055f, 0.23f), new(0, 0.21f)], 7, Atlas.Dark);
    }

    private static void Mug(MeshBuilder b, Vector3 at)
    {
        using var _ = b.Push(Matrix4x4.CreateTranslation(at));
        b.Lathe([new(0.05f, 0), new(0.045f, 0.13f)], 7, Atlas.PlainWood);
        using (b.Shade(Linen)) b.Lathe([new(0.045f, 0.13f), new(0, 0.15f)], 7, Atlas.Lime);
    }

    private static void Bowl(MeshBuilder b, Vector3 at)
    {
        using var _ = b.Push(Matrix4x4.CreateTranslation(at));
        b.Lathe([new(0.05f, 0), new(0.1f, 0.05f)], 7, Atlas.PlainWood);
        using (b.Shade(Bread)) b.Lathe([new(0.1f, 0.05f), new(0, 0.035f)], 7, Atlas.Lime);
    }

    /// <summary>A row of plates leaning on the wall.</summary>
    private static void Dishes(MeshBuilder b, float y, float z, float half)
    {
        for (int i = -1; i <= 1; i++)
            using (b.Push(Matrix4x4.CreateRotationX(1.35f) * Matrix4x4.CreateTranslation(i * half, y + 0.12f, z)))
            using (b.Shade(i == 0 ? Blue * 1.3f : Clay)) b.Lathe([new(0.12f, 0), new(0.1f, 0.015f), new(0, 0.005f)], 9, Atlas.Lime);
    }

    internal static void Candle(MeshBuilder b, Vector3 at, float height)
    {
        using var _ = b.Push(Matrix4x4.CreateTranslation(at));
        using (b.Shade(Wax)) b.Lathe([new(0.03f, 0), new(0.028f, height), new(0, height + 0.005f)], 6, Atlas.Lime);
        b.Lathe([new(0.004f, height), new(0.018f, height + 0.03f), new(0, height + 0.09f)], 5, Atlas.Gold);
    }

    /// <summary>Logs and flames on a hearth, about half a metre across.</summary>
    internal static void Fire(MeshBuilder b, Vector3 at, float size)
    {
        using var _ = b.Push(Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(at));
        b.Beam(new(-0.05f, 0.06f, -0.26f), new(0.05f, 0.06f, 0.26f), Vector3.UnitX, 0.1f, 0.1f);
        b.Beam(new(0.1f, 0.06f, -0.24f), new(-0.02f, 0.14f, 0.24f), Vector3.UnitX, 0.09f, 0.09f);
        foreach (var (x, z, r, h, hot) in ((float, float, float, float, bool)[])[(0, 0, 0.12f, 0.42f, false), (0.04f, 0.12f, 0.08f, 0.28f, true), (-0.02f, -0.13f, 0.09f, 0.32f, true)])
            using (b.Push(Matrix4x4.CreateTranslation(x, 0.08f, z)))
            using (b.Shade(hot ? Vector3.One : new Vector3(1, 0.62f, 0.4f))) b.Lathe([new(r * 0.6f, 0), new(r, 0.08f), new(0, h)], 6, Atlas.Gold);
    }
}
