using System.Numerics;

namespace BadVillages.Core;

public enum ModelKind { Building, Part, Fence, Prop, Nature, Wall }

/// <param name="MaxDistance">Where the next level takes over, in metres. After the last level small things disappear.</param>
public sealed record ModelLod(MeshData Mesh, float MaxDistance);

/// <summary>A mesh that can stand in the village many times. All models share one material.</summary>
public sealed record Model(string Name, ModelKind Kind, IReadOnlyList<ModelLod> Lods, BuildingPlan? Plan = null)
{
    public float Radius { get; } = MathF.Max(Lods[0].Mesh.Bounds.Min.Length(), Lods[0].Mesh.Bounds.Max.Length());
}

/// <summary>Every model a village can use, built from the style and the recipe.</summary>
public sealed class Catalog
{
    public const int MaxSteps = 9, MaxRamps = 5;
    public const float RampRise = 0.3f;
    /// <summary>How much further than the storybook the proportions of wonky buildings go.</summary>
    private const float WonkyBook = 1.4f;

    private readonly VillageRecipe _recipe;
    private readonly BuildingStyle _style;
    private readonly List<Model> _models = [];
    private readonly Dictionary<string, int> _byName = [];
    private readonly Dictionary<(BridgeKind, float, float, float), int> _bridges = [];
    /// <summary>Houses drawn by hand that can be built. They take turns.</summary>
    private readonly List<HouseShapes.Design> _designs;

    public IReadOnlyList<Model> Models => _models;
    public IReadOnlyList<int> Houses { get; }
    /// <summary>What a town's streets are lined with; elsewhere empty.</summary>
    public IReadOnlyList<int> Townhouses { get; } = [];
    public IReadOnlyList<int> Barns { get; }
    public int Chapel { get; }
    public int Mill { get; }
    public int Watermill { get; }
    /// <summary>Only what the recipe asks for.</summary>
    public IReadOnlyDictionary<Trades, int> Trades { get; }
    public IReadOnlyList<int> Trees { get; }
    /// <summary>Only on a coast.</summary>
    public IReadOnlyList<int> Huts { get; private set; } = [];

    /// <summary>Only beside a quay.</summary>
    public IReadOnlyList<int> Warehouses { get; private set; } = [];

    /// <summary>What somebody should know about their drawings.</summary>
    public List<string> Notes { get; } = [];

    public int this[string name] => _byName[name];

