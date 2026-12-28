using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// Divides a building into rooms and furnishes them. Whatever it adds is only kept if every room, the stair and everything
/// already there can still be reached from the door.
/// </summary>
public sealed class InteriorPlanner
{
    private const float T = InteriorPlan.PartitionThickness, DoorHalf = InteriorPlan.DoorwayWidth / 2;

    private readonly InteriorPlan _plan;
    private readonly HallPlan _hall;
    private readonly Rng _rng;
    private readonly List<(int Storey, Rect Area)> _keepClear = [];
    private readonly List<(int Storey, Vector2 At)> _places = [];
    /// <summary>In front of the doorways to the wings, where no stair may start.</summary>
    private readonly List<Rect> _passages = [];
    /// <summary>Doorways that cannot be reached anyway. Only in rooms made by hand.</summary>
    private readonly HashSet<Vector2> _lost = [];
    private bool _cramped;

    public static InteriorPlan Plan(BuildingPlan building, ulong seed, FurnitureSet? set = null) => new InteriorPlanner(building, seed, set).Run();

    private InteriorPlanner(BuildingPlan building, ulong seed, FurnitureSet? set)
    {
        _hall = building.Hall;
        _rng = new Rng(Rng.Key(seed, 7000));
        _plan = new InteriorPlan { Building = building, Door = DoorOf(building), Set = set };
        _keepClear.Add((0, DoorSwing(building)));
    }

    // ---------------------------------------------------------------- what the building decides

    /// <summary>Just inside the front door.</summary>
    internal static Vector2 DoorOf(BuildingPlan building)
    {
        float t = building.Hall.Thickness;
        if (building.Own is { } own) return own.Door + own.In * (t + 0.4f);
        return building.Kind == BuildingKind.Chapel ? new Vector2(building.Hall.Width / 2 + building.TowerWidth - t - 0.4f, 0) : new Vector2(building.DoorX - building.Shift.X, building.Hall.Depth / 2 - t - 0.4f);
    }

    /// <summary>The door swings in here, and nobody wants to climb over a chest behind it.</summary>
    internal static Rect DoorSwing(BuildingPlan building)
    {
        var door = DoorOf(building);
        if (building.Own is { } own) return Pose.Around(own.Door - new Vector2(own.In.Y, own.In.X) * (building.DoorWidth / 2 + 0.1f), own.Door + new Vector2(own.In.Y, own.In.X) * (building.DoorWidth / 2 + 0.1f) + own.In * (building.DoorWidth + 0.25f));
        float half = building.DoorWidth / 2 + 0.1f, deep = building.DoorWidth > 2 ? 1.6f : building.DoorWidth + 0.25f;
        return building.Kind == BuildingKind.Chapel ? new Rect(door.X + 0.4f - deep, -half, door.X + 0.4f, half) : new Rect(door.X - half, door.Y + 0.4f - deep, door.X + half, door.Y + 0.4f);
    }

    internal static Hearth HutFire() => new(Rect.Around(Vector2.Zero, new Vector2(0.45f)), 1, 0);

    internal static Hearth LongFire(HallPlan hall) => new(Rect.Around(Vector2.Zero, new Vector2(Math.Clamp(InteriorPlan.Inside(hall, 0).Width * 0.11f, 0.6f, 1.3f), 0.4f)), 1, 0);

    internal static Hearth ForgeFire(HallPlan hall)
    {
        float chimney = hall.ChimneyX!.Value;
        int mouth = chimney > 0 ? -1 : 1;
        return new Hearth(Rect.Around(new Vector2(chimney + mouth * 0.05f, 0), new Vector2(0.52f, 0.62f)), mouth, chimney);
    }

    /// <summary>Under the chimney, with its back to a wall if there is one.</summary>
    internal static Hearth Fireplace(float chimney, (float X, int Mouth)? wall)
    {
        if (wall is var (x, mouth))
        {
            const float half = 0.62f;
            float front = chimney + mouth * 0.62f;
            return new Hearth(mouth > 0 ? new Rect(x + T / 2, -half, front, half) : new Rect(front, -half, x - T / 2, half), mouth, chimney);
        }
        int side = chimney < 0 ? 1 : -1;
        return new Hearth(Rect.Around(new Vector2(chimney + side * 0.05f, 0), new Vector2(0.52f, 0.55f)), side, chimney);
    }

    /// <summary>In front of a fireplace.</summary>
    private static Rect HearthStone(Hearth fire) => fire.Mouth > 0 ? new Rect(fire.Area.MaxX, -0.55f, fire.Area.MaxX + 0.75f, 0.55f) : new Rect(fire.Area.MinX - 0.75f, -0.55f, fire.Area.MinX, 0.55f);

    /// <summary>Where the middle of the doorway into a wing can be: not in the corners of the hall, even if the wing reaches further.</summary>
    internal static (float From, float To) PassageRange(HallPlan hall, Wing wing)
    {
        Rect area = wing.Inside(hall), inside = InteriorPlan.Inside(hall, 0);
        var (from, to) = wing.AtEnd ? (area.MinZ, area.MaxZ) : (area.MinX, area.MaxX);
        return (MathF.Max(from, wing.AtEnd ? inside.MinZ : inside.MinX) + DoorHalf + 0.12f, MathF.Min(to, wing.AtEnd ? inside.MaxZ : inside.MaxX) - DoorHalf - 0.12f);
    }

    // ---------------------------------------------------------------- help for rooms made by hand

