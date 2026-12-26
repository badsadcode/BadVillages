using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>Places nobody in the village has built, and nobody remembers who did.</summary>
public enum Ancient { Temple, Rotunda, StoneCircle, Pyramid, Abbey }

/// <summary>Which of them may stand around a village.</summary>
[Flags]
public enum AncientKinds { None = 0, Temple = 1, Rotunda = 2, StoneCircle = 4, Pyramid = 8, Abbey = 16, All = Temple | Rotunda | StoneCircle | Pyramid | Abbey }

/// <summary>
/// Temples, stone circles and stepped pyramids, much older than the village. They were never whole here: each is modelled as the ruin it is.
/// The origin is the ground at the highest side; everything reaches far enough down for slopes. The front is +Z.
/// </summary>
public static class AncientMesher
{
    private const float Deep = 2.2f, Rise = 0.27f, Tread = 0.4f;
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;
    /// <summary>Marble that has stood in the rain.</summary>
    private static readonly Vector3 Marble = new(0.86f, 0.83f, 0.74f);

    /// <summary>Half the ground it covers.</summary>
    public static Vector2 Half(Ancient kind) => kind switch { Ancient.Temple => new(6.2f, 9.6f), Ancient.Rotunda => new(5.6f, 5.6f), Ancient.StoneCircle => new(8.4f, 8.4f), Ancient.Abbey => new(8.2f, 9.9f), _ => new(8, 9.4f) };

    public static void Build(MeshBuilder b, Ancient kind, Vector3 leaf, int lod, Vector3? stone = null)
    {
        var stones = new Stonework(b, leaf, lod, stone is { } color ? Stonework.Match(color) : null);
        switch (kind)
        {
            case Ancient.Temple: Temple(b, stones, leaf, lod); break;
            case Ancient.Rotunda: Rotunda(b, leaf, lod); break;
            case Ancient.StoneCircle: Circle(b, lod); break;
            case Ancient.Abbey: AbbeyKit.Abbey(b, leaf, lod); break;
            default: Pyramid(b, stones, leaf, lod); break;
        }
    }

    private static void Temple(MeshBuilder b, Stonework stones, Vector3 leaf, int lod)
    {
        const float x = 4.7f, z = 8, high = 4.7f;
        const int across = 6, along = 9;
        float floor = Steps(b, 3, (low, i) => { float out_ = (2 - i) * Tread; b.Box(Atlas.Stone, new(-x - 0.6f - out_, low, -z - 0.6f - out_), new(x + 0.6f + out_, Rise * (i + 1), z + 0.6f + out_)); });
        Paving(b, x + 0.3f, z + 0.3f, floor, lod);
        Vector3 At(int i, int k) => new(-x + 2 * x * i / (across - 1), floor, z - 2 * z * k / (along - 1));
        // The front still stands, and part of one side with it.
        float Stands(int i, int k)
        {
            if (k == 0) return i < 5 ? 1 : 0.55f;
            if (i == 0) return k < 5 ? 1 : 0.7f - 0.09f * (k - 5);
            float dice = Noise.Hash(i, k, 601);
            return dice < 0.3f ? 0 : 0.08f + 0.62f * Noise.Hash(i, k, 602);
        }
        for (int i = 0; i < across; i++)
            for (int k = 0; k < along; k++)
                if (i == 0 || i == across - 1 || k == 0 || k == along - 1)
                    if (Stands(i, k) is > 0 and var share) Column(b, At(i, k), 0.46f, high, share, (ulong)(i * 20 + k), lod);
        // What lies across the columns.
        for (int i = 0; i < 4; i++) Lintel(b, At(i, 0) + Y * high, At(i + 1, 0) + Y * high, (ulong)i, lod);
        for (int k = 0; k < 4; k++) Lintel(b, At(0, k) + Y * high, At(0, k + 1) + Y * high, (ulong)(k + 9), lod);
        // Half of the gable.
        float top = floor + high + 1.05f, wide = x + 0.55f;
        var gable = new BuildingMesher.Wall(new(0, top, z + 0.42f), X, Z, wide * 2);
        var skin = Skins.Of(Atlas.Lime).Tinted(Marble);
        var left = new RuinWall(gable, 0.7f, [], at => 1.75f - MathF.Max(0, at + 0.6f) * 1.1f, at => MathF.Max(0, (wide - MathF.Abs(at)) * 0.36f), Crumble.Steps, 611, lod, 0, [0, 0.6f, 1.2f, 1.8f, 2.3f]);
        left.Build(b, skin, skin.Tinted(new(0.85f)), skin.Tinted(new(0.75f)));
        // The room inside, where the statue was.
        const float cx = 2.7f, cz = 5.4f, t = 0.55f;
        foreach (var face in Enum.GetValues<Face>())
        {
            var wall = BuildingMesher.WallOf(face, cx * 2, cz * 2, floor);
            var part = face is Face.Left or Face.Right ? wall with { Width = wall.Width - 2 * t } : wall;
            Hole[] holes = face == Face.Front ? [new(-0.9f, 0.9f, 0, 9)] : [];
            var stone = Skins.Of(Atlas.Stone);
            var cella = new RuinWall(part, t, holes, at => 0.5f + 1.5f * MathF.Max(0, Noise.Value(at * 0.4f + (int)face * 3, 2, 620) + 0.25f) + (face == Face.Back ? 0.9f : 0), _ => 3.6f, Crumble.Steps, (ulong)(621 + (int)face), lod);
            cella.Build(b, stone.Tinted(Marble), stone.Tinted(Marble * 0.85f), stone.Tinted(Marble * 0.9f));
            cella.Dress(b, stones, true, 0.6f);
            cella.Ivy(b, leaf, (ulong)(630 + (int)face), 0.5f, lod);
        }
        b.Box(Atlas.Stone, new(-0.7f, floor, -4.1f), new(0.7f, floor + 0.9f, -2.8f));
        // Pieces of columns, where they rolled.
        Fallen(b, new(3.5f, floor, -3.6f), 0.5f, 1.9f, 641, lod); Fallen(b, new(3.7f, floor, 1.4f), 2.4f, 1.2f, 642, lod); Fallen(b, new(1.1f, floor, 6.6f), 1.2f, 0.9f, 643, lod);
        if (lod < 2) { RuinMesher.Heap(b, Atlas.Stone, new(3.6f, floor, 4.6f), 1, 0.45f, 645, lod, Marble); RuinMesher.Heap(b, Atlas.Stone, new(-1.6f, floor, -6.7f), 1.1f, 0.5f, 646, lod, Marble); }
    }