    public Catalog(VillageRecipe recipe, BuildingStyle style)
    {
        if (recipe.Detail >= HouseDetail.Storybook) style = style.AsStorybook(recipe.Detail == HouseDetail.Wonky ? WonkyBook : 1);
        var detail = recipe.Detail == HouseDetail.Flat ? null : new Detailing(recipe.Detail >= HouseDetail.Storybook, style.Roofs, recipe.Look == Look.Rich);
        (_recipe, _style) = (recipe, style);
        var straw = Array.IndexOf(style.Roofs, RoofKind.Thatch) is >= 0 and var thatch ? Atlas.Roof(thatch) : Atlas.Straw;
        var leaf = Image.Color(style.Colors["leaf"]);

        int houses = (int)recipe.HomeModels;
        if (recipe.Settlement == Settlement.Town)
        {
            Townhouses = [.. Enumerable.Range(0, houses).Select(i => Building(BuildingPlan.Townhouse(style, recipe, "Townhouse" + (char)('A' + i), Key("Townhouse" + (char)('A' + i), 60 + i))))];
            houses = Math.Min(houses, 2); // for the few farms
        }
        // Drawn houses take turns, and each is built at least once.
        var designs = recipe.HomeShape == HomeShape.Drawn ? recipe.Designs.All.Select(d => HouseShapes.Read(d.Blocks)).Where(d => d.Problem is null).ToList() : [];
        _designs = designs;
        houses = Math.Max(houses, designs.Count);
        foreach (var (d, i) in recipe.HomeShape == HomeShape.Drawn ? recipe.Designs.All.Select((d, i) => (HouseShapes.Read(d.Blocks), i)) : [])
        {
            if (d.Problem is not null) Notes.Add($"House {i + 1} cannot be built: {d.Problem}.");
            else if (d.Lost) Notes.Add($"Some of house {i + 1} is left out: every part has to lean against the largest one, be at least {HouseShapes.LeastWing:0.0} metres wide and keep a metre from the others.");
        }
        if (recipe.HomeShape == HomeShape.Drawn && recipe.Designs.All.Count == 0) Notes.Add("No house has been drawn yet, so all are plain.");
        Houses = [.. Enumerable.Range(0, houses).Select(i => Building(BuildingPlan.House(style, recipe, "House" + (char)('A' + i), Key("House" + (char)('A' + i), i), designs.Count > 0 ? designs[i % designs.Count] : null)))];
        Barns = [.. Enumerable.Range(0, houses > 2 ? 2 : 1).Select(i => Building(BuildingPlan.Barn(style, recipe, "Barn" + (char)('A' + i), Key("Barn" + (char)('A' + i), 20 + i))))];
        Chapel = Building(BuildingPlan.Chapel(style, recipe, Key("Chapel", 40)));
        Mill = Building(BuildingPlan.Mill(style, recipe, Key("Windmill", 41)));
        Register(new Model("WindmillSails", ModelKind.Part, [new(Sails(0), 50), new(Sails(1), 130), new(Sails(2), float.PositiveInfinity)]));

        for (int i = 1; i <= MaxSteps; i++) { int n = i; Two("Steps" + n, ModelKind.Part, 60, 200, (b, _) => PropMesher.Steps(b, n)); }
        for (int i = 1; i <= MaxRamps; i++) { int n = i; Two("Ramp" + n, ModelKind.Part, 60, 260, (b, _) => PropMesher.Ramp(b, n * RampRise)); }

        foreach (var kind in new[] { style.YardFence, style.ChapelFence, FenceKind.Rail }.Distinct())
            NeedFence(kind);

        Three("Well", ModelKind.Prop, 30, 80, (b, lod) => PropMesher.Well(b, style, lod));
        Three("Haystack", ModelKind.Prop, 35, 90, (b, lod) => PropMesher.Haystack(b, straw, lod));
        Three("Shrine", ModelKind.Prop, 30, 80, (b, lod) => PropMesher.Shrine(b, style, lod));
        Two("Cart", ModelKind.Prop, 30, 160, (b, lod) => PropMesher.Cart(b, straw, lod));
        Two("Woodpile", ModelKind.Prop, 25, 140, PropMesher.Woodpile);
        Two("Barrel", ModelKind.Prop, 20, 100, PropMesher.Barrel);
        Two("Trough", ModelKind.Prop, 25, 110, (b, _) => PropMesher.Trough(b));
        Two("Bench", ModelKind.Prop, 25, 100, (b, _) => PropMesher.Bench(b));
        Two("Grave", ModelKind.Prop, 25, 120, (b, lod) => PropMesher.Grave(b, style, lod));
        Two("Crops", ModelKind.Prop, 25, 130, (b, lod) => PropMesher.Crops(b, leaf, lod));
        Trees = [.. style.Trees.Distinct().Select(kind => Three("Tree" + kind, ModelKind.Nature, 40, 110, (b, lod) => PropMesher.Tree(b, kind, leaf, lod)))];
        if (!_byName.ContainsKey("TreeFruit")) Three("TreeFruit", ModelKind.Nature, 40, 110, (b, lod) => PropMesher.Tree(b, TreeKind.Fruit, leaf, lod));
        Two("Bush", ModelKind.Nature, 30, 180, (b, lod) => PropMesher.Bush(b, leaf, lod));

        Watermill = Building(BuildingPlan.Watermill(style, recipe, Key("Watermill", 42)));

        var trades = new Dictionary<Trades, int>();
        if (recipe.Trades.HasFlag(Core.Trades.Smithy))
        {
            trades[Core.Trades.Smithy] = Building(BuildingPlan.Smithy(style, recipe, Key("Smithy", 43)));
            Two("Anvil", ModelKind.Prop, 25, 110, (b, _) => Furniture.Anvil(b));
        }
        if (recipe.Trades.HasFlag(Core.Trades.Tavern))
        {
            trades[Core.Trades.Tavern] = Building(BuildingPlan.Tavern(style, recipe, Key("Tavern", 44)));
            Two("TavernTable", ModelKind.Prop, 25, 110, (b, lod) => Furniture.TableSet(b, lod == 0));
        }
        Trades = trades;
        _building = Building;

        MeshData Sails(int lod) => style.Mill == MillKind.WindPump ? LandmarkMesher.PumpWheel(lod) : BuildingMesher.Sails(lod);
        ulong Key(string building, int number) => Rng.Key(Rng.Key(recipe.SeedFor(building), 100), number);
        int Building(BuildingPlan plan)
        {
            plan = plan.Finish(Key(plan.Name, 300)) with { Worship = style.Worship };
            plan = (recipe.Materials?.Cover(plan, style) ?? plan) with { Detail = detail };
            if (recipe.Detail == HouseDetail.Wonky && plan.Kind != BuildingKind.Keep) plan = plan with { Warp = new Warp(plan, style.Wonky, plan.Name.Aggregate(Key(plan.Name, 200), (key, letter) => Rng.Key(key, letter))) };
            return Register(new Model(plan.Name, ModelKind.Building, [.. new[] { 45f, 120f, float.PositiveInfinity }.Select((d, lod) => new ModelLod(BuildingMesher.Build(plan, style, lod), d))], plan));
        }
    }