    /// <summary>Carries on in rooms that exist. What cannot be reached now does not have to be reached later either.</summary>
    private InteriorPlanner(InteriorPlan plan, ulong seed)
    {
        (_plan, _hall, _rng) = (plan, plan.Hall, new Rng(Rng.Key(seed, 7001)));
        Keep(0, DoorSwing(plan.Building));
        if (plan.Hearth is { } fire) Keep(0, _hall.Round || _hall.ChimneyX is null ? fire.Area.Grow(0.15f) : HearthStone(fire));
        foreach (var (storey, way) in plan.Doorways()) Keep(storey, way.Grow(0.3f));
        foreach (var s in plan.Flights) Landings(s);
        for (int storey = 0; storey < _hall.Storeys; storey++)
        {
            var walk = Walk(storey);
            IEnumerable<Vector2> places = [.. plan.Rooms.Where(r => r.Storey == storey).Select(Middle), .. plan.Furnishings.Where(f => f.Storey == storey).Select(f => f.Use), .. plan.Flights.Where(f => f.From == storey).Select(f => f.Foot)];
            _places.AddRange(places.Where(p => walk.Near(p)).Select(p => (storey, p)));
            foreach (var (level, way) in plan.Doorways()) if (level == storey && !walk.Near(way.Center)) _lost.Add(way.Center);
        }
    }

    /// <summary>The furniture a room gets by itself. The plan stays as it was.</summary>
    internal static List<Furnishing> Furnish(InteriorPlan plan, Room room, ulong seed) => Added(plan, () => new InteriorPlanner(plan, seed).Furnish(room));

    /// <summary>A good place along the walls of a room for one more piece, or null if there is none. The plan stays as it was.</summary>
    internal static Furnishing? Place(InteriorPlan plan, Room room, string model, ulong seed) => Added(plan, () =>
    {
        var planner = new InteriorPlanner(plan, seed);
        if (!planner.AlongWalls(room.Storey, room.Area, model)) planner.AlongWalls(room.Storey, room.Area, model, shade: true);
    }).FirstOrDefault();

    private static List<Furnishing> Added(InteriorPlan plan, Action work)
    {
        int before = plan.Furnishings.Count;
        work();
        var added = plan.Furnishings[before..];
        plan.Furnishings.RemoveRange(before, added.Count);
        return added;
    }

    private InteriorPlan Run()
    {
        switch (_plan.Building.Kind)
        {
            case BuildingKind.Barn: Barn(); break;
            case BuildingKind.Chapel: Chapel(); break;
            case BuildingKind.WaterMill: Mill(); break;
            case BuildingKind.Smithy: Smithy(); break;
            case BuildingKind.FishingHut: Store(); break;
            case BuildingKind.Warehouse: Warehouse(); break;
            case BuildingKind.Keep: Stronghold(); break;
            case BuildingKind.Barracks: Barracks(); break;
            case BuildingKind.Armoury: Armoury(); break;
            case BuildingKind.House when _hall.Round: Hut(); break;
            case BuildingKind.House or BuildingKind.Tavern when _hall.ChimneyX is null: Longhouse(); break;
            default: House(); break;
        }
        return _plan;
    }

    // ---------------------------------------------------------------- rooms

    private bool IsTavern => _plan.Building.Kind == BuildingKind.Tavern;
    private RoomUse Main => IsTavern ? RoomUse.Taproom : RoomUse.Living;
    private RoomUse Side => IsTavern ? RoomUse.Kitchen : RoomUse.Pantry;

    /// <summary>Homes, and taverns, which are large ones where the living room is open to everybody.</summary>
    private void House()
    {
        var inside = InteriorPlan.Inside(_hall, 0);
        bool tall = _hall.Storeys > 1;
        // The wall between living room and chamber stands behind the hearth, which stands under the chimney.
        float chimney = _hall.ChimneyX ?? 0;
        var walls = new List<(float X, int Mouth)>();
        foreach (int mouth in (int[])[1, -1])
            for (float back = 0.42f; back < 1.25f; back += 0.08f)
            {
                float x = chimney - mouth * back;
                float small = mouth > 0 ? x - inside.MinX : inside.MaxX - x, large = inside.Width - small;
                bool door = mouth > 0 ? _plan.Door.X - 0.6f > x + T : _plan.Door.X + 0.6f < x - T;
                if (small >= 1.75f && large >= (tall ? 3.7f : 2.7f) && door && ClearOfWindows(0, x)) walls.Add((x, mouth));
            }
        // In a cramped house a wall can cut something off. Then the next one is tried, and last a single room.
        var tries = walls.OrderBy(_ => _rng.Value()).Select(w => ((float, int)?)w).Append(null).ToList();
        // Doorways to the wings and a stair compete for the same walls, so with both there are more ways to try.
        if (_hall.Wings.Count > 0) tries = [.. tries, null, null, .. tries, null, null];
        for (int i = 0; i < tries.Count; i++)
        {
            _plan.Rooms.Clear(); _plan.Partitions.Clear(); _plan.Stair = null;
            _keepClear.RemoveRange(1, _keepClear.Count - 1); // all but the door
            _places.Clear(); _plan.Furnishings.Clear(); _passages.Clear();
            var wall = tries[i];
            Divide(inside, chimney, wall);
            _cramped = i >= tries.Count / 2;
            if (!OpenWings()) continue;
            if (tall) UpperFloor();
            foreach (var room in _plan.Rooms) _places.Add((room.Storey, Middle(room)));
            if (_plan.Stair is not null != tall || _places.Any(p => !Walk(p.Storey).Near(p.At))) continue;
            // A house without a bed is no home. It goes in a chamber, or in the living room if there is none.
            if (_plan.Rooms.OrderBy(r => r.Use != RoomUse.Chamber).ThenBy(r => r.Use != Main).ToList().Any(r => Against(r.Storey, r.Area, "Bed", corner: true))) break;
        }
        foreach (var room in _plan.Rooms.ToList()) Furnish(room);
    }

