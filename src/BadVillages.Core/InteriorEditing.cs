using System.Numerics;

namespace BadVillages.Core;

/// <summary>What somebody can do to rooms made by hand. Everything takes a reading and gives back a changed design.</summary>
public static class InteriorEditing
{
    private const float T = InteriorPlan.PartitionThickness, DoorHalf = InteriorPlan.DoorwayWidth / 2, Gap = 0.03f, Stick = 0.14f;

    /// <summary>Five centimetres.</summary>
    public static float Snap(float v) => MathF.Round(MathF.Round(v * 20) / 20, 2);

    // ---------------------------------------------------------------- furniture

    /// <summary>Moves a piece near a place. Close to a wall it stands against it.</summary>
    /// <param name="stick">Off for the small steps of the arrow keys, which would never get away from a wall.</param>
    public static InteriorDesign MovePiece(this InteriorReading r, int piece, Vector2 to, bool stick = true)
    {
        var p = r.Design.Furniture[piece];
        var half = InteriorReading.HalfOf(p.Model, p.Turn);
        var rooms = r.Plan.Rooms.Where(room => room.Storey == p.Storey && InteriorReading.Clamp(room.Area, to, half) is not null).ToList();
        if (rooms.Count == 0) return r.Design;
        // Walls are easier to cross when the middle of the piece decides.
        var area = rooms.MinBy(room => Vector2.DistanceSquared(to, Vector2.Clamp(to, new(room.Area.MinX, room.Area.MinZ), new(room.Area.MaxX, room.Area.MaxZ))))!.Area;
        var at = new Vector2(Settle(to.X, area.MinX + half.X, area.MaxX - half.X), Settle(to.Y, area.MinZ + half.Y, area.MaxZ - half.Y));
        return r.Design with { Furniture = Replace(r.Design.Furniture, piece, p with { X = at.X, Z = at.Y }) };

        float Settle(float v, float lo, float hi) => !stick ? Math.Clamp(MathF.Round(v, 2), lo, MathF.Max(lo, hi)) : hi - lo < 2 * Gap ? (lo + hi) / 2 : v < lo + Stick ? lo + Gap : v > hi - Stick ? hi - Gap : Snap(v);
    }

    /// <summary>A quarter turn to the left, seen from above. Something that stood against a wall still does.</summary>
    public static InteriorDesign TurnPiece(this InteriorReading r, int piece)
    {
        var p = r.Design.Furniture[piece];
        var at = r.Pieces[piece]?.At ?? new(p.X, p.Z);
        var turned = r.Design with { Furniture = Replace(r.Design.Furniture, piece, p with { Turn = (p.Turn + 1) & 3 }) };
        if (r.Pieces[piece]?.Area is { } body && r.Plan.Rooms.FirstOrDefault(x => x.Storey == p.Storey && x.Area.Contains(at)) is { Area: var room })
        {
            const float close = 0.05f;
            at = new(body.MinX - room.MinX < close ? room.MinX : room.MaxX - body.MaxX < close ? room.MaxX : at.X, body.MinZ - room.MinZ < close ? room.MinZ : room.MaxZ - body.MaxZ < close ? room.MaxZ : at.Y);
        }
        return MovePiece(r.With(turned), piece, at);
    }

    /// <summary>Adds a piece where the room has space for it, or in its middle if there is none.</summary>
    public static InteriorDesign AddPiece(this InteriorReading r, Room room, string model)
    {
        ulong seed = (ulong)r.Design.Furniture.Count;
        var added = InteriorPlanner.Place(r.Plan, room, model, seed) is { } f ? Design(f) : new PieceDesign(model, room.Storey, Snap(room.Area.Center.X), Snap(room.Area.Center.Y), 0);
        return r.Design with { Furniture = [.. r.Design.Furniture, added] };
    }

    public static InteriorDesign DeletePiece(this InteriorReading r, int piece) => r.Design with { Furniture = Without(r.Design.Furniture, piece) };

    /// <summary>Takes out what stands in a room.</summary>
    public static InteriorDesign Empty(this InteriorReading r, Room room) =>
        r.Design with { Furniture = [.. r.Design.Furniture.Where((_, i) => r.Pieces[i] is not { } f || f.Storey != room.Storey || !room.Area.Contains(f.At))] };

    /// <summary>Fills a room with what its use calls for, in place of what stands there. Every seed does it differently.</summary>
    public static InteriorDesign Furnish(this InteriorReading r, Room room, ulong seed)
    {
        var empty = r.With(r.Empty(room));
        return empty.Design with { Furniture = [.. empty.Design.Furniture, .. InteriorPlanner.Furnish(empty.Plan, room, seed).Select(Design)] };
    }

    // ---------------------------------------------------------------- rooms and walls

    public static InteriorDesign SetUse(this InteriorReading r, Room room, RoomUse use) => r.Design with { Rooms = Labels(r.Plan.Rooms.Select(x => x == room ? x with { Use = use } : x)) };

