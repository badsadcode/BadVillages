using System.Numerics;
using System.Text.Json.Nodes;

namespace BadVillages.Core;

/// <summary>Something people do with a prop, in its own coordinates.</summary>
/// <param name="Kind">sit, sleep, open, fire or light.</param>
/// <param name="At">The seat, the middle of the mattress, the lid or the middle of the flames.</param>
/// <param name="Facing">Where a sitter looks, a sleeper's feet point, a container is opened from or a hearth is open to.</param>
public sealed record PropUse(string Kind, Vector3 At, Vector3? Facing = null);

/// <summary>What a prop has to meet: the lower end of a chimney, seen from the prop.</summary>
public sealed record PropConnection(string Kind, Vector3 At, Vector2 Size);

/// <summary>
/// What a game needs to know to put something better in the place of a loose thing. Written as "prop" into the extras of
/// furniture and into the layout file; docs/props.md has the format. Everything here stands on the floor with its back at -Z.
/// </summary>
/// <param name="Type">What it is, in snake_case; neither its style nor its model.</param>
public sealed record PropInfo(string Type, string[] Tags, params PropUse[] Uses)
{
    public JsonObject ToJson(Vector3 size, IEnumerable<string> more, int? seed = null, PropConnection? connection = null)
    {
        var json = new JsonObject { ["type"] = Type, ["size"] = Numbers(size), ["mount"] = "floor", ["tags"] = new JsonArray([.. Tags.Concat(more).Distinct().Select(t => (JsonNode)t)]) };
        if (seed is { } s) json["seed"] = s;
        if (Uses.Length > 0)
            json["use"] = new JsonArray([.. Uses.Select(u =>
            {
                var use = new JsonObject { ["kind"] = u.Kind, ["at"] = Numbers(u.At) };
                if (u.Facing is { } facing) use["facing"] = Numbers(facing);
                return (JsonNode)use;
            })]);
        if (connection is { } c) json["connect"] = new JsonArray(new JsonObject { ["kind"] = c.Kind, ["at"] = Numbers(c.At), ["size"] = new JsonArray(Round(c.Size.X), Round(c.Size.Y)) });
        return json;
    }

    private static JsonArray Numbers(Vector3 v) => new(Round(v.X), Round(v.Y), Round(v.Z));
    // Without the minus that rounding leaves on a zero.
    private static float Round(float v) => MathF.Round(v, 4) + 0f;
}

/// <summary>Which models are loose things, and what they are. A new piece of furniture or clutter needs a row here.</summary>
public static class Props
{
    private static readonly Vector3 Front = Vector3.UnitZ;
    private static PropUse Sit(float x, float y, float z = 0, bool turned = false) => new("sit", new(x, y, z), turned ? -Front : Front);
    private static PropUse Open(float y, float z) => new("open", new(0, y, z), Front);
    private static PropUse Light(float x, float y, float z) => new("light", new(x, y, z));
    private static PropUse Sleep(float y) => new("sleep", new(0, y, 0), Front);
    /// <summary>Seats that look at the middle.</summary>
    private static PropUse[] Around(float y, params Vector2[] seats) => [.. seats.Select(s => new PropUse("sit", new(s.X, y, s.Y), Vector3.Normalize(new(-s.X, 0, -s.Y))))];
    private static PropUse[] Benches(float z, params float[] xs) => [.. xs.Select(x => Sit(x, 0.45f, z, true)), .. xs.Select(x => Sit(x, 0.45f, -z))];

    private static readonly PropInfo TableSet = new("table_set", ["wood"], Benches(0.68f, -0.36f, 0.36f)), Anvil = new("anvil", ["iron", "wood", "smith"]);