    private void Hut()
    {
        var room = new Room(RoomUse.Living, 0, InteriorPlan.Inside(_hall, 0));
        _plan.Rooms.Add(room);
        _plan.Hearth = HutFire();
        Keep(0, _plan.Hearth.Area.Grow(0.12f));
        foreach (var (_, way) in _plan.Doorways()) Keep(0, way.Grow(0.3f));
        _places.Add((0, Middle(room)));
        for (int i = 0; i < 10 && !Against(0, room.Area, "Bed", corner: true); i++) { }
        string[] things = ["Table", "Chest", "Stool", "Sacks", "Bucket", "Shelf", "Barrel", "Stool"];
        if (_plan.Set?.Also.GetValueOrDefault(RoomUse.Living) is { } also) things = [.. things, .. also];
        for (int i = 0; i < things.Length; i++) if (i < 3 || _rng.Chance(0.6f)) Against(0, room.Area, things[i], corner: things[i] is "Barrel" or "Sacks" or "Chest");
    }

    /// <summary>One hall around a long fire, and a chamber or kitchen at the end away from the door.</summary>
    private void Longhouse()
    {
        var inside = InteriorPlan.Inside(_hall, 0);
        var fire = LongFire(_hall).Area;
        var walls = new List<float?>();
        for (float small = 1.9f; small < inside.Width * 0.32f; small += 0.1f)
        {
            float x = _plan.Door.X > 0 ? inside.MinX + small : inside.MaxX - small;
            if (ClearOfWindows(0, x) && MathF.Abs(x) > fire.MaxX + 1.1f && MathF.Abs(x - _plan.Door.X) > 1.2f) walls.Add(x);
        }
        foreach (var wall in walls.OrderBy(_ => _rng.Value()).Append(null).ToList())
        {
            _plan.Rooms.Clear(); _plan.Partitions.Clear();
            _keepClear.RemoveRange(1, _keepClear.Count - 1); // all but the door
            _places.Clear(); _plan.Furnishings.Clear(); _passages.Clear();
            _plan.Hearth = new Hearth(fire, 1, 0);
            Keep(0, fire.Grow(0.15f));
            if (wall is { } x)
            {
                _plan.Rooms.Add(new Room(Main, 0, x < 0 ? inside with { MinX = x + T / 2 } : inside with { MaxX = x - T / 2 }));
                _plan.Rooms.Add(new Room(IsTavern ? Side : RoomUse.Chamber, 0, x < 0 ? inside with { MaxX = x - T / 2 } : inside with { MinX = x + T / 2 }));
                _plan.Partitions.Add(new Partition(0, true, x, inside.MinZ, inside.MaxZ, [_rng.Signed() * (inside.Depth / 2 - DoorHalf - 0.5f)]));
            }
            else _plan.Rooms.Add(new Room(Main, 0, inside));
            foreach (var (_, way) in _plan.Doorways()) Keep(0, way.Grow(0.6f));
            if (!OpenWings()) continue;
            foreach (var room in _plan.Rooms) _places.Add((0, Middle(room)));
            if (_places.Any(p => !Walk(0).Near(p.At))) continue;
            if (_plan.Rooms.OrderBy(r => r.Use != RoomUse.Chamber).ThenBy(r => r.Use != Main).ToList().Any(r => Against(0, r.Area, "Bed", corner: true))) break;
        }
        // Benches line the walls, as close to the fire as the way past it allows.
        if (!IsTavern) for (int i = 0; i < 3; i++) Against(0, _plan.Rooms[0].Area, "Bench");
        foreach (var room in _plan.Rooms.ToList()) Furnish(room);
    }

    /// <summary>A doorway into every wing, where it can be reached from the front door.</summary>
    private bool OpenWings()
    {
        _plan.Passages.Clear();
        for (int i = 0; i < _hall.Wings.Count; i++)
        {
            var wing = _hall.Wings[i];
            var area = wing.Inside(_hall);
            _plan.Rooms.Add(new Room(IsTavern ? Side : i == 0 ? RoomUse.Chamber : RoomUse.Pantry, 0, area));
            var (from, to) = PassageRange(_hall, wing);
            bool found = false;
            var places = Enumerable.Range(0, 13).Select(k => from + (to - from) * k / 12).OrderBy(_ => _rng.Value());
            // The stair takes the middle of the back wall, so a doorway there keeps to the ends.
            foreach (float at in (_hall.Storeys > 1 && wing.Side == Face.Back ? places.OrderByDescending(MathF.Abs) : places).ToList())
            {
                _plan.Passages.Add((i, at));
                var walk = Walk(0);
                var way = _plan.Doorways().Last(d => d.Storey == 0 && _plan.Building.Kind != BuildingKind.Chapel).Area;
                bool clear = !_plan.Partitions.Any(p => p.Storey == 0 && (p.AlongZ ? new Rect(p.At - T / 2, p.From, p.At + T / 2, p.To) : new Rect(p.From, p.At - T / 2, p.To, p.At + T / 2)).Overlaps(way.Grow(0.05f)));
                if (clear && walk.Near(way.Center) && walk.Near(area.Center)) { Keep(0, way.Grow(0.6f)); _passages.Add(way.Grow(_cramped ? 0.1f : 0.45f)); _places.Add((0, way.Center)); found = true; break; }
                _plan.Passages.RemoveAt(_plan.Passages.Count - 1);
            }
            if (!found) return false;
        }
        return true;
    }

