using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace BadVillages.Core;

public enum Landmark { None, Chapel, Windmill, Both }

/// <summary>Buildings where somebody works. A village has at most one of each.</summary>
[Flags]
public enum Trades { None = 0, Smithy = 1, Tavern = 2, All = Smithy | Tavern }

/// <summary>How large and how dense the place is. It sets the usual value of many settings and decides how plots are laid out.</summary>
public enum Settlement
{
    /// <summary>A handful of farmsteads, each set back from the road as it pleases.</summary>
    Hamlet,
    Village,
    /// <summary>Townhouses shoulder to shoulder along paved streets, with their yards behind them.</summary>
    Town,
}

public enum StreetPaving
{
    /// <summary>Cobbles in a town, logs between rows of houses, earth everywhere else.</summary>
    Usual,
    Earth,
    Cobbles,
    /// <summary>Logs side by side, as far as somebody lives along the street.</summary>
    Logs,
}

/// <summary>How surfaces are painted. It moves nothing and changes no shape, except that painted shutters get their battens from the texture.</summary>
public enum Look
{
    /// <summary>Flat colours with a little grain, in one small texture. The look of recipes from before there was a choice.</summary>
    Simple,
    /// <summary>Carved-looking materials with a normal map, and ground with grass and pebbles up close.</summary>
    Rich,
}

/// <summary>Everything that decides what a village looks like. The same recipe always gives the same village.</summary>
public sealed record VillageRecipe
{
    public const int CurrentVersion = 24;
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public int Version { get; init; } = CurrentVersion;
    public string Name { get; init; } = "Village";
    public ulong Seed { get; init; } = 1;
    public Settlement Settlement { get; init; } = Settlement.Village;
    public string Style { get; init; } = "slavic";
    public Look Look { get; init; } = Look.Rich;
    public Landmark Landmark { get; init; } = Landmark.Both;
    public Trades Trades { get; init; } = Trades.All;
    /// <summary>Around everything but the mills.</summary>
    public CityWall CityWall { get; init; }
    /// <summary>Around the castle, and what its keep is built of. There is only one kind of stone in a village, so beside a city wall of stone the castle takes that one: see <see cref="CastleKind"/>.</summary>
    public CityWall CastleWall { get; init; } = CityWall.Ashlar;
    /// <summary>Around yards and towards the street. Null leaves it to the style, and to <see cref="FenceVariety"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FenceKind? YardFence { get; init; }
    /// <summary>Around the sides and back of farms.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FenceKind? FarmFence { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FenceKind? ChapelFence { get; init; }
    /// <summary>Whether styles that have dry stone walls build them. Off in recipes from before there were any, so that their villages stay the same.</summary>
    public bool DryStone { get; init; } = true;
    public VillageShape Shape { get; init; }
    /// <summary>What streets are covered with.</summary>
    public StreetPaving Paving { get; init; }
    /// <summary>Adds a stream to a ready-made shape. A drawn village has the streams somebody drew.</summary>
    public bool Stream { get; init; }
    /// <summary>Puts a sea beside a ready-made shape. A shore, a gród and a port always have one, and a drawn village has the coast somebody drew.</summary>
    public bool Sea { get; init; }
    /// <summary>Parapets on brackets, with openings to drop things through, and small turrets that hang on the walls. For walls of dressed stone and brick, a castle's as well as a city's.</summary>
    public bool Machicolations { get; init; }
    /// <summary>Water all around a fortress. In a drawing it is a stream that ends where it starts.</summary>
    public bool Moat { get; init; } = true;
    /// <summary>What was drawn by hand. Only used while <see cref="Shape"/> is Drawn, but kept when trying another one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Sketch? Sketch { get; init; }

    /// <summary>Buildings that somebody put in their place. Only used while <see cref="Shape"/> is Drawn, but kept when trying another one. Null leaves all of them to the planner.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Placements? Placed { get; init; }
    /// <summary>Whether the planner adds homes along the roads, up to <see cref="Homes"/>, where others were placed by hand.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AddHomes { get; init; }

    /// <summary>Whether somebody decides what stands where.</summary>
    [JsonIgnore]
    public bool ByHand => Shape == VillageShape.Drawn && Placed is not null;

