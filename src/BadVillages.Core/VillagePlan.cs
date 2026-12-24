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
    public required Polyline Street { get; init; }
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
    public float LaneWidth => MathF.Min(2.6f, Recipe.StreetWidth);
}
