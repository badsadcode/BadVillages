using System.Numerics;

namespace BadVillages.Core;

/// <summary>What an own house has besides its halls, in the coordinates of its main hall.</summary>
/// <param name="Ways">Openings from block to block, as deep as the two walls they go through.</param>
/// <param name="Door">The middle of the front door, on the outside of its wall.</param>
/// <param name="In">Which way is in.</param>
/// <param name="Walls">The inner walls of the ground floor, in the order in which they cut it.</param>
/// <param name="Rooms">What its rooms are for.</param>
public sealed record OwnParts(OwnLayout Layout, IReadOnlyList<Rect> Ways, Vector2 Door, Vector2 In, IReadOnlyList<WallDesign> Walls, IReadOnlyList<RoomLabel> Rooms, StairDesign? Stair)
{
    /// <summary>Somebody's rooms on the ground floor this house now has. The house plan decides about its walls, and the design about everything else.</summary>
    public InteriorDesign Fit(InteriorDesign design) => design with
    {
        Walls = [.. Walls, .. design.Walls.Where(w => w.Storey > 0)], Rooms = [.. Rooms, .. design.Rooms.Where(r => r.Storey > 0)], Passages = [], Stair = design.Stair ?? Stair,
    };
}

/// <summary>Turns the drawing of an <see cref="OwnHouse"/> into a <see cref="BuildingPlan"/>: halls, doors, windows, hearth and stair.</summary>
internal static class OwnBuilder
{
    private const float Wall = InteriorPlan.WallThickness;
    /// <summary>Metres from the wall plate to the highest ridge. Wide houses get flatter roofs.</summary>
    private const float HighestRoof = 4.6f;

    /// <param name="look">The house it is to look like, as it comes from the style.</param>
    public static BuildingPlan Build(OwnLayout layout, BuildingPlan look, string name, ulong seed)
    {
        if (layout.Problems.Count > 0) throw new ArgumentException(layout.Problems[0].Text, nameof(layout));
        BuildingPlan? best = null;
        // The stair goes up along the back wall. Which of the long walls is the back is free.
        foreach (int turn in (int[])[0, 2])
        {
            var plan = Build(layout, look, name, seed, turn);
            if (best is null || plan.Hall.Storeys > best.Hall.Storeys) best = plan;
            if (!layout.House.Upper || best.Hall.Storeys > 1) break;
        }
        return best!;
    }

