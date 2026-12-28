using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BadVillages.Core;

/// <summary>A building in its yard, in the yard's own coordinates: metres from its middle, +Z towards the street, and degrees.</summary>
public readonly record struct YardBuilding(string Model, float X, float Z, float Turn);

/// <summary>
/// A yard that somebody put in its place, with what stands on it. The first building is the main one; a farm has its barn
/// as well, and a village green has none.
/// </summary>
/// <param name="Id">Its fences and clutter come from this number, so they stay the same wherever it goes.</param>
/// <param name="X">Middle of the yard, in metres from the middle of the land.</param>
/// <param name="Turn">Degrees. At 0 the street side looks towards +Z.</param>
public sealed record Placement(int Id, PlotKind Kind, float X, float Z, float Turn, float Width, float Depth, IReadOnlyList<YardBuilding> Buildings)
{
    private const float Degree = MathF.PI / 180;

    [JsonIgnore]
    public Obb Area => new(new Vector2(X, Z), new Vector2(Width, Depth) / 2, Turn * Degree);

    /// <summary>The ground under one of its buildings.</summary>
    public Obb Footprint(int building, Vector2 half) => Buildings[building] is var b ? new(Area.ToWorld(b.X, b.Z), half, (Turn + b.Turn) * Degree) : default;

    /// <summary>What turns and moves with the mouse: the main building, or the middle of a green.</summary>
    [JsonIgnore]
    public Vector2 Anchor => Buildings.Count > 0 ? Area.ToWorld(Buildings[0].X, Buildings[0].Z) : Area.Center;

    /// <summary>The same yard with its main building at another place, turned to look in another direction.</summary>
    public Placement At(Vector2 anchor, float turn)
    {
        var turned = this with { Turn = Round(((turn % 360) + 360) % 360, 1) };
        var centre = turned.Area.Center + anchor - turned.Anchor;
        return turned with { X = Round(centre.X, 2), Z = Round(centre.Y, 2) };
    }

    public bool Equals(Placement? other) => other is not null && (Id, Kind, X, Z, Turn, Width, Depth) == (other.Id, other.Kind, other.X, other.Z, other.Turn, other.Width, other.Depth) && Buildings.SequenceEqual(other.Buildings);
    public override int GetHashCode() => HashCode.Combine(Id, Kind, X, Z, Turn, Buildings.Count);

    internal static float Round(float v, int digits) => (float)Math.Round((double)v, digits);

    /// <summary>A yard as the planner laid it out.</summary>
    internal static Placement Of(Plot plot, IEnumerable<PlacedBuilding> buildings)
    {
        float turn = Round(plot.Area.Yaw / Degree, 2);
        var yard = new Placement(plot.Id, plot.Kind, Round(plot.Area.Center.X, 3), Round(plot.Area.Center.Y, 3), turn, Round(plot.Area.Half.X * 2, 3), Round(plot.Area.Half.Y * 2, 3), []);
        return yard with
        {
            Buildings = [.. buildings.Select(b =>
            {
                var at = plot.Area.ToLocal(b.Footprint.Center);
                // A ruin is a state of the house, not another house.
                string name = b.Plan.Decay == Decay.None ? b.Plan.Name : b.Plan.Name[..^b.Plan.Decay.ToString().Length];
                return new YardBuilding(name, Round(at.X, 3), Round(at.Y, 3), Round((b.Footprint.Yaw - plot.Area.Yaw) / Degree, 2));
            })],
        };
    }

    /// <summary>A yard of a sensible size for one building, with its main building at the middle of the land.</summary>
    public static Placement New(int id, PlotKind kind, string? model, BuildingPlan? plan)
    {
        if (plan is null || model is null) return new Placement(id, PlotKind.Green, 0, 0, 0, 15, 13, []);
        float w = plan.Half.X * 2, d = plan.Half.Y * 2, over = plan.Clearance;
        // Wide, deep and how much of that is in front of the house. The planner uses the same sizes for its own.
        var (width, depth, front) = kind switch
        {
            PlotKind.Chapel => (w + 11, d + 10, 5.5f),
            PlotKind.Tavern => (w + 4, d + 12, 7.5f),
            PlotKind.Smithy => (w + 4, d + 10, 6),
            PlotKind.Windmill => (15, 15, 7.5f - plan.Half.Y),
            PlotKind.Watermill => (w + 3, d + 6, 6),
            PlotKind.Warehouse => (w + over * 2 + 0.6f, d + 3.4f, 1.6f),
            PlotKind.Hut => (w + 1.8f, d + 2.2f, 1.1f),
            PlotKind.Townhouse => (w + over, d + 7.5f, 1.3f),
            PlotKind.Barn => (w + over * 2 + 2, d + over + 5, 4),
            _ => (w + over * 2 + 6, d + over * 2 + 10, 4.5f + over),
        };
        return new Placement(id, kind, 0, 0, 0, Round(width, 2), Round(depth, 2), [new(model, 0, Round(depth / 2 - front - d / 2, 2), 0)]).At(Vector2.Zero, 0);
    }