    private static void Rotunda(MeshBuilder b, Vector3 leaf, int lod)
    {
        const float r = 3.7f, high = 4;
        const int columns = 10;
        int sides = lod == 0 ? 20 : lod == 1 ? 14 : 10;
        float floor = Steps(b, 3, (low, i) => { float out_ = r + 0.65f + (2 - i) * Tread, y = Rise * (i + 1); b.Lathe([new(out_, low), new(out_, y)], sides, Atlas.Stone); using (b.Shade(0.95f)) b.Lathe([new(out_, y), new(out_ - Tread - 0.05f, y)], sides, Atlas.Stone); });
        using (b.Shade(Marble)) b.Lathe([new(r + 0.35f, floor), new(1.8f, floor)], sides, Atlas.Stone);
        using (b.Shade(Marble * 0.92f)) b.Lathe([new(1.8f, floor), new(0, floor)], sides, Atlas.Stone);
        Vector3 At(int i) { float a = MathF.Tau * (i + 0.5f) / columns; return new(MathF.Sin(a) * r, floor, MathF.Cos(a) * r); }
        for (int i = 0; i < columns; i++)
        {
            float share = i is >= 3 and <= 7 ? 1 : i == 0 ? 0 : 0.12f + 0.6f * Noise.Hash(i, 1, 652);
            if (share > 0) Column(b, At(i), 0.36f, high, share, (ulong)(660 + i), lod);
        }
        for (int i = 3; i < 7; i++) Lintel(b, At(i) + Y * high, At(i + 1) + Y * high, (ulong)(670 + i), lod);
        // An altar with ivy over one side.
        using (b.Shade(Marble)) b.Lathe([new(0.85f, floor), new(0.75f, floor + 0.12f), new(0.62f, floor + 0.2f), new(0.62f, floor + 0.85f), new(0.8f, floor + 1), new(0.8f, floor + 1.1f), new(0, floor + 1.08f)], lod == 0 ? 12 : 7, Atlas.Lime);
        Fallen(b, new(1.9f, floor, 1.6f), 0.7f, 1.5f, 681, lod); Fallen(b, new(-1.8f, floor, 1.9f), 2, 0.8f, 682, lod);
        if (lod < 2) RuinMesher.Heap(b, Atlas.Stone, new(0.4f, floor, 2.7f), 0.8f, 0.35f, 683, lod, Marble);
    }