    private static BuildingPlan Build(OwnLayout layout, BuildingPlan look, string name, ulong seed, int turn)
    {
        var old = look.Hall;
        var s = old.Style;
        var areas = layout.Blocks.Select(b => layout.ToBuilding.At(b.Area)).ToList();
        // The ridge runs along the longer side of the main block.
        if (areas[0].Depth > areas[0].Width + 0.01f) turn++;
        var toHall = new Pose(turn, areas[0].Center); // from the hall to the building
        Rect InHall(Rect r) => Pose.Around(toHall.Back(new(r.MinX, r.MinZ)), toHall.Back(new(r.MaxX, r.MaxZ)));
        Vector2 Place(Vector2 drawn) => toHall.Back(layout.ToBuilding.At(drawn));
        Vector2 Way(Vector2 drawn) => Pose.Turn(Pose.Turn(drawn, layout.ToBuilding.Quarters), -turn);
        var boxes = areas.Select(InHall).ToList();
        var rooms = layout.House.Rooms.Select((r, i) => (r.Use, Area: InHall(layout.ToBuilding.At(layout.Inside(i))))).ToList();

        var walls = new List<WallDesign>();
        for (int k = 0; k < boxes.Count; k++)
        {
            var cuts = new List<(bool AlongZ, float At, float Through)>();
            OwnLayout.Cuts(boxes[k], [.. layout.Blocks[k].Rooms.Select(i => InHall(layout.ToBuilding.At(layout.House.Rooms[i].Area)))], cuts);
            walls.AddRange(cuts.Select(c => new WallDesign(0, c.AlongZ, c.At, c.Through, [])));
        }
        int BlockOf(int room) => Enumerable.Range(0, layout.Blocks.Count).First(b => layout.Blocks[b].Rooms.Contains(room));
        var ways = new List<Rect>();
        foreach (var w in layout.Doorways)
        {
            var (at, out_) = (Place(w.At), Way(w.Wall.AlongZ ? Vector2.UnitX : Vector2.UnitY));
            bool alongZ = MathF.Abs(out_.X) > 0.5f;
            if (BlockOf(w.Wall.A) != BlockOf(w.Wall.B)) { ways.Add(Rect.Around(at, alongZ ? new(Wall + 0.01f, InteriorPlan.DoorwayWidth / 2) : new(InteriorPlan.DoorwayWidth / 2, Wall + 0.01f))); continue; }
            var (a, b) = (rooms[w.Wall.A].Area.Center, rooms[w.Wall.B].Area.Center);
            // The wall that lies between these two rooms: the one on this line that cuts the part both are in.
            int i = Enumerable.Range(0, walls.Count).Where(i => walls[i].AlongZ == alongZ && MathF.Abs(walls[i].At - (alongZ ? at.X : at.Y)) < 0.01f).MinBy(i => Reach(walls, boxes[BlockOf(w.Wall.A)], i) is var (from, to) ? MathF.Max(from - (alongZ ? at.Y : at.X), (alongZ ? at.Y : at.X) - to) : 0);
            walls[i] = walls[i] with { Doorways = [.. walls[i].Doorways, MathF.Round(alongZ ? at.Y : at.X, 3)] };
        }

        Vector2 door = Place(layout.Door), into = -Way(layout.DoorOut);
        float pitch = s.Flat ? 0 : MathF.Min(old.Pitch, HighestRoof / (boxes[0].Depth / 2));
        var style = s with { Props = false };
        var hall = old with
        {
            Round = false, Width = boxes[0].Width, Depth = boxes[0].Depth, Pitch = pitch, Style = style, Storeys = 1, Jetty = 0, Porch = false, Veranda = 0, Balcony = false, FalseFront = false, FrontGable = 0, ChimneyX = null, Wings = [], Openings = [],
            Hip = boxes.Count == 1 && turn % 2 == 0 ? old.Hip : 0, Sag = MathF.Min(old.Sag, boxes[0].Width * 0.03f), BaysX = Bays(boxes[0].Width), BaysZ = Bays(boxes[0].Depth), Facade = old.Facade with { Dormers = [], FlowerBoxes = old.Facade.FlowerBoxes, StoneGround = false, Shields = false },
        };

        // What nothing else may stand on: doorways, and where the front door swings.
        var clear = ways.Select(w => w.Grow(0.35f)).Append(Pose.Around(door + new Vector2(-into.Y, into.X) * 0.65f, door - new Vector2(-into.Y, into.X) * 0.65f + into * 1.45f)).ToList();
        foreach (var w in walls) foreach (float d in w.Doorways) clear.Add(Rect.Around(w.AlongZ ? new(w.At, d) : new(d, w.At), w.AlongZ ? new(0.42f, 0.5f) : new(0.5f, 0.42f)));
        var inMain = layout.Blocks[0].Rooms.Select(i => rooms[i]).ToList();

        StairDesign? stair = null;
        if (layout.House.Upper && !s.OpenFire)
        {
            var high = hall with { Storeys = 2, Jetty = boxes.Count == 1 && old.Jetty > 0 ? old.Jetty : 0 };
            stair = StairPlace(high, inMain, clear);
            if (stair is { } found) { hall = high; var a = InteriorReading.Fit(high, found).Area; clear.Add(a with { MinX = a.MinX - 0.8f, MaxX = a.MaxX + 0.8f, MaxZ = a.MaxZ + 0.1f }); }
        }

        if (!s.OpenFire) hall = hall with { ChimneyX = Chimney(inMain, walls, clear) };
        else if (InteriorPlanner.LongFire(hall).Area.Grow(0.3f) is var fire && (!inMain.Any(r => r.Area.Contains(fire)) || clear.Any(c => c.Overlaps(fire)))) hall = hall with { Style = style with { OpenFire = false } };

        // The other blocks, each a hall with its own roof.
        var wings = new List<Wing>();
        for (int k = 1; k < boxes.Count; k++) wings.Add(Side(hall, boxes, k));
        hall = hall with { Wings = wings };
        hall = Openings(hall, rooms.Select(r => r.Area).ToList(), door, -into, stair is { } up ? InteriorReading.Fit(hall, up).Area : null, old.Openings.Any(o => o.Kind == OpeningKind.Loft), seed);

        var at0 = layout.ToBuilding.At(layout.Door);
        return look with
        {
            Name = name, Kind = BuildingKind.House, Hall = hall, HallTurn = turn & 3, Half = layout.Half, Shift = areas[0].Center, DoorX = at0.X, DoorLine = at0.Y + BuildingPlan.PlinthMargin, DoorWidth = 1, Row = false, Turned = false, Sign = Trades.None,
            Clearance = MathF.Max(s.Overhang, s.GableOverhang) + hall.Jetty,
            Own = new OwnParts(layout, ways, door, into, walls, [.. rooms.Select(r => new RoomLabel(0, r.Area.Center.X, r.Area.Center.Y, r.Use))], stair),
        };
    }

