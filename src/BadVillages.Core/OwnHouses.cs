using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BadVillages.Core;

/// <summary>One room of a house that somebody drew, from the middles of its walls or the outside of the house. Metres; Z towards the bottom of the drawing.</summary>
public readonly record struct OwnRoom(float X, float Z, float Width, float Depth, RoomUse Use)
{
    [JsonIgnore]
    public Rect Area => new(X - Width / 2, Z - Depth / 2, X + Width / 2, Z + Depth / 2);
    public static OwnRoom Of(Rect a, RoomUse use) => new(a.Center.X, a.Center.Y, a.Width, a.Depth, use);
}

/// <summary>Where a door or a doorway is in the drawing.</summary>
public readonly record struct OwnSpot(float X, float Z)
{
    [JsonIgnore]
    public Vector2 At => new(X, Z);
    public static OwnSpot Of(Vector2 p) => new(MathF.Round(p.X, 2), MathF.Round(p.Y, 2));
}

/// <summary>A house that somebody designed room by room. <see cref="OwnLayout"/> finds out how to build it.</summary>
public sealed record OwnHouse
{
    public const int MostRooms = 16;
    /// <summary>Shortest and longest side of a room, and of the whole house.</summary>
    public const float LeastSide = 1.5f, LongestRoom = 20, LongestHouse = 24;
    /// <summary>Widest room a roof can span.</summary>
    public const float Span = 8;
    /// <summary>Rooms are drawn on lines this far apart.</summary>
    public const float Grid = 0.25f;

    /// <summary>Name of the model: "Own1", "Own2" and so on.</summary>
    public required string Name { get; init; }
    /// <summary>The house it takes its walls, roof and colours from, like HouseC.</summary>
    public string From { get; init; } = "HouseA";
    public IReadOnlyList<OwnRoom> Rooms { get; init; } = [];
    /// <summary>The front door goes to the outer wall closest to here. Null leaves the choice to the builder.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OwnSpot? Door { get; init; }
    /// <summary>Doorways between rooms. A room that nobody could get into gets one of its own accord.</summary>
    public IReadOnlyList<OwnSpot> Doorways { get; init; } = [];
    /// <summary>An upper floor over the main part, if there is a place for a stair.</summary>
    public bool Upper { get; init; }

    public bool Equals(OwnHouse? o) => o is not null && (Name, From, Door, Upper) == (o.Name, o.From, o.Door, o.Upper) && Rooms.SequenceEqual(o.Rooms) && Doorways.SequenceEqual(o.Doorways);
    public override int GetHashCode() => HashCode.Combine(Name, From, Rooms.Count, Doorways.Count, Upper);

    public static float Snap(float v) => MathF.Round(v / Grid) * Grid;

    /// <summary>Two rooms to start from.</summary>
    public static OwnHouse Start(string name, string from) => new()
    {
        Name = name, From = from, Rooms = [new(-1.5f, 0, 5, 5, RoomUse.Living), new(2.5f, 0, 3, 5, RoomUse.Chamber)],
    };

    /// <summary>An existing home as a drawing: the same rooms, doorways and front door, moved to the lines of the grid. The street is at the bottom.</summary>
    public static OwnHouse Of(InteriorPlan plan, string name, string from)
    {
        var hall = plan.Hall;
        var shift = plan.Building.Shift;
        var outline = hall.Wings.Select(w => w.Area(hall)).Prepend(Rect.Around(Vector2.Zero, new Vector2(hall.Width, hall.Depth) / 2)).ToList();
        var walls = plan.Partitions.Where(p => p.Storey == 0).ToList();
        float[] xs = [.. outline.SelectMany(a => new[] { a.MinX, a.MaxX }), .. walls.Where(w => w.AlongZ).Select(w => w.At)], zs = [.. outline.SelectMany(a => new[] { a.MinZ, a.MaxZ }), .. walls.Where(w => !w.AlongZ).Select(w => w.At)];
        // A room ends at the nearest wall outside it. The hall's square inside a round hut ends at the wall of the hut.
        float Low(float v, float[] lines, float by) => Snap(lines.Where(l => l <= v + 0.01f).DefaultIfEmpty(v).Max() + by);
        float High(float v, float[] lines, float by) => Snap(lines.Where(l => l >= v - 0.01f).DefaultIfEmpty(v).Min() + by);
        Rect Grown(Rect a) => new(Low(a.MinX, xs, shift.X), Low(a.MinZ, zs, shift.Y), High(a.MaxX, xs, shift.X), High(a.MaxZ, zs, shift.Y));

        var door = OwnSpot.Of(plan.Door + shift + new Vector2(0, hall.Thickness + 0.4f));
        var house = new OwnHouse
        {
            Name = name, From = from, Upper = hall.Storeys > 1, Door = door,
            Rooms = [.. plan.Rooms.Where(r => r.Storey == 0).Select(r => OwnRoom.Of(Grown(r.Area), r.Use))],
            Doorways = [.. plan.Doorways().Where(d => d.Storey == 0 && !hall.Round).Select(d => OwnSpot.Of(d.Area.Center + shift))],
        };
        if (OwnLayout.Read(house).Problems.Count == 0) return house;
        // Rooms too narrow for the grid: without their inner walls.
        return house with { Rooms = [.. outline.Select((a, i) => OwnRoom.Of(Grown(a), i == 0 ? RoomUse.Living : RoomUse.Chamber))], Doorways = [] };
    }

