using System.Numerics;

namespace BadVillages.Core;

/// <summary>What homes look like from above.</summary>
public enum HomeShape
{
    /// <summary>Plain rectangles. The shape of recipes from before there was a choice.</summary>
    Rectangles,
    /// <summary>Some plain, some with one wing or two.</summary>
    Mixed,
    L, T, U,
    /// <summary>A lower piece at one end.</summary>
    Annex,
    /// <summary>What somebody drew: <see cref="VillageRecipe.Designs"/>.</summary>
    Drawn,
}

/// <summary>One rectangle of a drawn house, in metres. X runs along the street and Z towards it.</summary>
public readonly record struct Block(float X, float Z, float Width, float Depth);

/// <summary>A one-storey part of a house that stands against a wall of its hall, with a gable at the far end.</summary>
/// <param name="Along">Its middle on the hall's X for a wing at the front or back, on the hall's Z for one at an end.</param>
/// <param name="Hall">Its own coordinates: +X points away from the main hall, which its left end leans against.</param>
public sealed record Wing(Face Side, float Along, HallPlan Hall)
{
    public bool AtEnd => Side is Face.Left or Face.Right;
    /// <summary>Only in own houses: the ground it covers, which may be anywhere beside the others. It has all four walls, and Side only says which way it looks.</summary>
    public Rect? Box { get; init; }
    /// <summary>With a box: which block its left end leans against, 0 being the main hall, or -1.</summary>
    public int Joins { get; init; } = -1;

    /// <summary>The ground it covers, in the coordinates of the main hall.</summary>
    public Rect Area(HallPlan main)
    {
        if (Box is { } box) return box;
        float half = Hall.Depth / 2, length = Hall.Width;
        return Side switch
        {
            Face.Front => new(Along - half, main.Depth / 2, Along + half, main.Depth / 2 + length),
            Face.Back => new(Along - half, -main.Depth / 2 - length, Along + half, -main.Depth / 2),
            Face.Right => new(main.Width / 2, Along - half, main.Width / 2 + length, Along + half),
            _ => new(-main.Width / 2 - length, Along - half, -main.Width / 2, Along + half),
        };
    }

    /// <summary>Its floor between the walls. The one it shares belongs to the main hall.</summary>
    public Rect Inside(HallPlan main)
    {
        const float t = InteriorPlan.WallThickness;
        var a = Area(main);
        if (Box is not null) return a.Grow(-t);
        return Side switch
        {
            Face.Front => new(a.MinX + t, a.MinZ, a.MaxX - t, a.MaxZ - t), Face.Back => new(a.MinX + t, a.MinZ + t, a.MaxX - t, a.MaxZ),
            Face.Right => new(a.MinX, a.MinZ + t, a.MaxX - t, a.MaxZ - t), _ => new(a.MinX + t, a.MinZ + t, a.MaxX, a.MaxZ - t),
        };
    }

    /// <summary>From its own coordinates to those of the main hall.</summary>
    public Matrix4x4 ToMain(HallPlan main)
    {
        var c = Area(main).Center;
        float turn = Side switch { Face.Front => -MathF.PI / 2, Face.Back => MathF.PI / 2, Face.Right => 0, _ => MathF.PI };
        return Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(c.X, 0, c.Y);
    }

    /// <summary>
    /// Its roof, carried on until it runs into the main one. Both have straight slopes, so the valley between them is a straight line.
    /// Below an upper storey and at the ends of the hall it stops at the wall.
    /// </summary>
    internal RoofShape Roof(HallPlan main, int lod)
    {
        var own = BuildingMesher.RoofOf(Hall);
        if (AtEnd || main.Storeys > 1) return own with { Join = Vector2.Zero };
        var other = BuildingMesher.RoofOf(main);
        // A sagging ridge makes the slope below it flatter, as far as the level of detail shows it.
        float sag = lod == 0 || lod == 1 && MathF.Abs(main.Sag) > 0.12f ? main.Sag * (1 - Along * Along / (other.HalfLength * other.HalfLength)) : 0;
        float slope = main.Pitch - sag / other.HalfSpan;
        float rise = own.Thickness - other.Thickness;
        return own with { Join = new((own.EaveY + rise - other.EaveY) / slope - other.Overhang, (own.RidgeY - own.EaveY) / slope + 0.04f) };
    }
}

/// <summary>Gives halls their wings, rolled or drawn.</summary>
public static class HouseShapes
{
    public const float LeastWing = 2.8f;