    private void Divide(Rect inside, float chimney, (float X, int Mouth)? wall)
    {
        bool tall = _hall.Storeys > 1;
        if (wall is var (x, mouth))
        {
            const float half = 0.62f;
            var small = mouth > 0 ? inside with { MaxX = x - T / 2 } : inside with { MinX = x + T / 2 };
            var large = mouth > 0 ? inside with { MinX = x + T / 2 } : inside with { MaxX = x - T / 2 };
            _plan.Rooms.Add(new Room(Main, 0, large));
            float side = half + 0.12f + DoorHalf;
            // Two small rooms where the house is deep enough, with a door each.
            float? middle = !tall && small.Depth >= 4 ? Enumerable.Range(-4, 9).Select(i => i * 0.1f).Where(z => ClearOfWindows(0, z, mouth > 0 ? Face.Left : Face.Right)).OrderBy(MathF.Abs).Select(z => (float?)z).FirstOrDefault() : null;
            if (middle is { } m && _rng.Chance(IsTavern ? 1 : 0.6f))
            {
                bool swap = _rng.Chance(0.5f);
                _plan.Rooms.Add(new Room(swap ? Side : RoomUse.Chamber, 0, small with { MaxZ = m - T / 2 }));
                _plan.Rooms.Add(new Room(swap ? RoomUse.Chamber : Side, 0, small with { MinZ = m + T / 2 }));
                _plan.Partitions.Add(new Partition(0, true, x, inside.MinZ, inside.MaxZ, [-side, side]));
                _plan.Partitions.Add(new Partition(0, false, m, small.MinX, small.MaxX, []));
            }
            else
            {
                _plan.Rooms.Add(new Room(IsTavern || tall && _rng.Chance(0.5f) ? Side : RoomUse.Chamber, 0, small));
                // The stair takes the back wall.
                _plan.Partitions.Add(new Partition(0, true, x, inside.MinZ, inside.MaxZ, [tall || _rng.Chance(0.5f) ? side : -side]));
            }
        }
        else
        {
            _plan.Rooms.Add(new Room(Main, 0, inside));
        }
        _plan.Hearth = Fireplace(chimney, wall);
        Keep(0, HearthStone(_plan.Hearth));
        foreach (var (storey, area) in _plan.Doorways()) Keep(storey, area.Grow(0.6f));
    }

    private void UpperFloor()
    {
        var below = _plan.Rooms[0].Area;
        var above = InteriorPlan.Inside(_hall, 1);
        const float width = 0.85f;
        float run = Math.Clamp(below.Width - 1.5f, 2, 2.5f);
        var options = new List<Stair>();
        foreach (int up in (int[])[1, -1])
            for (float x = below.MinX; x + run <= below.MaxX + 1e-3f; x += 0.1f)
            {
                var stair = new Stair(new Rect(x, below.MinZ, x + run, below.MinZ + width), up);
                if (!_passages.Any(stair.Area.Overlaps) && below.Contains(Rect.Around(stair.Foot, new Vector2(0.3f))) && above.Contains(Rect.Around(stair.Head, new Vector2(0.35f)))) options.Add(stair);
            }
        // Prefer a stair that leaves the windows behind it alone.
        var rest = options.OrderBy(_ => _rng.Value()).OrderBy(s => _hall.Openings.Count(o => o is { Face: Face.Back, Storey: 0 } && MathF.Abs(-o.Along - s.Area.Center.X) < run / 2 + 0.3f)).ToList();
        _plan.Rooms.Add(new Room(RoomUse.Chamber, 1, above));
        foreach (var stair in rest)
        {
            _plan.Stair = stair;
            // Upstairs somebody must get past the chimney to both ends.
            var up = Walk(1);
            if (Reaches(0, stair.Foot) && up.Near(new Vector2(above.MinX + 0.4f, above.MaxZ - 0.4f)) && up.Near(new Vector2(above.MaxX - 0.4f, above.MaxZ - 0.4f))) break;
            _plan.Stair = null;
        }
        // Never happens with the sizes a recipe allows; a test watches over it.
        if (_plan.Stair is not { } s) { _plan.Rooms.RemoveAt(_plan.Rooms.Count - 1); return; }
        Keep(0, Rect.Around(s.Foot, new Vector2(0.4f, 0.42f)));
        Keep(1, Rect.Around(s.Head, new Vector2(0.4f, 0.42f)));
        _places.Add((0, s.Foot));
        if (_plan.Building.Kind == BuildingKind.Warehouse) return;

        // A landing with the stair, and a chamber beside it if both are big enough.
        var walls = new List<(float X, bool ChamberRight)>();
        float left = MathF.Min(s.Hole.MinX, MathF.Min(s.Head.X - 0.45f, _plan.Hearth!.ChimneyX - 0.36f)), right = MathF.Max(s.Hole.MaxX, MathF.Max(s.Head.X + 0.45f, _plan.Hearth.ChimneyX + 0.36f));
        float least = IsTavern ? 2.5f : 1.9f;
        for (float x = above.MinX + least; x <= above.MaxX - least; x += 0.1f)
            if (ClearOfWindows(1, x) && (x > right + T || x < left - T)) walls.Add((x, x > right));
        if (walls.Count == 0) return;
        _plan.Rooms.RemoveAt(_plan.Rooms.Count - 1);
        var landing = above;
        var first = walls[_rng.Index(walls.Count)];
        SplitOff(first.X, first.ChamberRight);
        // A tavern has guest rooms at both ends.
        var others = walls.Where(w => w.ChamberRight != first.ChamberRight).ToList();
        if (IsTavern && others.Count > 0) SplitOff(others[_rng.Index(others.Count)].X, !first.ChamberRight);
        _plan.Rooms.Add(new Room(RoomUse.Landing, 1, landing));

        void SplitOff(float at, bool chamberRight)
        {
            _plan.Rooms.Add(new Room(RoomUse.Chamber, 1, chamberRight ? above with { MinX = at + T / 2 } : above with { MaxX = at - T / 2 }));
            landing = chamberRight ? landing with { MaxX = at - T / 2 } : landing with { MinX = at + T / 2 };
            // Not right behind the chimney.
            float nearest = MathF.Abs(at - _plan.Hearth!.ChimneyX) < 1.2f ? 0.36f + RoomWalk.Radius + DoorHalf + 0.05f : 0.2f;
            _plan.Partitions.Add(new Partition(1, true, at, above.MinZ, above.MaxZ, [_rng.Range(nearest, above.MaxZ - DoorHalf - 0.12f)]));
        }
        foreach (var (storey, area) in _plan.Doorways()) if (storey == 1) Keep(1, area.Grow(0.6f));
    }