    /// <summary>Cuts a room in two, as close to its middle as goes without trouble, with a doorway. Null if the room is too small or round.</summary>
    /// <param name="alongZ">From the back to the front; otherwise from end to end.</param>
    public static InteriorDesign? AddWall(this InteriorReading r, Room room, bool alongZ)
    {
        if (r.Plan.Hall.Round || room.Use == RoomUse.Entrance || r.Design.Walls.Count >= InteriorDesign.MostWalls) return null;
        var a = room.Area;
        var (lo, hi, through) = alongZ ? (a.MinX, a.MaxX, a.Center.Y) : (a.MinZ, a.MaxZ, a.Center.X);
        float least = InteriorReading.LeastRoom + T / 2, reach = (hi - lo) / 2 - least;
        if (reach < 0) return null;
        r = r.With(r.Design with { Rooms = Labels(r.Plan.Rooms) });
        // The new part becomes a chamber, the part around the fire or the door stays what it was.
        InteriorDesign? best = null;
        int fewest = int.MaxValue;
        for (float off = 0; off <= reach; off += 0.1f)
            foreach (int side in off == 0 ? [1] : (int[])[1, -1])
            {
                float at = Snap((lo + hi) / 2 + side * off);
                if (at - lo < least || hi - at < least) continue;
                var plain = new WallDesign(room.Storey, alongZ, at, through, []);
                var first = r.With(r.Design with { Walls = [.. r.Design.Walls, plain] });
                if (first.Walls[^1] is not { } built || first.Problems.Any(p => p.Wall >= 0 && !r.Problems.Any(q => q.Wall == p.Wall))) continue;
                var design = first.AddDoorway(first.Walls.Count - 1) ?? first.Design;
                var part = first.Plan.Rooms.Where(x => x.Storey == room.Storey && room.Area.Contains(x.Area)).OrderBy(x => x.Area.Grow(0.2f).Contains(r.Plan.Door) || r.Plan.Hearth is { } fire && x.Area.Overlaps(fire.Area)).ThenBy(x => x.Area.Width * x.Area.Depth).First();
                design = design with { Rooms = Labels(first.Plan.Rooms.Select(x => x == part ? x with { Use = RoomUse.Chamber } : x)) };
                int problems = r.With(design).Problems.Count;
                if (problems >= fewest) continue;
                (best, fewest) = (design, problems);
                if (problems <= r.Problems.Count) return best;
            }
        return best;
    }

    /// <summary>Moves a wall sideways, as far as the rooms beside it let it. Everything beside it stays on its side.</summary>
    public static InteriorDesign MoveWall(this InteriorReading r, int wall, float to)
    {
        if (r.Walls[wall] is not { } p) return r.Design;
        const float least = InteriorReading.LeastRoom + T / 2;
        var beside = r.Plan.Rooms.Where(x => x.Storey == p.Storey && Along(x.Area) is var (from, end) && end > p.From + 0.01f && from < p.To - 0.01f).Select(x => Across(x.Area)).ToList();
        float lo = beside.Where(x => MathF.Abs(x.To - (p.At - T / 2)) < 0.01f).Select(x => x.From).DefaultIfEmpty(p.At).Max() + least, hi = beside.Where(x => MathF.Abs(x.From - (p.At + T / 2)) < 0.01f).Select(x => x.To).DefaultIfEmpty(p.At).Min() - least;
        if (lo > hi) return r.Design;
        float at = Math.Clamp(Snap(to), lo, hi);
        // Places that say which room is meant must not change sides.
        float Keep(float across, float along) => along < p.From || along > p.To ? across : across < p.At && across > at - 0.1f ? at - 0.1f : across > p.At && across < at + 0.1f ? at + 0.1f : across;
        return r.Design with
        {
            Walls = [.. r.Design.Walls.Select((w, i) => i == wall ? w with { At = at } : w.Storey == p.Storey && w.AlongZ != p.AlongZ ? w with { Through = Keep(w.Through, w.At) } : w)],
            Rooms = [.. r.Design.Rooms.Select(l => l.Storey != p.Storey ? l : p.AlongZ ? l with { X = Keep(l.X, l.Z) } : l with { Z = Keep(l.Z, l.X) })],
        };

        (float From, float To) Along(Rect a) => p.AlongZ ? (a.MinZ, a.MaxZ) : (a.MinX, a.MaxX);
        (float From, float To) Across(Rect a) => p.AlongZ ? (a.MinX, a.MaxX) : (a.MinZ, a.MaxZ);
    }