    /// <summary>
    /// This recipe with everything the planner had decided written down: each building where it stands, the tracks it laid and
    /// the wall it raised. The village stays as it is, but from now on nothing in it moves unless somebody moves it.
    /// </summary>
    /// <param name="plan">What was made from this recipe.</param>
    /// <param name="drawn">The drawing, if it has changed since.</param>
    public VillageRecipe TakenOver(VillagePlan plan, Sketch? drawn = null)
    {
        if (ByHand && !AddHomes) return drawn is null ? this : Drawn(drawn);
        var sketch = drawn ?? plan.Sketch;
        if (!ByHand)
        {
            if (sketch.Wall is null && plan.Sketch.Wall is null && plan.Rampart is { } wall && sketch.Shapes.Count < Sketch.MostShapes) sketch = sketch.With(wall.ToShape());
            foreach (var lane in plan.Lanes.Where(l => l.Length > 1)) if (sketch.Shapes.Count < Sketch.MostShapes) sketch = sketch.With(Sketcher.Trace(lane, SketchKind.Track, 7));
        }
        return Drawn(sketch) with { Placed = Placements.Of(plan), AddHomes = false };
    }

    /// <summary>The recipe with a changed drawing. Somebody who draws a wall wants one, and somebody who deletes it does not.</summary>
    public VillageRecipe Drawn(Sketch sketch)
    {
        bool had = Shape == VillageShape.Drawn && Sketch?.Wall is not null, has = sketch.Wall is not null;
        return this with { Shape = VillageShape.Drawn, Sketch = sketch, CityWall = has && !had && CityWall == CityWall.None ? Settlement == Settlement.Town ? CityWall.Ashlar : CityWall.Palisade : had && !has ? CityWall.None : CityWall };
    }

    /// <summary>Whether this village asks for a castle.</summary>
    public bool WantsCastle() => Shape is VillageShape.Castle or VillageShape.Fortress || Shape == VillageShape.Drawn && Sketch?.Castle is not null;
    /// <summary>What the castle is really built of.</summary>
    public CityWall CastleKind() => Rampart.OfStone(CityWall) && Rampart.OfStone(CastleWall) ? CityWall : CastleWall;
    /// <summary>The kind of wall whose stones the texture shows. Not one of stone if there are none.</summary>
    public CityWall Masonry() => !Rampart.OfStone(CityWall) && WantsCastle() ? CastleKind() : CityWall;

    /// <summary>Pictures and patterns to use instead of the style's own surfaces.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Materials? Materials { get; init; }

    /// <summary>How buildings are modelled. Only the storybook and the wonky ones change their proportions.</summary>
    public HouseDetail Detail { get; init; }

    public HomeShape HomeShape { get; init; } = HomeShape.Mixed;
    /// <summary>Houses drawn by hand. Only used while <see cref="HomeShape"/> is Drawn, but kept when trying another one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public HouseDesigns Designs { get; init; }
    /// <summary>Houses designed room by room, each for the one place it was put in. The village does not build them on its own.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public OwnHouses OwnHouses { get; init; }
    /// <summary>Rooms made by hand, by building. They change nothing outside. Kept for buildings this village happens not to have.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public InteriorDesigns Interiors { get; init; }

    /// <summary>Whether rooms get the beds, tables and hearths of their style. Off in recipes from before there were any, so that nobody's rooms change.</summary>
    public bool StyleFurniture { get; init; } = true;

    /// <summary>The seed one building is made from: the village's, unless its rooms were made by hand for another.</summary>
    internal ulong SeedFor(string building) => Interiors.Of(building)?.Seed ?? Seed;

    public float Size { get; init; } = 200;
    public float Relief { get; init; } = 14;
    public float HillSize { get; init; } = 90;
    public float Roughness { get; init; } = 0.4f;
    public float StreamWidth { get; init; } = 4;