    internal OwnHouse Checked()
    {
        if (!OwnHouses.IsName(Name)) throw new FormatException($"'{Name}' is no name for an own house. They are called Own1, Own2 and so on.");
        if (From is null || !(From.StartsWith("House") || From.StartsWith("Townhouse")) || !Catalog.CanBuild(From)) throw new FormatException($"{Name} cannot look like '{From}'.");
        if (Rooms is null || Doorways is null || Doorways.Count > MostRooms * 4) throw new FormatException($"Something is wrong with the rooms of {Name}.");
        if (Rooms.Any(r => !Enum.IsDefined(r.Use) || !(MathF.Abs(r.X) + MathF.Abs(r.Z) + MathF.Abs(r.Width) + MathF.Abs(r.Depth) < 1000)) || Doorways.Append(Door ?? default).Any(d => !(MathF.Abs(d.X) + MathF.Abs(d.Z) < 1000))) throw new FormatException($"{Name} has a room that makes no sense.");
        var house = this with
        {
            Rooms = [.. Rooms.Select(r => OwnRoom.Of(new Rect(Snap(r.Area.MinX), Snap(r.Area.MinZ), Snap(r.Area.MaxX), Snap(r.Area.MaxZ)), r.Use))],
        };
        if (OwnLayout.Read(house).Problems.FirstOrDefault() is { } problem) throw new FormatException($"{Name} cannot be built: {problem.Text}.");
        return house;
    }
}

/// <summary>The houses of a recipe that were designed room by room, compared by what is in them.</summary>
[JsonConverter(typeof(Converter))]
public readonly struct OwnHouses(IReadOnlyList<OwnHouse> all) : IEquatable<OwnHouses>
{
    public const int Most = 64;
    private const string Prefix = "Own";
    private readonly IReadOnlyList<OwnHouse>? _all = all;
    public IReadOnlyList<OwnHouse> All => _all ?? [];
    public bool Equals(OwnHouses other) => All.SequenceEqual(other.All);
    public override bool Equals(object? o) => o is OwnHouses d && Equals(d);
    public override int GetHashCode() => All.Count == 0 ? 0 : All[0].GetHashCode() ^ All.Count;

    public static bool IsName(string? name) => name is not null && name.StartsWith(Prefix, StringComparison.Ordinal) && name.Length is > 3 and < 8 && name[3] is >= '1' and <= '9' && name[3..].All(char.IsAsciiDigit);
    public OwnHouse? Of(string name) => All.FirstOrDefault(h => h.Name == name);
    public OwnHouses With(OwnHouse house) => Of(house.Name) is null ? new([.. All, house]) : new([.. All.Select(h => h.Name == house.Name ? house : h)]);
    /// <summary>A name that no house has yet.</summary>
    public string NextName() { for (int i = 1; ; i++) if (Of(Prefix + i) is null) return Prefix + i; }

    internal OwnHouses Checked()
    {
        if (All.Count > Most) throw new FormatException($"A recipe can have at most {Most} own houses.");
        if (All.Any(h => h is null) || All.Select(h => h.Name).Distinct().Count() != All.Count) throw new FormatException("Two own houses have the same name.");
        return All.Count == 0 ? this : new([.. All.Select(h => h.Checked())]);
    }

    private sealed class Converter : JsonConverter<OwnHouses>
    {
        public override OwnHouses Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => new(JsonSerializer.Deserialize<List<OwnHouse>>(ref reader, options) ?? []);
        public override void Write(Utf8JsonWriter writer, OwnHouses value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value.All, options);
    }
}