    private static int Bays(float length) => Math.Max(1, (int)MathF.Round(length / 1.85f));

    /// <summary>From where to where a wall runs, given those that cut its block before it.</summary>
    private static (float From, float To) Reach(List<WallDesign> walls, Rect block, int wall)
    {
        var w = walls[wall];
        var part = block;
        for (int i = 0; i < wall; i++)
        {
            var o = walls[i];
            Vector2 on = w.AlongZ ? new(w.At, w.Through) : new(w.Through, w.At);
            if (!part.Contains(o.AlongZ ? new(o.At, o.Through) : new Vector2(o.Through, o.At))) continue;
            part = o.AlongZ ? on.X > o.At ? part with { MinX = o.At } : part with { MaxX = o.At } : on.Y > o.At ? part with { MinZ = o.At } : part with { MaxZ = o.At };
        }
        return w.AlongZ ? (part.MinZ, part.MaxZ) : (part.MinX, part.MaxX);
    }

    /// <summary>Under the ridge, in the room people live in, with a wall behind it if there is one.</summary>
    private static float? Chimney(List<(RoomUse Use, Rect Area)> rooms, List<WallDesign> walls, List<Rect> clear)
    {
        float? best = null;
        float rate = float.MaxValue;
        foreach (var (use, a) in rooms)
        {
            if (a.MinZ > -0.7f || a.MaxZ < 0.7f) continue;
            for (float x = a.MinX + 0.45f; x <= a.MaxX - 0.45f; x += 0.05f)
            {
                // The same wall that the rooms will find behind the chimney.
                var behind = walls.Where(w => w.AlongZ && MathF.Abs(w.At - x) is >= 0.419f and < 1.26f && (MathF.Abs(w.At - a.MinX) < 0.1f || MathF.Abs(w.At - a.MaxX) < 0.1f)).OrderBy(w => MathF.Abs(w.At - x)).ToList();
                var hearth = InteriorPlanner.Fireplace(x, behind.Count > 0 ? (behind[0].At, behind[0].At < x ? 1 : -1) : null);
                var place = hearth.Area with { MinX = hearth.Area.MinX - (hearth.Mouth < 0 ? 0.8f : 0), MaxX = hearth.Area.MaxX + (hearth.Mouth > 0 ? 0.8f : 0) };
                if (!a.Contains(place) || !a.Contains(Rect.Around(new(x, 0), new(0.4f))) || clear.Any(c => c.Overlaps(place))) continue;
                float bad = (use is RoomUse.Living or RoomUse.Hall or RoomUse.Taproom ? 0 : use == RoomUse.Kitchen ? 3 : 8) + (behind.Count > 0 ? 0 : 1.5f) + hearth.Area.Width + MathF.Abs(x) * 0.1f;
                if (bad < rate) (best, rate) = (MathF.Round(x, 2), bad);
            }
        }
        return best;
    }

    /// <summary>Along the back wall of the main block, in one room and with a step of floor before it.</summary>
    private static StairDesign? StairPlace(HallPlan hall, List<(RoomUse Use, Rect Area)> rooms, List<Rect> clear)
    {
        var inside = InteriorPlan.Inside(hall, 0);
        (StairDesign Stair, float Bad)? best = null;
        foreach (int up in (int[])[1, -1])
            for (float x = inside.MinX; x < inside.MaxX; x += 0.1f)
            {
                var stair = InteriorReading.Fit(hall, new(x, 2.5f, up));
                var a = stair.Area;
                if (a.Width < 2.3f) continue;
                var with = (up > 0 ? a with { MinX = a.MinX - 0.7f } : a with { MaxX = a.MaxX + 0.7f }) with { MaxZ = a.MaxZ };
                int room = rooms.FindIndex(r => r.Area.Contains(with) && r.Area.MaxZ > a.MaxZ + 0.75f);
                if (room < 0 || clear.Any(c => c.Overlaps(with))) continue;
                float bad = (rooms[room].Use is RoomUse.Living or RoomUse.Entrance or RoomUse.Landing or RoomUse.Hall ? 0 : 5) + MathF.Min(a.MinX - inside.MinX, inside.MaxX - a.MaxX);
                if (best is null || bad < best.Value.Bad - 0.01f) best = (new(a.MinX, a.Width, up), bad);
            }
        return best?.Stair;
    }