    public float SeaShare { get; init; } = 0.3f;
    public float Beach { get; init; } = 8;
    public float Piers { get; init; } = 2;
    public float Huts { get; init; } = 5;
    public float Boats { get; init; } = 0.7f;
    /// <summary>These three only matter where there is a quay.</summary>
    public float Warehouses { get; init; } = 4;
    public float Cranes { get; init; } = 1;
    /// <summary>At the end of a stone mole.</summary>
    public bool Lighthouse { get; init; } = true;

    public float StreetWidth { get; init; } = 5;
    public float StreetBend { get; init; } = 0.5f;

    public float Homes { get; init; } = 12;
    public float PlotWidth { get; init; } = 21;
    public float PlotDepth { get; init; } = 32;
    public float Spacing { get; init; } = 2.5f;
    public float Farms { get; init; } = 0.6f;

    public float HomeModels { get; init; } = 4;
    public float BuildingScale { get; init; } = 1;
    public float RoofPitch { get; init; } = 1;
    public float RoofSag { get; init; } = 1;
    public float Facades { get; init; } = 0.7f;

    public float WallHeight { get; init; } = 1;
    public float WallTowers { get; init; } = 34;

    /// <summary>These three only matter where there is a castle.</summary>
    public float CastleHill { get; init; } = 5;
    public float CastleHeight { get; init; } = 1.2f;
    public float Buttresses { get; init; } = 1.5f;
    /// <summary>Only where there is a garrison.</summary>
    public float Barracks { get; init; } = 6;

    /// <summary>Which part of the place falls into ruin, if <see cref="Ruins"/> is not 0.</summary>
    public RuinPlace RuinsIn { get; init; }
    /// <summary>How much of it: share of buildings and of the length of walls.</summary>
    public float Ruins { get; init; }
    /// <summary>How far gone the ruins are: from holes in the roof to a few low walls.</summary>
    public float Decay { get; init; } = 0.6f;
    /// <summary>Temples and stone circles that are much older than the village.</summary>
    public float Ancient { get; init; }
    /// <summary>Which ones. Those that were not asked for never stand.</summary>
    public AncientKinds AncientKinds { get; init; } = AncientKinds.All;

    public float Fences { get; init; } = 0.85f;
    public float FenceVariety { get; init; } = 0.5f;
    public float Props { get; init; } = 0.7f;
    public float Fields { get; init; } = 0.8f;
    public float Trees { get; init; } = 0.6f;

    /// <summary>What a settlement of some shape looks like before anybody turns a knob.</summary>
    public static VillageRecipe Usual(Settlement settlement, VillageShape shape)
    {
        var r = Usual(settlement);
        var (homes, size) = settlement switch { Settlement.Hamlet => (12, 170), Settlement.Town => (76, 280), _ => (38, 220) };
        if (shape == VillageShape.Port)
        {
            (homes, size) = settlement switch { Settlement.Hamlet => (8, 200), Settlement.Town => (70, 290), _ => (26, 250) };
            var (piers, huts, warehouses, cranes) = settlement switch { Settlement.Hamlet => (2, 3, 1, 1), Settlement.Town => (5, 4, 7, 2), _ => (3, 5, 4, 1) };
            return r with { Shape = shape, Beach = 6, Piers = piers, Huts = huts, Warehouses = warehouses, Cranes = cranes, Boats = 0.8f, Relief = MathF.Min(r.Relief, 10), Homes = homes, Size = size };
        }
        if (shape == VillageShape.Castle)
        {
            (homes, size) = settlement switch { Settlement.Hamlet => (6, 200), Settlement.Town => (70, 300), _ => (26, 240) };
            return r with { Shape = shape, CastleHill = settlement switch { Settlement.Hamlet => 4, Settlement.Town => 6, _ => 5 }, Relief = MathF.Min(r.Relief, 10), Homes = homes, Size = size };
        }
        if (shape == VillageShape.Fortress)
        {
            (homes, size) = settlement switch { Settlement.Hamlet => (3, 210), Settlement.Town => (26, 320), _ => (9, 260) };
            return r with
            {
                Shape = shape, CityWall = CityWall.Ashlar, Machicolations = true, CastleHill = 2.5f, StreamWidth = settlement == Settlement.Hamlet ? 5 : 7, WallHeight = 1.1f, WallTowers = 30, Relief = MathF.Min(r.Relief, 7), StreetWidth = 5,
                Barracks = settlement switch { Settlement.Hamlet => 3, Settlement.Town => 14, _ => 8 }, Homes = homes, Size = size,
            };
        }
        return shape != VillageShape.Grod ? r : r with
        {
            Shape = shape, CityWall = CityWall.Timber, StreetWidth = 3.5f, Beach = 3, Huts = 3, Piers = 2, Relief = MathF.Min(r.Relief, 8), Spacing = 2.5f, Farms = 0.6f,
            Homes = homes, Size = size,
        };
    }

