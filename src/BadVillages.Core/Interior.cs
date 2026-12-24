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

    /// <param name="design">Rooms made by hand. Without them the building plans its own.</param>
    public static Interior Build(BuildingPlan building, BuildingStyle style, ulong seed, InteriorDesign? design = null)
    {
        var plan = design is null ? InteriorPlanner.Plan(building, seed) : InteriorReading.Of(building, design, seed).Plan;
        var mesher = new InteriorMesher(plan, style);
        var (parts, doors) = (mesher.Parts(), mesher.Doors());
        if (building.Warp is { } warp)
        {
            parts = [.. parts.Select(p => p with { Mesh = warp.Bend(p.Mesh) })];
            doors = [.. doors.Select(d => warp.Bend(d.Mesh, d.Hinge, d.Yaw) is var (mesh, hinge) ? d with { Mesh = mesh, Hinge = hinge } : d)];
        }
        return new Interior { Plan = plan, Parts = parts, Doors = doors, ToBuilding = mesher.ToBuilding };
    }

    /// <summary>Where a point of the plan ends up in the building, bent if the building is.</summary>
    public Vector3 At(Vector2 p, float y) => Vector3.Transform(new Vector3(p.X, y, p.Y), ToBuilding) is var at && Plan.Building.Warp is { } warp ? warp.At(at) : at;

    /// <summary>Where a piece of furniture stands in the building.</summary>
    public (Vector3 Position, Quaternion Rotation) Place(Furnishing f)
    {
        Matrix4x4.Decompose(ToBuilding, out _, out var turn, out _);
        var rotation = Quaternion.Concatenate(Quaternion.CreateFromAxisAngle(Vector3.UnitY, f.Yaw), turn);
        float floor = Plan.FloorOf(f.Storey);
        if (Plan.Building.Warp is not { } warp) return (At(f.At, floor), rotation);
        // Furniture stays upright in a crooked room. Halfway up it is where it belongs, so it misses the wall by the least at both ends.
        Vector3 middle = At(f.At, floor + Furniture.Get(f.Model).Height / 2), straight = Vector3.Transform(new Vector3(f.At.X, floor, f.At.Y), ToBuilding);
        return (middle with { Y = warp.At(straight).Y }, Quaternion.Concatenate(rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitY, warp.TurnAt(straight))));
    }

    public int Triangles => Parts.Sum(p => p.Mesh.TriangleCount) + Doors.Sum(d => d.Mesh.TriangleCount) + Plan.Furnishings.Sum(f => Furniture.Mesh(f.Model).TriangleCount);
}