    private readonly Func<BuildingPlan, int> _building;

    // ---------------------------------------------------------------- by name, for buildings that somebody placed

    private static readonly string[] Lettered = ["House", "Townhouse", "Barn", "FishingHut", "Warehouse"], Single = ["Chapel", "Windmill", "Watermill", "Smithy", "Tavern"];

    /// <summary>Whether a building of this name can stand in any village. "HouseA" to "HouseH" are different houses, and so are townhouses, barns, huts and warehouses.</summary>
    public static bool CanBuild(string name) => OwnHouses.IsName(name) || Single.Contains(name) || name.Length > 1 && name[^1] is >= 'A' and <= 'H' && Lettered.Contains(name[..^1]);

    /// <summary>The building of this name, whether the village has one yet or not. Adds nothing to the catalog.</summary>
    public BuildingPlan Blueprint(string name)
    {
        if (Find(name) is { } known) return _models[known].Plan ?? throw new ArgumentException($"{name} is not a building.", nameof(name));
        if (!CanBuild(name)) throw new ArgumentException($"There is no building called '{name}'.", nameof(name));
        if (OwnHouses.IsName(name)) return Own(_recipe.OwnHouses.Of(name) ?? throw new ArgumentException($"There is no plan of {name}.", nameof(name)));
        int letter = name[^1] - 'A';
        // The same numbers as for buildings the planner asks for, so a house looks the same however it got here.
        ulong Key(int number) => Rng.Key(Rng.Key(_recipe.SeedFor(name), 100), number);
        return name switch
        {
            "Smithy" => BuildingPlan.Smithy(_style, _recipe, Key(43)),
            "Tavern" => BuildingPlan.Tavern(_style, _recipe, Key(44)),
            _ => name[..^1] switch
            {
                "House" => BuildingPlan.House(_style, _recipe, name, Key(letter), _designs.Count > 0 ? _designs[letter % _designs.Count] : null),
                "Townhouse" => BuildingPlan.Townhouse(_style, _recipe, name, Key(60 + letter)),
                "Barn" => BuildingPlan.Barn(_style, _recipe, name, Key(20 + letter)),
                "FishingHut" => BuildingPlan.FishingHut(_style, _recipe, name, Key(70 + letter)),
                _ => BuildingPlan.Warehouse(_style, _recipe, name, Key(90 + letter)),
            },
        };
    }