    /// <summary>The recipe with another shape. Settings nobody has changed move to what is usual for it.</summary>
    public VillageRecipe Shaped(VillageShape shape)
    {
        VillageRecipe from = Usual(Settlement, Shape), to = Usual(Settlement, shape);
        var result = this with { Shape = shape, CityWall = CityWall == from.CityWall ? to.CityWall : CityWall, Machicolations = Machicolations == from.Machicolations ? to.Machicolations : Machicolations };
        // Somebody who starts to draw keeps everything as it is.
        return shape == VillageShape.Drawn ? this with { Shape = shape } : Moved(result, from, to);
    }

    private VillageRecipe Moved(VillageRecipe result, VillageRecipe from, VillageRecipe to) => VillageParameters.All.Aggregate(result, (r, p) => p.Get(this) == p.Get(from) ? p.With(r, p.Get(to)) : r);

    /// <summary>What a settlement looks like before anybody turns a knob.</summary>
    public static VillageRecipe Usual(Settlement settlement) => settlement switch
    {
        Settlement.Hamlet => new() { Settlement = settlement, Landmark = Landmark.None, Trades = Trades.None, Size = 160, StreetWidth = 3.5f, Homes = 5, PlotWidth = 25, Spacing = 8, Farms = 0.9f, Fences = 0.6f, Facades = 0.5f },
        Settlement.Town => new()
        {
            Settlement = settlement, Shape = VillageShape.Market, Size = 240, Relief = 5, HillSize = 140, Roughness = 0.2f, StreetWidth = 6, StreetBend = 0.35f,
            Homes = 70, Spacing = 0.5f, Farms = 0.1f, HomeModels = 8, Facades = 0.9f, Fields = 0.6f,
        },
        _ => new(),
    };

    /// <summary>Turns this place into another kind of settlement. Settings somebody has changed stay as they are.</summary>
    public VillageRecipe As(Settlement settlement)
    {
        VillageRecipe from = Usual(Settlement, Shape), to = Usual(settlement, Shape);
        var result = this with
        {
            Settlement = settlement, Landmark = Landmark == from.Landmark ? to.Landmark : Landmark, Trades = Trades == from.Trades ? to.Trades : Trades, Shape = Shape == from.Shape ? to.Shape : Shape,
        };
        return Moved(result, from, to);
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>For a file in <paramref name="folder"/>: pictures are named relative to it, so both can move together.</summary>
    public string ToJson(string folder) => (this with { Materials = Materials.Map(Materials, (_, m) => m.File is null ? m : m with { File = Path.GetRelativePath(folder, m.File).Replace('\\', '/') }) }).ToJson();

    /// <summary>Reads a recipe file, and finds its pictures next to it.</summary>
    public static VillageRecipe Load(string path)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var recipe = FromJson(File.ReadAllText(path));
        return recipe with { Materials = Materials.Map(recipe.Materials, (_, m) => m.File is null ? m : m with { File = Path.GetFullPath(m.File, folder) }) };
    }