    private void Barn()
    {
        var inside = InteriorPlan.Inside(_hall, 0);
        _plan.Rooms.Add(new Room(RoomUse.Barn, 0, inside));
        // The way in stays open right through; hay on one side, animals on the other.
        Keep(0, new Rect(-1.2f, inside.MinZ + 1.4f, 1.2f, inside.MaxZ));
        _places.Add((0, new Vector2(0, 0)));
        int side = _rng.Chance(0.5f) ? 1 : -1;
        Rect Half(int s) => s > 0 ? inside with { MinX = 1.25f } : inside with { MaxX = -1.25f };
        Against(0, Half(side), "HayPile", corner: true);
        Against(0, Half(side), "HayPile", corner: true);
        // Under a flat roof there is no loft to climb to.
        if (!_hall.Style.Flat) Against(0, Half(side), "Ladder");
        int stalls = (int)((inside.Depth - 0.9f) / 1.9f);
        for (int i = 0; i < stalls; i++)
        {
            var at = new Vector2(side > 0 ? inside.MinX + Furniture.Get("Manger").Half.Y : inside.MaxX - Furniture.Get("Manger").Half.Y, inside.MinZ + 0.85f + i * 1.9f);
            Put(0, inside, "Manger", at, side * MathF.PI / 2);
        }
        foreach (var name in (string[])["ToolRack", "Sacks", "Barrel", "Crate", "Bucket", "Sacks"]) if (_rng.Chance(0.75f)) Against(0, inside, name);
    }

    private void Chapel()
    {
        var nave = InteriorPlan.Inside(_hall, 0);
        float half = _plan.Building.TowerWidth / 2 - InteriorPlan.WallThickness, start = _hall.Width / 2;
        var entrance = new Rect(start, -half, start + _plan.Building.TowerWidth - InteriorPlan.WallThickness, half);
        _plan.Rooms.Add(new Room(RoomUse.Entrance, 0, entrance));
        _plan.Rooms.Add(new Room(RoomUse.Nave, 0, nave));
        Keep(0, new Rect(nave.MinX + 1.9f, -0.45f, entrance.MaxX, 0.45f)); // the aisle
        _places.Add((0, new Vector2(nave.MinX + 2.2f, 0)));
        bool church = _plan.Building.Worship == Worship.Church;
        if (_plan.Building.Worship != Worship.Mosque) Put(0, nave, church ? "Altar" : "Offerings", new Vector2(nave.MinX + 0.75f, 0), MathF.PI / 2);
        foreach (int side in (int[])[1, -1]) Put(0, nave, "CandleStand", new Vector2(nave.MinX + 0.6f, side * 1.45f), MathF.PI / 2);
        var pew = Furniture.Get("Pew").Half;
        float z = 0.55f + pew.X;
        for (float x = nave.MinX + 3.1f; x + pew.Y < nave.MaxX - 0.8f; x += 1.05f)
            foreach (int side in (int[])[1, -1]) Put(0, nave, church ? "Pew" : "Mat", new Vector2(x, side * z), -MathF.PI / 2, false);
        if (church) Put(0, nave, "Font", new Vector2(nave.MinX + 1.7f, nave.MaxZ - 0.5f), MathF.PI);
        Against(0, entrance, "Bench");
        Against(0, nave, "Chest");
    }

    private void Smithy()
    {
        var inside = InteriorPlan.Inside(_hall, 0);
        _plan.Rooms.Add(new Room(RoomUse.Forge, 0, inside));
        _plan.Hearth = ForgeFire(_hall);
        var (_, mouth, chimney) = _plan.Hearth;
        float front = mouth > 0 ? _plan.Hearth.Area.MaxX : _plan.Hearth.Area.MinX;
        // The smith turns from the fire to the anvil in one step.
        Put(0, inside, "Anvil", new Vector2(front + mouth * 1.25f, -0.35f), -mouth * MathF.PI / 2);
        Keep(0, mouth > 0 ? new Rect(front, -0.6f, front + 0.8f, 0.6f) : new Rect(front - 0.8f, -0.6f, front, 0.6f));
        _places.Add((0, new Vector2(front + mouth * 0.45f, 0)));
        Put(0, inside, "Bellows", new Vector2(chimney + mouth * 0.05f, -0.62f - Furniture.Get("Bellows").Half.Y - 0.04f), MathF.PI);
        foreach (var name in (string[])["SmithRack", "Trough", "Workbench", "Grindstone", "SmithRack", "Barrel", "Crate", "Stool", "Bucket", "Barrel"]) Against(0, inside, name);
    }

    private void Store()
    {
        var inside = InteriorPlan.Inside(_hall, 0);
        _plan.Rooms.Add(new Room(RoomUse.Store, 0, inside));
        _places.Add((0, inside.Center));
        foreach (var name in (string[])["Nets", "Barrel", "Workbench", "Crate", "Barrel", "ToolRack", "Bucket", "Stool"]) if (name is "Nets" or "Barrel" || _rng.Chance(0.75f)) Against(0, inside, name, corner: name is "Nets" or "Barrel");
    }

    /// <summary>Goods along the walls, and a way through the middle for a cart. Upstairs is one large loft.</summary>
    private void Warehouse()
    {
        var inside = InteriorPlan.Inside(_hall, 0);
        _plan.Rooms.Add(new Room(RoomUse.Store, 0, inside));
        Keep(0, new Rect(-1.1f, inside.MinZ + 2.2f, 1.1f, inside.MaxZ));
        _places.Add((0, inside.Center));
        if (_hall.Storeys > 1)
        {
            UpperFloor();
            if (_plan.Stair is not null)
            {
                _plan.Rooms[^1] = _plan.Rooms[^1] with { Use = RoomUse.Store };
                // Whatever the hoist brings up has to come in.
                var above = InteriorPlan.Inside(_hall, 1);
                Keep(1, new Rect(-1, above.MaxZ - 1.6f, 1, above.MaxZ));
                _places.Add((1, above.Center));
            }
        }
        foreach (var room in _plan.Rooms.ToList())
            foreach (var name in (string[])["Crate", "Barrel", "Sacks", "Crate", "Barrel", "Crate", "Sacks", "Barrel", "Shelf", "Crate", "Sacks", "Workbench", "Barrel", "Crate", "Crate", "Sacks", "Barrel", "Barrel", "Crate", "Sacks"])
                if (_rng.Chance(0.9f)) Against(room.Storey, room.Area, name);
    }