    /// <summary>Adds the wings of a shape to a finished house, with random numbers of their own, so the hall itself stays what it was.</summary>
    internal static HallPlan Roll(HallPlan hall, HomeShape shape, ulong seed)
    {
        if (shape is HomeShape.Rectangles or HomeShape.Drawn || hall.Round) return hall;
        var rng = new Rng(Rng.Key(seed, 6000));
        float roll = rng.Value();
        if (shape == HomeShape.Mixed) shape = roll < 0.34f ? HomeShape.Rectangles : roll < 0.62f ? HomeShape.L : roll < 0.78f ? HomeShape.T : roll < 0.88f ? HomeShape.U : HomeShape.Annex;
        if (shape == HomeShape.Rectangles) return hall;

        float door = hall.Openings[0].Along, end = rng.Chance(0.5f) ? 1 : -1, wide = Math.Clamp(hall.Depth * rng.Range(0.60f, 0.76f), LeastWing, 4.6f), length = rng.Range(2.8f, 4.4f);
        bool front = rng.Chance(0.5f);
        if (shape == HomeShape.Annex) return Add(hall, [new(end > 0 ? Face.Right : Face.Left, 0, MathF.Min(wide, hall.Depth - 1), length * 0.85f)], rng);
        float edge = hall.Width / 2 - wide / 2;
        if (shape == HomeShape.U)
        {
            wide = Math.Clamp(MathF.Min(wide, (hall.Width - 2.8f) / 2), LeastWing, 4);
            edge = hall.Width / 2 - wide / 2;
            if (hall.Width - 2 * wide < 1.8f) shape = HomeShape.L;
        }
        bool Free(float along) => MathF.Abs(along - door) > wide / 2 + Gap(hall);
        float[] places = shape switch { HomeShape.U => [edge, -edge], HomeShape.T => [hall.Width * 0.08f * rng.Signed()], _ => [end * edge] };
        // At the front only where the door stays free, on the other end if need be.
        if (front && shape == HomeShape.L && !Free(places[0]) && Free(-places[0])) places[0] *= -1;
        var side = front && places.All(Free) ? Face.Front : Face.Back;
        // Upstairs one gets along the back wall. Where the doorways leave no room for that, the wing goes to the end of the house.
        if (side == Face.Back && hall.Storeys > 1 && StairRoom(hall.Width, places.Select(p => (p, wide))) < LeastStair) return Add(hall, [new(end > 0 ? Face.Right : Face.Left, 0, MathF.Min(wide, hall.Depth - 1), length * 0.85f)], rng);
        return Add(hall, [.. places.Select(p => new Place(side, p, wide, length))], rng);
    }

    /// <summary>The longest stretch of the back wall that is left for a stair when every wing there has its doorway where it is least in the way.</summary>
    internal static float StairRoom(float hallWidth, IEnumerable<(float Along, float Wide)> backWings)
    {
        const float t = InteriorPlan.WallThickness, half = InteriorPlan.DoorwayWidth / 2 + 0.12f;
        float end = hallWidth / 2 - t;
        var ways = backWings.Select(w => (Low: MathF.Max(w.Along - w.Wide / 2 + t, -end) + half, High: MathF.Min(w.Along + w.Wide / 2 - t, end) - half)).ToList();
        float best = 0;
        for (int choice = 0; choice < 1 << ways.Count; choice++)
        {
            float from = -end;
            foreach (float at in ways.Select((w, i) => (choice >> i & 1) == 0 ? w.Low : w.High).Order().Append(end + half)) { best = MathF.Max(best, at - half - from); from = at + half; }
        }
        return best;
    }

    /// <summary>What a stair takes, with the step before it.</summary>
    internal const float LeastStair = 3.5f;

    /// <summary>From the middle of the door to the nearest wing.</summary>
    internal static float Gap(HallPlan hall) => hall.Porch ? 1.75f : 1.25f;

    /// <param name="Wide">Along the wall it leans against.</param>
    public readonly record struct Place(Face Side, float Along, float Wide, float Length);