    /// <summary>Reads a recipe, puts out-of-range numbers back in range and rejects what it does not understand.</summary>
    public static VillageRecipe FromJson(string json)
    {
        var node = JsonNode.Parse(json);
        // Villages from before there were trades, facades and rich textures keep looking the way they did.
        if (node is JsonObject old && old["version"] is JsonValue version && version.TryGetValue(out int number) && number < 5)
        {
            if (!old.ContainsKey("look")) old["look"] = "simple";
            if (number < 4 && !old.ContainsKey("trades")) old["trades"] = "none";
            if (number < 4 && !old.ContainsKey("facades")) old["facades"] = 0;
        }
        if (node is JsonObject earlier && earlier["version"] is JsonValue v && v.TryGetValue(out int saved) && saved < 9 && !earlier.ContainsKey("fenceVariety")) earlier["fenceVariety"] = 0;
        if (node is JsonObject plain && plain["version"] is JsonValue w && w.TryGetValue(out int written) && written < 10 && !plain.ContainsKey("homeShape")) plain["homeShape"] = "rectangles";
        if (node is JsonObject bare && bare["version"] is JsonValue x && x.TryGetValue(out int kept) && kept < 17 && !bare.ContainsKey("buttresses")) bare["buttresses"] = 0;
        if (node is JsonObject walled && walled["version"] is JsonValue y && y.TryGetValue(out int stored) && stored < 19 && !walled.ContainsKey("dryStone")) walled["dryStone"] = false;
        if (node is JsonObject furnished && furnished["version"] is JsonValue z && z.TryGetValue(out int then) && then < 20 && !furnished.ContainsKey("styleFurniture")) furnished["styleFurniture"] = false;
        var recipe = node.Deserialize<VillageRecipe>(Json) ?? throw new FormatException("The recipe is empty.");
        if (recipe.Version > CurrentVersion) throw new FormatException($"This recipe was saved by a newer BadVillages (format {recipe.Version}).");
        // There was no abbey before, and its place would go to it from something else.
        if (recipe.Version < 22) recipe = recipe with { AncientKinds = AncientKinds.All & ~AncientKinds.Abbey };
        return recipe.Checked() with { Version = CurrentVersion };
    }

    /// <summary>The recipe with every number in range. Throws if the style does not exist.</summary>
    public VillageRecipe Checked()
    {
        _ = BuildingStyle.Find(Style);
        if (!Enum.IsDefined(Settlement)) throw new FormatException($"Unknown settlement '{Settlement}'.");
        if (!Enum.IsDefined(Look)) throw new FormatException($"Unknown look '{Look}'.");
        if (!Enum.IsDefined(Landmark)) throw new FormatException($"Unknown landmark '{Landmark}'.");
        if ((Trades & ~Trades.All) != 0) throw new FormatException($"Unknown trades '{Trades}'.");
        if (!Enum.IsDefined(CityWall)) throw new FormatException($"Unknown city wall '{CityWall}'.");
        if (!Enum.IsDefined(CastleWall) || CastleWall == CityWall.None) throw new FormatException($"Unknown castle wall '{CastleWall}'.");
        foreach (var fence in new[] { YardFence, FarmFence, ChapelFence }.OfType<FenceKind>()) if (!Enum.IsDefined(fence)) throw new FormatException($"Unknown fence '{fence}'.");
        if (!Enum.IsDefined(Shape)) throw new FormatException($"Unknown shape '{Shape}'.");
        if (!Enum.IsDefined(Paving)) throw new FormatException($"Unknown paving '{Paving}'.");
        if ((AncientKinds & ~AncientKinds.All) != 0) throw new FormatException($"Unknown ancient places '{AncientKinds}'.");
        if (!Enum.IsDefined(RuinsIn)) throw new FormatException($"Unknown place of ruins '{RuinsIn}'.");
        if (!Enum.IsDefined(Detail)) throw new FormatException($"Unknown detail '{Detail}'.");
        if (!Enum.IsDefined(HomeShape)) throw new FormatException($"Unknown shape of homes '{HomeShape}'.");
        if (Placed is not null)
            foreach (var p in Placed.All)
            {
                p.Check();
                if (p.Buildings.FirstOrDefault(b => OwnHouses.IsName(b.Model) && OwnHouses.Of(b.Model) is null) is { Model: { } lost }) throw new FormatException($"{lost} stands in the village, but its plan is missing.");
            }
        var sound = this with { OwnHouses = OwnHouses.Checked(), Designs = Designs.Checked(), Interiors = Interiors.Checked(), Materials = Materials.Map(Materials, (_, m) => m.Checked()) };
        return VillageParameters.All.Aggregate(sound, (r, p) => p.With(r, p.Get(r)));
    }
}

