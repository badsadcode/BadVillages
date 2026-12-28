using System.Numerics;

namespace BadVillages.Core;

public enum RoomUse { Living, Chamber, Pantry, Landing, Barn, Entrance, Nave, Mill, Forge, Taproom, Kitchen, Store, Hall, Barracks, Armoury }

/// <summary>A rectangle on the floor, along the building's walls.</summary>
public readonly record struct Rect(float MinX, float MinZ, float MaxX, float MaxZ)
{
    public float Width => MaxX - MinX;
    public float Depth => MaxZ - MinZ;
    public Vector2 Center => new((MinX + MaxX) / 2, (MinZ + MaxZ) / 2);
    public Rect Grow(float by) => new(MinX - by, MinZ - by, MaxX + by, MaxZ + by);
    public bool Contains(Vector2 p) => p.X >= MinX && p.X <= MaxX && p.Y >= MinZ && p.Y <= MaxZ;
    public bool Contains(Rect r) => r.MinX >= MinX - 1e-3f && r.MaxX <= MaxX + 1e-3f && r.MinZ >= MinZ - 1e-3f && r.MaxZ <= MaxZ + 1e-3f;
    public bool Overlaps(Rect r) => r.MinX < MaxX - 1e-3f && r.MaxX > MinX + 1e-3f && r.MinZ < MaxZ - 1e-3f && r.MaxZ > MinZ + 1e-3f;
    public static Rect Around(Vector2 center, Vector2 half) => new(center.X - half.X, center.Y - half.Y, center.X + half.X, center.Y + half.Y);
}

public sealed record Room(RoomUse Use, int Storey, Rect Area);

/// <summary>A thin wall between rooms, from wall to wall.</summary>
/// <param name="AlongZ">Whether it runs along Z, at x = <paramref name="At"/>; otherwise along X, at that z.</param>
/// <param name="Doorways">Middles of the openings, on the axis it runs along.</param>
public sealed record Partition(int Storey, bool AlongZ, float At, float From, float To, IReadOnlyList<float> Doorways);

/// <param name="Area">The masonry on the ground floor.</param>
/// <param name="Mouth">The side the fire is on: 1 towards +X, -1 towards -X.</param>
/// <param name="ChimneyX">The stack rises here, through every storey.</param>
public sealed record Hearth(Rect Area, int Mouth, float ChimneyX);

/// <summary>A steep stair along the back wall, up from the ground floor. Keeps have more of them, some along the front.</summary>
/// <param name="Up">1 climbs towards +X, -1 towards -X.</param>
public sealed record Stair(Rect Area, int Up)
{
    /// <summary>The storey it starts on.</summary>
    public int From { get; init; }
    /// <summary>Whether it stands against the front wall.</summary>
    public bool Front => Area.Center.Y > 0;
    /// <summary>The opening above it. The first steps have enough headroom without one.</summary>
    public Rect Hole => Up > 0 ? Area with { MinX = Area.MinX + 0.35f } : Area with { MaxX = Area.MaxX - 0.35f };
    public Vector2 Foot => new(Up > 0 ? Area.MinX - 0.4f : Area.MaxX + 0.4f, Area.Center.Y);
    public Vector2 Head => new(Up > 0 ? Area.MaxX + 0.4f : Area.MinX - 0.4f, Area.Center.Y);
}

/// <param name="Model">A name from <see cref="Furniture"/>.</param>
/// <param name="Yaw">A multiple of a quarter turn. Unturned, the back is at -Z.</param>
/// <param name="Use">Where somebody stands to use it.</param>
public sealed record Furnishing(string Model, int Storey, Vector2 At, float Yaw, Rect Area, Vector2 Use);

/// <summary>
/// What is inside a building: rooms, inner walls, hearth, stair and furniture, in the coordinates of its hall, whose ridge
/// runs along X. Made from the <see cref="BuildingPlan"/> with a random stream of its own, so it never changes the outside.
/// </summary>
public sealed class InteriorPlan
{
    public const float WallThickness = 0.2f, PartitionThickness = 0.12f, DoorwayWidth = 0.95f, DoorwayHeight = 1.95f, FloorLift = 0.02f;

