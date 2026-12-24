using System.Numerics;

namespace BadVillages.Core;

/// <param name="Level">The storey it belongs to. The roof comes after the last one, so hiding high levels opens the building from above.</param>
public sealed record InteriorPart(string Name, int Level, MeshData Mesh);

/// <summary>A door leaf. Its mesh has the hinge at the origin and is closed at <paramref name="Yaw"/>.</summary>
/// <param name="OpenBy">Turn around +Y that opens it inwards, in radians.</param>
public sealed record DoorLeaf(string Name, MeshData Mesh, Vector3 Hinge, float Yaw, float OpenBy);

/// <summary>
/// A building somebody can walk into: its outside with real openings, cut into storeys and roof, plus rooms and furniture.
/// It takes the place of the closed model when a player comes near.
/// </summary>
public sealed class Interior
{
    public required InteriorPlan Plan { get; init; }
    public required IReadOnlyList<InteriorPart> Parts { get; init; }
    public required IReadOnlyList<DoorLeaf> Doors { get; init; }
    /// <summary>From the plan's coordinates to the building's. Only chapels differ: their hall is turned.</summary>
    public required Matrix4x4 ToBuilding { get; init; }

    public int RoofLevel => Plan.Hall.Storeys;

    public static Interior Build(BuildingPlan building, BuildingStyle style, ulong seed)
    {
        var plan = InteriorPlanner.Plan(building, seed);
        var mesher = new InteriorMesher(plan, style);
        return new Interior { Plan = plan, Parts = mesher.Parts(), Doors = mesher.Doors(), ToBuilding = mesher.ToBuilding };
    }

    /// <summary>Where a piece of furniture stands in the building.</summary>
    public (Vector3 Position, Quaternion Rotation) Place(Furnishing f)
    {
        Matrix4x4.Decompose(ToBuilding, out _, out var turn, out _);
        return (Vector3.Transform(new Vector3(f.At.X, Plan.FloorOf(f.Storey), f.At.Y), ToBuilding), Quaternion.Concatenate(Quaternion.CreateFromAxisAngle(Vector3.UnitY, f.Yaw), turn));
    }

    public int Triangles => Parts.Sum(p => p.Mesh.TriangleCount) + Doors.Sum(d => d.Mesh.TriangleCount) + Plan.Furnishings.Sum(f => Furniture.Mesh(f.Model).TriangleCount);
}