    internal static HallPlan Add(HallPlan hall, IReadOnlyList<Place> places, Rng rng)
    {
        var s = hall.Style;
        var wings = new List<Wing>();
        foreach (var p in places)
        {
            bool atEnd = p.Side is Face.Left or Face.Right;
            // A hip would leave a wing at the end of the hall without a roof to lean on.
            if (atEnd || hall.Storeys == 1 && MathF.Abs(p.Along) + p.Wide / 2 > hall.Width / 2 * (1 - hall.Hip * 0.6f) - 0.2f) hall = hall with { Hip = 0 };
            float wide = p.Wide, along = p.Along;
            if (atEnd && hall.Storeys == 1)
            {
                // Lower than the hall's roof all along, so one slides under the other.
                float room = s.Flat ? hall.Depth / 2 : hall.Depth / 2 - (s.RoofThickness + 0.05f) / hall.Pitch, low = MathF.Max(along - wide / 2, -room), high = MathF.Min(along + wide / 2, room);
                (wide, along) = (high - low, (low + high) / 2);
            }
            float overhang = MathF.Max(0.15f, MathF.Min(s.Overhang, s.GableOverhang + 0.05f));
            float highest = hall.Storeys == 1 ? hall.RidgeHeight - 0.3f : hall.TopHeight - s.Overhang * hall.Pitch - s.RoofThickness - 0.15f;
            float pitch = s.Flat ? 0 : MathF.Max(0.3f, MathF.Min(hall.Pitch, (highest - hall.WallHeight) / (wide / 2)));
            int nx = Math.Max(1, (int)MathF.Round(p.Length / 1.9f)), nz = wide > 4 ? 2 : 1;
            var kind = hall.Openings.Any(o => o.Kind == OpeningKind.ShutteredWindow) ? OpeningKind.ShutteredWindow : OpeningKind.Window;
            float chance = s.OpenFire ? 0.4f : 0.7f;
            var openings = new List<Opening>();
            foreach (var face in (Face[])[Face.Right, Face.Front, Face.Back])
                for (int i = 0, n = face == Face.Right ? nz : nx; i < n; i++)
                {
                    float width = face == Face.Right ? wide : p.Length, at = ((i + 0.5f) / n - 0.5f) * width;
                    // Not in the corner beside the hall, where its eaves are.
                    float fromHall = face == Face.Front ? at + width / 2 : width / 2 - at;
                    if ((face == Face.Right || fromHall > 0.9f + s.Overhang) && (rng.Chance(chance) || face == Face.Right && nz == 1)) openings.Add(new Opening(face, 0, at, 0.95f, 0.85f, 0.95f, kind));
                }
            wings.Add(new Wing(p.Side, along, new HallPlan
            {
                Width = p.Length, Depth = wide, WallHeight = hall.WallHeight, Pitch = pitch, BaysX = nx, BaysZ = nz, Openings = openings,
                Style = s with { Overhang = overhang, Props = false, OpenFire = false, Walls = hall.WallsOf(0) },
                Facade = hall.Facade with { Dormers = [], Finials = false, Shields = false, FlowerBoxes = false, StoneGround = false },
            }));
        }
        return hall with
        {
            Wings = wings, Openings = [.. hall.Openings.Where(o => !wings.Any(w => Covers(w, hall, o)))],
            Facade = hall.Facade with { Dormers = [.. hall.Facade.Dormers.Where(x => !wings.Any(w => w.Side == Face.Front && MathF.Abs(w.Along - x) < w.Hall.Depth / 2 + 1.1f))] },
        };
    }

    /// <summary>Whether a wing or its roof is in front of a window.</summary>
    private static bool Covers(Wing w, HallPlan hall, Opening o)
    {
        if (o.Face != w.Side || o.Kind == OpeningKind.Door) return false;
        float at = o.Face is Face.Front or Face.Left ? o.Along : -o.Along, reach = w.Hall.Depth / 2 + o.Width / 2 + 0.5f;
        if (o.Storey == 0) return MathF.Abs(at - w.Along) < reach + 0.1f;
        float sill = o.Storey * hall.WallHeight + o.Sill;
        return MathF.Abs(at - w.Along) < reach + w.Hall.Style.Overhang && w.Hall.RidgeHeight + w.Hall.Style.RoofThickness > sill - 0.1f;
    }

    // ---------------------------------------------------------------- drawn houses

    private const float Cell = 0.5f, LeastDoor = 2;
    public const float LongestSide = 20, DeepestHall = 7.5f;

    /// <summary>What a drawing becomes: a hall with wings, or the reason why it cannot be built.</summary>
    /// <param name="Turned">Whether the ridge runs away from the street. The hall is then turned a quarter: what the drawing has on its right is at the back.</param>
    public sealed record Design(float Width, float Depth, IReadOnlyList<Place> Wings, bool Turned, string? Problem, bool Lost)
    {
        /// <summary>The middle of the hall in the drawing.</summary>
        public Vector2 Middle { get; init; }
        /// <summary>From the hall's own X and Z to those of the drawing.</summary>
        public Vector2 ToDrawing(Vector2 p) => Middle + (Turned ? new Vector2(-p.Y, p.X) : p);
    }

