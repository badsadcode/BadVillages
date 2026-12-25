using System.Text.Json;
using System.Text.Json.Serialization;

namespace BadVillages.Core;

public enum WallKind { Logs, Timber, Plaster, Boards, Stone, Clay, Turf }
public enum RoofKind { Thatch, Shingles, Tiles, Turf, Slate,
    /// <summary>Beaten earth, for flat roofs.</summary>
    Clay }
public enum FenceKind
{
    Picket, Wattle, Rail, StoneWall,
    /// <summary>Tall and closed, nobody looks in.</summary>
    Boards,
    /// <summary>Rough pointed stakes side by side.</summary>
    Stakes,
    /// <summary>Two rails with a cross between them.</summary>
    Crossed,
    /// <summary>Split rails stacked in a zigzag.</summary>
    Zigzag,
    /// <summary>Slanting poles tied between pairs of uprights.</summary>
    Roundpole,
    Hedge,
    /// <summary>Railings on a stone foot.</summary>
    Iron,
    /// <summary>A plastered wall under a small roof.</summary>
    Plaster,
    /// <summary>Upright canes tied to three poles.</summary>
    Bamboo,
    /// <summary>A heap of cut thorn bushes, as around cattle.</summary>
    Thorns,
    /// <summary>Stacked without mortar, with a row of stones on edge along the top.</summary>
    DryStone,
}

/// <summary>Fences that suit a style besides its usual ones.</summary>
public sealed record FenceChoice
{
    public FenceKind[] Yard { get; init; } = [];
    /// <summary>For the sides and back of a farm.</summary>
    public FenceKind[] Farm { get; init; } = [];
    public FenceKind[] Chapel { get; init; } = [];
}
/// <summary>What a home cooks and warms itself with: stone cheeks under a hood, a low range of clay with pots on it, or a round iron stove.</summary>
public enum HearthKind { Open, Clay, Iron }

/// <summary>How a style furnishes its rooms. What it does not name is the same everywhere.</summary>
public sealed record FurnitureSet
{
    /// <summary>By the name of a common piece in <see cref="Furniture"/>: what stands there instead. Of several, dice pick one each time. Where none of them fits, the common piece stands.</summary>
    public Dictionary<string, string[]> Instead { get; init; } = [];
    /// <summary>Pieces that a room for some use gets besides the usual ones.</summary>
    public Dictionary<RoomUse, string[]> Also { get; init; } = [];
    /// <summary>For homes and taverns that have a chimney and, with <see cref="BuildingStyle.Stove"/>, no other stove.</summary>
    public HearthKind Hearth { get; init; }
}

/// <summary>What stands on the tower of the place of worship. The later ones carry no cross.</summary>
public enum SteepleKind { Onion, Spire, Low, Stave, Battlements, Pagoda, Pavilion, Minaret, Toron }
/// <summary>What stands on the hill outside. A lookout grinds nothing: it is for places without windmills.</summary>
public enum MillKind { Post, Tower, WindPump, Lookout }
public enum TreeKind { Broadleaf, Birch, Conifer, Fruit, Poplar, Palm, Acacia, Baobab, Cactus, Bamboo, Blossom, Pine }
/// <summary>How the smoke leaves a fireplace.</summary>
public enum FlueKind { Stack, Vent, Pipe, Clay }
/// <summary>A gate over the street where it enters the village.</summary>
public enum StreetGateKind { None, Torii, Temple, Ranch, Arch }

/// <summary>Pairs of numbers are [min, max]; each building model picks a value in between.</summary>
public sealed record HallStyle
{
    public required WallKind Walls { get; init; }
    /// <summary>Material of the triangle under the roof.</summary>
    public required WallKind Gable { get; init; }
    /// <summary>0 uses the style's main roof material, 1 its second one.</summary>
    public int Roof { get; init; }
    public required float[] Length { get; init; }
    public required float[] Depth { get; init; }
    public required float[] WallHeight { get; init; }
    /// <summary>Degrees.</summary>
    public required float[] Pitch { get; init; }
    public float Overhang { get; init; } = 0.45f;
    public float GableOverhang { get; init; } = 0.4f;
    public float RoofThickness { get; init; } = 0.2f;
    /// <summary>How far the middle of the ridge hangs down, in metres. Below 0 it rises instead, like an upturned boat.</summary>
    public float[] Sag { get; init; } = [0, 0];
    /// <summary>0 is a plain gable, 1 a full hip, anything between cuts the gable's tip off.</summary>
    public float[] Hip { get; init; } = [0, 0];
    public float UpperFloor { get; init; }
    public float Porch { get; init; }
    /// <summary>Chance of being a round hut with a pointed roof instead; houses only.</summary>
    public float Round { get; init; }
    /// <summary>One room with a long fire in the middle and a hole in the roof for the smoke, instead of a chimney. Always one storey.</summary>
    public bool OpenFire { get; init; }
    /// <summary>Posts that lean against the long walls.</summary>
    public bool Props { get; init; }
    /// <summary>A flat roof behind a parapet. Pitch and hip are then ignored.</summary>
    public bool Flat { get; init; }
    /// <summary>A dome on that flat roof.</summary>
    public bool Dome { get; init; }
    /// <summary>Depth of a roofed deck along the front, 0 for none.</summary>
    public float Veranda { get; init; }
    public float VerandaChance { get; init; } = 1;
    /// <summary>A narrow roof around a house between its two storeys.</summary>
    public bool Skirt { get; init; }
    /// <summary>Chance of a balcony along the upper floor.</summary>
    public float Balcony { get; init; }
    /// <summary>Chance of a front carried up as a board wall that hides the roof.</summary>
    public float FalseFront { get; init; }
    /// <summary>Stones and poles that keep the shingles down.</summary>
    public bool RoofStones { get; init; }
    public bool Shutters { get; init; } = true;
    /// <summary>For a chapel: a tower plastered like its nave. Otherwise only stone and clay go up the tower.</summary>
    public bool PlasteredTower { get; init; }
    public FlueKind Flue { get; init; }
    /// <summary>How far the eaves curl up. The storybook adds to it.</summary>
    public float Flare { get; init; }
    /// <summary>Only for the storybook: see <see cref="Storybook"/>.</summary>
    [JsonIgnore]
    public float Prow { get; init; }
    [JsonIgnore]
    public float Lean { get; init; }
    /// <summary>How far chimneys rise over the ridge, if not as usual.</summary>
    [JsonIgnore]
    public float? ChimneyTop { get; init; }
    /// <summary>Chance of standing with the narrow end to the street.</summary>
    public float GableToStreet { get; init; }
}