    public required BuildingPlan Building { get; init; }
    /// <summary>The furniture of its style, or null for the common one.</summary>
    public FurnitureSet? Set { get; init; }
    public List<Room> Rooms { get; } = [];
    public List<Partition> Partitions { get; } = [];
    public Hearth? Hearth { get; set; }
    public Stair? Stair { get; set; }
    /// <summary>Stairs that start above the ground floor. The last one may lead out onto the roof.</summary>
    public List<Stair> Higher { get; } = [];
    public IEnumerable<Stair> Flights => Stair is { } first ? Higher.Prepend(first) : Higher;
    /// <summary>The stair that arrives on a storey.</summary>
    public Stair? To(int storey) => Flights.FirstOrDefault(f => f.From == storey - 1);
    public List<Furnishing> Furnishings { get; } = [];
    /// <summary>Doorways into the wings, through the wall of the hall: index of the wing and the middle, on the hall's X or Z.</summary>
    public List<(int Wing, float At)> Passages { get; } = [];
    /// <summary>Just inside the door.</summary>
    public required Vector2 Door { get; init; }

    public HallPlan Hall => Building.Hall;
    /// <summary>Whether the roof can be seen from inside; otherwise there is a ceiling.</summary>
    public bool OpenRoof => !Hall.Style.Flat && (Building.Kind is BuildingKind.Barn or BuildingKind.Chapel or BuildingKind.Smithy or BuildingKind.FishingHut or BuildingKind.Armoury || Building.Kind == BuildingKind.Warehouse && Hall.Storeys == 1 || Hall.Round || Hall.Style.OpenFire && Building.Kind is BuildingKind.House or BuildingKind.Tavern && Hall.ChimneyX is null);
    public float FloorOf(int storey) => storey * Hall.WallHeight + FloorLift;

    /// <summary>The floor of a storey between its outer walls. In a round hut this is the square whose corners touch the wall.</summary>
    public static Rect Inside(HallPlan h, int storey)
    {
        if (h.Round) return Rect.Around(Vector2.Zero, new Vector2((h.Width / 2 - h.Thickness) * MathF.Sqrt(0.5f)));
        float x = h.Width / 2 + storey * h.Jetty - h.Thickness, z = h.Depth / 2 + storey * h.Jetty - h.Thickness;
        return new Rect(-x, -z, x, z);
    }

    /// <summary>Windmills have no rooms yet.</summary>
    public static bool Fits(BuildingPlan building) => !building.OnMillHill && building.Decay == Decay.None;

    /// <summary>Openings to walk through between rooms, as deep as the walls they go through.</summary>
    public IEnumerable<(int Storey, Rect Area)> Doorways()
    {
        const float half = DoorwayWidth / 2, deep = PartitionThickness / 2 + 0.01f;
        foreach (var p in Partitions)
            foreach (float at in p.Doorways)
                yield return (p.Storey, p.AlongZ ? new Rect(p.At - deep, at - half, p.At + deep, at + half) : new Rect(at - half, p.At - deep, at + half, p.At + deep));
        foreach (var (wing, at) in Passages)
        {
            float x = Hall.Width / 2, z = Hall.Depth / 2, out_ = 0.01f, in_ = WallThickness + 0.01f;
            yield return (0, Hall.Wings[wing].Side switch
            {
                Face.Front => new Rect(at - half, z - in_, at + half, z + out_), Face.Back => new Rect(at - half, -z - out_, at + half, -z + in_),
                Face.Right => new Rect(x - in_, at - half, x + out_, at + half), _ => new Rect(-x - out_, at - half, -x + in_, at + half),
            });
        }
        // Between the blocks of an own house.
        foreach (var way in Building.Own?.Ways ?? []) yield return (0, way);
        // From the door of a round hut to the square its furniture stands in.
        if (Hall.Round) yield return (0, new Rect(-0.6f, Inside(Hall, 0).MaxZ - 0.01f, 0.6f, Hall.Depth / 2 - WallThickness));
        if (Building.Kind == BuildingKind.Chapel) yield return (0, new Rect(Hall.Width / 2 - WallThickness - 0.01f, -ArchWidth / 2, Hall.Width / 2 + 0.01f, ArchWidth / 2));
    }