    /// <summary>One of the smaller blocks: which way its ridge runs, and whether its roof runs into another one.</summary>
    private static Wing Side(HallPlan main, List<Rect> boxes, int k)
    {
        var a = boxes[k];
        var s = main.Style;
        Face? best = null;
        int joins = -1;
        float widest = 0;
        foreach (var face in Enum.GetValues<Face>())
        {
            bool alongX = face is Face.Left or Face.Right;
            // Its left end, the one towards the other block.
            float at = face switch { Face.Right => a.MinX, Face.Left => a.MaxX, Face.Front => a.MinZ, _ => a.MaxZ }, across = alongX ? a.Depth : a.Width, length = alongX ? a.Width : a.Depth;
            if (across > length * 1.9f || across > OwnHouse.Span) continue;
            for (int i = 0; i < k; i++)
            {
                var b = boxes[i];
                float edge = face switch { Face.Right => b.MaxX, Face.Left => b.MinX, Face.Front => b.MaxZ, _ => b.MinZ };
                float shared = alongX ? MathF.Min(a.MaxZ, b.MaxZ) - MathF.Max(a.MinZ, b.MinZ) : MathF.Min(a.MaxX, b.MaxX) - MathF.Max(a.MinX, b.MinX);
                if (MathF.Abs(edge - at) > 0.01f || shared <= widest) continue;
                (best, joins, widest) = (face, i, shared);
            }
        }
        var side = best ?? (a.Width >= a.Depth ? Face.Right : Face.Back);
        bool atEnd = side is Face.Left or Face.Right;
        float deep = atEnd ? a.Depth : a.Width, wide = atEnd ? a.Width : a.Depth;
        // Below the eaves of an upper floor, and never as steep that a wide block becomes a tower.
        bool touches = boxes[0].Grow(0.05f).Overlaps(a);
        float highest = main.Storeys == 1 || !touches ? HighestRoof : main.WallHeight - s.Overhang * main.Pitch - s.RoofThickness - 0.15f;
        float pitch = s.Flat ? 0 : MathF.Max(0.25f, MathF.Min(main.Pitch, highest / (deep / 2)));
        var hall = new HallPlan
        {
            Width = wide, Depth = deep, WallHeight = main.WallHeight, Pitch = pitch, BaysX = Bays(wide), BaysZ = Bays(deep),
            // A little thinner from block to block, so that two roofs in one plane do not flicker.
            Style = s with { Props = false, OpenFire = false, GableOverhang = MathF.Min(s.GableOverhang, 0.18f), RoofThickness = s.RoofThickness * (1 - 0.06f * MathF.Min(k, 6)) },
            Facade = main.Facade with { Finials = false },
        };
        return new Wing(side, atEnd ? a.Center.Y : a.Center.X, hall) { Box = a, Joins = joins };
    }

    // ---------------------------------------------------------------- doors and windows