/// <summary>An architectural style. All of it is data: a new JSON file in Styles is a new style, as long as it combines the existing kinds.</summary>
public sealed record BuildingStyle
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required HallStyle House { get; init; }
    public required HallStyle Barn { get; init; }
    public required HallStyle Chapel { get; init; }
    public required SteepleKind Steeple { get; init; }
    public required MillKind Mill { get; init; }
    /// <summary>For streets. Tracks always get timber.</summary>
    public required BridgeKind Bridge { get; init; }
    public required RoofKind[] Roofs { get; init; }
    public required FenceKind YardFence { get; init; }
    public required FenceKind ChapelFence { get; init; }
    /// <summary>Fences around yards and farms that are dry stone walls instead, unless the recipe is older than those. See <see cref="VillageRecipe.DryStone"/>.</summary>
    public FenceKind[] DryStone { get; init; } = [];
    public FenceChoice OtherFences { get; init; } = new();
    public required TreeKind[] Trees { get; init; }
    /// <summary>Wayside shrine at the village entrance.</summary>
    public bool Shrine { get; init; }
    /// <summary>A carved standing stone takes the shrine's place.</summary>
    public bool RuneStone { get; init; }
    public StreetGateKind StreetGate { get; init; }
    /// <summary>Windows and doors of paper on a lattice.</summary>
    public bool Paper { get; init; }
    /// <summary>Rice in flooded fields instead of strips of grain.</summary>
    public bool Paddies { get; init; }
    /// <summary>What else stands around in its yards; see <see cref="Clutter"/> for the names.</summary>
    public string[] Clutter { get; init; } = [];
    public FurnitureSet Indoors { get; init; } = new();
    /// <summary>For wells and the like, which are never flat.</summary>
    internal int SmallRoof => Chapel.Flat ? 1 - Chapel.Roof : Chapel.Roof;
    internal Worship Worship => Crosses ? Worship.Church : Steeple is SteepleKind.Minaret or SteepleKind.Toron ? Worship.Mosque : Worship.Temple;
    /// <summary>Whether crosses mark its graves and towers.</summary>
    internal bool Crosses => Steeple <= SteepleKind.Battlements;
    /// <summary>Whether homes have a whitewashed stove with an oven instead of an open fireplace.</summary>
    public bool Stove { get; init; }
    /// <summary>How much its houses can differ from each other.</summary>
    public FacadeStyle? Facade { get; init; }
    /// <summary>What becomes of its proportions in a picture book.</summary>
    public Storybook Storybook { get; init; } = new();

    /// <summary>How crooked its wonky buildings get.</summary>
    public Wonk Wonky { get; init; } = new();

    /// <summary>The style with those proportions. Its chapel stays a little more serious.</summary>
    /// <param name="how">1 is the storybook itself, more goes further.</param>
    public BuildingStyle AsStorybook(float how = 1) => this with { House = Storybook.Bend(House, how), Barn = Storybook.Bend(Barn, how), Chapel = Storybook.Bend(Chapel, 0.6f * how) };

    /// <summary>Hex colours by surface; see <see cref="Atlas"/> for the names.</summary>
    public required Dictionary<string, string> Colors { get; init; }

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static IReadOnlyList<BuildingStyle> All { get; } = Load();

    public static BuildingStyle Find(string id) => All.FirstOrDefault(s => s.Id == id)
        ?? throw new FormatException($"Unknown style '{id}'. Available: {string.Join(", ", All.Select(s => s.Id))}.");

    private static List<BuildingStyle> Load()
    {
        var assembly = typeof(BuildingStyle).Assembly;
        return [.. assembly.GetManifestResourceNames().Where(n => n.StartsWith("style.", StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(name =>
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            return JsonSerializer.Deserialize<BuildingStyle>(stream, Json)!;
        })];
    }
}