    /// <summary>One large room on every storey: stores and guards, the great hall, and the chamber of whoever owns it all.</summary>
    private void Stronghold()
    {
        RoomUse[] uses = [RoomUse.Store, RoomUse.Hall, RoomUse.Chamber];
        for (int storey = 0; storey < _hall.Storeys; storey++) _plan.Rooms.Add(new Room(uses[Math.Min(storey, uses.Length - 1)], storey, InteriorPlan.Inside(_hall, storey)));
        _plan.Stair = KeepMesher.Flight(_hall, 0);
        _plan.Higher.AddRange(KeepMesher.Flights(_hall).Skip(1));
        foreach (var flight in _plan.Flights) { Landings(flight); _places.Add((flight.From, flight.Foot)); }
        foreach (var room in _plan.Rooms)
        {
            var a = room.Area;
            if (room.Storey > 0) Put(room.Storey, a, "WallFire", new Vector2(a.MinX + Furniture.Get("WallFire").Half.Y + 0.01f, 0), MathF.PI / 2);
            if (room.Use == RoomUse.Chamber) for (int i = 0; i < 6 && !Against(room.Storey, a, "Bed", corner: true); i++) { }
            string[] things = room.Use switch
            {
                RoomUse.Store => ["WeaponRack", "WeaponRack", "TableSet", "Barrel", "Crate", "Barrel", "Sacks", "Crate", "Barrel", "Shelf", "Sacks", "Barrel", "Crate", "Barrel", "Crate", "Barrel", "Sacks", "Crate"],
                RoomUse.Hall => ["WeaponRack", "CandleStand", "CandleStand", "WeaponRack", "Chest", "Bench", "Cupboard", "Barrel", "Bench", "Barrel"],
                _ => ["Chest", "Cupboard", "CandleStand", "Table", "Stool", "Chest", "Shelf", "SpinningWheel", "Bench", "Chest", "Stool"],
            };
            if (room.Use == RoomUse.Hall)
            {
                // The lord sits at the end of the table, facing the fire.
                float seat = a.MaxX - Furniture.Get("HighSeat").Half.Y - 0.02f;
                Put(room.Storey, a, "HighSeat", new Vector2(seat, 0), -MathF.PI / 2);
                Put(room.Storey, a, "LongTable", new Vector2((a.MinX + a.MaxX) / 2 + 0.15f, 0), 0);
            }
            foreach (var name in things) if (_rng.Chance(0.92f)) Against(room.Storey, a, name, corner: name is "Barrel" or "Crate");
        }
    }

    /// <summary>Beds in two rows with their heads to the walls and a way between them. The end with the fire is where everybody sits.</summary>
    private void Barracks()
    {
        var inside = InteriorPlan.Inside(_hall, 0);
        _plan.Rooms.Add(new Room(RoomUse.Barracks, 0, inside));
        int side = _hall.ChimneyX < 0 ? -1 : 1;
        float End(float in_) => side > 0 ? inside.MaxX - in_ : inside.MinX + in_;
        _places.Add((0, inside.Center));
        Vector2 fire = Furniture.Get("WallFire").Half, bed = Furniture.Get("Bed").Half;
        Put(0, inside, "WallFire", new Vector2(End(fire.Y + 0.01f), 0), -side * MathF.PI / 2);
        Put(0, inside, Own("TableSet"), new Vector2(End(1.05f), inside.MinZ + 0.95f), 0);
        Put(0, inside, Own("TableSet"), new Vector2(End(1.05f), inside.MaxZ - 0.95f), MathF.PI);
        // Weapons by the other end, where the last man of the row can reach them.
        foreach (int s in (int[])[1, -1]) Put(0, inside, "WeaponRack", new Vector2(side > 0 ? inside.MinX + 0.2f : inside.MaxX - 0.2f, s * 0.8f), side * MathF.PI / 2);
        for (float x = 0.45f + bed.X; x < inside.Width - 2.4f; x += 1.42f)
            foreach (bool back in (bool[])[true, false])
                Put(0, inside, Own("Bed"), new Vector2(side > 0 ? inside.MinX + x : inside.MaxX - x, back ? inside.MinZ + bed.Y + 0.03f : inside.MaxZ - bed.Y - 0.03f), back ? 0 : MathF.PI);
        foreach (var name in (string[])["Barrel", "Chest", "Stool", "Bucket", "Chest"]) Against(0, inside, name, corner: name == "Barrel");
    }

    /// <summary>Spears and shields along every wall, and somewhere to mend and sharpen them.</summary>
    private void Armoury()
    {
        var inside = InteriorPlan.Inside(_hall, 0);
        _plan.Rooms.Add(new Room(RoomUse.Armoury, 0, inside));
        _places.Add((0, inside.Center));
        for (float x = inside.MinX + 0.85f; x < inside.MaxX - 0.8f; x += 1.6f) Put(0, inside, "WeaponRack", new Vector2(x, inside.MinZ + 0.19f), 0);
        foreach (int s in (int[])[1, -1]) for (int i = 0; i < 2; i++) Put(0, inside, "WeaponRack", new Vector2(s * (inside.MaxX - 0.19f), (i == 0 ? -0.75f : 0.85f)), -s * MathF.PI / 2);
        foreach (var name in (string[])["Workbench", "Grindstone", "Chest", "Chest", "Barrel", "Crate", "Crate", "Stool"]) Against(0, inside, name, corner: name is "Barrel" or "Crate");
    }

