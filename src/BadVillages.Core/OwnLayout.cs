using System.Numerics;

namespace BadVillages.Core;

/// <summary>Why a drawing cannot be built.</summary>
/// <param name="Room">Index of the room it is about, or -1.</param>
public sealed record OwnProblem(string Text, int Room = -1);

/// <summary>Quarter turns around the origin, then a move. The same turns as <see cref="Matrix4x4.CreateRotationY(float)"/>.</summary>
public readonly record struct Pose(int Quarters, Vector2 Move)
{
    public static Vector2 Turn(Vector2 p, int quarters) => (quarters & 3) switch { 1 => new(p.Y, -p.X), 2 => -p, 3 => new(-p.Y, p.X), _ => p };
    public Vector2 At(Vector2 p) => Turn(p, Quarters) + Move;
    public Vector2 Back(Vector2 p) => Turn(p - Move, -Quarters);
    public Rect At(Rect r) => Around(At(new Vector2(r.MinX, r.MinZ)), At(new Vector2(r.MaxX, r.MaxZ)));
    public static Rect Around(Vector2 p, Vector2 q) => new(MathF.Min(p.X, q.X), MathF.Min(p.Y, q.Y), MathF.Max(p.X, q.X), MathF.Max(p.Y, q.Y));
}

/// <summary>
/// How the rooms of an <see cref="OwnHouse"/> become a building. Rooms that together make a rectangle share one block with thin
/// walls inside and one roof over it. Blocks stand wall to wall, each with outer walls of its own, so every arrangement can be
/// built: at worst each room is a block. All coordinates are those of the drawing.
/// </summary>
public sealed class OwnLayout
{
    private const float Wall = InteriorPlan.WallThickness, Thin = InteriorPlan.PartitionThickness / 2, DoorHalf = InteriorPlan.DoorwayWidth / 2, Eps = 1e-3f;
    /// <summary>From the middle of the front door to the end of the outer wall it is in.</summary>
    private const float DoorSide = 0.8f;

    /// <param name="Rooms">Their indices.</param>
    public sealed record Block(Rect Area, IReadOnlyList<int> Rooms);

    /// <summary>A wall between two rooms that is long enough for a doorway.</summary>
    /// <param name="AlongZ">Whether it runs along Z, at x = <paramref name="At"/>.</param>
    /// <param name="From">Where the middle of a doorway can be, from here to <paramref name="To"/>.</param>
    public readonly record struct Shared(int A, int B, bool AlongZ, float At, float From, float To)
    {
        public Vector2 Spot(float along) => AlongZ ? new(At, along) : new(along, At);
        public float Closest(Vector2 p) => Math.Clamp(AlongZ ? p.Y : p.X, From, To);
        public float Distance(Vector2 p) => Vector2.Distance(p, Spot(Closest(p)));
    }

    /// <param name="Wall">Which of <see cref="Walls"/> it is in.</param>
    /// <param name="Chosen">Whether somebody asked for it, or the house needs it.</param>
    public readonly record struct Doorway(Vector2 At, Shared Wall, bool Chosen);

    /// <summary>A stretch of a room's outer wall.</summary>
    /// <param name="Out">Which way is out.</param>
    public readonly record struct Outer(int Room, Vector2 Out, float At, float From, float To)
    {
        public bool AlongZ => Out.X != 0;
        public Vector2 Spot(float along) => AlongZ ? new(At, along) : new(along, At);
        public float Length => To - From;
    }

    public required OwnHouse House { get; init; }
    public IReadOnlyList<OwnProblem> Problems { get; private init; } = [];
    public IReadOnlyList<Block> Blocks { get; private init; } = [];
    public IReadOnlyList<Shared> Walls { get; private init; } = [];
    public IReadOnlyList<Doorway> Doorways { get; private init; } = [];
    /// <summary>Outer walls that the front door can go into.</summary>
    public IReadOnlyList<Outer> DoorWalls { get; private init; } = [];
    public Vector2 Door { get; private init; }
    public Vector2 DoorOut { get; private init; }
    public int DoorRoom { get; private init; }

