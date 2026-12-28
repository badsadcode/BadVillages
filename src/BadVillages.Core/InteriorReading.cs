using System.Numerics;

namespace BadVillages.Core;

/// <summary>Something that will bother whoever walks into rooms made by hand. They are built all the same.</summary>
/// <param name="Piece">Index of the furniture in the design, or -1.</param>
/// <param name="Wall">Index of the wall in the design, or -1.</param>
public sealed record InteriorProblem(string Text, int Piece = -1, int Wall = -1);

/// <summary>
/// An <see cref="InteriorDesign"/> fitted to a building. A house can change under its design, with another seed or style, so
/// everything is moved to where it fits, and what fits nowhere is left out and reported.
/// </summary>
public sealed class InteriorReading
{
    /// <summary>Metres a room has to keep on both sides of a wall.</summary>
    public const float LeastRoom = 0.8f;
    private const float T = InteriorPlan.PartitionThickness, DoorHalf = InteriorPlan.DoorwayWidth / 2, Corner = 0.05f;

    public required InteriorDesign Design { get; init; }
    public required InteriorPlan Plan { get; init; }
    /// <summary>What became of each wall of the design; null if it has no place.</summary>
    public required IReadOnlyList<Partition?> Walls { get; init; }
    /// <summary>What became of each piece of furniture in the design; null if it has no place.</summary>
    public required IReadOnlyList<Furnishing?> Pieces { get; init; }
    public required IReadOnlyList<InteriorProblem> Problems { get; init; }