    /// <summary>Nothing may stand where somebody steps on or off a stair.</summary>
    private void Landings(Stair s)
    {
        Keep(s.From, Rect.Around(s.Foot, new Vector2(0.4f, 0.42f)));
        Keep(s.From + 1, Rect.Around(s.Head, new Vector2(0.4f, 0.42f)));
    }

    private void Mill()
    {
        var inside = InteriorPlan.Inside(_hall, 0);
        _plan.Rooms.Add(new Room(RoomUse.Mill, 0, inside));
        _places.Add((0, inside.Center));
        // The shaft of the wheel comes through the middle of the back wall.
        Put(0, inside, "Millworks", new Vector2(0, inside.MinZ + Furniture.Get("Millworks").Half.Y), 0);
        foreach (var name in (string[])["GrainBin", "Sacks", "Sacks", "Workbench", "Barrel", "Sacks", "Stool", "Bucket"]) Against(0, inside, name);
    }

    // ---------------------------------------------------------------- furniture

    private void Furnish(Room room)
    {
        string[] things = room.Use switch
        {
            RoomUse.Living => ["TableSet", "Cupboard", "Shelf", "Chest", "SpinningWheel", "Bucket", "Stool", "Barrel", "Bench"],
            RoomUse.Chamber => [_plan.Furnishings.Any(f => Furniture.Get(f.Model).Is("Bed") && f.Storey == room.Storey && room.Area.Contains(f.Area)) ? "Chest" : "Bed", _rng.Chance(0.5f) || IsTavern ? "Bed" : "Cradle", "Stool", "Shelf", "Chest"],
            RoomUse.Taproom => ["Bar", "TableSet", "TableSet", "TableSet", "Barrel", "TableSet", "Bench", "Barrel", "Table", "Stool"],
            RoomUse.Kitchen => ["Table", "Shelf", "Cupboard", "Barrel", "Sacks", "Bucket", "Crate"],
            RoomUse.Pantry => ["Shelf", "Barrel", "Sacks", "Crate", "Barrel", "Sacks", "Shelf"],
            // Only asked for by hand. The buildings made for them have their own way above.
            RoomUse.Barn => ["HayPile", "Manger", "ToolRack", "Manger", "Sacks", "Barrel", "Crate", "Bucket"],
            RoomUse.Forge => ["Anvil", "SmithRack", "Trough", "Workbench", "Grindstone", "Barrel", "Crate"],
            RoomUse.Store => ["Nets", "Barrel", "Crate", "Barrel", "ToolRack", "Workbench", "Bucket"],
            RoomUse.Mill => ["GrainBin", "Sacks", "Workbench", "Sacks", "Barrel", "Bucket"],
            RoomUse.Nave when _plan.Building.Worship == Worship.Mosque => ["Mat", "Mat", "Mat", "Mat", "CandleStand", "CandleStand", "Mat", "Mat"],
            RoomUse.Nave when _plan.Building.Worship == Worship.Temple => ["Offerings", "CandleStand", "CandleStand", "Mat", "Mat", "Mat", "Mat", "Bench"],
            RoomUse.Nave => ["Altar", "CandleStand", "CandleStand", "Pew", "Pew", "Font", "Bench"],
            RoomUse.Entrance => ["Bench"],
            RoomUse.Hall => ["LongTable", "HighSeat", "WallFire", "WeaponRack", "CandleStand", "CandleStand", "Chest", "Bench"],
            RoomUse.Barracks => ["Bed", "Bed", "Bed", "WeaponRack", "Bed", "Bed", "Bed", "Chest", "TableSet", "Bed", "Chest", "Barrel"],
            RoomUse.Armoury => ["WeaponRack", "WeaponRack", "WeaponRack", "Workbench", "Chest", "WeaponRack", "Grindstone", "Crate", "Barrel", "Crate"],
            _ => ["Chest", "SpinningWheel", "Shelf", "Bed", "Bench", "Crate", "Stool"],
        };
        if (_plan.Set?.Also.GetValueOrDefault(room.Use) is { } also) things = [.. things.Take(1), .. also, .. things.Skip(1)];
        for (int i = 0; i < things.Length; i++)
        {
            // Enough is enough: people still have to turn around in here.
            if (_plan.Solids(room.Storey).Where(s => s.Overlaps(room.Area)).Sum(s => s.Width * s.Depth) > room.Area.Width * room.Area.Depth * 0.42f) return;
            // The first things make the room what it is; of the rest some are missing.
            if (i < 3 || _rng.Chance(0.7f))
                if (!Against(room.Storey, room.Area, things[i], corner: things[i] is "Bed" or "TableSet" or "Barrel"))
                {
                    if (things[i] == "TableSet") Against(room.Storey, room.Area, "Table");
                    // No tavern without a bar, even if it takes some daylight.
                    if (things[i] == "Bar") Against(room.Storey, room.Area, "Bar", shade: true);
                }
        }
    }

    /// <summary>Puts a piece by a wall of an area: the style's own one if it has any and there is room for it, or else the common one.</summary>
    private bool Against(int storey, Rect area, string model, bool corner = false, bool shade = false)
    {
        if (_plan.Set?.Instead.GetValueOrDefault(model) is { } own)
            foreach (var piece in own.OrderBy(_ => _rng.Value()).ToList()) if (AlongWalls(storey, area, piece, corner, shade)) return true;
        return AlongWalls(storey, area, model, corner, shade);
    }

    /// <summary>The style's own piece, if it takes no more room than the common one, for places that are counted out.</summary>
    private string Own(string model)
    {
        var common = Furniture.Get(model);
        return _plan.Set?.Instead.GetValueOrDefault(model)?.FirstOrDefault(n => Furniture.Get(n) is var k && k.Half.X <= common.Half.X && k.Half.Y <= common.Half.Y && k.Height < 0.95f) ?? model;
    }