    /// <summary>A house that somebody designed. Throws if its plan has a problem, so ask <see cref="OwnLayout.Read"/> first.</summary>
    public BuildingPlan Own(OwnHouse house)
    {
        // Straight from the style: the house it looks like has no say in rooms, wings or a round shape.
        int letter = house.From[^1] - 'A';
        bool town = house.From.StartsWith("Townhouse");
        ulong key = Rng.Key(Rng.Key(_recipe.SeedFor(house.From), 100), town ? 60 + letter : letter);
        var plain = _recipe with { HomeShape = HomeShape.Rectangles };
        return OwnBuilder.Build(OwnLayout.Read(house), town ? BuildingPlan.Townhouse(_style, plain, house.From, key) : BuildingPlan.House(_style, plain, house.From, key), house.Name, key);
    }

    /// <summary>Makes the building of this name if there is none, and what belongs in its yard.</summary>
    public int NeedBuilding(string name)
    {
        int model = Find(name) ?? _building(Blueprint(name));
        if (name == "Smithy" && Find("Anvil") is null) Two("Anvil", ModelKind.Prop, 25, 110, (b, _) => Furniture.Anvil(b));
        if (name == "Tavern" && Find("TavernTable") is null) Two("TavernTable", ModelKind.Prop, 25, 110, (b, lod) => Furniture.TableSet(b, lod == 0));
        return model;
    }

    private int Two(string name, ModelKind kind, float a, float end, Action<MeshBuilder, int> make) =>
        Register(new Model(name, kind, [new(PropMesher.Make(m => make(m, 0)), a), new(PropMesher.Make(m => make(m, 1)), end)]));

    /// <summary>Fishing huts, boats and gear, for a village that turned out to have a coast.</summary>
    public void NeedShore()
    {
        if (Huts.Count > 0) return;
        ulong Seed(string name, int number) => Rng.Key(Rng.Key(_recipe.SeedFor(name), 100), number);
        if (_recipe.Huts > 0) Huts = [.. Enumerable.Range(0, _recipe.Huts > 2 ? 2 : 1).Select(i => _building(BuildingPlan.FishingHut(_style, _recipe, "FishingHut" + (char)('A' + i), Seed("FishingHut" + (char)('A' + i), 70 + i))))];
        // Painted like the doors and shutters of the village, or tarred where nobody paints.
        var paints = _style.Facade?.Paints is { Length: > 0 } own ? own : [_style.Colors["shutter"], _style.Colors["accent"]];
        bool prow = _style.RuneStone;
        var sail = Sail(prow);
        for (int i = 0; i < 2; i++)
        {
            var paint = Linear(paints[(i + (int)(_recipe.Seed % 7)) % paints.Length]) * 1.25f;
            string letter = i == 0 ? "A" : "B";
            Three("Rowboat" + letter, ModelKind.Prop, 28, 80, (b, lod) => BoatMesher.Rowboat(b, paint, prow, lod));
            Three("FishingBoat" + letter, ModelKind.Prop, 38, 110, (b, lod) => BoatMesher.FishingBoat(b, paint, sail, prow, lod));
        }
        Small("NetRack", 22, 100, ShoreMesher.NetRack);
        Small("FishRack", 24, 120, ShoreMesher.FishRack);
        Small("NetPile", 24, 100, ShoreMesher.NetPile);
        Small("LobsterPots", 20, 90, ShoreMesher.LobsterPots);
        Small("FishCrates", 20, 90, ShoreMesher.FishCrates);
        Small("Anchor", 20, 90, ShoreMesher.Anchor);
        Small("PortDog", 18, 80, ShoreMesher.PortDog);

        void Small(string name, float a, float end, Action<MeshBuilder, int> make) => Register(new Model(name, ModelKind.Prop, [new(PropMesher.Make(m => make(m, 0)), a), new(PropMesher.Make(m => make(m, 1)), end)]));
    }