    /// <summary>From the drawing to the building, whose front door looks towards +Z and whose foundation has its middle at the origin.</summary>
    public Pose ToBuilding { get; private init; }
    /// <summary>Half the foundation, in the building's coordinates.</summary>
    public Vector2 Half { get; private init; }

    /// <summary>The floor of a room between its walls.</summary>
    public Rect Inside(int room) => Inside(Blocks.First(b => b.Rooms.Contains(room)).Area, House.Rooms[room].Area);

    private static Rect Inside(Rect block, Rect room) => new(
        room.MinX + (room.MinX < block.MinX + Eps ? Wall : Thin), room.MinZ + (room.MinZ < block.MinZ + Eps ? Wall : Thin),
        room.MaxX - (room.MaxX > block.MaxX - Eps ? Wall : Thin), room.MaxZ - (room.MaxZ > block.MaxZ - Eps ? Wall : Thin));

    private static OwnLayout No(OwnHouse house, params IEnumerable<OwnProblem> problems) => new() { House = house, Problems = [.. problems] };

    public static OwnLayout Read(OwnHouse house)
    {
        var areas = house.Rooms.Select(r => r.Area).ToArray();
        if (areas.Length == 0) return No(house, new OwnProblem("it has no rooms yet"));
        if (areas.Length > OwnHouse.MostRooms) return No(house, new OwnProblem($"it has more than {OwnHouse.MostRooms} rooms"));
        var problems = new List<OwnProblem>();
        for (int i = 0; i < areas.Length; i++)
        {
            var a = areas[i];
            float narrow = MathF.Min(a.Width, a.Depth), wide = MathF.Max(a.Width, a.Depth);
            if (!(narrow > OwnHouse.LeastSide - Eps)) problems.Add(new($"the {Name(i)} is narrower than {OwnHouse.LeastSide:0.0} metres", i));
            else if (narrow > OwnHouse.Span + Eps) problems.Add(new($"no roof can span the {Name(i)}, one of its sides has to be {OwnHouse.Span:0} metres or less", i));
            else if (wide > OwnHouse.LongestRoom + Eps) problems.Add(new($"the {Name(i)} is longer than {OwnHouse.LongestRoom:0} metres", i));
            for (int k = 0; k < i; k++) if (a.Overlaps(areas[k])) { problems.Add(new($"the {Name(i)} and the {Name(k)} lie on top of each other", i)); break; }
        }
        var whole = Union(areas);
        if (MathF.Max(whole.Width, whole.Depth) > OwnHouse.LongestHouse + Eps) problems.Add(new($"it is longer than {OwnHouse.LongestHouse:0} metres"));
        if (problems.Count > 0) return No(house, problems);

        var blocks = Group(areas);
        var inside = new Rect[areas.Length];
        foreach (var b in blocks) foreach (int room in b.Rooms) inside[room] = Inside(b.Area, areas[room]);
        var walls = new List<Shared>();
        for (int i = 0; i < areas.Length; i++) for (int k = i + 1; k < areas.Length; k++) if (Between(i, k) is { } wall) walls.Add(wall);

        // The front door.
        var outer = Enumerable.Range(0, areas.Length).SelectMany(i => OuterOf(areas, i, 1.5f)).Select(o => o with { From = o.From + DoorSide, To = o.To - DoorSide }).Where(o => o.Length > -Eps).ToList();
        if (outer.Count == 0) return No(house, new OwnProblem("there is no outer wall long enough for the front door"));
        (Outer Wall, float Along) door;
        if (house.Door is { } wish) door = outer.Select(o => (o, Math.Clamp(o.AlongZ ? wish.Z : wish.X, o.From, o.To))).MinBy(o => Vector2.Distance(o.o.Spot(o.Item2), wish.At));
        // People enter from the street, at the bottom of the drawing, and into the room they live in.
        else door = outer.OrderBy(o => o.Out.Y > 0 ? 0 : o.Out.X != 0 ? 1 : 2).ThenBy(o => Rank(house.Rooms[o.Room].Use)).ThenByDescending(o => o.Length).Select(o => (o, (o.From + o.To) / 2)).First();

        // The doorways somebody asked for, each in the wall it is closest to, and then whatever it takes to get everywhere.
        var ways = new List<Doorway>();
        foreach (var spot in house.Doorways)
        {
            if (walls.Count == 0) break;
            var wall = walls.MinBy(w => w.Distance(spot.At));
            var at = wall.Spot(wall.Closest(spot.At));
            if (wall.Distance(spot.At) < 0.8f && ways.All(w => w.Wall != wall || Vector2.Distance(w.At, at) > DoorHalf * 2 + 0.1f)) ways.Add(new(at, wall, true));
        }
        var reached = new HashSet<int> { door.Wall.Room };
        while (true)
        {
            while (ways.FindIndex(w => reached.Contains(w.Wall.A) != reached.Contains(w.Wall.B)) is >= 0 and var i) { reached.Add(ways[i].Wall.A); reached.Add(ways[i].Wall.B); }
            var next = walls.Where(w => reached.Contains(w.A) != reached.Contains(w.B)).OrderBy(w => Rank(house.Rooms[reached.Contains(w.A) ? w.A : w.B].Use)).ThenByDescending(w => MathF.Round(w.To - w.From, 1)).ToList();
            if (next.Count == 0) break;
            ways.Add(new(next[0].Spot((next[0].From + next[0].To) / 2), next[0], false));
        }
        for (int i = 0; i < areas.Length; i++) if (!reached.Contains(i)) problems.Add(new(Enumerable.Range(0, areas.Length).Any(k => k != i && areas[k].Grow(0.01f).Overlaps(areas[i])) ? $"there is no wall long enough for a doorway into the {Name(i)}: let it share at least 1.5 metres with another room" : $"the {Name(i)} does not touch the rest of the house: move it against another room", i));
        if (problems.Count > 0) return No(house, problems);

        int quarters = door.Wall.Out switch { { Y: > 0.5f } => 0, { X: > 0.5f } => 3, { Y: < -0.5f } => 2, _ => 1 };
        var turned = new Pose(quarters, Vector2.Zero).At(whole);
        return new OwnLayout
        {
            House = house, Blocks = blocks, Walls = walls, Doorways = ways, DoorWalls = outer,
            Door = door.Wall.Spot(door.Along), DoorOut = door.Wall.Out, DoorRoom = door.Wall.Room,
            ToBuilding = new Pose(quarters, -turned.Center), Half = new Vector2(turned.Width, turned.Depth) / 2 + new Vector2(BuildingPlan.PlinthMargin),
        };

        string Name(int room) => InteriorReading.Name(house.Rooms[room].Use);

        Shared? Between(int i, int k)
        {
            Rect a = areas[i], b = areas[k], p = inside[i], q = inside[k];
            bool alongZ = MathF.Abs(a.MaxX - b.MinX) < Eps || MathF.Abs(a.MinX - b.MaxX) < Eps, alongX = MathF.Abs(a.MaxZ - b.MinZ) < Eps || MathF.Abs(a.MinZ - b.MaxZ) < Eps;
            const float corner = 0.06f;
            float FromZ() => MathF.Max(p.MinZ, q.MinZ) + DoorHalf + corner; float ToZ() => MathF.Min(p.MaxZ, q.MaxZ) - DoorHalf - corner;
            float FromX() => MathF.Max(p.MinX, q.MinX) + DoorHalf + corner; float ToX() => MathF.Min(p.MaxX, q.MaxX) - DoorHalf - corner;
            if (alongZ && ToZ() - FromZ() > -Eps) return new(i, k, true, MathF.Abs(a.MaxX - b.MinX) < Eps ? a.MaxX : a.MinX, FromZ(), MathF.Max(FromZ(), ToZ()));
            if (alongX && ToX() - FromX() > -Eps) return new(i, k, false, MathF.Abs(a.MaxZ - b.MinZ) < Eps ? a.MaxZ : a.MinZ, FromX(), MathF.Max(FromX(), ToX()));
            return null;
        }
    }