/// <summary>One number in the recipe that the app shows as a slider and the command line as an option.</summary>
public sealed record VillageParameter(string Key, string Group, string Label, string Help, float Min, float Max, float Step,
    Func<VillageRecipe, float> Get, Func<VillageRecipe, float, VillageRecipe> Set)
{
    public VillageRecipe With(VillageRecipe recipe, float value)
    {
        if (!float.IsFinite(value)) value = Min;
        decimal step = (decimal)Step;
        return Set(recipe, Math.Clamp((float)(Math.Round((decimal)Math.Clamp(value, Min, Max) / step) * step), Min, Max));
    }
}

public static class VillageParameters
{
    private const string RuinShare = "ruins";
    /// <summary>Settings that nobody wants to find changed by a surprise.</summary>
    public static bool OnlyByHand(VillageParameter p) => p.Group == "Ruins";

    /// <summary>A new row here is a new slider, command line option and shuffle target.</summary>
    public static readonly IReadOnlyList<VillageParameter> All =
    [
        new("size", "Land", "Size", "Length of the land's sides, in metres", 120, 320, 10, r => r.Size, (r, v) => r with { Size = v }),
        new("relief", "Land", "Relief", "Height between valley and hilltop, in metres", 0, 24, 0.5f, r => r.Relief, (r, v) => r with { Relief = v }),
        new("hills", "Land", "Hill size", "Metres from one hill to the next. Small values make steep land", 50, 200, 5, r => r.HillSize, (r, v) => r with { HillSize = v }),
        new("roughness", "Land", "Roughness", "Small bumps, in metres", 0, 1.5f, 0.05f, r => r.Roughness, (r, v) => r with { Roughness = v }),
        new("streamwidth", "Land", "Stream width", "Metres, if there is a stream", 3, 8, 0.25f, r => r.StreamWidth, (r, v) => r with { StreamWidth = v }),
        new("seashare", "Sea", "Share of land", "How much of the land lies under water, if there is a sea. A drawn coast stays as drawn", 0.12f, 0.5f, 0.02f, r => r.SeaShare, (r, v) => r with { SeaShare = v }),
        new("beach", "Sea", "Beach", "Metres of sand between water and grass", 2, 20, 0.5f, r => r.Beach, (r, v) => r with { Beach = v }),
        new("piers", "Sea", "Piers", "Jetties on posts, each with a track from the street", 0, 6, 1, r => r.Piers, (r, v) => r with { Piers = v }),
        new("huts", "Sea", "Fishing huts", "Above the beach, where nets and barrels are kept", 0, 14, 1, r => r.Huts, (r, v) => r with { Huts = v }),
        new("boats", "Sea", "Boats", "At the piers, at anchor and pulled up on the beach", 0, 1, 0.05f, r => r.Boats, (r, v) => r with { Boats = v }),
        new("warehouses", "Sea", "Warehouses", "Along the street beside the quay, if there is one", 0, 14, 1, r => r.Warehouses, (r, v) => r with { Warehouses = v }),
        new("cranes", "Sea", "Cranes", "On the quay, if there is one", 0, 4, 1, r => r.Cranes, (r, v) => r with { Cranes = v }),
        new("street", "Street", "Width", "Metres", 3, 9, 0.25f, r => r.StreetWidth, (r, v) => r with { StreetWidth = v }),
        new("bend", "Street", "Bend", "How far roads wander from a straight line and rings from a circle. Drawn roads stay as drawn", 0, 1, 0.05f, r => r.StreetBend, (r, v) => r with { StreetBend = v }),
        new("homes", "Plots", "Homes", "How many to build, if they fit. A smithy and a tavern count as one each", 2, 80, 1, r => r.Homes, (r, v) => r with { Homes = v }),
        new("plotwidth", "Plots", "Plot width", "Metres along the street. A townhouse takes only what it needs", 16, 32, 0.5f, r => r.PlotWidth, (r, v) => r with { PlotWidth = v }),
        new("plotdepth", "Plots", "Plot depth", "Metres back from the street", 22, 46, 0.5f, r => r.PlotDepth, (r, v) => r with { PlotDepth = v }),
        new("spacing", "Plots", "Spacing", "Metres between plots", 0.5f, 14, 0.5f, r => r.Spacing, (r, v) => r with { Spacing = v }),
        new("farms", "Plots", "Farms", "Share of homes with a barn", 0, 1, 0.05f, r => r.Farms, (r, v) => r with { Farms = v }),
        new("variety", "Buildings", "House models", "Different houses to build. Fewer means fewer draw calls", 1, 8, 1, r => r.HomeModels, (r, v) => r with { HomeModels = v }),
        new("scale", "Buildings", "House size", "Length and depth of houses and barns", 0.8f, 1.25f, 0.05f, r => r.BuildingScale, (r, v) => r with { BuildingScale = v }),
        new("pitch", "Buildings", "Roof steepness", "Relative to the style", 0.7f, 1.3f, 0.05f, r => r.RoofPitch, (r, v) => r with { RoofPitch = v }),
        new("sag", "Buildings", "Roof sag", "How tired the ridges look", 0, 2.5f, 0.1f, r => r.RoofSag, (r, v) => r with { RoofSag = v }),
        new("facades", "Buildings", "Facades", "How much houses differ: paint, timber patterns, dormers, flower boxes, stone ground floors", 0, 1, 0.05f, r => r.Facades, (r, v) => r with { Facades = v }),
        new("wallheight", "City wall", "Height", "Relative to what is usual for the kind of wall, if there is one", 0.7f, 1.5f, 0.05f, r => r.WallHeight, (r, v) => r with { WallHeight = v }),
        new("towers", "City wall", "Between towers", "Metres from one tower to the next", 16, 80, 2, r => r.WallTowers, (r, v) => r with { WallTowers = v }),
        new("castlehill", "Castle", "Hill", "How far the castle's ground is raised above the land around it, in metres, if there is a castle", 0, 12, 0.5f, r => r.CastleHill, (r, v) => r with { CastleHill = v }),
        new("castleheight", "Castle", "Wall height", "Relative to what is usual for the kind of wall", 0.8f, 1.6f, 0.05f, r => r.CastleHeight, (r, v) => r with { CastleHeight = v }),
        new("buttresses", "Castle", "Buttresses", "How many lean against 10 metres of the castle's walls. Walls of logs get slanted props instead", 0, 3, 0.25f, r => r.Buttresses, (r, v) => r with { Buttresses = v }),
        new("barracks", "Castle", "Barracks", "Houses for soldiers, where there is a garrison", 1, 16, 1, r => r.Barracks, (r, v) => r with { Barracks = v }),
        new(RuinShare, "Ruins", "Ruins", "Share of buildings and walls that nobody looks after any more", 0, 1, 0.05f, r => r.Ruins, (r, v) => r with { Ruins = v }),
        new("decay", "Ruins", "Decay", "How far gone they are: holes in the roof, then no roof, then low walls with trees between them", 0, 1, 0.05f, r => r.Decay, (r, v) => r with { Decay = v }),
        new("ancient", "Ruins", "Ancient ruins", "Temples, stone circles and pyramids on free land, much older than the village", 0, 6, 1, r => r.Ancient, (r, v) => r with { Ancient = v }),
        new("fences", "Details", "Fences", "Share of plots with a fence", 0, 1, 0.05f, r => r.Fences, (r, v) => r with { Fences = v }),
        new("fencevariety", "Details", "Fence variety", "How often a neighbour has another kind of fence, where the style decides", 0, 1, 0.05f, r => r.FenceVariety, (r, v) => r with { FenceVariety = v }),
        new("props", "Details", "Yard clutter", "Woodpiles, barrels, carts, haystacks", 0, 1, 0.05f, r => r.Props, (r, v) => r with { Props = v }),
        new("fields", "Details", "Fields", "Share of plots with a field behind them", 0, 1, 0.05f, r => r.Fields, (r, v) => r with { Fields = v }),
        new("trees", "Details", "Trees", "Simple stand-ins for real vegetation", 0, 1, 0.05f, r => r.Trees, (r, v) => r with { Trees = v }),
    ];
}