    private static HallPlan Openings(HallPlan main, List<Rect> rooms, Vector2 door, Vector2 doorOut, Rect? stair, bool lofts, ulong seed)
    {
        var s = main.Style;
        var kind = s.OpenFire || !s.Shutters ? OpeningKind.Window : OpeningKind.ShutteredWindow;
        const float wide = 0.85f, low = 0.95f, high = 0.95f;
        float room = kind == OpeningKind.ShutteredWindow ? wide / 2 + 0.5f : wide / 2 + 0.25f, chance = s.OpenFire ? 0.4f : 0.72f;
        var halls = BlockMesher.Boxes(main);
        var found = new List<(int Box, int Room, Opening Opening, float Length, float Dice, bool Door)>();
        for (int k = 0; k < halls.Count; k++)
            foreach (var face in Enum.GetValues<Face>())
            {
                var h = halls[k].Hall;
                var wall = BuildingMesher.WallOf(face, h.Width, h.Depth, 0);
                var to = halls[k].ToMain;
                Vector3 o = Vector3.Transform(wall.Origin, to), right = Vector3.TransformNormal(wall.Right, to), out_ = Vector3.TransformNormal(wall.Out, to);
                float Along(Vector2 p) => (p.X - o.X) * right.X + (p.Y - o.Z) * right.Z;
                float Off(Vector2 p) => (p.X - o.X) * out_.X + (p.Y - o.Z) * out_.Z;
                foreach (var (from, end, _) in BlockMesher.Free(main, k, face, 0.7f))
                {
                    float? doorAt = Vector2.Dot(new(out_.X, out_.Z), doorOut) > 0.9f && MathF.Abs(Off(door)) < 0.05f && Along(door) > from && Along(door) < end ? Along(door) : null;
                    if (doorAt is { } way) found.Add((k, -1, new Opening(face, 0, way, 0, 1, 1.95f, OpeningKind.Door), 0, 0, true));
                    for (int i = 0; i < rooms.Count; i++)
                    {
                        // Rooms whose floor ends at this wall.
                        Vector2 p = new(rooms[i].MinX, rooms[i].MinZ), q = new(rooms[i].MaxX, rooms[i].MaxZ);
                        if (MathF.Abs(MathF.Max(Off(p), Off(q)) + Wall) > 0.02f) continue;
                        float lo = MathF.Max(from, MathF.Min(Along(p), Along(q))) + 0.05f, hi = MathF.Min(end, MathF.Max(Along(p), Along(q))) - 0.05f;
                        var blocked = doorAt is { } d ? [(d - 0.85f, d + 0.85f)] : new List<(float, float)>();
                        // Nobody wants to look at the underside of a stair.
                        if (stair is { } st && k == 0 && face == Face.Back) blocked.Add((-st.MaxX - 0.05f, -st.MinX + 0.05f));
                        foreach (var (x0, x1) in OwnLayout.Without(lo, hi, blocked))
                        {
                            var pane = x1 - x0 >= room * 2 ? kind : OpeningKind.Window;
                            if (x1 - x0 < wide + 0.2f) continue;
                            int n = Math.Max(1, (int)((x1 - x0) / 1.9f));
                            for (int j = 0; j < n; j++)
                            {
                                float at = x0 + (x1 - x0) * (j + 0.5f) / n;
                                var spot = new Vector2(o.X + right.X * at, o.Z + right.Z * at);
                                // By its place, so that changing one room leaves the windows of the others alone.
                                float dice = Noise.Hash((int)MathF.Round(spot.X * 4) + 500, (int)MathF.Round(spot.Y * 4) + 500, Rng.Key(seed, 6100));
                                found.Add((k, i, new Opening(face, 0, at, low, wide, high, pane), x1 - x0, dice, false));
                            }
                        }
                    }
                }
            }
        // Every room gets some light if it has an outer wall.
        var chosen = found.Where(f => f.Door || f.Dice < chance).ToList();
        for (int i = 0; i < rooms.Count; i++) if (!chosen.Any(c => c.Room == i) && found.Where(f => f.Room == i).OrderByDescending(f => f.Length).FirstOrDefault() is { Opening: not null } one) chosen.Add(one);

        // The upper floor, over the roofs of the other blocks.
        var upper = new List<Opening>();
        if (main.Storeys > 1)
            foreach (var face in Enum.GetValues<Face>())
            {
                bool along = face is Face.Front or Face.Back;
                float width = (along ? main.Width : main.Depth) + main.Jetty * 2;
                int n = Bays(width);
                for (int j = 0; j < n; j++)
                {
                    float at = ((j + 0.5f) / n - 0.5f) * width;
                    if (Noise.Hash(j, (int)face, Rng.Key(seed, 6101)) > 0.75f || main.Wings.Any(w => Hides(w, face, at))) continue;
                    upper.Add(new Opening(face, 1, at, low, wide, high, width / n >= 1.75f ? kind : OpeningKind.Window));
                }
            }
        if (lofts && !s.Flat && main.Hip < 0.05f)
            foreach (var face in (Face[])[Face.Right, Face.Left])
                if (main.Depth / 2 * main.Pitch > 1.9f && (main.Storeys > 1 || BlockMesher.Free(main, 0, face, 0.1f) is [{ From: var f, To: var t }] && t - f > main.Depth - 0.1f)) upper.Add(new Opening(face, main.Storeys, 0, 0.55f, 0.7f, 0.8f, OpeningKind.Loft));
        return main with
        {
            Openings = [.. chosen.Where(c => c.Box == 0).OrderByDescending(c => c.Door).Select(c => c.Opening), .. upper],
            Wings = [.. main.Wings.Select((w, i) => w with { Hall = w.Hall with { Openings = [.. chosen.Where(c => c.Box == i + 1).OrderByDescending(c => c.Door).Select(c => c.Opening)] } })],
        };

        bool Hides(Wing w, Face face, float at)
        {
            var a = w.Box!.Value;
            float x = main.Width / 2, z = main.Depth / 2, reach = wide / 2 + 0.6f;
            bool beside = face switch { Face.Front => MathF.Abs(a.MinZ - z) < 0.6f, Face.Back => MathF.Abs(a.MaxZ + z) < 0.6f, Face.Right => MathF.Abs(a.MinX - x) < 0.6f, _ => MathF.Abs(a.MaxX + x) < 0.6f };
            // Along the wall seen from outside, on X or Z.
            float real = face is Face.Front or Face.Left ? at : -at;
            var (from, to) = face is Face.Front or Face.Back ? (a.MinX, a.MaxX) : (a.MinZ, a.MaxZ);
            return beside && real > from - reach && real < to + reach && w.Hall.Depth / 2 * w.Hall.Pitch + w.Hall.Style.RoofThickness > low - 0.1f;
        }
    }

