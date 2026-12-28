using System.Numerics;

namespace BadVillages.Core;

public enum PlotKind { Home, Farm, Chapel, Green, Windmill, Watermill, Smithy, Tavern, Townhouse, Hut, Rowhouse, Warehouse, Castle, Garrison,
    /// <summary>A barn on its own. Only people put one there.</summary>
    Barn }

/// <param name="Area">The street side is local +Z.</param>
/// <param name="GateX">Middle of the opening to the street, along local X.</param>
public sealed record Plot(int Id, PlotKind Kind, Obb Area, float GateX = 0)
{
    public Vector2 Gate => Area.ToWorld(GateX, Area.Half.Y);
}

/// <param name="Model">Index into the catalog.</param>
public sealed record PlacedBuilding(int Plot, int Model, BuildingPlan Plan, Obb Footprint)
{
    /// <summary>World height of the floor.</summary>
    public float Floor { get; init; }
    /// <summary>Steps or ramp in front of the door, if the ground there is lower than the floor.</summary>
    public int? Approach { get; init; }
    /// <summary>How far the approach reaches out from the foundation.</summary>
    public float ApproachLength { get; init; }

    public Vector2 Door => Footprint.ToWorld(Plan.DoorX, Plan.DoorZ);
    /// <summary>The parts of the footprint with walls on them; the rest is yard.</summary>
    public IEnumerable<Obb> Blocks() => Plan.Hall.Wings.Count == 0 ? [Footprint] : Plan.Blocks().Select(r => new Obb(Footprint.ToWorld(r.Center.X, r.Center.Y), new Vector2(r.Width, r.Depth) / 2, Footprint.Yaw));
    /// <summary>Metres from a place to the nearest wall; 0 inside.</summary>
    public float Distance(Vector2 p) => Plan.Hall.Wings.Count == 0 ? Footprint.Distance(p) : Blocks().Min(b => b.Distance(p));
    /// <summary>Where someone leaving through the door first stands on the ground.</summary>
    public Vector2 Foot => Footprint.ToWorld(Plan.DoorX, Plan.DoorZ + ApproachLength + 0.35f);
    /// <summary>The ground covered by the approach.</summary>
    public Obb ApproachArea
    {
        get
        {
            float half = MathF.Max(Plan.DoorWidth / 2 + 0.2f, Plan.Kind is BuildingKind.Smithy or BuildingKind.Warehouse ? 1.55f : 0.75f);
            return new Obb(Footprint.ToWorld(Plan.DoorX, Plan.DoorZ + ApproachLength / 2), new Vector2(half, ApproachLength / 2), Footprint.Yaw);
        }
    }
}

/// <param name="Gap">The opening of a gate rather than a panel.</param>
public readonly record struct FenceRun(Vector2 From, Vector2 To, FenceKind Kind, bool Gap = false);

/// <param name="Level">World height of the water.</param>
public sealed record Pond(Polygon Shore, float Level);

/// <param name="Fallow">Nobody has ploughed it for years, and the grass is coming back.</param>
public sealed record Field(Obb Area, ulong Seed, bool Fallow = false);

public readonly record struct Instance(int Model, Vector3 Position, Quaternion Rotation, Vector3 Scale)
{
    public Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);
}

/// <summary>Where everything stands. No meshes yet, apart from the catalog it chooses from.</summary>
public sealed class VillagePlan
{
    public required VillageRecipe Recipe { get; init; }
    public required BuildingStyle Style { get; init; }
    public required Catalog Catalog { get; init; }
    public required Terrain Terrain { get; init; }
    /// <summary>What the village was built from. Drawing this by hand gives practically the same village.</summary>
    public required Sketch Sketch { get; init; }
    /// <summary>Roads with plots along them. None if nobody has drawn one yet.</summary>
    public required IReadOnlyList<Polyline> Streets { get; init; }
    /// <summary>Narrow ways without plots, the one to the mill included.</summary>
    public required List<Polyline> Tracks { get; init; }
    public required IReadOnlyList<Polygon> Greens { get; init; }
    /// <summary>Paved, up to the middle of a road that runs around it.</summary>
    public required IReadOnlyList<Polygon> Squares { get; init; }
    /// <summary>Greens and squares: ground that stays free of plots.</summary>
    public IEnumerable<Polygon> Commons => Greens.Concat(Squares);
    /// <summary>Whether any of it is paved.</summary>
    public bool Paved => Squares.Count > 0 || Quay is not null || Cobbled || PavedGarrison;
    /// <summary>Whether that includes the streets.</summary>
    public bool Cobbled => Recipe.Paving == StreetPaving.Cobbles || Recipe.Paving == StreetPaving.Usual && Recipe.Settlement == Settlement.Town;
    /// <summary>Soldiers cobble the streets of their yard, unless the recipe says otherwise.</summary>
    public bool PavedGarrison => Garrisons.Count > 0 && Recipe.Paving is StreetPaving.Usual or StreetPaving.Cobbles;
    /// <summary>Areas full of equal houses.</summary>
    public IReadOnlyList<RowQuarter> Quarters { get; init; } = [];
    /// <summary>Areas where soldiers live.</summary>
    public IReadOnlyList<Polygon> Garrisons { get; init; } = [];
    public List<Pond> Ponds { get; } = [];
    public List<Watercourse> Watercourses { get; } = [];
    /// <summary>Null away from the coast.</summary>
    public Sea? Sea { get; set; }
    public List<Pier> Piers { get; } = [];
    /// <summary>Null without a port.</summary>
    public Quay? Quay { get; set; }
    public List<Bridge> Bridges { get; } = [];
    /// <summary>Null without a city wall.</summary>
    public Rampart? Rampart { get; set; }
    /// <summary>Null without a castle.</summary>
    public Castle? Castle { get; set; }
    /// <summary>The city wall and the castle's, as far as they stand.</summary>
    public IEnumerable<Rampart> Ramparts => new[] { Rampart, Castle?.Wall }.OfType<Rampart>();
    /// <summary>The tracks that nobody drew: to the mill and to the piers.</summary>
    public List<Polyline> Lanes { get; } = [];
    /// <summary>The track to the mill.</summary>
    public Polyline? Lane { get; set; }
    public List<Plot> Plots { get; } = [];
    public List<PlacedBuilding> Buildings { get; } = [];
    /// <summary>Trodden paths from doors to gates.</summary>
    public List<Polyline> Paths { get; } = [];
    public List<FenceRun> Fences { get; } = [];
    public List<Obb> Gardens { get; } = [];
    public List<Field> Fields { get; } = [];
    /// <summary>Temples and stone circles from long before the village. Local +Z is their front.</summary>
    public List<(Ancient Kind, Obb Area)> Ancients { get; } = [];
    /// <summary>Ground covered by solid props.</summary>
    public List<Obb> Obstacles { get; } = [];
    public List<Instance> Instances { get; } = [];
    /// <summary>Anything the recipe asked for that did not fit.</summary>
    public List<string> Notes { get; } = [];