    /// <param name="seed">For what a design does not say, like the stair of a house that has only now grown an upper floor.</param>
    /// <param name="set">What rooms are furnished with when somebody asks for that.</param>
    public static InteriorReading Of(BuildingPlan building, InteriorDesign design, ulong seed, FurnitureSet? set = null)
    {
        var hall = building.Hall;
        if (building.Own is { } own) design = own.Fit(design);
        var plan = new InteriorPlan { Building = building, Door = InteriorPlanner.DoorOf(building), Set = set };
        plan.Rooms.AddRange(Undivided(building));
        var problems = new List<InteriorProblem>();

        var walls = new Partition?[design.Walls.Count];
        for (int i = 0; i < walls.Length; i++)
        {
            walls[i] = Cut(plan, design.Walls[i]);
            if (walls[i] is null) problems.Add(new("An inner wall does not fit in here and is left out", Wall: i));
        }
        for (int i = 0; i < plan.Rooms.Count; i++)
        {
            var room = plan.Rooms[i];
            foreach (var label in design.Rooms)
                if (label.Storey == room.Storey && room.Use != RoomUse.Entrance && room.Area.Contains(new Vector2(label.X, label.Z))) { plan.Rooms[i] = room with { Use = label.Use }; break; }
        }

        plan.Hearth = building.Kind switch
        {
            BuildingKind.Smithy => InteriorPlanner.ForgeFire(hall),
            BuildingKind.House when hall.Round => InteriorPlanner.HutFire(),
            // Not every own house has a place for one.
            BuildingKind.House when building.Own is not null && hall is { ChimneyX: null, Style.OpenFire: false } => null,
            BuildingKind.House or BuildingKind.Tavern => hall.ChimneyX is { } chimney ? InteriorPlanner.Fireplace(chimney, BehindTheFire(plan, chimney)) : InteriorPlanner.LongFire(hall),
            _ => null,
        };
        for (int i = 0; building.Own is null && i < hall.Wings.Count; i++)
        {
            var (from, to) = InteriorPlanner.PassageRange(hall, hall.Wings[i]);
            float at = design.Passages.Where(p => p.Wing == i).Select(p => p.At).DefaultIfEmpty((from + to) / 2).First();
            plan.Passages.Add((i, Within(at, from, to)));
        }
        if (building.Kind == BuildingKind.Keep) plan.Higher.AddRange(KeepMesher.Flights(hall).Skip(1));
        if (hall.Storeys > 1) plan.Stair = design.Stair is { } s ? Fit(hall, s) : InteriorPlanner.Plan(building, seed, set).Stair;

        var pieces = new Furnishing?[design.Furniture.Count];
        var walks = new RoomWalk?[hall.Storeys];
        for (int i = 0; i < pieces.Length; i++)
        {
            var p = design.Furniture[i];
            if (Fit(plan, p) is not var (at, area)) { problems.Add(new($"No room here for the {Furniture.Label(p.Model)}, so it is left out", i)); continue; }
            float yaw = p.Turn == 3 ? -MathF.PI / 2 : p.Turn * MathF.PI / 2;
            pieces[i] = new Furnishing(p.Model, p.Storey, at, yaw, area, UseOf(p.Model, at, yaw, 0));
            plan.Furnishings.Add(pieces[i]!);
        }
        Judge();
        return new InteriorReading { Design = design, Plan = plan, Walls = walls, Pieces = pieces, Problems = problems };

        void Judge()
        {
            var swing = InteriorPlanner.DoorSwing(building);
            var ways = plan.Doorways().ToList();
            var openings = Openings(building).ToList();
            for (int i = 0; i < walls.Length; i++)
            {
                if (walls[i] is not { } w) continue;
                var body = Body(w);
                string? why = w.Storey == 0 && body.Overlaps(swing) ? "stands behind the front door"
                    : plan.Hearth is { } fire && (w.Storey == 0 && body.Overlaps(fire.Area) || hall.ChimneyX is not null && body.Overlaps(Rect.Around(new(fire.ChimneyX, 0), new(0.36f)))) ? "runs through the chimney"
                    : plan.Flights.Any(s => s.From == w.Storey && body.Overlaps(s.Area) || s.From == w.Storey - 1 && body.Overlaps(s.Hole)) ? "runs through the stair"
                    : openings.Any(o => o.Storey == w.Storey && o.Area.Overlaps(w.AlongZ ? body with { MinZ = body.MinZ - 0.05f, MaxZ = body.MaxZ + 0.05f } : body with { MinX = body.MinX - 0.05f, MaxX = body.MaxX + 0.05f })) ? "ends in a window or a door"
                    : ways.Any(d => d.Storey == w.Storey && d.Area.Overlaps(body) && !Own(w, d.Area)) ? "blocks a doorway" : null;
                if (why is not null) problems.Add(new($"An inner wall {why}", Wall: i));
            }
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i] is not { } f) continue;
                string name = Furniture.Label(f.Model);
                var body = f.Area.Grow(-0.01f);
                if (f.Storey == 0 && body.Overlaps(swing)) problems.Add(new($"In the way of the front door: the {name}", i));
                else if (ways.Any(d => d.Storey == f.Storey && d.Area.Overlaps(body))) problems.Add(new($"In a doorway: the {name}", i));
                else if (plan.Hearth is { } fire && body.Overlaps(f.Storey == 0 ? fire.Area : Rect.Around(new(fire.ChimneyX, 0), new(hall.ChimneyX is null ? 0 : 0.36f)))) problems.Add(new($"In the {(f.Storey == 0 ? "fire" : "chimney")}: the {name}", i));
                else if (plan.Flights.FirstOrDefault(s => s.From == f.Storey && body.Overlaps(s.Area) || s.From == f.Storey - 1 && body.Overlaps(s.Hole)) is { } stair) problems.Add(new($"{(f.Storey == stair.From ? "Under" : "Above")} the stair: the {name}", i));
                for (int k = 0; k < i; k++)
                    if (pieces[k] is { } other && other.Storey == f.Storey && other.Area.Overlaps(body)) { problems.Add(new($"In each other: the {Furniture.Label(other.Model)} and the {name}", i)); break; }
            }
            // On foot from the front door, as far as one gets.
            for (int storey = 0; storey < hall.Storeys; storey++)
            {
                var start = storey == 0 ? plan.Door : plan.To(storey)!.Head;
                var walk = walks[storey] = new RoomWalk(plan, storey, start);
                if (!walk.Near(start)) { problems.Add(new(storey == 0 ? "Nobody gets past the front door" : "Nobody gets off the stair upstairs")); return; }
                var shut = plan.Rooms.Where(r => r.Storey == storey && !Reached(walk, r.Area)).ToList();
                foreach (var room in shut) problems.Add(new($"No way into the {Name(room.Use)}{(storey > 0 ? " upstairs" : "")}"));
                for (int i = 0; i < pieces.Length; i++)
                {
                    if (pieces[i] is not { } f || f.Storey != storey || shut.Any(r => r.Area.Contains(f.At))) continue;
                    // From its front if possible, else from any side.
                    var from = Enumerable.Range(0, 4).Select(side => UseOf(f.Model, f.At, f.Yaw, side)).Where(p => walk.Near(p)).Select(p => (Vector2?)p).FirstOrDefault();
                    if (from is not { } use) { problems.Add(new($"Nobody gets to the {Furniture.Label(f.Model)}", i)); continue; }
                    if (use == f.Use) continue;
                    int at = plan.Furnishings.IndexOf(f);
                    plan.Furnishings[at] = pieces[i] = f with { Use = use };
                }
                if (plan.To(storey + 1) is { } up && !walk.Near(up.Foot)) { problems.Add(new("Nobody gets to the stair")); return; }
            }
        }
    }

    public static string Name(RoomUse use) => use == RoomUse.Living ? "living room" : use == RoomUse.Store ? "store room" : use == RoomUse.Hall ? "great hall" : use.ToString().ToLowerInvariant();

    /// <summary>The floor a wall stands on.</summary>
    public static Rect Body(Partition p) => p.AlongZ ? new Rect(p.At - T / 2, p.From, p.At + T / 2, p.To) : new Rect(p.From, p.At - T / 2, p.To, p.At + T / 2);

    /// <summary>Where the middle of a doorway can be along a wall.</summary>
    public static (float From, float To) DoorRange(Partition p) => (p.From + DoorHalf + Corner, p.To - DoorHalf - Corner);

    /// <summary>Windows and doors in the outer walls, a little deeper than the walls, without the ones high up that no wall can reach.</summary>
    public static IEnumerable<(int Storey, Rect Area, bool Door)> Openings(BuildingPlan building)
    {
        var hall = building.Hall;
        foreach (var o in hall.Openings.Where(o => o.Storey < hall.Storeys && o.Kind != OpeningKind.Loft)) yield return (o.Storey, Spot(hall, o, Matrix4x4.Identity), o.Kind is OpeningKind.Door or OpeningKind.BarnDoor);
        foreach (var wing in hall.Wings)
            foreach (var o in wing.Hall.Openings.Where(o => o.Storey == 0 && o.Kind != OpeningKind.Loft)) yield return (0, Spot(wing.Hall, o, wing.ToMain(hall)), o.Kind == OpeningKind.Door);

        static Rect Spot(HallPlan h, Opening o, Matrix4x4 to)
        {
            var wall = BuildingMesher.WallOf(o.Face, h.Width + o.Storey * h.Jetty * 2, h.Depth + o.Storey * h.Jetty * 2, 0);
            Vector3 a = Vector3.Transform(wall.At(o.Along - o.Width / 2, 0), to), b = Vector3.Transform(wall.At(o.Along + o.Width / 2, 0, -h.Thickness - 0.01f), to);
            return new Rect(MathF.Min(a.X, b.X), MathF.Min(a.Z, b.Z), MathF.Max(a.X, b.X), MathF.Max(a.Z, b.Z));
        }
    }

    /// <summary>The rooms between the outer walls, before anybody divides them.</summary>
    private static IEnumerable<Room> Undivided(BuildingPlan building)
    {
        var hall = building.Hall;
        bool tavern = building.Kind == BuildingKind.Tavern;
        if (building.Kind == BuildingKind.Chapel)
        {
            float half = building.TowerWidth / 2 - InteriorPlan.WallThickness, start = hall.Width / 2;
            yield return new Room(RoomUse.Entrance, 0, new Rect(start, -half, start + building.TowerWidth - InteriorPlan.WallThickness, half));
        }
        yield return new Room(building.Kind switch
        {
            BuildingKind.Barn => RoomUse.Barn, BuildingKind.Chapel => RoomUse.Nave, BuildingKind.WaterMill => RoomUse.Mill, BuildingKind.Smithy => RoomUse.Forge, BuildingKind.Barracks => RoomUse.Barracks, BuildingKind.Armoury => RoomUse.Armoury, BuildingKind.FishingHut or BuildingKind.Warehouse or BuildingKind.Keep => RoomUse.Store, _ => tavern ? RoomUse.Taproom : RoomUse.Living,
        }, 0, InteriorPlan.Inside(hall, 0));
        for (int i = 0; i < hall.Wings.Count; i++) yield return new Room(tavern ? RoomUse.Kitchen : i == 0 ? RoomUse.Chamber : RoomUse.Pantry, 0, hall.Wings[i].Inside(hall));
        for (int storey = 1; storey < hall.Storeys; storey++) yield return new Room(building.Kind == BuildingKind.Warehouse ? RoomUse.Store : building.Kind == BuildingKind.Keep && storey == 1 ? RoomUse.Hall : RoomUse.Chamber, storey, InteriorPlan.Inside(hall, storey));
    }

    /// <summary>Cuts the room a wall goes through. The part without a label of its own keeps the use of the whole.</summary>
    private static Partition? Cut(InteriorPlan plan, WallDesign w)
    {
        // Between the square of a round hut and its wall there would be gaps.
        if (plan.Hall.Round) return null;
        int index = -1;
        float off = 0.5f;
        for (int i = 0; i < plan.Rooms.Count; i++)
        {
            var (use, storey, a) = plan.Rooms[i];
            var (lo, hi, from, to) = w.AlongZ ? (a.MinX, a.MaxX, a.MinZ, a.MaxZ) : (a.MinZ, a.MaxZ, a.MinX, a.MaxX);
            if (storey != w.Storey || use == RoomUse.Entrance || w.At - T / 2 - lo < LeastRoom - 1e-3f || hi - w.At - T / 2 < LeastRoom - 1e-3f) continue;
            float away = MathF.Max(0, MathF.Max(from - w.Through, w.Through - to));
            if (away < off) (index, off) = (i, away);
        }
        if (index < 0) return null;
        var room = plan.Rooms[index];
        var area = room.Area;
        plan.Rooms[index] = room with { Area = w.AlongZ ? area with { MaxX = w.At - T / 2 } : area with { MaxZ = w.At - T / 2 } };
        plan.Rooms.Insert(index + 1, room with { Area = w.AlongZ ? area with { MinX = w.At + T / 2 } : area with { MinZ = w.At + T / 2 } });
        var wall = new Partition(w.Storey, w.AlongZ, w.At, w.AlongZ ? area.MinZ : area.MinX, w.AlongZ ? area.MaxZ : area.MaxX, []);
        var (first, last) = DoorRange(wall);
        if (first <= last) wall = wall with { Doorways = [.. w.Doorways.Select(d => Within(d, first, last))] };
        plan.Partitions.Add(wall);
        return wall;
    }

    /// <summary>The wall a fireplace leans against: close behind the chimney and wide enough.</summary>
    private static (float X, int Mouth)? BehindTheFire(InteriorPlan plan, float chimney) =>
        plan.Partitions.Where(p => p is { Storey: 0, AlongZ: true, From: < -0.62f, To: > 0.62f } && MathF.Abs(p.At - chimney) is >= 0.419f and < 1.26f)
            .OrderBy(p => MathF.Abs(p.At - chimney)).Select(p => ((float, int)?)(p.At, p.At < chimney ? 1 : -1)).FirstOrDefault();

    /// <summary>Along the back wall, with a step of floor at both ends.</summary>
    internal static Stair Fit(HallPlan hall, StairDesign s)
    {
        Rect below = InteriorPlan.Inside(hall, 0), above = InteriorPlan.Inside(hall, 1);
        int up = s.Up < 0 ? -1 : 1;
        const float foot = 0.7f, head = 0.75f;
        // Higher storeys need a longer stair, and a keep has the room for it.
        float wide = hall.Thickness > 0.25f ? 0.95f : 0.85f;
        float from = up > 0 ? below.MinX + foot : MathF.Max(below.MinX, above.MinX + head), to = up > 0 ? MathF.Min(below.MaxX, above.MaxX - head) : below.MaxX - foot;
        float run = MathF.Min(Math.Clamp(s.Run, 2, wide > 0.9f ? 3.5f : 2.5f), to - from), x = Within(s.X, from, to - run);
        return new Stair(new Rect(x, below.MinZ, x + run, below.MinZ + wide), up);
    }

    /// <summary>The spot closest to where a piece should stand that is inside one room.</summary>
    private static (Vector2 At, Rect Area)? Fit(InteriorPlan plan, PieceDesign p)
    {
        var half = HalfOf(p.Model, p.Turn);
        var at = new Vector2(p.X, p.Z);
        (Vector2, Rect)? best = null;
        float off = 0.6f;
        foreach (var room in plan.Rooms)
        {
            if (room.Storey != p.Storey || Clamp(room.Area, at, half) is not { } spot) continue;
            // The room it stands in comes first, even if another one would leave it where it is.
            float away = Vector2.Distance(spot, at) - (room.Area.Contains(at) ? 0.6f : 0);
            if (away < off) (best, off) = ((spot, Rect.Around(spot, half)), away);
        }
        return best;
    }

    public static Vector2 HalfOf(string model, int turn) => Furniture.Get(model).Half is var h && (turn & 1) == 1 ? new Vector2(h.Y, h.X) : h;

    /// <summary>Moves a place just far enough that something fits in a room around it. Null if the room is too small.</summary>
    internal static Vector2? Clamp(Rect room, Vector2 at, Vector2 half)
    {
        if (room.Width < half.X * 2 - 1e-3f || room.Depth < half.Y * 2 - 1e-3f) return null;
        if (room.Contains(Rect.Around(at, half))) return at;
        return new(Within(at.X, room.MinX + half.X, room.MaxX - half.X), Within(at.Y, room.MinZ + half.Y, room.MaxZ - half.Y));
    }

    /// <summary>Moves a number into a range, but leaves one alone that is only outside by a rounding error.</summary>
    private static float Within(float v, float lo, float hi) => lo > hi ? (lo + hi) / 2 : v > lo - 1e-3f && v < hi + 1e-3f ? v : Math.Clamp(v, lo, hi);

    private static Vector2 UseOf(string model, Vector2 at, float yaw, int side)
    {
        // Front, right, left, back.
        float turn = yaw + side switch { 1 => MathF.PI / 2, 2 => -MathF.PI / 2, 3 => MathF.PI, _ => 0 };
        var half = Furniture.Get(model).Half;
        return at + new Vector2(MathF.Sin(turn), MathF.Cos(turn)) * ((side is 1 or 2 ? half.X : half.Y) + RoomWalk.Radius + 0.05f);
    }

    private static bool Reached(RoomWalk walk, Rect room)
    {
        for (int x = 1; x < 20; x++)
            for (int z = 1; z < 20; z++)
                if (walk.Near(new Vector2(room.MinX + room.Width * x / 20, room.MinZ + room.Depth * z / 20), 0.05f)) return true;
        return false;
    }

    /// <summary>Whether a doorway is one of the wall's own.</summary>
    private static bool Own(Partition w, Rect way) => w.Doorways.Any(d => Vector2.DistanceSquared(way.Center, w.AlongZ ? new(w.At, d) : new(d, w.At)) < 1e-4f);
}