    /// <summary>How well a room does as the one that others open into.</summary>
    private static int Rank(RoomUse use) => use switch { RoomUse.Entrance or RoomUse.Landing => 0, RoomUse.Living or RoomUse.Hall or RoomUse.Taproom => 1, RoomUse.Kitchen => 2, RoomUse.Chamber or RoomUse.Pantry => 4, _ => 3 };

    internal static Rect Union(IEnumerable<Rect> all) => all.Aggregate((r, a) => new Rect(MathF.Min(r.MinX, a.MinX), MathF.Min(r.MinZ, a.MinZ), MathF.Max(r.MaxX, a.MaxX), MathF.Max(r.MaxZ, a.MaxZ)));

    /// <summary>The parts of a room's walls with nothing in front of them.</summary>
    /// <param name="free">How far away the next wall has to be.</param>
    public static IEnumerable<Outer> OuterOf(IReadOnlyList<Rect> areas, int room, float free)
    {
        var a = areas[room];
        foreach (var way in (Vector2[])[new(0, 1), new(1, 0), new(-1, 0), new(0, -1)])
        {
            bool alongZ = way.X != 0;
            float at = way switch { { Y: > 0 } => a.MaxZ, { Y: < 0 } => a.MinZ, { X: > 0 } => a.MaxX, _ => a.MinX }, from = alongZ ? a.MinZ : a.MinX, to = alongZ ? a.MaxZ : a.MaxX;
            var strip = alongZ ? Pose.Around(new(at, from), new(at + way.X * free, to)) : Pose.Around(new(from, at), new(to, at + way.Y * free));
            foreach (var (low, high) in Without(from, to, areas.Where((b, i) => i != room && b.Overlaps(strip)).Select(b => alongZ ? (b.MinZ, b.MaxZ) : (b.MinX, b.MaxX)))) yield return new Outer(room, way, at, low, high);
        }
    }