    /// <summary>Warehouses and large ships, for a village with a quay. The rest is made when somebody asks for it.</summary>
    public void NeedPort()
    {
        if (Warehouses.Count > 0 || _recipe.Warehouses <= 0) return;
        Warehouses = [.. Enumerable.Range(0, Math.Min(3, (int)_recipe.Warehouses)).Select(i => "Warehouse" + (char)('A' + i)).Select((name, i) => _building(BuildingPlan.Warehouse(_style, _recipe, name, Rng.Key(Rng.Key(_recipe.SeedFor(name), 100), 90 + i))))];
    }

    /// <summary>Nobody puts thatch above an open fire.</summary>
    private Strip Fireproof => Array.FindIndex([.. _style.Roofs], r => r is not (RoofKind.Thatch or RoofKind.Turf)) is >= 0 and var i ? Atlas.Roof(i) : Atlas.Boards;

    public int QuayPiece(int variant) => Masonry("Quay" + (char)('A' + variant), (b, lod) => PortMesher.Piece(b, variant, lod));
    public int QuayCorner() => Masonry("QuayCorner", PortMesher.Corner);
    public int MolePiece() => Masonry("Mole", PortMesher.MolePiece);
    public int MoleHead() => Masonry("MoleHead", PortMesher.MoleHead);
    /// <summary>Of stone where chapels are, else of timber.</summary>
    public int Lighthouse() => Masonry("Lighthouse", (b, lod) =>
    {
        if (_style.Chapel.Walls is WallKind.Stone or WallKind.Plaster) PortMesher.StoneLighthouse(b, Linear(_style.Colors["accent"]) * 1.2f, Fireproof, lod); else PortMesher.TimberBeacon(b, Fireproof, lod);
    });
    private int Masonry(string name, Action<MeshBuilder, int> make) => Find(name) ?? Three(name, ModelKind.Part, 45, 140, make);

    /// <summary>What ships bring, and what lifts it out of them.</summary>
    public int Cargo(string name) => Find(name) ?? name switch
    {
        "Crane" => Three(name, ModelKind.Part, 45, 130, (b, lod) => PortMesher.Crane(b, Fireproof, lod)),
        "CargoCrates" => Goods(name, PortMesher.Crates), "CargoBarrels" => Goods(name, PortMesher.Barrels), "CargoSacks" => Goods(name, PortMesher.Sacks), "CargoTimber" => Goods(name, PortMesher.Timber),
        _ => throw new ArgumentException($"There is no '{name}' in a harbour.", nameof(name)),
    };
    private int Goods(string name, Action<MeshBuilder, int> make) => Register(new Model(name, ModelKind.Prop, [new(PropMesher.Make(m => make(m, 0)), 24), new(PropMesher.Make(m => make(m, 1)), 120)]));

    /// <summary>A ship for goods, in one of two colours.</summary>
    public int CargoShip(int color)
    {
        string name = "CargoShip" + (char)('A' + color);
        if (Find(name) is { } known) return known;
        var paints = _style.Facade?.Paints is { Length: > 0 } own ? own : [_style.Colors["shutter"], _style.Colors["accent"]];
        bool prow = _style.RuneStone;
        var paint = Linear(paints[(color + 1 + (int)(_recipe.Seed % 5)) % paints.Length]) * 1.25f;
        return Three(name, ModelKind.Prop, 50, 140, (b, lod) => BoatMesher.CargoShip(b, paint, Sail(prow), prow, lod));
    }

    private static Vector3 Linear(string color) { var c = Image.Color(color); return new(MathF.Pow(c.X, 2.2f), MathF.Pow(c.Y, 2.2f), MathF.Pow(c.Z, 2.2f)); }
    private static Vector3 Sail(bool prow) => prow ? new Vector3(0.50f, 0.13f, 0.09f) : new Vector3(0.74f, 0.66f, 0.50f);

