using System.Numerics;

namespace BadVillages.Core;

public enum PlotKind { Home, Farm, Chapel, Green, Windmill }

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

    public Vector2 Door => Footprint.ToWorld(Plan.DoorX, Footprint.Half.Y);
    /// <summary>Where someone leaving through the door first stands on the ground.</summary>
    public Vector2 Foot => Footprint.ToWorld(Plan.DoorX, Footprint.Half.Y + ApproachLength + 0.35f);
    /// <summary>The ground covered by the approach.</summary>
    public Obb ApproachArea
    {
        get
        {
            float half = MathF.Max(Plan.DoorWidth / 2 + 0.2f, 0.75f);
            return new Obb(Footprint.ToWorld(Plan.DoorX, Footprint.Half.Y + ApproachLength / 2), new Vector2(half, ApproachLength / 2), Footprint.Yaw);
        }
    }
}

/// <param name="Gap">The opening of a gate rather than a panel.</param>
public readonly record struct FenceRun(Vector2 From, Vector2 To, FenceKind Kind, bool Gap = false);

/// <param name="Level">World height of the water.</param>
public sealed record Pond(Polygon Shore, float Level);

public sealed record Field(Obb Area, ulong Seed);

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
    /// <summary>Narrow ways without plots, the one to the windmill included.</summary>
    public required List<Polyline> Tracks { get; init; }
    public required IReadOnlyList<Polygon> Greens { get; init; }
    public List<Pond> Ponds { get; } = [];
    /// <summary>The track to the windmill.</summary>
    public Polyline? Lane { get; set; }
    public List<Plot> Plots { get; } = [];
    public List<PlacedBuilding> Buildings { get; } = [];
    /// <summary>Trodden paths from doors to gates.</summary>
    public List<Polyline> Paths { get; } = [];
    public List<FenceRun> Fences { get; } = [];
    public List<Obb> Gardens { get; } = [];
    public List<Field> Fields { get; } = [];
    /// <summary>Ground covered by solid props.</summary>
    public List<Obb> Obstacles { get; } = [];
    public List<Instance> Instances { get; } = [];
    /// <summary>Anything the recipe asked for that did not fit.</summary>
    public List<string> Notes { get; } = [];

    public int Homes => Plots.Count(p => p.Kind is PlotKind.Home or PlotKind.Farm);
    /// <summary>The closest street, how far away its middle is, and how far along it.</summary>
    public (Polyline Street, float Distance, float Along) Nearest(Vector2 p)
    {
        (Polyline, float, float)? best = null;
        foreach (var street in Streets)
            if (street.Closest(p) is var (distance, along) && !(best?.Item2 <= distance)) best = (street, distance, along);
        return best ?? throw new InvalidOperationException("This village has no streets.");
    }

    /// <summary>Metres to the nearest shore, negative in the water. Beyond 20 m only roughly right.</summary>
    public float ToWater(Vector2 p) => Ponds.Count == 0 ? 1000 : Ponds.Min(w => w.Shore.Distance(p, 20));

    /// <summary>Whether water covers this spot. A dam through a pond is dry.</summary>
    public bool IsWet(Vector2 p) => Ponds.Any(w => w.Shore.Contains(p) && Terrain.HeightAt(p) < w.Level);

    /// <summary>One flat mesh for all ponds. It reaches a little under the banks, which hide its edge.</summary>
    public MeshData BuildWater()
    {
        var vertices = new List<Vertex>();
        var indices = new List<int>();
        foreach (var pond in Ponds)
        {
            int first = vertices.Count;
            vertices.AddRange(pond.Shore.Points.Select(p => new Vertex(new Vector3(p.X, pond.Level, p.Y), Vector3.UnitY, p / 4, 0xFFFFFFFF)));
            indices.AddRange(pond.Shore.Triangulate().Select(i => i + first));
        }
        return new MeshData([.. vertices], [.. indices]);
    }

    public float LaneWidth => MathF.Min(2.6f, Recipe.StreetWidth);
}