    /// <summary>Tries places along the walls of an area.</summary>
    private bool AlongWalls(int storey, Rect area, string model, bool corner = false, bool shade = false)
    {
        var kind = Furniture.Get(model);
        for (int attempt = 0; attempt < 40; attempt++)
        {
            var face = (Face)_rng.Index(4);
            bool wide = face is Face.Front or Face.Back;
            float room = (wide ? area.Width : area.Depth) / 2 - kind.Half.X - 0.03f;
            if (room < 0) continue;
            float along = _rng.Chance(corner ? 0.85f : 0.25f) ? (_rng.Chance(0.5f) ? room : -room) : _rng.Signed() * room, deep = kind.Half.Y + 0.03f;
            var c = area.Center;
            var (at, yaw) = face switch
            {
                Face.Front => (new Vector2(c.X + along, area.MaxZ - deep), MathF.PI),
                Face.Back => (new Vector2(c.X + along, area.MinZ + deep), 0f),
                Face.Right => (new Vector2(area.MaxX - deep, c.Y + along), -MathF.PI / 2),
                _ => (new Vector2(area.MinX + deep, c.Y + along), MathF.PI / 2),
            };
            if (kind.Height > 0.95f && !shade && Shades(storey, face, at, kind)) continue;
            if (Put(storey, area, model, at, yaw)) return true;
        }
        return false;
    }

    /// <summary>Whether something tall would stand in front of a window.</summary>
    private bool Shades(int storey, Face face, Vector2 at, FurnitureKind kind)
    {
        if (storey == 0 && _hall.Wings.FirstOrDefault(w => w.Inside(_hall).Contains(at)) is { } wing) return ShadesIn(wing, at, kind);
        var inside = InteriorPlan.Inside(_hall, storey);
        float gap = face switch { Face.Front => inside.MaxZ - at.Y, Face.Back => at.Y - inside.MinZ, Face.Right => inside.MaxX - at.X, _ => at.X - inside.MinX };
        if (gap > kind.Half.Y + 0.1f) return false; // on an inner wall
        return Windows(storey, face).Any(o => MathF.Abs((face is Face.Front or Face.Back ? at.X : at.Y) - o.At) < kind.Half.X + o.Half);
    }

    private bool ShadesIn(Wing wing, Vector2 at, FurnitureKind kind)
    {
        var toMain = wing.ToMain(_hall);
        foreach (var o in wing.Hall.Openings)
        {
            var p = Vector3.Transform(BuildingMesher.WallOf(o.Face, wing.Hall.Width, wing.Hall.Depth, 0).At(o.Along, 0, -InteriorPlan.WallThickness), toMain);
            if (Vector2.Distance(new(p.X, p.Z), at) < kind.Half.X + o.Width / 2) return true;
        }
        return false;
    }

    private bool Put(int storey, Rect room, string model, Vector2 at, float yaw, bool use = true)
    {
        var kind = Furniture.Get(model);
        bool turned = MathF.Abs(MathF.Sin(yaw)) > 0.5f;
        var area = Rect.Around(at, turned ? new Vector2(kind.Half.Y, kind.Half.X) : kind.Half);
        if (!room.Contains(area) || _keepClear.Any(k => k.Storey == storey && k.Area.Overlaps(area)) || _plan.Solids(storey).Any(s => s.Grow(0.02f).Overlaps(area))) return false;
        var front = at + new Vector2(MathF.Sin(yaw), MathF.Cos(yaw)) * (kind.Half.Y + RoomWalk.Radius + 0.05f);
        var walk = Walk(storey, area);
        // Reaching the end of a bench or a bed is enough when its front is blocked.
        if (!use) front = at + new Vector2(0, -MathF.Sign(at.Y)) * (kind.Half.X + RoomWalk.Radius + 0.05f);
        if (!walk.Near(front) || _places.Any(p => p.Storey == storey && !walk.Near(p.At))) return false;
        foreach (var (level, doorway) in _plan.Doorways()) if (level == storey && !_lost.Contains(doorway.Center) && !walk.Near(doorway.Center)) return false;
        _plan.Furnishings.Add(new Furnishing(model, storey, at, yaw, area, front));
        _places.Add((storey, front));
        return true;
    }

    // ---------------------------------------------------------------- helpers

    private RoomWalk Walk(int storey, Rect? extra = null) => new(_plan, storey, storey == 0 ? _plan.Door : _plan.To(storey)!.Head, extra);
    private bool Reaches(int storey, Vector2 p) => Walk(storey).Near(p) && _plan.Doorways().All(d => d.Storey != storey || Walk(storey).Near(d.Area.Center));
    private void Keep(int storey, Rect area) => _keepClear.Add((storey, area));

    /// <summary>A place in the room that has to stay reachable.</summary>
    private Vector2 Middle(Room room)
    {
        var walk = Walk(room.Storey);
        var spots = from x in Enumerable.Range(1, 9) from z in Enumerable.Range(1, 9) select new Vector2(room.Area.MinX + room.Area.Width * x / 10, room.Area.MinZ + room.Area.Depth * z / 10);
        return spots.OrderBy(p => Vector2.DistanceSquared(p, room.Area.Center)).Where(p => walk.Near(p, 0.05f)).DefaultIfEmpty(room.Area.Center).First();
    }

    /// <summary>Middles and half widths of the windows in a wall, along X or Z.</summary>
    private IEnumerable<(float At, float Half)> Windows(int storey, Face face) =>
        _hall.Openings.Where(o => o.Face == face && o.Storey == storey).Select(o => (face is Face.Front or Face.Left ? o.Along : -o.Along, o.Width / 2 + 0.06f));

    /// <summary>Whether a wall along Z at this x would miss the windows and doors at both its ends.</summary>
    private bool ClearOfWindows(int storey, float x) => ClearOfWindows(storey, x, Face.Front) && ClearOfWindows(storey, x, Face.Back);
    private bool ClearOfWindows(int storey, float at, Face face) => Windows(storey, face).All(o => MathF.Abs(at - o.At) > o.Half + T / 2);
}