    /// <summary>Stones on end, some still with a stone across them.</summary>
    private static void Circle(MeshBuilder b, int lod)
    {
        const int count = 12;
        const float r = 6.4f;
        for (int i = 0; i < count; i++)
        {
            float a = MathF.Tau * i / count, dice = Noise.Hash(i, 1, 701);
            using var _ = b.Push(Matrix4x4.CreateRotationY(a) * Matrix4x4.CreateTranslation(MathF.Sin(a) * r, 0, MathF.Cos(a) * r));
            if (i is 4 or 9) { Rock(b, new(0.2f, -0.12f, 0.4f), new(0.75f, 0.66f, 1.5f), (ulong)(710 + i), 0, lod); continue; }
            float high = i is 0 or 1 or 2 or 6 or 7 ? 3 : 1.7f + 1.4f * dice;
            Rock(b, new(0, high / 2 - Deep / 2, 0), new(0.72f, (high + Deep) / 2, 0.42f), (ulong)(710 + i), i is 0 or 1 or 2 or 6 or 7 ? 0 : (dice - 0.5f) * 0.3f, lod);
        }
        foreach (int i in (int[])[0, 1, 6])
        {
            float a = MathF.Tau * (i + 0.5f) / count, r1 = r * MathF.Cos(MathF.PI / count);
            using (b.Push(Matrix4x4.CreateRotationY(a) * Matrix4x4.CreateTranslation(MathF.Sin(a) * r1, 3.22f, MathF.Cos(a) * r1))) Rock(b, Vector3.Zero, new(1.78f, 0.3f, 0.5f), (ulong)(730 + i), 0, lod);
        }
        // The great gate in the middle, and the stone people left things on.
        foreach (int s in (int[])[1, -1]) Rock(b, new(s * 1.15f, 0.9f, -1.9f), new(0.6f, 3.1f, 0.5f), (ulong)(740 + s), 0, lod);
        Rock(b, new(0, 4.3f, -1.9f), new(2, 0.36f, 0.6f), 745, 0, lod);
        Rock(b, new(0, 0.3f, 1), new(1.3f, 0.45f, 0.6f), 746, 0, lod);
    }

    private static void Pyramid(MeshBuilder b, Stonework stones, Vector3 leaf, int lod)
    {
        const int tiers = 4;
        const float tall = 1.45f, first = 7.6f, back = 1.55f, stair = 1.7f;
        var stone = Skins.Of(Atlas.Stone);
        for (int i = 0; i < tiers; i++)
        {
            float half = first - i * back, low = i * tall, t = 0.8f;
            foreach (var face in Enum.GetValues<Face>())
            {
                var wall = BuildingMesher.WallOf(face, half * 2, half * 2, low);
                var part = face is Face.Left or Face.Right ? wall with { Width = wall.Width - 2 * t } : wall;
                float worn = Noise.Hash(i, (int)face, 801) * 4;
                var side = new RuinWall(part, t, [], at => tall + 0.12f - 1.3f * MathF.Max(0, Noise.Value(at * 0.45f + worn, i * 2.7f, (ulong)(802 + (int)face)) - 0.25f), _ => tall, Crumble.Steps, (ulong)(810 + i * 4 + (int)face), lod, i == 0 ? -Deep : -0.1f);
                side.Build(b, stone.Tinted(new(0.95f, 0.93f, 0.82f)), stone.Tinted(new(0.6f)), stone.Tinted(new(0.85f)));
                side.Dress(b, stones, true, 0.35f, false);
                side.Ivy(b, leaf, (ulong)(830 + i * 4 + (int)face), 0.6f, lod);
            }
            float inner = half - t + 0.05f, y = low + tall - 0.12f;
            using (b.Shade(new Vector3(0.7f, 0.72f, 0.58f))) b.Box(Atlas.Stone, new(-inner, y - 0.6f, -inner), new(inner, y, inner), Sides.Top);
        }
        // A steep stair up the front.
        int steps = lod == 0 ? 20 : lod == 1 ? 10 : 5;
        float top = tiers * tall, foot = first + 1.5f, head = first - (tiers - 1) * back - 0.1f;
        for (int i = 0; i < steps; i++)
        {
            float y = top * (i + 1) / steps, z = foot + (head - foot) * i / steps, next = foot + (head - foot) * (i + 1) / steps, chip = 0.12f * Noise.Hash(i, 3, 850);
            b.Box(Atlas.Stone, new(-stair + chip, i == 0 ? -Deep : y - top / steps - 0.02f, head), new(stair - 0.12f * Noise.Hash(i, 4, 850), y, z), Sides.Front | Sides.Left | Sides.Right);
            using (b.Shade(0.95f)) b.Box(Atlas.Stone, new(-stair + chip, y - 0.01f, next), new(stair - 0.12f * Noise.Hash(i, 4, 850), y, z), Sides.Top);
        }
        // The shrine on top has lost its roof.
        const float s = 1.75f, w = 0.5f;
        foreach (var face in Enum.GetValues<Face>())
        {
            var wall = BuildingMesher.WallOf(face, s * 2, s * 2, top - 0.12f);
            var part = face is Face.Left or Face.Right ? wall with { Width = wall.Width - 2 * w } : wall;
            Hole[] holes = face == Face.Front ? [new(-0.6f, 0.6f, 0, 2)] : [];
            var shrine = new RuinWall(part, w, holes, at => face == Face.Front ? 3 : 1.7f + 1.1f * Noise.Value(at * 0.8f, (int)face * 3, 860), _ => 2.6f, Crumble.Steps, (ulong)(861 + (int)face), lod);
            shrine.Build(b, stone.Tinted(new(0.95f, 0.93f, 0.82f)), stone.Tinted(new(0.75f)), stone.Tinted(new(0.85f)));
            shrine.Dress(b, stones, true, 0.6f);
            shrine.Ivy(b, leaf, (ulong)(870 + (int)face), 0.58f, lod);
        }
    }