    public static Design Read(IReadOnlyList<Block> blocks)
    {
        static Design No(string why) => new(0, 0, [], false, why, false);
        if (blocks.Count == 0) return No("nothing is drawn");
        float x0 = blocks.Min(b => b.X - b.Width / 2), z0 = blocks.Min(b => b.Z - b.Depth / 2), x1 = blocks.Max(b => b.X + b.Width / 2), z1 = blocks.Max(b => b.Z + b.Depth / 2);
        if (x1 - x0 > LongestSide + 0.01f || z1 - z0 > LongestSide + 0.01f) return No($"it is longer than {LongestSide:0} metres");
        int nx = (int)MathF.Round((x1 - x0) / Cell), nz = (int)MathF.Round((z1 - z0) / Cell);
        var cells = new bool[nx, nz];
        foreach (var b in blocks)
            for (int x = 0; x < nx; x++)
                for (int z = 0; z < nz; z++)
                    if (MathF.Abs(x0 + (x + 0.5f) * Cell - b.X) < b.Width / 2 && MathF.Abs(z0 + (z + 0.5f) * Cell - b.Z) < b.Depth / 2) cells[x, z] = true;

        // The largest rectangle a roof can span is the hall.
        int span = (int)(DeepestHall / Cell);
        var hall = Largest(nx, nz, (x, z) => cells[x, z], r => MathF.Min(r.W, r.D) <= span && MathF.Max(r.W, r.D) * Cell >= 6 && MathF.Min(r.W, r.D) * Cell >= 4.5f);
        if (hall is not { } h) return No("no part of it is at least 6 by 4.5 metres");
        bool turned = h.D > h.W;
        var middle = new Vector2(x0 + (h.X + h.W / 2f) * Cell, z0 + (h.Z + h.D / 2f) * Cell);
        if (turned)
        {
            // Turned so that the left of the drawing is the front.
            var other = new bool[nz, nx];
            for (int x = 0; x < nx; x++) for (int z = 0; z < nz; z++) other[z, nx - 1 - x] = cells[x, z];
            (cells, h, nx, nz) = (other, new Box(h.Z, nx - h.X - h.W, h.D, h.W), nz, nx);
        }
        Clear(h);
        var wings = new List<Place>();
        var taken = new List<Box>();
        int least = (int)MathF.Ceiling(LeastWing / Cell);
        float middleX = h.X + h.W / 2f, middleZ = h.Z + h.D / 2f;
        while (true)
        {
            Box? best = null; Face side = default;
            foreach (var face in Enum.GetValues<Face>())
            {
                bool Leans(Box r) => (face switch
                {
                    Face.Front => r.Z == h.Z + h.D && r.X >= h.X && r.X + r.W <= h.X + h.W, Face.Back => r.Z + r.D == h.Z && r.X >= h.X && r.X + r.W <= h.X + h.W,
                    Face.Right => r.X == h.X + h.W && r.Z >= h.Z && r.Z + r.D <= h.Z + h.D, _ => r.X + r.W == h.X && r.Z >= h.Z && r.Z + r.D <= h.Z + h.D,
                }) && (face is Face.Front or Face.Back ? r.W >= least && r.D >= 4 && r.W <= span : r.D >= least && r.W >= 4 && r.D <= span)
                    // Two wings need air between them for their eaves.
                    && taken.All(t => r.X >= t.X + t.W + 2 || t.X >= r.X + r.W + 2 || r.Z >= t.Z + t.D + 2 || t.Z >= r.Z + r.D + 2);
                if (Largest(nx, nz, (x, z) => cells[x, z], Leans) is { } found && (best is null || found.W * found.D > best.Value.W * best.Value.D)) (best, side) = (found, face);
            }
            if (best is not { } w) break;
            Clear(w); taken.Add(w);
            wings.Add(side is Face.Front or Face.Back ? new(side, (w.X + w.W / 2f - middleX) * Cell, w.W * Cell, w.D * Cell) : new(side, (w.Z + w.D / 2f - middleZ) * Cell, w.D * Cell, w.W * Cell));
        }
        bool lost = false;
        foreach (bool cell in cells) lost |= cell;
        var design = new Design(h.W * Cell, h.D * Cell, wings, turned, null, lost) { Middle = middle };
        return DoorPlace(design).Room < LeastDoor ? No("the wings leave no room for a door towards " + (turned ? "the left" : "the street")) : design;

        void Clear(Box r) { for (int x = r.X; x < r.X + r.W; x++) for (int z = r.Z; z < r.Z + r.D; z++) cells[x, z] = false; }
    }

    private readonly record struct Box(int X, int Z, int W, int D);