    /// <summary>What is left of a stretch without others.</summary>
    internal static IEnumerable<(float From, float To)> Without(float from, float to, IEnumerable<(float From, float To)> others)
    {
        foreach (var (low, high) in others.OrderBy(o => o.From))
        {
            if (low - from > 0.02f) yield return (from, MathF.Min(low, to));
            from = MathF.Max(from, high);
            if (from >= to) yield break;
        }
        if (to - from > 0.02f) yield return (from, to);
    }

    // ---------------------------------------------------------------- blocks

    /// <summary>The fewest rectangles that rooms add up to, and of those the largest ones.</summary>
    private static List<Block> Group(Rect[] areas)
    {
        int n = areas.Length;
        float[] xs = [.. areas.SelectMany(a => new[] { a.MinX, a.MaxX }).Distinct().Order()], zs = [.. areas.SelectMany(a => new[] { a.MinZ, a.MaxZ }).Distinct().Order()];
        var groups = new Dictionary<int, Rect>();
        for (int x0 = 0; x0 < xs.Length; x0++) for (int x1 = x0 + 1; x1 < xs.Length; x1++)
            for (int z0 = 0; z0 < zs.Length; z0++) for (int z1 = z0 + 1; z1 < zs.Length; z1++)
            {
                var r = new Rect(xs[x0], zs[z0], xs[x1], zs[z1]);
                if (MathF.Min(r.Width, r.Depth) > OwnHouse.Span + Eps) continue;
                int mask = 0;
                float left = r.Width * r.Depth;
                bool whole = true;
                for (int i = 0; i < n && whole; i++)
                    if (areas[i].Overlaps(r)) { whole = r.Contains(areas[i]); mask |= 1 << i; left -= areas[i].Width * areas[i].Depth; }
                if (whole && mask != 0 && MathF.Abs(left) < 0.01f && Cuts(r, [.. Members(mask).Select(i => areas[i])], null)) groups[mask] = r;
            }

        // Always the first room that has no block yet; the best way to go on is the same however one got here.
        var best = new Dictionary<int, (int Count, float Size, int Group)>();
        int all = (1 << n) - 1;
        var byRoom = Enumerable.Range(0, n).Select(i => groups.Where(g => (g.Key >> i & 1) == 1).ToList()).ToArray();
        (int Count, float Size, int Group) Rest(int done)
        {
            if (done == all) return (0, 0, 0);
            if (best.TryGetValue(done, out var known)) return known;
            (int Count, float Size, int Group) result = (int.MaxValue, 0, 0);
            foreach (var (mask, r) in byRoom[BitOperations.TrailingZeroCount(~done)])
            {
                if ((mask & done) != 0) continue;
                var rest = Rest(done | mask);
                float size = rest.Size + r.Width * r.Depth * r.Width * r.Depth;
                if (rest.Count + 1 < result.Count || rest.Count + 1 == result.Count && size > result.Size) result = (rest.Count + 1, size, mask);
            }
            return best[done] = result;
        }
        var blocks = new List<Block>();
        for (int done = 0; done != all;) { int mask = Rest(done).Group; blocks.Add(new Block(groups[mask], [.. Members(mask)])); done |= mask; }
        // The largest is the main one, with the hearth, the chimney and the upper floor.
        return [.. blocks.OrderByDescending(b => b.Area.Width * b.Area.Depth)];

        IEnumerable<int> Members(int mask) => Enumerable.Range(0, n).Where(i => (mask >> i & 1) == 1);
    }