    /// <summary>
    /// Takes a wall out. The room keeps the use of the half with the front door, or else of the larger one. Walls that ended at this one
    /// now run on through the whole room; one that comes too close to another then goes as well.
    /// </summary>
    public static InteriorDesign DeleteWall(this InteriorReading r, int wall)
    {
        var design = r.Design with { Walls = Without(r.Design.Walls, wall), Rooms = Labels(r.Plan.Rooms.OrderByDescending(x => x.Area.Contains(r.Plan.Door)).ThenByDescending(x => x.Area.Width * x.Area.Depth)) };
        var after = r.With(design);
        // One label per room, or an old one would come back with the next wall.
        return design with { Walls = [.. design.Walls.Where((_, i) => after.Walls[i] is not null || r.Walls[i < wall ? i : i + 1] is null)], Rooms = Labels(after.Plan.Rooms) };
    }

    // ---------------------------------------------------------------- doorways and the stair

    /// <summary>One more doorway, where nothing stands in its way. Null if the wall has no place for it.</summary>
    public static InteriorDesign? AddDoorway(this InteriorReading r, int wall)
    {
        if (r.Walls[wall] is not { } p) return null;
        var (from, to) = InteriorReading.DoorRange(p);
        var solids = r.Plan.Solids(p.Storey).ToList();
        var others = r.Walls.Where((w, i) => i != wall && w is { } && w.Storey == p.Storey).Select(w => InteriorReading.Body(w!)).ToList();
        float? best = null;
        float rate = float.MaxValue;
        for (float at = from; at <= to + 1e-3f; at += 0.05f)
        {
            if (p.Doorways.Any(d => MathF.Abs(d - at) < DoorHalf * 2 + 0.1f)) continue;
            Rect Way(float deep) => p.AlongZ ? new(p.At - deep, at - DoorHalf, p.At + deep, at + DoorHalf) : new(at - DoorHalf, p.At - deep, at + DoorHalf, p.At + deep);
            if (others.Any(o => o.Overlaps(Way(T)))) continue;
            // Free floor in front of it counts most, then being close to the middle.
            float bad = solids.Count(s => s.Overlaps(Way(0.7f))) * 100 + MathF.Abs(at - (p.From + p.To) / 2);
            if (bad < rate) (best, rate) = (at, bad);
        }
        return best is { } spot ? WithDoorways(r, wall, [.. r.Design.Walls[wall].Doorways, Snap(spot)]) : null;
    }

    public static InteriorDesign MoveDoorway(this InteriorReading r, int wall, int doorway, float to)
    {
        if (r.Walls[wall] is not { } p) return r.Design;
        var (from, end) = InteriorReading.DoorRange(p);
        return from > end ? r.Design : WithDoorways(r, wall, Replace(r.Design.Walls[wall].Doorways, doorway, Math.Clamp(Snap(to), from, end)));
    }

    public static InteriorDesign DeleteDoorway(this InteriorReading r, int wall, int doorway) => WithDoorways(r, wall, Without(r.Design.Walls[wall].Doorways, doorway));

    public static InteriorDesign MovePassage(this InteriorReading r, int wing, float to)
    {
        var (from, end) = InteriorPlanner.PassageRange(r.Plan.Hall, r.Plan.Hall.Wings[wing]);
        return from > end ? r.Design : r.Design with { Passages = [.. r.Plan.Passages.Select(p => new PassageDesign(p.Wing, p.Wing == wing ? Math.Clamp(Snap(to), from, end) : p.At))] };
    }

    /// <param name="x">Where its left end should be.</param>
    public static InteriorDesign MoveStair(this InteriorReading r, float x) => r.Plan.Stair is { } s ? r.Design with { Stair = new(Snap(x), s.Area.Width, s.Up) } : r.Design;

    /// <summary>Lets the stair climb the other way.</summary>
    public static InteriorDesign TurnStair(this InteriorReading r) => r.Plan.Stair is { } s ? r.Design with { Stair = new(s.Area.MinX, s.Area.Width, -s.Up) } : r.Design;

    // ---------------------------------------------------------------- helpers

    /// <summary>The same building with another design.</summary>
    public static InteriorReading With(this InteriorReading r, InteriorDesign design) => InteriorReading.Of(r.Plan.Building, r.Plan.Stair is { } s && design.Stair is null ? design with { Stair = new(s.Area.MinX, s.Area.Width, s.Up) } : design, 0, r.Plan.Set);

    private static PieceDesign Design(Furnishing f) => new(f.Model, f.Storey, f.At.X, f.At.Y, (int)MathF.Round(f.Yaw / (MathF.PI / 2)) & 3);
    private static List<RoomLabel> Labels(IEnumerable<Room> rooms) => [.. rooms.Select(x => new RoomLabel(x.Storey, x.Area.Center.X, x.Area.Center.Y, x.Use))];
    private static InteriorDesign WithDoorways(InteriorReading r, int wall, IReadOnlyList<float> doorways) => r.Design with { Walls = Replace(r.Design.Walls, wall, r.Design.Walls[wall] with { Doorways = doorways }) };
    private static List<V> Replace<V>(IReadOnlyList<V> all, int index, V value) => [.. all.Select((v, i) => i == index ? value : v)];
    private static List<V> Without<V>(IReadOnlyList<V> all, int index) => [.. all.Where((_, i) => i != index)];
}