    // ---------------------------------------------------------------- pieces

    /// <summary>Steps around a platform. The lowest one reaches into the ground. Returns the height of the floor.</summary>
    private static float Steps(MeshBuilder b, int count, Action<float, int> step)
    {
        using (b.Shade(new Vector3(0.97f, 0.95f, 0.88f))) for (int i = 0; i < count; i++) step(i == 0 ? -Deep : Rise * i, i);
        return Rise * count;
    }

    private static void Paving(MeshBuilder b, float x, float z, float y, int lod)
    {
        if (lod == 2) return;
        // Slabs, some of them sunk away under the grass.
        int nx = lod == 0 ? 7 : 4, nz = lod == 0 ? 12 : 6;
        for (int i = 0; i < nx; i++)
            for (int k = 0; k < nz; k++)
            {
                float x0 = -x + 2 * x * i / nx, z0 = z - 2 * z * k / nz, dice = Noise.Hash(i, k, 590);
                using (b.Shade(Marble * (0.82f + 0.2f * dice))) b.Picture(dice < 0.16f ? Atlas.Grass : Atlas.Lime, new(x0 + 0.02f, y + 0.012f, z0 - 0.02f), X * (2 * x / nx - 0.04f), -Z * (2 * z / nz - 0.04f));
            }
    }

    /// <summary>A column on a square foot. Less than a whole one ends in a slanted break.</summary>
    private static void Column(MeshBuilder b, Vector3 at, float r, float high, float share, ulong seed, int lod)
    {
        int sides = lod == 0 ? 12 : lod == 1 ? 7 : 5;
        using var _ = b.Push(Matrix4x4.CreateRotationY(Noise.Hash((int)seed, 5, 591) * 2) * Matrix4x4.CreateTranslation(at));
        using var tint = b.Shade(Marble * (0.93f + 0.1f * Noise.Hash((int)seed, 6, 591)));
        bool whole = share >= 1;
        float top = whole ? high - 0.45f : MathF.Max(0.35f, high * share);
        if (lod < 2) b.Lathe([new(r * 1.32f, 0), new(r * 1.32f, 0.14f), new(r * 1.05f, 0.26f)], sides, Atlas.Lime);
        // Drums, with a line where one stands on the other.
        int drums = lod == 0 ? Math.Max(1, (int)MathF.Round(top / 1.05f)) : 1;
        float R(float y) => r * (1 - 0.17f * y / high);
        int mark = b.Mark;
        for (int i = 0; i < drums; i++)
        {
            float y0 = top * i / drums, y1 = top * (i + 1) / drums;
            using (b.Shade(0.92f + 0.12f * Noise.Hash((int)seed, i, 592)))
                if (lod == 0) b.Lathe([new(R(y0) - 0.03f, y0), new(R(y0), y0 + 0.05f), new(R(y1), y1)], sides, Atlas.Lime); else b.Lathe([new(R(y0), y0), new(R(y1), y1)], sides, Atlas.Lime);
        }
        if (!whole)
        {
            using (b.Shade(0.82f)) b.Lathe([new(R(top) - (lod == 0 ? 0.025f : 0), top), new(0, top)], sides, Atlas.Lime);
            // Broken off at a slant.
            float slant = 0.35f + 0.4f * Noise.Hash((int)seed, 7, 592), edge = top - MathF.Min(0.5f, top * 0.4f);
            b.Reshape(mark, p => p.Y <= edge ? p : p with { Y = p.Y + (p.X / r * slant - 0.1f) * (p.Y - edge) });
            return;
        }
        b.Lathe([new(R(top), top), new(r * 1.28f, top + 0.24f)], sides, Atlas.Lime);
        using (b.Push(Matrix4x4.CreateRotationY(-Noise.Hash((int)seed, 5, 591) * 2))) b.Box(Atlas.Lime, new(-r * 1.4f, top + 0.24f, -r * 1.4f), new(r * 1.4f, high, r * 1.4f), Sides.All);
    }