    internal void Check()
    {
        if (!Enum.IsDefined(Kind)) throw new FormatException($"Unknown kind of yard '{Kind}'.");
        if (Buildings is null || Buildings.Count > 8 || Buildings.Any(b => b.Model is null || !float.IsFinite(b.X + b.Z + b.Turn) || MathF.Max(MathF.Abs(b.X), MathF.Abs(b.Z)) > 100)) throw new FormatException("A placed yard has buildings that make no sense.");
        if (Buildings.Count == 0 && Kind != PlotKind.Green) throw new FormatException("A placed yard has no building.");
        if (!float.IsFinite(X + Z + Turn) || !(Width is > 0 and < 200) || !(Depth is > 0 and < 200)) throw new FormatException("A placed yard has a size or place that makes no sense.");
        foreach (var b in Buildings) if (!Catalog.CanBuild(b.Model)) throw new FormatException($"There is no building called '{b.Model}'.");
    }
}

/// <summary>All yards that somebody placed. A village that has them builds these and no others, unless it is asked to add homes.</summary>
[JsonConverter(typeof(PlacementsJson))]
public sealed class Placements : IEquatable<Placements>
{
    public const int Most = 250;
    public static readonly Placements Empty = new([]);

    public IReadOnlyList<Placement> All { get; }

    public Placements(IEnumerable<Placement> all)
    {
        All = [.. all.OrderBy(p => p.Id)];
        if (All.Count > Most) throw new FormatException($"A village can have at most {Most} placed yards.");
        if (All.Select(p => p.Id).Distinct().Count() != All.Count || All.Any(p => p.Id is < 0 or > 1_000_000)) throw new FormatException("Two placed yards have the same number.");
    }

    public int NextId => All.Count == 0 ? 0 : All[^1].Id + 1;
    public Placement? Of(int id) => All.FirstOrDefault(p => p.Id == id);
    public Placements With(Placement placement) => new([.. All.Where(p => p.Id != placement.Id), placement]);
    public Placements Without(int id) => new(All.Where(p => p.Id != id));

    /// <summary>Whatever a drawn area brings with it is left to that area.</summary>
    public static bool Movable(PlotKind kind) => kind is not (PlotKind.Castle or PlotKind.Garrison or PlotKind.Rowhouse);

    /// <summary>Everything that stands in a village, where it stands. What was placed by hand keeps its exact place.</summary>
    public static Placements Of(VillagePlan plan)
    {
        var known = plan.Recipe.ByHand ? plan.Recipe.Placed! : Empty;
        return new([.. known.All, .. plan.Plots.Where(p => Movable(p.Kind) && known.Of(p.Id) is null)
            .Select(p => Placement.Of(p, plan.Buildings.Where(b => b.Plot == p.Id))).Where(p => p.Kind == PlotKind.Green || p.Buildings.Count > 0)]);
    }

    /// <summary>Takes a building out of the yard it shares and gives it one of its own. Its place on the land stays the same.</summary>
    public (Placements All, Placement Own) Detach(Placement yard, int building, BuildingPlan plan)
    {
        var place = yard.Footprint(building, plan.Half);
        var own = Placement.New(NextId, plan.Kind == BuildingKind.Barn ? PlotKind.Barn : PlotKind.Home, yard.Buildings[building].Model, plan).At(place.Center, place.Yaw * 180 / MathF.PI);
        return (With(WithoutBuilding(yard, building)).With(own), own);
    }

    /// <summary>A farm without its barn is a home.</summary>
    public static Placement WithoutBuilding(Placement yard, int building) => yard with { Kind = yard.Kind == PlotKind.Farm ? PlotKind.Home : yard.Kind, Buildings = [.. yard.Buildings.Where((_, i) => i != building)] };

    public bool Equals(Placements? other) => other is not null && All.SequenceEqual(other.All);
    public override bool Equals(object? obj) => Equals(obj as Placements);
    public override int GetHashCode() => All.Aggregate(19, HashCode.Combine);

    private sealed class PlacementsJson : JsonConverter<Placements>
    {
        public override Placements Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var all = JsonSerializer.Deserialize<Placement[]>(ref reader, options) ?? [];
            foreach (var p in all) (p ?? throw new FormatException("A placed yard is empty.")).Check();
            return new Placements(all);
        }

        public override void Write(Utf8JsonWriter writer, Placements value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value.All, options);
    }
}