    /// <summary>The rooms of an own house as it builds them: furnished, and with the upper floor divided if it is large.</summary>
    public static InteriorDesign Rooms(BuildingPlan building, ulong seed, FurnitureSet? set)
    {
        var reading = InteriorReading.Of(building, new InteriorDesign { Building = building.Name }, seed, set);
        if (reading.Plan.Rooms.FirstOrDefault(r => r.Storey == 1) is { } above && above.Area.Width > 5.5f && reading.AddWall(above, true) is { } divided) reading = InteriorReading.Of(building, divided, seed, set);
        var plan = reading.Plan;
        foreach (var room in plan.Rooms.ToList()) plan.Furnishings.AddRange(InteriorPlanner.Furnish(plan, room, Rng.Key(seed, room.Storey * 100 + (int)room.Use * 7 + (int)MathF.Round(room.Area.Width * 4))));
        return InteriorDesign.Of(plan);
    }

    /// <summary>
    /// Rooms made by hand after the house around them has changed: every piece stays where it was on the land, unless there is no
    /// room any more. Rooms that were not there before get furniture of their own.
    /// </summary>
    public static InteriorDesign Refit(InteriorDesign design, BuildingPlan before, BuildingPlan after, ulong seed, FurnitureSet? set)
    {
        Pose Hall(BuildingPlan p) => new(p.HallTurn, p.Shift);
        if (before.Own is not { } old || after.Own is not { } now) return Rooms(after, seed, set) with { Seed = design.Seed };
        // By way of the drawing, which both have in common.
        Vector2 Move(Vector2 p) => Hall(after).Back(now.Layout.ToBuilding.At(old.Layout.ToBuilding.Back(Hall(before).At(p))));
        int turn = Hall(before).Quarters - old.Layout.ToBuilding.Quarters + now.Layout.ToBuilding.Quarters - Hall(after).Quarters;
        var pieces = new List<PieceDesign>();
        var plain = InteriorReading.Of(after, new InteriorDesign { Building = after.Name }, seed, set).Plan;
        foreach (var p in design.Furniture)
        {
            var at = Move(new(p.X, p.Z));
            var piece = p with { X = at.X, Z = at.Y, Turn = (p.Turn + turn) & 3 };
            var area = Rect.Around(at, InteriorReading.HalfOf(p.Model, piece.Turn));
            if (plain.Rooms.Any(r => r.Storey == p.Storey && r.Area.Grow(0.05f).Contains(area)) && !plain.Doorways().Any(d => d.Storey == p.Storey && d.Area.Grow(0.2f).Overlaps(area)) && !plain.Solids(p.Storey).Any(s => s.Overlaps(area.Grow(-0.02f))) && !(p.Storey == 0 && InteriorPlanner.DoorSwing(after).Overlaps(area))) pieces.Add(piece);
        }
        var fitted = InteriorReading.Of(after, new InteriorDesign { Building = after.Name, Seed = design.Seed, Furniture = pieces }, seed, set);
        foreach (var room in fitted.Plan.Rooms.ToList())
            if (!fitted.Plan.Furnishings.Any(f => f.Storey == room.Storey && room.Area.Contains(f.At))) fitted.Plan.Furnishings.AddRange(InteriorPlanner.Furnish(fitted.Plan, room, seed));
        return InteriorDesign.Of(fitted.Plan) with { Seed = design.Seed };
    }
}