    /// <summary>Whether walls from side to side, one after the other, can divide a block into its rooms, and which.</summary>
    internal static bool Cuts(Rect block, IReadOnlyList<Rect> rooms, List<(bool AlongZ, float At, float Through)>? walls)
    {
        if (rooms.Count == 1) return true;
        foreach (bool alongZ in (bool[])[true, false])
            foreach (float at in rooms.Select(r => alongZ ? r.MaxX : r.MaxZ).Distinct().Order())
            {
                if (at > (alongZ ? block.MaxX : block.MaxZ) - Eps || rooms.Any(r => alongZ ? r.MinX < at - Eps && r.MaxX > at + Eps : r.MinZ < at - Eps && r.MaxZ > at + Eps)) continue;
                walls?.Add((alongZ, at, alongZ ? block.Center.Y : block.Center.X));
                // Any wall from side to side will do: if the whole can be divided, so can both its parts.
                return Cuts(alongZ ? block with { MaxX = at } : block with { MaxZ = at }, [.. rooms.Where(r => alongZ ? r.MaxX < at + Eps : r.MaxZ < at + Eps)], walls)
                    && Cuts(alongZ ? block with { MinX = at } : block with { MinZ = at }, [.. rooms.Where(r => alongZ ? r.MinX > at - Eps : r.MinZ > at - Eps)], walls);
            }
        return false;
    }

    /// <summary>The house in its yard after its drawing has changed: whatever was drawn at some place is still there.</summary>
    public static YardBuilding Moved(YardBuilding b, Pose before, OwnLayout after, string model)
    {
        const float degree = MathF.PI / 180;
        static Vector2 Turn(Vector2 p, float degrees) => new(p.X * MathF.Cos(degrees * degree) + p.Y * MathF.Sin(degrees * degree), -p.X * MathF.Sin(degrees * degree) + p.Y * MathF.Cos(degrees * degree));
        float turn = b.Turn + 90 * (before.Quarters - after.ToBuilding.Quarters);
        var at = new Vector2(b.X, b.Z) + Turn(before.Move, b.Turn) - Turn(after.ToBuilding.Move, turn);
        return new YardBuilding(model, MathF.Round(at.X, 3), MathF.Round(at.Y, 3), MathF.Round(MathF.IEEERemainder(turn, 360), 2));
    }
}