    private static Box? Largest(int nx, int nz, Func<int, int, bool> full, Func<Box, bool> allowed)
    {
        // How many full cells lie from each one towards +Z.
        var run = new int[nx, nz];
        for (int x = 0; x < nx; x++) for (int z = nz - 1; z >= 0; z--) run[x, z] = full(x, z) ? 1 + (z + 1 < nz ? run[x, z + 1] : 0) : 0;
        Box? best = null;
        for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
                for (int w = 1, deep = int.MaxValue; x + w <= nx && (deep = Math.Min(deep, run[x + w - 1, z])) > 0; w++)
                    for (int d = deep; d > 0 && w * d > (best is { } b ? b.W * b.D : 0); d--)
                        if (new Box(x, z, w, d) is var r && allowed(r)) { best = r; break; }
        return best;
    }

    /// <summary>The middle of the longest stretch of front wall without a wing, and how long it is.</summary>
    public static (float Along, float Room) DoorPlace(Design d)
    {
        var walls = d.Wings.Where(w => w.Side == Face.Front).OrderBy(w => w.Along).ToList();
        float from = -d.Width / 2;
        (float, float) best = (0, 0);
        foreach (var (low, high) in walls.Select(w => (w.Along - w.Wide / 2, w.Along + w.Wide / 2)).Append((d.Width / 2, d.Width / 2)))
        {
            if (low - from > best.Item2) best = ((low + from) / 2, low - from);
            from = high;
        }
        return best;
    }
}

/// <summary>One drawn house: rectangles that may overlap. Their union is what counts.</summary>
public sealed record HouseDesign(IReadOnlyList<Block> Blocks)
{
    public const int MostBlocks = 12;
    public bool Equals(HouseDesign? other) => other is not null && Blocks.SequenceEqual(other.Blocks);
    public override int GetHashCode() => Blocks.Count == 0 ? 0 : Blocks[0].GetHashCode() ^ Blocks.Count;
}

/// <summary>The drawn houses of a recipe, compared by what is in them.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(Converter))]
public readonly struct HouseDesigns(IReadOnlyList<HouseDesign> all) : IEquatable<HouseDesigns>
{
    public const int Most = 8;
    private readonly IReadOnlyList<HouseDesign>? _all = all;
    public IReadOnlyList<HouseDesign> All => _all ?? [];
    public bool Equals(HouseDesigns other) => All.SequenceEqual(other.All);
    public override bool Equals(object? o) => o is HouseDesigns d && Equals(d);
    public override int GetHashCode() => All.Count == 0 ? 0 : All[0].GetHashCode() ^ All.Count;

    /// <summary>On half-metre lines and of sensible sizes. Throws if a number is none.</summary>
    internal HouseDesigns Checked()
    {
        if (All.Count > Most) throw new FormatException($"A recipe can have at most {Most} drawn houses.");
        foreach (var d in All)
        {
            if (d?.Blocks is null) throw new FormatException("A drawn house has no blocks.");
            if (d.Blocks.Count > HouseDesign.MostBlocks) throw new FormatException($"A drawn house can have at most {HouseDesign.MostBlocks} rectangles.");
            if (d.Blocks.Any(b => !float.IsFinite(b.X + b.Z + b.Width + b.Depth))) throw new FormatException("A drawn house has a size that is not a number.");
        }
        return new([.. All.Select(d => new HouseDesign([.. d.Blocks.Select(Snap)]))]);
    }

    private static Block Snap(Block b)
    {
        static float Half(float v) => MathF.Round(v * 2) / 2;
        const float most = HouseShapes.LongestSide;
        float x0 = Half(Math.Clamp(b.X - b.Width / 2, -most, most)), x1 = Half(Math.Clamp(b.X + b.Width / 2, -most, most)), z0 = Half(Math.Clamp(b.Z - b.Depth / 2, -most, most)), z1 = Half(Math.Clamp(b.Z + b.Depth / 2, -most, most));
        return new Block((x0 + x1) / 2, (z0 + z1) / 2, MathF.Abs(x1 - x0), MathF.Abs(z1 - z0));
    }

    private sealed class Converter : System.Text.Json.Serialization.JsonConverter<HouseDesigns>
    {
        public override HouseDesigns Read(ref System.Text.Json.Utf8JsonReader reader, Type type, System.Text.Json.JsonSerializerOptions options) => new(System.Text.Json.JsonSerializer.Deserialize<List<HouseDesign>>(ref reader, options) ?? []);
        public override void Write(System.Text.Json.Utf8JsonWriter writer, HouseDesigns value, System.Text.Json.JsonSerializerOptions options) => System.Text.Json.JsonSerializer.Serialize(writer, value.All, options);
    }
}
