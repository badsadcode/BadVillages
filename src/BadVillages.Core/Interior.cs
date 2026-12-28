using System.Numerics;

namespace BadVillages.Core;

/// <param name="Level">The storey it belongs to. The roof comes after the last one, so hiding high levels opens the building from above.</param>
public sealed record InteriorPart(string Name, int Level, MeshData Mesh);

/// <summary>A door leaf. Its mesh has the hinge at the origin and is closed at <paramref name="Yaw"/>.</summary>
/// <param name="OpenBy">Turn around +Y that opens it inwards, in radians.</param>
public sealed record DoorLeaf(string Name, MeshData Mesh, Vector3 Hinge, float Yaw, float OpenBy);

/// <summary>A fireplace, stove, forge or fire pit apart from the storey it is built into. Its mesh has the floor in its middle at the origin and is open to +Z.</summary>
/// <param name="Size">What it may fill, up to the ceiling or its chimney.</param>
public sealed record Fireside(PropInfo Prop, MeshData Mesh, Vector3 Position, Quaternion Rotation, Vector3 Size, PropConnection? Chimney);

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

    private readonly Lazy<(IReadOnlyList<InteriorPart> Parts, Fireside? Fire)> _loose;
    private Interior(Func<Interior, (IReadOnlyList<InteriorPart>, Fireside?)> loose) => _loose = new(() => loose(this));

    /// <summary>The same as <see cref="Parts"/>, with the fire on the ground floor on its own, so that something else can take its place.</summary>
    public (IReadOnlyList<InteriorPart> Parts, Fireside? Fire) Loose => _loose.Value;

    public int RoofLevel => Plan.Hall.Storeys;

    /// <param name="design">Rooms made by hand. Without them the building plans its own.</param>
    /// <param name="own">Whether it gets the furniture of its style, or the common one.</param>
    public static Interior Build(BuildingPlan building, BuildingStyle style, ulong seed, InteriorDesign? design = null, bool own = true)
    {
        var set = own ? style.Indoors : null;
        if (design is null && building.Own is not null) design = OwnBuilder.Rooms(building, seed, set);
        var plan = design is null ? InteriorPlanner.Plan(building, seed, set) : InteriorReading.Of(building, design, seed, set).Plan;
        var mesher = new InteriorMesher(plan, style);
        var (parts, doors) = (mesher.Parts(), mesher.Doors());
        if (building.Warp is { } warp)
        {
            parts = Bent(parts);
            doors = [.. doors.Select(d => warp.Bend(d.Mesh, d.Hinge, d.Yaw) is var (mesh, hinge) ? d with { Mesh = mesh, Hinge = hinge } : d)];
        }
        return new Interior(Loosen) { Plan = plan, Parts = parts, Doors = doors, ToBuilding = mesher.ToBuilding };

        List<InteriorPart> Bent(List<InteriorPart> straight) => building.Warp is { } bend ? [.. straight.Select(p => p with { Mesh = bend.Bend(p.Mesh) })] : straight;

        (IReadOnlyList<InteriorPart>, Fireside?) Loosen(Interior whole)
        {
            if (plan.Hearth is not { } hearth || mesher.Fireside() is not { } mesh) return (whole.Parts, null);
            if (building.Warp is { } bend) mesh = bend.Bend(mesh);
            var (type, tags, flames, chimney) = mesher.AboutFireside();
            // The mouth looks along X in the plan. A fire pit is open all around.
            float yaw = chimney is null ? 0 : hearth.Mouth * MathF.PI / 2;
            var (at, turn) = whole.Place(hearth.Area.Center, 0, yaw, 1);
            var back = Quaternion.Conjugate(turn);
            Vector3 Local(Vector3 p) => Vector3.Transform(whole.At(new(p.X, p.Z), p.Y) - at, back);
            var size = chimney is { } top ? new Vector3(hearth.Area.Depth, top.Y - plan.FloorOf(0), hearth.Area.Width) : new Vector3(hearth.Area.Width, 1.35f, hearth.Area.Depth);
            mesh = new([.. mesh.Vertices.Select(v => v with { Position = Vector3.Transform(v.Position - at, back), Normal = Vector3.Normalize(Vector3.Transform(v.Normal, back)) })], mesh.Indices);
            return (Bent(mesher.Parts(false)), new Fireside(new PropInfo(type, tags, new PropUse("fire", Local(flames), chimney is null ? null : Vector3.UnitZ)), mesh, at, turn, size,
                chimney is { } c ? new PropConnection("chimney", Local(c), new(0.72f)) : null));
        }
    }

    /// <summary>Where a point of the plan ends up in the building, bent if the building is.</summary>
    public Vector3 At(Vector2 p, float y) => Vector3.Transform(new Vector3(p.X, y, p.Y), ToBuilding) is var at && Plan.Building.Warp is { } warp ? warp.At(at) : at;

    /// <summary>Where a piece of furniture stands in the building.</summary>
    public (Vector3 Position, Quaternion Rotation) Place(Furnishing f) => Place(f.At, f.Storey, f.Yaw, Furniture.Get(f.Model).Height);

    private (Vector3 Position, Quaternion Rotation) Place(Vector2 at, int storey, float yaw, float height)
    {
        Matrix4x4.Decompose(ToBuilding, out _, out var turn, out _);
        var rotation = Quaternion.Concatenate(Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), turn);
        float floor = Plan.FloorOf(storey);
        if (Plan.Building.Warp is not { } warp) return (At(at, floor), rotation);
        // Furniture stays upright in a crooked room. Halfway up it is where it belongs, so it misses the wall by the least at both ends.
        Vector3 middle = At(at, floor + height / 2), straight = Vector3.Transform(new Vector3(at.X, floor, at.Y), ToBuilding);
        return (middle with { Y = warp.At(straight).Y }, Quaternion.Concatenate(rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitY, warp.TurnAt(straight))));
    }

    public int Triangles => Parts.Sum(p => p.Mesh.TriangleCount) + Doors.Sum(d => d.Mesh.TriangleCount) + Plan.Furnishings.Sum(f => Furniture.Mesh(f.Model).TriangleCount);
}