    /// <summary>The gate over a street of this width.</summary>
    public int StreetGate(float width) => Find("StreetGate") ?? Three("StreetGate", ModelKind.Part, 45, 140, (b, lod) => Clutter.Gate(b, _style, width, lod));
    /// <summary>One of the things only some styles have in their yards.</summary>
    public int Extra(string name) => Find(name) ?? Three(name, ModelKind.Prop, 30, 90, (b, lod) => Clutter.Build(b, name, _style, lod));

    /// <summary>The house of every quarter full of rows.</summary>
    public int Rowhouse() => Find("Rowhouse") ?? _building(BuildingPlan.Rowhouse(_style, _recipe, "Rowhouse", Rng.Key(Rng.Key(_recipe.SeedFor("Rowhouse"), 100), 80)));

    /// <summary>The buildings in a castle's courtyard.</summary>
    public int Keep() => Find("Keep") ?? _building(BuildingPlan.Keep(_style, _recipe, CastleKey("Keep", 100)));
    public int GuardHouse() => Find("GuardHouse") ?? _building(BuildingPlan.House(_style, _recipe with { HomeShape = HomeShape.Rectangles, BuildingScale = 1 }, "GuardHouse", CastleKey("GuardHouse", 101)));
    public int Stable() => Find("Stable") ?? _building(BuildingPlan.Barn(_style, _recipe with { BuildingScale = 1 }, "Stable", CastleKey("Stable", 102)));
    /// <summary>The buildings of a garrison. Its horses stand in the same kind of stable.</summary>
    public int Barracks(int variant) => Find("Barracks" + (char)('A' + variant)) ?? _building(BuildingPlan.Barracks(_style, _recipe, "Barracks" + (char)('A' + variant), CastleKey("Barracks" + (char)('A' + variant), 103 + variant)));
    public int Storehouse() => Find("Storehouse") ?? _building(BuildingPlan.Warehouse(_style, _recipe, "Storehouse", CastleKey("Storehouse", 106)));
    public int Armoury() => Find("Armoury") ?? _building(BuildingPlan.Armoury(_style, _recipe, CastleKey("Armoury", 105)));
    public void NeedDrill()
    {
        if (Find("TrainingDummy") is not null) return;
        var straw = Array.IndexOf(_style.Roofs, RoofKind.Thatch) is >= 0 and var thatch ? Atlas.Roof(thatch) : Atlas.Straw;
        Three("TrainingDummy", ModelKind.Prop, 25, 90, (b, lod) => DrillMesher.Dummy(b, straw, lod));
        Three("ArcheryTarget", ModelKind.Prop, 25, 90, (b, lod) => DrillMesher.Target(b, straw, lod));
    }
    private ulong CastleKey(string name, int number) => Rng.Key(Rng.Key(_recipe.SeedFor(name), 100), number);

    /// <summary>Two metres of a street paved with logs.</summary>
    public int LogRoad(float width) => Find("LogRoad") ?? Register(new Model("LogRoad", ModelKind.Part, [.. new[] { 26f, 80, float.PositiveInfinity }.Select((d, lod) => new ModelLod(PropMesher.Make(b => CoverMesher.LogRoad(b, width, lod)), d))]));

    /// <summary>Stakes in the water in front of a rampart.</summary>
    public int Breakwater() => Find("Breakwater") ?? Register(new Model("Breakwater", ModelKind.Part, [new(PropMesher.Make(b => CoverMesher.Breakwater(b, 0)), 45), new(PropMesher.Make(b => CoverMesher.Breakwater(b, 1)), 260)]));

    /// <summary>A pier made to measure. Equal ones share a model.</summary>
    public int Pier(float width, float length, float drop, bool head)
    {
        string name = FormattableString.Invariant($"Pier{MathF.Round(width * 10)}_{MathF.Round(length * 10)}_{MathF.Round(drop * 10)}{(head ? "T" : "")}");
        return Find(name) ?? Register(new Model(name, ModelKind.Part, [.. new[] { 40f, 110, float.PositiveInfinity }.Select((d, lod) => new ModelLod(PropMesher.Make(b => ShoreMesher.Pier(b, width, length, drop, head, lod)), d))]));
    }