    /// <summary>From the middle of one capital to the next.</summary>
    private static void Lintel(MeshBuilder b, Vector3 from, Vector3 to, ulong seed, int lod)
    {
        var d = to - from;
        float length = d.Length(), yaw = MathF.Atan2(-d.Z, d.X);
        using (b.Push(Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation((from + to) / 2)))
        using (b.Shade(Marble * (0.92f + 0.12f * Noise.Hash((int)seed, 1, 593))))
        {
            float x = length / 2 + 0.36f;
            b.Box(Atlas.Lime, new(-x, 0, -0.36f), new(x, 0.55f, 0.36f), Sides.All);
            b.Box(Atlas.Lime, new(-x, 0.55f, -0.32f), new(x, 0.9f, 0.32f), Sides.Around);
            b.Box(Atlas.Lime, new(-x - 0.06f, 0.9f, -0.46f), new(x + 0.06f, 1.05f, 0.46f), Sides.All);
            if (lod > 0) return;
            int count = Math.Max(2, (int)(length / 0.62f));
            for (int i = 0; i < count; i++)
                foreach (int s in (int[])[1, -1])
                    using (b.Shade(0.9f)) b.Box(Atlas.Lime, new(-length / 2 + length * (i + 0.5f) / count - 0.13f, 0.57f, s > 0 ? 0.32f : -0.37f), new(-length / 2 + length * (i + 0.5f) / count + 0.13f, 0.88f, s > 0 ? 0.37f : -0.32f), Sides.Around);
        }
    }

    /// <summary>A length of column on its side.</summary>
    private static void Fallen(MeshBuilder b, Vector3 at, float yaw, float length, ulong seed, int lod)
    {
        const float r = 0.42f;
        int sides = lod == 0 ? 12 : lod == 1 ? 8 : 5;
        using (b.Push(Matrix4x4.CreateTranslation(0, -length / 2, 0) * Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(at + Y * (r - 0.04f))))
        using (b.Shade(Marble * (0.85f + 0.1f * Noise.Hash((int)seed, 1, 594)))) b.Lathe([new(0, 0), new(r - 0.03f, 0), new(r, 0.04f), new(r, length - 0.04f), new(r - 0.03f, length), new(0, length)], sides, Atlas.Lime);
    }

    /// <summary>A block that nobody cut straight.</summary>
    private static void Rock(MeshBuilder b, Vector3 middle, Vector3 half, ulong seed, float lean, int lod)
    {
        Vector3 Corner(int i)
        {
            var side = new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1);
            float thin = side.Y > 0 && half.Y > half.X ? 0.86f : 1;
            var p = side * half * new Vector3(thin, 1, thin) + new Vector3(Noise.Hash(i, 1, seed) - 0.5f, Noise.Hash(i, 2, seed) - 0.5f, Noise.Hash(i, 3, seed) - 0.5f) * 0.3f * MathF.Min(1, half.Z * 2);
            p.X += lean * (p.Y + half.Y);
            return middle + p;
        }
        using var _ = b.Shade(new Vector3(0.56f, 0.55f, 0.5f) * (0.85f + 0.25f * Noise.Hash(9, 1, seed)));
        foreach (var (p, q, r, s) in ((int, int, int, int)[])[(4, 5, 7, 6), (1, 0, 2, 3), (5, 1, 3, 7), (0, 4, 6, 2), (6, 7, 3, 2), (0, 1, 5, 4)])
        {
            Vector3 a = Corner(p), c = Corner(q), d = Corner(r), e = Corner(s);
            float w = Vector3.Distance(a, c), h = Vector3.Distance(a, e), u = Noise.Hash(p, q, seed);
            // Plain: with the pattern of a wall, one stone would look like many.
            float wide = MathF.Min(1, w / 3), tall = MathF.Min(1, h / 3), x = u * (1 - wide), y = u * (1 - tall);
            Vector2 Uv(float s, float t) => Atlas.Lime.Uv(x + s * wide, y + t * tall);
            b.Triangle(a, c, d, Uv(0, 0), Uv(1, 0), Uv(1, 1)); b.Triangle(a, d, e, Uv(0, 0), Uv(1, 1), Uv(0, 1));
        }
    }
}