    /// <summary>By the names in <see cref="Furniture"/>.</summary>
    private static readonly Dictionary<string, PropInfo> Indoors = new()
    {
        ["Bed"] = new("bed", ["wood", "cloth"], new PropUse("sleep", new(0, 0.56f, 0), Front)),
        ["Cradle"] = new("cradle", ["wood", "cloth"]),
        ["Chest"] = new("chest", ["wood", "iron"], Open(0.52f, 0.26f)),
        ["Table"] = new("table", ["wood"]),
        ["TableSet"] = TableSet,
        ["Bench"] = new("bench", ["wood"], Sit(-0.36f, 0.45f), Sit(0.36f, 0.45f)),
        ["Stool"] = new("stool", ["wood"], Sit(0, 0.45f)),
        ["Cupboard"] = new("cupboard", ["wood"], Open(0.5f, 0.24f)),
        ["Shelf"] = new("shelf", ["wood"], Open(1, 0.14f)),
        ["SpinningWheel"] = new("spinning_wheel", ["wood"]),
        ["Bucket"] = new("bucket", ["wood", "water"]),
        ["Barrel"] = new("barrel", ["wood"], Open(1.03f, 0)),
        ["Sacks"] = new("sacks", ["cloth"]),
        ["Crate"] = new("crate", ["wood", "food"], Open(0.42f, 0)),
        ["HayPile"] = new("hay_pile", ["hay"]),
        ["Manger"] = new("manger", ["wood", "hay"]),
        ["Ladder"] = new("ladder", ["wood"]),
        ["ToolRack"] = new("tool_rack", ["wood", "iron"]),
        ["Workbench"] = new("workbench", ["wood"]),
        ["Pew"] = new("pew", ["wood", "worship"], Sit(-0.42f, 0.45f), Sit(0.42f, 0.45f)),
        ["Altar"] = new("altar", ["stone", "cloth", "worship"], Light(-0.5f, 1.23f, -0.2f), Light(0.5f, 1.23f, -0.2f)),
        ["CandleStand"] = new("candle_stand", ["iron"], Light(0, 1.42f, 0)),
        ["Font"] = new("font", ["stone", "water", "worship"]),
        ["Bar"] = new("bar_counter", ["wood", "drink"]),
        ["Anvil"] = Anvil,
        ["Bellows"] = new("bellows", ["wood", "leather", "smith"]),
        ["Trough"] = new("water_trough", ["wood", "water"]),
        ["Grindstone"] = new("grindstone", ["stone", "wood"]),
        ["SmithRack"] = new("smith_rack", ["wood", "iron", "smith"]),
        ["Millworks"] = new("millworks", ["wood", "stone"]),
        ["GrainBin"] = new("grain_bin", ["wood", "food"], Open(0.88f, 0.4f)),
        ["Nets"] = new("net_pile", ["rope", "fishing"]),
        ["WallFire"] = new("wall_fireplace", ["stone"], new PropUse("fire", new(0, 0.42f, -0.02f), Front)),
        ["LongTable"] = new("long_table_set", ["wood"], [.. Benches(0.7f, -1.2f, -0.4f, 0.4f, 1.2f), .. new[] { -1.4f, -0.5f, 0.95f }.Select(x => Light(x, 0.95f, 0.02f))]),
        ["HighSeat"] = new("throne", ["wood", "cloth", "rich"], Sit(0, 0.63f, -0.06f)),
        ["WeaponRack"] = new("weapon_rack", ["wood", "iron", "weapons"]),
        ["Offerings"] = new("offering_table", ["wood", "cloth", "worship"], Light(-0.28f, 0.81f, 0.12f), Light(0.28f, 0.81f, 0.12f)),
        ["Mat"] = new("floor_mat", ["cloth", "worship"], Sit(0, 0.1f)),
        // Those of some styles. Where they do what a common piece does, they have its type, and a tag says how they differ.
        ["Futon"] = new("bed", ["cloth", "straw", "futon", "low"], Sleep(0.2f)),
        ["PlankBed"] = new("bed", ["wood", "straw", "low"], Sleep(0.44f)),
        ["RopeBed"] = new("bed", ["wood", "rope", "low"], Sleep(0.45f)),
        ["FurBed"] = new("bed", ["wood", "fur"], Sleep(0.45f)),
        ["QuiltBed"] = new("bed", ["iron", "cloth", "quilt"], Sleep(0.535f)),
        ["BoxBed"] = new("bed", ["wood", "cloth", "box_bed", "tall"], new PropUse("sleep", new(0, 0.67f, -0.03f), Vector3.UnitX)),
        ["CanopyBed"] = new("bed", ["wood", "cloth", "canopy", "tall"], Sleep(0.58f)),
        ["FloorTable"] = new("table_set", ["wood", "cloth", "low"], Around(0.11f, new(0, 0.57f), new(0, -0.57f), new(0.62f, 0), new(-0.62f, 0))),
        ["TrayTable"] = new("table_set", ["brass", "cloth", "low"], Around(0.13f, new(0.5f, 0.48f), new(0.5f, -0.48f), new(-0.5f, 0.48f), new(-0.5f, -0.48f))),
        ["ChairTable"] = new("table_set", ["wood", "chairs"], [.. new[] { -0.36f, 0.36f }.SelectMany(x => new[] { Sit(x, 0.46f, 0.6f, true), Sit(x, 0.46f, -0.6f) })]),
        ["FoodMat"] = new("table_set", ["straw", "wood", "low"], Around(0.25f, new(0.42f, 0.42f), new(0.42f, -0.42f), new(-0.42f, 0.42f), new(-0.42f, -0.42f))),
        ["Cushion"] = new("cushion", ["cloth"], Sit(0, 0.11f)),
        ["CarvedStool"] = new("stool", ["wood", "carved", "low"], Sit(0, 0.32f)),
        ["RockingChair"] = new("rocking_chair", ["wood", "cloth"], Sit(0, 0.48f)),
        ["Settle"] = new("bench", ["wood", "high_back"], Sit(-0.36f, 0.45f), Sit(0.36f, 0.45f)),
        ["CushionBench"] = new("bench", ["plaster", "cloth", "low"], Sit(-0.45f, 0.4f), Sit(0.45f, 0.4f)),
        ["DrawerChest"] = new("drawer_chest", ["wood", "iron"], Open(0.6f, 0.21f)),
        ["PaintedCupboard"] = new("cupboard", ["wood", "painted"], Open(0.95f, 0.23f)),
        ["PaintedChest"] = new("chest", ["wood", "painted"], Open(0.5f, 0.24f)),
        ["Washstand"] = new("washstand", ["wood", "water"]),
        ["Jars"] = new("clay_jars", ["clay"], Open(0.75f, 0)),
        ["Baskets"] = new("baskets", ["wicker", "food"]),
        ["Loom"] = new("loom", ["wood", "cloth"]),
        ["Quern"] = new("quern", ["stone", "food"]),
        ["FoldingScreen"] = new("folding_screen", ["wood", "paper"]),
        ["Piano"] = new("piano", ["wood", "music"], Light(-0.6f, 1.46f, -0.14f), Light(0.6f, 1.46f, -0.14f)),
    };