    /// <summary>Homes, and the trades with their people. This is what the recipe asks for.</summary>
    public int Households => Homes + Plots.Count(p => p.Kind is PlotKind.Smithy or PlotKind.Tavern);
    public int Homes => Plots.Count(p => p.Kind is PlotKind.Home or PlotKind.Farm or PlotKind.Townhouse or PlotKind.Rowhouse);
    /// <summary>The closest street, how far away its middle is, and how far along it.</summary>
    public (Polyline Street, float Distance, float Along) Nearest(Vector2 p)
    {
        (Polyline, float, float)? best = null;
        foreach (var street in Streets)
            if (street.Closest(p) is var (distance, along) && !(best?.Item2 <= distance)) best = (street, distance, along);
        return best ?? throw new InvalidOperationException("This village has no streets.");
    }

    /// <summary>Metres to the nearest water's edge, negative in the water. Beyond 20 m only roughly right.</summary>
    public float ToWater(Vector2 p)
    {
        float best = Sea?.Distance(p) ?? 1000;
        foreach (var w in Ponds) best = MathF.Min(best, w.Shore.Distance(p, 20));
        foreach (var w in Watercourses) best = MathF.Min(best, w.Distance(p));
        return best;
    }

    /// <summary>World height of the water that covers a spot, or null where it is dry. A dam through a pond is dry; under a bridge it is wet.</summary>
    public float? WaterOver(Vector2 p)
    {
        if (Sea is { } sea && sea.Distance(p) < 0 && Terrain.HeightAt(p) < sea.Level) return sea.Level;
        foreach (var w in Ponds) if (w.Shore.Contains(p) && Terrain.HeightAt(p) < w.Level) return w.Level;
        foreach (var w in Watercourses)
            if (w.Closest(p) is var (distance, along) && distance < w.Width / 2 + WaterMesher.Under && w.LevelAt(along) is var level && Terrain.HeightAt(p) < level) return level;
        return null;
    }

    public bool IsWet(Vector2 p) => WaterOver(p) is not null;

    /// <summary>The bridge someone at this spot would stand on.</summary>
    public Bridge? BridgeAt(Vector2 p)
    {
        foreach (var b in Bridges) if (b.Way.Contains(p)) return b;
        return null;
    }

    /// <summary>World height of the bridge, pier or quay someone at this spot would stand on.</summary>
    public float? DeckAt(Vector2 p)
    {
        if (BridgeAt(p) is { } bridge) return bridge.Deck;
        foreach (var pier in Piers) if (pier.Holds(p)) return pier.Deck;
        if (Quay?.Holds(p) == true) return Quay.Top;
        return null;
    }

    /// <summary>The direction from a place to the nearest road or track, as the yaw of a building that looks that way. Null if it is far.</summary>
    public float? TowardsRoad(Vector2 p)
    {
        var ends = Streets.Concat(Tracks).Select(r => r.At(r.Closest(p).Along).Position).ToList();
        if (ends.Count == 0) return null;
        var way = ends.MinBy(e => Vector2.Distance(e, p)) - p;
        return way.Length() is < 0.5f or > 45 ? null : MathF.Atan2(way.X, way.Y);
    }

    /// <summary>Why nobody could put a building here, in words for whoever tries, or null if they can. Leaves other buildings out of it, except those that belong to a castle, a garrison or a quarter of rows.</summary>
    public string? Hindrance(Obb footprint)
    {
        if (footprint.Corners().Any(c => !Terrain.Inside(c, 0.5f))) return "That is past the end of the land.";
        var spots = footprint.Grow(-0.2f).Samples(1).ToList();
        if (spots.Any(p => ToWater(p) < 0)) return "That is in the water.";
        if (Streets.Any(s => spots.Any(p => s.Closest(p).Distance < Recipe.StreetWidth / 2)) || Tracks.Any(t => spots.Any(p => t.Closest(p).Distance < LaneWidth / 2))) return "That is on the road.";
        if (Ramparts.SelectMany(w => w.Solids()).Any(s => s.Overlaps(footprint))) return "The wall is in the way there.";
        if (Buildings.Any(b => b.Footprint.Overlaps(footprint) && Plots.FirstOrDefault(p => p.Id == b.Plot) is { } plot && !Placements.Movable(plot.Kind))) return "Another building is in the way there.";
        return null;
    }

    public float LaneWidth => MathF.Min(2.6f, Recipe.StreetWidth);
}