    /// <summary>Between a chapel's entrance and its nave.</summary>
    public const float ArchWidth = 1.5f, ArchHeight = 2.5f;

    /// <summary>What nobody can walk through on a storey.</summary>
    public IEnumerable<Rect> Solids(int storey)
    {
        if (Hearth is { } hearth) yield return storey == 0 ? hearth.Area : Rect.Around(new Vector2(hearth.ChimneyX, 0), new Vector2(0.36f));
        foreach (var stair in Flights) if (stair.From == storey) yield return stair.Area; else if (stair.From == storey - 1) yield return stair.Hole;
        foreach (var f in Furnishings) if (f.Storey == storey) yield return f.Area;
    }
}

/// <summary>Finds out where somebody can walk on one storey, on a fine grid.</summary>
public sealed class RoomWalk
{
    public const float Radius = 0.28f;
    private const float Cell = 0.1f;
    private readonly Rect _bounds;
    private readonly int _across, _down;
    private readonly bool[] _reached;

    public RoomWalk(InteriorPlan plan, int storey, Vector2 start, Rect? extra = null)
    {
        var open = plan.Rooms.Where(r => r.Storey == storey).Select(r => r.Area).Concat(plan.Doorways().Where(d => d.Storey == storey).Select(d => d.Area)).ToArray();
        var solid = plan.Solids(storey).Concat(extra is { } e ? [e] : Array.Empty<Rect>()).Select(r => r.Grow(Radius)).ToArray();
        _bounds = new Rect(open.Min(r => r.MinX), open.Min(r => r.MinZ), open.Max(r => r.MaxX), open.Max(r => r.MaxZ));
        _across = (int)(_bounds.Width / Cell) + 1;
        _down = (int)(_bounds.Depth / Cell) + 1;
        _reached = new bool[_across * _down];
        var seen = new bool[_across * _down];
        var queue = new Queue<int>();
        Visit(Index(start));
        while (queue.TryDequeue(out int i))
        {
            int x = i % _across, z = i / _across;
            if (x > 0) Visit(i - 1);
            if (x < _across - 1) Visit(i + 1);
            if (z > 0) Visit(i - _across);
            if (z < _down - 1) Visit(i + _across);
        }

        void Visit(int i)
        {
            if (seen[i]) return;
            seen[i] = true;
            if (Free(new Vector2(_bounds.MinX + i % _across * Cell, _bounds.MinZ + i / _across * Cell))) { _reached[i] = true; queue.Enqueue(i); }
        }

        bool Free(Vector2 p)
        {
            foreach (var s in solid) if (s.Contains(p)) return false;
            for (int i = 0; i < 8; i++)
            {
                var q = p + new Vector2(MathF.Cos(i * MathF.PI / 4), MathF.Sin(i * MathF.PI / 4)) * Radius;
                bool inside = false;
                foreach (var o in open) if (o.Contains(q)) { inside = true; break; }
                if (!inside) return false;
            }
            return true;
        }
    }

    private int Index(Vector2 p) => Math.Clamp((int)MathF.Round((p.Y - _bounds.MinZ) / Cell), 0, _down - 1) * _across + Math.Clamp((int)MathF.Round((p.X - _bounds.MinX) / Cell), 0, _across - 1);

    /// <summary>Whether somebody can get within an arm's length of a place.</summary>
    public bool Near(Vector2 p, float reach = 0.25f)
    {
        int around = (int)(reach / Cell);
        for (int z = -around; z <= around; z++)
            for (int x = -around; x <= around; x++)
            {
                var q = p + new Vector2(x, z) * Cell;
                if (_bounds.Contains(q) && _reached[Index(q)]) return true;
            }
        return false;
    }
}