    /// <summary>By model name. What is missing belongs to the land, the walls or the water, or was made to measure.</summary>
    private static readonly Dictionary<string, PropInfo> Outdoors = new()
    {
        ["Rubble"] = new("rubble", ["stone", "ruin"]), ["Well"] = new("well", ["stone", "wood", "water"]), ["Haystack"] = new("haystack", ["hay"]), ["Shrine"] = new("shrine", ["stone", "worship"]), ["Cart"] = new("cart", ["wood", "hay"]),
        ["Woodpile"] = new("woodpile", ["wood"]), ["Barrel"] = new("barrel", ["wood"], Open(0.88f, 0)), ["Trough"] = new("water_trough", ["wood", "water"]),
        ["Bench"] = new("bench", ["wood"], Sit(-0.4f, 0.5f), Sit(0.4f, 0.5f)), ["Grave"] = new("grave_marker", ["worship"]), ["Anvil"] = Anvil, ["TavernTable"] = TableSet,
        ["StallA"] = new("market_stall", ["wood", "cloth"]), ["StallB"] = new("market_stall", ["wood", "cloth"]), ["StallC"] = new("market_stall", ["wood", "cloth"]),
        ["NetRack"] = new("net_rack", ["wood", "rope", "fishing"]), ["FishRack"] = new("fish_rack", ["wood", "food", "fishing"]), ["NetPile"] = new("net_pile", ["rope", "fishing"]),
        ["LobsterPots"] = new("lobster_pots", ["wicker", "fishing"]), ["FishCrates"] = new("fish_crates", ["wood", "food", "fishing"]), ["Anchor"] = new("anchor", ["iron"]),
        ["CargoCrates"] = new("crate_stack", ["wood", "cargo"]), ["CargoBarrels"] = new("barrel_stack", ["wood", "cargo"]), ["CargoSacks"] = new("sack_stack", ["cloth", "cargo"]), ["CargoTimber"] = new("timber_stack", ["wood", "cargo"]),
        ["TrainingDummy"] = new("training_dummy", ["wood", "straw"]), ["ArcheryTarget"] = new("archery_target", ["wood", "straw"]),
        ["StoneLantern"] = new("stone_lantern", ["stone"], Light(0, 1.32f, 0)), ["HitchingRail"] = new("hitching_rail", ["wood"]), ["WaterTower"] = new("water_tower", ["wood", "water"]),
        ["WagonWheel"] = new("wagon_wheel", ["wood"]), ["Granary"] = new("granary", ["clay", "wood"]), ["ClayJars"] = new("clay_jars", ["clay"]), ["Mortar"] = new("mortar", ["wood"]),
        ["DryingRack"] = new("drying_rack", ["wood", "hay"]), ["Beehives"] = new("beehives", ["straw", "wood"]), ["Awning"] = new("awning", ["wood", "cloth"]),
    };
    private static readonly PropInfo RuneStone = new("rune_stone", ["stone"]);

    /// <summary>Every type there is, for those who make replacements.</summary>
    public static IReadOnlyList<string> Types { get; } = [.. Indoors.Values.Concat(Outdoors.Values).Append(RuneStone).Select(p => p.Type).Concat(["fireplace", "stove", "forge", "fire_pit"]).Distinct().Order(StringComparer.Ordinal)];

    public static PropInfo Of(FurnitureKind kind) => Indoors[kind.Name];
    /// <summary>What the planner keeps free for a piece, as high as the piece is.</summary>
    public static Vector3 SizeOf(FurnitureKind kind) => new(kind.Half.X * 2, Furniture.Mesh(kind.Name).Bounds.Max.Y, kind.Half.Y * 2);

    /// <summary>What a model out of doors is, or null if it is no loose thing.</summary>
    public static PropInfo? Of(Model model, BuildingStyle style) => model.Name == "Shrine" && style.RuneStone ? RuneStone : Outdoors.GetValueOrDefault(model.Name);
    /// <summary>From the ground up and centred on the origin. What is buried does not count.</summary>
    public static Vector3 SizeOf(Model model)
    {
        var (min, max) = model.Lods[0].Mesh.Bounds;
        return new(MathF.Max(-min.X, max.X) * 2, max.Y, MathF.Max(-min.Z, max.Z) * 2);
    }

    /// <summary>A name in the form tags have, like "main_hall" for MainHall.</summary>
    public static string Tag(string name) => string.Concat(name.Select((c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
}