    private int Three(string name, ModelKind kind, float a, float b, Action<MeshBuilder, int> make) =>
        Register(new Model(name, kind, [.. new[] { a, b, float.PositiveInfinity }.Select((d, lod) => new ModelLod(PropMesher.Make(m => make(m, lod)), d))]));

    /// <summary>Adds the panel, post and gate of a fence, unless they are here already.</summary>
    public void NeedFence(FenceKind kind)
    {
        if (Find("Fence" + kind) is not null) return;
        Three("Fence" + kind, ModelKind.Fence, 28, 75, (b, lod) => PropMesher.FencePanel(b, kind, _style, lod));
        Three("Post" + kind, ModelKind.Fence, 28, 75, (b, lod) => PropMesher.FencePost(b, kind, _style, lod));
        Three("Gate" + kind, ModelKind.Fence, 28, 75, (b, lod) => PropMesher.Gate(b, kind, _style, lod));
    }

    // Some models depend on where they stand. The planner orders them, so they are only here if the village has one.

    /// <summary>A bridge made to measure. Equal ones share a model.</summary>
    public int Bridge(BridgeKind kind, float width, float length, float drop)
    {
        if (_bridges.TryGetValue((kind, width, length, drop), out int known)) return known;
        ModelLod Lod(int lod, float distance) => new(PropMesher.Make(b => BridgeMesher.Build(b, kind, width, length, drop, lod)), distance);
        return _bridges[(kind, width, length, drop)] = Register(new Model("Bridge" + (_bridges.Count + 1), ModelKind.Part, [Lod(0, 45), Lod(1, 120), Lod(2, float.PositiveInfinity)]));
    }

    /// <summary>A market stall under a striped cloth, in one of three colours.</summary>
    public int Stall(int color) => Find("Stall" + (char)('A' + color)) ?? Register(new Model("Stall" + (char)('A' + color), ModelKind.Prop,
        [.. new[] { 30f, 85, float.PositiveInfinity }.Select((d, lod) => new ModelLod(PropMesher.Make(b => PropMesher.Stall(b, color, lod)), d))]));

    /// <param name="shaftBehind">Whether the shaft points to -Z instead of +Z.</param>
    public int Wheel(bool shaftBehind) => Find("WaterWheel") ?? Register(new Model("WaterWheel", ModelKind.Part,
        [new(BuildingMesher.Wheel(0, shaftBehind), 45), new(BuildingMesher.Wheel(1, shaftBehind), 120), new(BuildingMesher.Wheel(2, shaftBehind), float.PositiveInfinity)]));

    // The city wall, and the castle's, which is higher and may be of something else. A wall is seen from far away, so its simplest level never disappears.

    public int WallPanel(int variant, bool castle = false) => Rampart(castle, "WallPanel" + (char)('A' + variant), (b, m, lod) => m.Panel(b, variant, lod));
    public int WallJoint(bool castle = false) => Rampart(castle, "WallJoint", (b, m, lod) => m.Joint(b, lod));
    /// <summary>Behind a bend in a palisade, and between two of its panels at different heights.</summary>
    public int WalkLanding(bool castle = false) => Rampart(castle, "WallLanding", (b, m, lod) => m.Landing(b, lod));
    public int WalkStep() => Rampart(false, "WallStep", (b, _, lod) => RampartMesher.WalkStep(b, lod));
    public int Buttress() => Rampart(true, "Buttress", (b, m, lod) => m.Buttress(b, lod));
    public int Bartizan(bool castle) => Rampart(castle, "Bartizan", (b, m, lod) => m.Bartizan(b, lod));
    public int WallTower(bool castle = false) => Rampart(castle, "WallTower", (b, m, lod) => m.Tower(b, lod));
    public int WallGate(GateKind kind, float passage, bool castle = false) => Rampart(castle, kind == GateKind.Street ? "WallGate" : "WallPostern", (b, m, lod) => { if (kind == GateKind.Street) m.Gate(b, passage, lod); else m.Postern(b, passage, lod); });
    // Ruins. They are made when something falls, so a sound village has none.

