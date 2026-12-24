using System.Text.Json;
using System.Text.Json.Serialization;

namespace BadVillages.Core;

/// <summary>An inner wall that cuts one room in two, from wall to wall, so rooms are always rectangles.</summary>
/// <param name="AlongZ">Whether it runs along Z, at x = <paramref name="At"/>; otherwise along X, at that z.</param>
/// <param name="Through">Any place on the axis it runs along. Together with <paramref name="At"/> it says which room is cut.</param>
/// <param name="Doorways">Their middles, on the axis it runs along.</param>
public sealed record WallDesign(int Storey, bool AlongZ, float At, float Through, IReadOnlyList<float> Doorways)
{
    public bool Equals(WallDesign? o) => o is not null && (Storey, AlongZ, At, Through) == (o.Storey, o.AlongZ, o.At, o.Through) && Doorways.SequenceEqual(o.Doorways);
    public override int GetHashCode() => HashCode.Combine(Storey, AlongZ, At, Through, Doorways.Count);
}

/// <summary>What the room around a place is for.</summary>
public readonly record struct RoomLabel(int Storey, float X, float Z, RoomUse Use);

/// <param name="Model">A name from <see cref="Furniture"/>.</param>
/// <param name="Turn">Quarter turns, 0 to 3. Unturned, the back is at -Z.</param>
public readonly record struct PieceDesign(string Model, int Storey, float X, float Z, int Turn);

/// <summary>The stair along the back wall: where it starts on X, how long it is, and 1 to climb towards +X or -1 towards -X.</summary>
public readonly record struct StairDesign(float X, float Run, int Up);

/// <summary>The doorway into a wing, on the X or Z of the hall.</summary>
public readonly record struct PassageDesign(int Wing, float At);

/// <summary>
/// The rooms of one building, made by hand, in the coordinates of its hall: metres, ridge along X, front towards +Z. The hearth is
/// not in here, because it stands under the chimney. <see cref="InteriorReading"/> fits a design to its building.
/// </summary>
public sealed record InteriorDesign
{
    public const int MostWalls = 24, MostPieces = 160;

    /// <summary>Name of the model, like HouseA. All copies of a model share their rooms.</summary>
    public required string Building { get; init; }
    /// <summary>
    /// The seed of the village the building comes from. The building keeps the outside it had there, so its rooms still fit when the
    /// village is shuffled. Without it, the building follows the village.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ulong? Seed { get; init; }
    /// <summary>In the order in which they cut the building.</summary>
    public IReadOnlyList<WallDesign> Walls { get; init; } = [];
    public IReadOnlyList<RoomLabel> Rooms { get; init; } = [];
    public IReadOnlyList<PassageDesign> Passages { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StairDesign? Stair { get; init; }
    public IReadOnlyList<PieceDesign> Furniture { get; init; } = [];

    public bool Equals(InteriorDesign? o) => o is not null && Building == o.Building && Seed == o.Seed && Stair == o.Stair && Walls.SequenceEqual(o.Walls) && Rooms.SequenceEqual(o.Rooms) && Passages.SequenceEqual(o.Passages) && Furniture.SequenceEqual(o.Furniture);
    public override int GetHashCode() => HashCode.Combine(Building, Walls.Count, Rooms.Count, Furniture.Count);

    /// <summary>What a finished plan would have to be designed as.</summary>
    public static InteriorDesign Of(InteriorPlan plan) => new()
    {
        Building = plan.Building.Name,
        Walls = [.. plan.Partitions.Select(p => new WallDesign(p.Storey, p.AlongZ, p.At, (p.From + p.To) / 2, [.. p.Doorways]))],
        Rooms = [.. plan.Rooms.Select(r => new RoomLabel(r.Storey, r.Area.Center.X, r.Area.Center.Y, r.Use))],
        Passages = [.. plan.Passages.Select(p => new PassageDesign(p.Wing, p.At))],
        Stair = plan.Stair is { } s ? new(s.Area.MinX, s.Area.Width, s.Up) : null,
        Furniture = [.. plan.Furnishings.Select(f => new PieceDesign(f.Model, f.Storey, f.At.X, f.At.Y, (int)MathF.Round(f.Yaw / (MathF.PI / 2)) & 3))],
    };

    /// <summary>Throws if something in it makes no sense in any building.</summary>
    internal void Check()
    {
        if (string.IsNullOrWhiteSpace(Building)) throw new FormatException("Rooms made by hand do not say which building they are for.");
        if (Walls is null || Rooms is null || Passages is null || Furniture is null || Walls.Any(w => w?.Doorways is null)) throw new FormatException($"Something is missing in the rooms of {Building}.");
        if (Walls.Count > MostWalls) throw new FormatException($"{Building} has more than {MostWalls} inner walls.");
        if (Furniture.Count > MostPieces) throw new FormatException($"{Building} has more than {MostPieces} pieces of furniture.");
        foreach (var p in Furniture) if (!Core.Furniture.Knows(p.Model)) throw new FormatException($"{Building} has furniture that does not exist: '{p.Model}'.");
        if (Rooms.Any(r => !Enum.IsDefined(r.Use))) throw new FormatException($"{Building} has a room for an unknown use.");
        var numbers = Walls.SelectMany(w => w.Doorways.Append(w.At).Append(w.Through)).Concat(Rooms.SelectMany(r => new[] { r.X, r.Z })).Concat(Passages.Select(p => p.At)).Concat(Furniture.SelectMany(p => new[] { p.X, p.Z }));
        if (Stair is { } s) numbers = numbers.Append(s.X).Append(s.Run);
        if (numbers.Any(v => !(MathF.Abs(v) < 1000))) throw new FormatException($"{Building} has a room with a number that cannot be right.");
    }
}

/// <summary>The rooms made by hand in a recipe, at most one design per building. A building without one plans its own.</summary>
[JsonConverter(typeof(Converter))]
public readonly struct InteriorDesigns(IReadOnlyList<InteriorDesign> all) : IEquatable<InteriorDesigns>
{
    public const int Most = 64;
    private readonly IReadOnlyList<InteriorDesign>? _all = all;
    public IReadOnlyList<InteriorDesign> All => _all ?? [];
    public bool Equals(InteriorDesigns other) => All.SequenceEqual(other.All);
    public override bool Equals(object? o) => o is InteriorDesigns d && Equals(d);
    public override int GetHashCode() => All.Count == 0 ? 0 : All[0].GetHashCode() ^ All.Count;

    public InteriorDesign? Of(string building) => All.FirstOrDefault(d => d.Building == building);
    public InteriorDesigns Without(string building) => new([.. All.Where(d => d.Building != building)]);
    public InteriorDesigns With(InteriorDesign design) => Of(design.Building) is null ? new([.. All, design]) : new([.. All.Select(d => d.Building == design.Building ? design : d)]);

    internal InteriorDesigns Checked()
    {
        if (All.Count > Most) throw new FormatException($"A recipe can have at most {Most} buildings with rooms made by hand.");
        foreach (var d in All) (d ?? throw new FormatException("A building with rooms made by hand is empty.")).Check();
        if (All.GroupBy(d => d.Building).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new FormatException($"{twice.Key} has its rooms twice.");
        return this;
    }

    private sealed class Converter : JsonConverter<InteriorDesigns>
    {
        public override InteriorDesigns Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => new(JsonSerializer.Deserialize<List<InteriorDesign>>(ref reader, options) ?? []);
        public override void Write(Utf8JsonWriter writer, InteriorDesigns value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value.All, options);
    }
}