    private Vector3 Ivy => PropMesher.LeafTint(Image.Color(_style.Colors["leaf"]), 0.62f, -0.04f);

    /// <summary>What is left of a building.</summary>
    public int Ruin(int building, Decay stage)
    {
        var plan = _models[building].Plan!;
        stage = RuinMesher.StageOf(plan, stage);
        string name = plan.Name + stage;
        if (Find(name) is { } known) return known;
        plan = plan with { Name = name, Decay = stage };
        return Register(new Model(name, ModelKind.Building, [.. new[] { 45f, 120f, float.PositiveInfinity }.Select((d, lod) => new ModelLod(BuildingMesher.Build(plan, _style, lod), d))], plan));
    }

    public int RuinedPanel(int left, int right, bool castle) => Rampart(castle, $"WallRuin{left}{right}", (b, m, lod) => m.RuinedPanel(b, left, right, Ivy, lod));
    public int RuinedJoint(int step, bool castle) => Rampart(castle, $"WallJointRuin{step}", (b, m, lod) => m.RuinedJoint(b, step, lod));
    public int RuinedTower(Decay stage, bool castle) => Rampart(castle, "WallTower" + stage, (b, m, lod) => m.RuinedTower(b, stage, Ivy, lod));
    public int RuinedGate(GateKind kind, float passage, Decay stage, bool castle) => Rampart(castle, (kind == GateKind.Street ? "WallGate" : "WallPostern") + stage, (b, m, lod) => m.RuinedGate(b, kind, passage, stage, Ivy, lod));
    /// <summary>A heap of stones beside a ruin.</summary>
    public int Rubble() => Find("Rubble") ?? Register(new Model("Rubble", ModelKind.Prop, [new(PropMesher.Make(b => RuinMesher.Heap(b, Atlas.Stone, Vector3.Zero, 1, 0.45f, 97, 0)), 28), new(PropMesher.Make(b => RuinMesher.Heap(b, Atlas.Stone, Vector3.Zero, 1, 0.45f, 97, 1)), 130)]));
    /// <summary>A piece of the abbey, for building with it by hand; see <see cref="AbbeyKit.Names"/>. No village has them.</summary>
    public int Piece(string name) => Find("Abbey" + name) ?? Three("Abbey" + name, ModelKind.Part, 40, 120, (b, lod) => AbbeyKit.Build(b, name, Ivy, lod));
    public int Ancient(Ancient kind) => Find("Ancient" + kind) ?? Three("Ancient" + kind, ModelKind.Part, 55, 150, (b, lod) => AncientMesher.Build(b, kind, Ivy, lod, Image.Color(_style.Colors["stone"])));

    /// <param name="water">How far the water is below the banks.</param>
    public int WaterGate(float passage, float water, bool castle = false) => Rampart(castle, $"WaterGate{(int)MathF.Round(passage * 100)}_{(int)MathF.Round(water * 100)}", (b, m, lod) => m.WaterGate(b, passage, water, lod));

    private int Rampart(bool castle, string name, Action<MeshBuilder, RampartMesher, int> make)
    {
        if (castle) name = "Castle" + name;
        if (Find(name) is { } known) return known;
        var mesher = new RampartMesher(castle ? _recipe.CastleKind() : _recipe.CityWall, castle ? Core.Rampart.UsualHeight(_recipe.CastleKind()) * _recipe.CastleHeight : Core.Rampart.UsualHeight(_recipe.CityWall) * _recipe.WallHeight, _style, _recipe.Machicolations);
        return Register(new Model(name, ModelKind.Wall, [.. new[] { 50f, 130, float.PositiveInfinity }.Select((d, lod) => new ModelLod(PropMesher.Make(b => make(b, mesher, lod)), d))]));
    }

    public int? Find(string name) => _byName.TryGetValue(name, out int i) ? i : null;

    private int Register(Model model)
    {
        _byName.Add(model.Name, _models.Count);
        _models.Add(model);
        return _models.Count - 1;
    }
}
