using System.Numerics;

namespace BadVillages.Core;

public enum BuildingKind { House, Barn, Chapel, PostMill, TowerMill, WaterMill, Smithy, Tavern, FishingHut, Warehouse, Keep, Barracks, Armoury, WindPump, Lookout }
public enum Worship { Church, Temple, Mosque }
public enum OpeningKind { Door, ChapelDoor, BarnDoor, Window, ShutteredWindow, ChapelWindow, Loft,
    /// <summary>A narrow slit in a thick wall, to shoot through.</summary>
    Loop }

/// <summary>Sides of a hall: Front is +Z, Back -Z, Right +X, Left -X.</summary>
public enum Face { Front, Back, Right, Left }

/// <param name="Along">Middle of the opening, metres from the middle of the wall, rightwards seen from outside.</param>
/// <param name="Sill">Height above that storey's floor.</param>
public sealed record Opening(Face Face, int Storey, float Along, float Sill, float Width, float Height, OpeningKind Kind);

/// <summary>A rectangular block under one roof, ridge along X, floor at y = 0.</summary>
public sealed record HallPlan
{
    public required float Width { get; init; }
    public required float Depth { get; init; }
    public required float WallHeight { get; init; }
    /// <summary>Rise over run.</summary>
    public required float Pitch { get; init; }
    public required HallStyle Style { get; init; }
    /// <summary>Of the outer walls.</summary>
    public float Thickness { get; init; } = InteriorPlan.WallThickness;
    public float Sag { get; init; }
    public float Hip { get; init; }
    /// <summary>A round hut: as wide as it is deep, one storey, and only one opening in each direction. See <see cref="HutMesher"/>.</summary>
    public bool Round { get; init; }
    public int Storeys { get; init; } = 1;
    /// <summary>How far each upper storey sticks out over the one below, on every side.</summary>
    public float Jetty { get; init; }
    public float? ChimneyX { get; init; }
    public bool Porch { get; init; }
    /// <summary>Depth of a roofed deck along the whole front, 0 for none. It stands on the foundation.</summary>
    public float Veranda { get; init; }
    public bool Balcony { get; init; }
    public bool FalseFront { get; init; }
    /// <summary>Width of a second gable facing the street, 0 for none.</summary>
    public float FrontGable { get; init; }
    public int BaysX { get; init; } = 1;
    public int BaysZ { get; init; } = 1;
    public IReadOnlyList<Opening> Openings { get; init; } = [];
    public Facade Facade { get; init; } = Facade.Plain;
    /// <summary>Lower parts that lean against it. Wings have none of their own.</summary>
    public IReadOnlyList<Wing> Wings { get; init; } = [];

    /// <summary>What a storey's outer walls are made of.</summary>
    public WallKind WallsOf(int storey) => storey == 0 && Facade.StoneGround ? WallKind.Stone : Style.Walls;

    /// <summary>How far its walls lean out at the top: never so far that they show through the roof.</summary>
    public float Lean => Style.Lean <= 0 || Round || Style.Flat ? 0 : MathF.Max(0, MathF.Min(Style.Lean, MathF.Min((Style.RoofThickness - 0.03f) / Pitch, Style.GableOverhang - 0.05f)));

    public float TopHeight => WallHeight * Storeys;
    public float RoofWidth => Width + Jetty * 2 * (Storeys - 1);
    public float RoofDepth => Depth + Jetty * 2 * (Storeys - 1);
    public float RidgeHeight => TopHeight + RoofDepth / 2 * Pitch;
}

/// <summary>
/// What a building is, before any triangles. The mesher reads it once per level of detail; interiors and decay
/// are meant to read or change the same plan.
/// </summary>
public sealed record BuildingPlan
{
    /// <summary>How far foundations reach below the floor. Terrain is graded so that this is always enough.</summary>
    public const float FoundationDepth = 2.2f;
    public const float PlinthMargin = 0.1f;

    public required string Name { get; init; }
    public required BuildingKind Kind { get; init; }
    public required HallPlan Hall { get; init; }
    /// <summary>Half the outer size of the foundation, along X and Z.</summary>
    public required Vector2 Half { get; init; }
    /// <summary>The middle of the main hall. The origin is the middle of the whole foundation, so wings move the hall out of it.</summary>
    public Vector2 Shift { get; init; }
    /// <summary>Where the main door is, on the front of the hall's foundation: X of its middle.</summary>
    public required float DoorX { get; init; }
    /// <summary>How far in front of the middle the foundation below the door ends. Wings at the front reach further.</summary>
    public float DoorZ => DoorLine ?? (Hall.Wings.Count == 0 ? Half.Y : Shift.Y + Hall.Depth / 2 + PlinthMargin + Hall.Veranda);
    /// <summary>In place of that, for own houses, whose door can be anywhere.</summary>
    public float? DoorLine { get; init; }
    /// <summary>What only houses have that somebody designed room by room.</summary>
    public OwnParts? Own { get; init; }
    /// <summary>Quarter turns from the main hall to the building. Only in own houses, where the door can be in any wall.</summary>
    public int HallTurn { get; init; }
    /// <summary>A house drawn with its ridge away from the street stands that way.</summary>
    public bool Turned { get; init; }

    /// <summary>The rectangles its foundation is made of. They meet, but do not overlap.</summary>
    public IEnumerable<Rect> Blocks()
    {
        if (Hall.Wings.Count == 0) { yield return Rect.Around(Vector2.Zero, Half); yield break; }
        if (Own is not null)
        {
            var turn = new Pose(HallTurn, Shift);
            foreach (var (area, _, _) in BlockMesher.Boxes(Hall)) yield return turn.At(area).Grow(PlinthMargin);
            yield break;
        }
        Rect Moved(Rect r) => new(r.MinX + Shift.X, r.MinZ + Shift.Y, r.MaxX + Shift.X, r.MaxZ + Shift.Y);
        yield return Moved(Rect.Around(Vector2.Zero, Foundation(Hall)) is var hall && Hall.Veranda > 0 ? hall with { MaxZ = hall.MaxZ + Hall.Veranda } : hall);
        foreach (var w in Hall.Wings)
        {
            var a = w.Area(Hall).Grow(PlinthMargin);
            yield return Moved(w.Side switch
            {
                Face.Front => a with { MinZ = Hall.Depth / 2 + PlinthMargin }, Face.Back => a with { MaxZ = -Hall.Depth / 2 - PlinthMargin },
                Face.Right => a with { MinX = Hall.Width / 2 + PlinthMargin }, _ => a with { MaxX = -Hall.Width / 2 - PlinthMargin },
            });
        }
    }
    public required float DoorWidth { get; init; }
    /// <summary>Space needed around the foundation, for example for eaves and mill sails.</summary>
    public float Clearance { get; init; } = 0.6f;
    /// <summary>Side of the square tower; chapels only.</summary>
    public float TowerWidth { get; init; }
    public float TowerHeight { get; init; }
    /// <summary>Null for buildings that are modelled with few triangles.</summary>
    public Detailing? Detail { get; init; }
    /// <summary>What bends the finished building, if anything does.</summary>
    public Warp? Warp { get; init; }
    /// <summary>How far gone it is. Anything but None is a ruin: open, empty and with a mesher of its own.</summary>
    public Decay Decay { get; init; }
    /// <summary>Whether it stands wall to wall with others.</summary>
    public bool Row { get; init; }
    /// <summary>What a keep is built of, like the walls of its castle; None for all other buildings.</summary>
    public CityWall Castle { get; init; }
    /// <summary>The trade whose sign hangs beside the door.</summary>
    public Trades Sign { get; init; }
    /// <summary>Doors for carts have a ramp instead of steps.</summary>
    public bool HasRamp => Kind is BuildingKind.Barn or BuildingKind.Smithy or BuildingKind.Warehouse;

    /// <summary>What a chapel has inside: pews and an altar, mats before an offering table, or only mats.</summary>
    public Worship Worship { get; init; }
    /// <summary>Whether sails turn on it. They are the first to go when a mill falls into ruin.</summary>
    public bool HasSails => Decay <= Decay.Worn && Kind is BuildingKind.PostMill or BuildingKind.TowerMill or BuildingKind.WindPump;
    /// <summary>Stands on the hill outside, and nobody can go in.</summary>
    public bool OnMillHill => Kind is BuildingKind.PostMill or BuildingKind.TowerMill or BuildingKind.WindPump or BuildingKind.Lookout;

    /// <summary>Verandas, balconies, false fronts and flat roofs, for the styles that have them. Other buildings stay as they are.</summary>
    internal BuildingPlan Finish(ulong seed)
    {
        var (h, s) = (Hall, Hall.Style);
        if (Kind == BuildingKind.Keep || OnMillHill || Own is not null) return this;
        if (!s.Shutters && h.Openings.Any(o => o.Kind == OpeningKind.ShutteredWindow)) return (this with { Hall = h with { Openings = [.. h.Openings.Select(o => o.Kind == OpeningKind.ShutteredWindow ? o with { Kind = OpeningKind.Window } : o)] } }).Finish(seed);
        if (h.Round) return this;
        bool lived = Kind is BuildingKind.House or BuildingKind.Tavern && !Row, open = h.Wings.All(w => w.Side != Face.Front);
        if (s.Flat) h = h with { FrontGable = 0, Openings = [.. h.Openings.Where(o => o.Storey < h.Storeys)] };
        if (!lived || s is { Veranda: <= 0, Balcony: <= 0, FalseFront: <= 0 }) return ReferenceEquals(h, Hall) ? this : this with { Hall = h };
        // A random stream of its own, always rolled in the same order.
        var rng = new Rng(Rng.Key(seed, 7000));
        bool veranda = rng.Chance(s.VerandaChance) && s.Veranda > 0 && open, balcony = rng.Chance(s.Balcony), front = rng.Chance(s.FalseFront) && open;
        if (front) h = h with { FalseFront = true, FrontGable = 0, Facade = h.Facade with { Dormers = [] }, Openings = [.. h.Openings.Where(o => o.Face != Face.Front || o.Storey < h.Storeys)] };
        if (balcony && h.Storeys > 1 && !veranda && open) h = h with { Balcony = true, Porch = false };
        if (!veranda) return this with { Hall = h };
        // The deck belongs to the foundation, whose middle is the origin.
        float low = -Half.Y, high = MathF.Max(Half.Y, Shift.Y + h.Depth / 2 + PlinthMargin + s.Veranda), middle = (low + high) / 2;
        return this with { Hall = h with { Veranda = s.Veranda, Porch = false }, Half = new(Half.X, (high - low) / 2), Shift = Shift with { Y = Shift.Y - middle }, Clearance = MathF.Max(Clearance, 0.45f) };
    }

    /// <param name="design">What somebody drew, if they did.</param>
    public static BuildingPlan House(BuildingStyle style, VillageRecipe recipe, string name, ulong seed, HouseShapes.Design? design = null)
    {
        var rng = new Rng(seed);
        if (design is null && recipe.HomeShape is (HomeShape.Mixed or HomeShape.Rectangles) && style.House.Round > 0 && rng.Chance(style.House.Round)) return Hut(style, recipe, name, seed, rng);
        var hall = RollHall(style.House, recipe, rng, recipe.BuildingScale) with
        {
            Storeys = rng.Chance(style.House.UpperFloor) && !style.House.OpenFire ? 2 : 1, Porch = rng.Chance(style.House.Porch),
        };
        // A stair needs the back wall, and a drawing may have wings there.
        if (design is not null && HouseShapes.StairRoom(design.Width, design.Wings.Where(w => w.Side == Face.Back).Select(w => (w.Along, w.Wide))) < HouseShapes.LeastStair) hall = hall with { Storeys = 1 };
        if (hall.Storeys == 2) hall = hall with { Jetty = Jetty(style.House.Walls), Width = hall.Width * 0.88f };
        if (design is not null) hall = hall with { Width = design.Width, Depth = design.Depth };
        int nx = Math.Max(4, (int)MathF.Round(hall.Width / 1.8f)), nz = Math.Max(2, (int)MathF.Round(hall.Depth / 1.9f));
        int door = 1 + rng.Index(nx - 2);
        float doorAt = Bay(door, nx, hall.Width);
        if (design is not null)
        {
            // In the longest free stretch of the front.
            (doorAt, float room) = HouseShapes.DoorPlace(design);
            if (room < 3.7f) hall = hall with { Porch = false };
        }
        var openings = new List<Opening> { new(Face.Front, 0, doorAt, 0, 1.0f, 1.95f, OpeningKind.Door) };
        for (int storey = 0; storey < hall.Storeys; storey++)
        {
            float width = hall.Width + storey * hall.Jetty * 2, depth = hall.Depth + storey * hall.Jetty * 2;
            foreach (var face in Enum.GetValues<Face>())
            {
                bool wide = face is Face.Front or Face.Back;
                int n = wide ? nx : nz;
                float chance = face == Face.Front ? 0.8f : face == Face.Back ? 0.45f : 0.6f;
                for (int i = 0; i < n; i++)
                    if (rng.Chance(chance * Light(style.House)) && !(face == Face.Front && storey == 0 && (design is null ? i == door : MathF.Abs(Bay(i, n, width) - doorAt) < 1.55f)))
                        openings.Add(new Opening(face, storey, Bay(i, n, wide ? width : depth), 0.95f, 0.85f, 0.95f, Pane(style.House)));
            }
        }
        foreach (var face in (Face[])[Face.Right, Face.Left])
            if (hall.Hip < 0.05f && rng.Chance(0.7f)) openings.Add(new Opening(face, hall.Storeys, 0, 0.55f, 0.7f, 0.8f, OpeningKind.Loft));
        hall = hall with { BaysX = nx, BaysZ = nz, Openings = openings, ChimneyX = Chimney(hall, rng.Range(-0.25f, 0.25f) * hall.Width) };
        hall = Facade.Dress(hall, style.Facade, recipe.Facades, seed, recipe.Look == Look.Rich);
        hall = design is null ? HouseShapes.Roll(hall, recipe.HomeShape, seed) : HouseShapes.Add(hall, design.Wings, new Rng(Rng.Key(seed, 6000)));
        var whole = hall.Wings.Aggregate(Rect.Around(Vector2.Zero, new Vector2(hall.Width, hall.Depth) / 2), (r, w) => w.Area(hall) is var a ? new Rect(MathF.Min(r.MinX, a.MinX), MathF.Min(r.MinZ, a.MinZ), MathF.Max(r.MaxX, a.MaxX), MathF.Max(r.MaxZ, a.MaxZ)) : r);
        return new BuildingPlan
        {
            Name = name, Kind = BuildingKind.House, Hall = hall, Half = new Vector2(whole.Width, whole.Depth) / 2 + new Vector2(PlinthMargin), Shift = -whole.Center, DoorX = openings[0].Along - whole.Center.X, DoorWidth = 1,
            Turned = design?.Turned ?? false,
            Clearance = MathF.Max(MathF.Max(style.House.Overhang, style.House.GableOverhang) + hall.Jetty, style.House.Props ? LonghouseMesher.PropReach : 0),
        };
    }

    /// <summary>One round room with a fire in the middle. The smoke finds its own way out through the thatch.</summary>
    private static BuildingPlan Hut(BuildingStyle style, VillageRecipe recipe, string name, ulong seed, Rng rng)
    {
        // As deep as the style's houses, and never too small for a bed beside the fire.
        float across = MathF.Max(6.1f, rng.Range(style.House.Depth) * 1.2f * recipe.BuildingScale);
        var hall = RollHall(style.House, recipe, rng, 1) with { Round = true, Width = across, Depth = across, Sag = 0, Hip = 0 };
        var openings = new List<Opening> { new(Face.Front, 0, 0, 0, 1.0f, 1.95f, OpeningKind.Door) };
        foreach (var (face, chance) in ((Face, float)[])[(Face.Right, 0.7f), (Face.Left, 0.7f), (Face.Back, 0.3f)])
            if (rng.Chance(chance)) openings.Add(new Opening(face, 0, 0, 1.1f, 0.75f, 0.75f, OpeningKind.Window));
        hall = Facade.Dress(hall with { Openings = openings }, style.Facade, recipe.Facades, seed, recipe.Look == Look.Rich);
        return new BuildingPlan { Name = name, Kind = BuildingKind.House, Hall = hall, Half = Foundation(hall), DoorX = 0, DoorWidth = 1, Clearance = style.House.Overhang };
    }

    /// <summary>A house in a row: tall and narrow, windows only to the street and the yard, and often a gable to the street.</summary>
    public static BuildingPlan Townhouse(BuildingStyle style, VillageRecipe recipe, string name, ulong seed)
    {
        var rng = new Rng(seed);
        var look = style.House with { Length = [5.8f, 8.6f], Depth = [6.4f, 7.4f], Overhang = 0.28f, GableOverhang = 0.06f, Hip = [0, 0], Sag = [0, 0.08f], Props = false, Prow = 0 };
        var hall = RollHall(look, recipe, rng, recipe.BuildingScale) with { Storeys = rng.Chance(0.86f) && !look.OpenFire ? 2 : 1 };
        if (hall.Storeys == 2 && style.House.Walls == WallKind.Timber) hall = hall with { Jetty = 0.12f };
        int nx = Math.Max(3, (int)MathF.Round(hall.Width / 1.75f)), nz = 3, door = rng.Index(nx);
        var openings = new List<Opening> { new(Face.Front, 0, Bay(door, nx, hall.Width), 0, 1.0f, 1.95f, OpeningKind.Door) };
        for (int storey = 0; storey < hall.Storeys; storey++)
            foreach (var face in (Face[])[Face.Front, Face.Back])
                for (int i = 0; i < nx; i++)
                    if (rng.Chance(face == Face.Back ? 0.5f : storey == 0 ? 0.8f : 0.95f) && !(face == Face.Front && storey == 0 && i == door))
                        openings.Add(new Opening(face, storey, Bay(i, nx, hall.Width + storey * hall.Jetty * 2), 0.95f, 0.85f, 0.95f, look.Shutters ? OpeningKind.ShutteredWindow : OpeningKind.Window));
        // As wide as the house if the main ridge is high enough to take it.
        bool gable = rng.Chance(0.35f + 0.4f * style.House.GableToStreet);
        float wide = hall.RoofWidth <= hall.RoofDepth - 0.2f ? hall.RoofWidth : MathF.Min(hall.RoofDepth * 0.62f, hall.RoofWidth * 0.6f);
        if (gable)
        {
            hall = hall with { FrontGable = wide };
            float high = wide / 2 * hall.Pitch;
            if (high > 2) openings.Add(new Opening(Face.Front, hall.Storeys, 0, MathF.Min(0.7f, high * 0.18f), 0.75f, 0.95f, OpeningKind.Loft));
        }
        hall = hall with { BaysX = nx, BaysZ = nz, Openings = openings, ChimneyX = Chimney(hall, rng.Range(-0.25f, 0.25f) * hall.Width) };
        hall = Facade.Dress(hall, style.Facade, recipe.Facades, seed, recipe.Look == Look.Rich);
        return new BuildingPlan { Name = name, Row = true, Kind = BuildingKind.House, Hall = hall, Half = Foundation(hall), DoorX = openings[0].Along, DoorWidth = 1, Clearance = 0.3f };
    }

    /// <summary>Half the ground a house in a quarter of rows takes. All of them are equal, so rows can be laid out before anything is built.</summary>
    public static Vector2 RowhouseHalf(VillageRecipe recipe) => new Vector2(RowWidth, RowDepth) * recipe.BuildingScale / 2 + new Vector2(PlinthMargin);
    private const float RowWidth = 7.4f, RowDepth = 6.8f;

    /// <summary>One of many equal houses in a row. Its roof ends flush with its walls, so that a row on even ground has one long roof.</summary>
    public static BuildingPlan Rowhouse(BuildingStyle style, VillageRecipe recipe, string name, ulong seed)
    {
        var rng = new Rng(seed);
        var look = style.House with { Length = [RowWidth, RowWidth], Depth = [RowDepth, RowDepth], Overhang = MathF.Min(style.House.Overhang, 0.45f), GableOverhang = PlinthMargin, Hip = [0, 0], Sag = [0, 0], Props = false, Prow = 0 };
        var hall = RollHall(look, recipe, rng, recipe.BuildingScale);
        int side = rng.Chance(0.5f) ? 1 : -1;
        float door = side * hall.Width / 4;
        var openings = new List<Opening> { new(Face.Front, 0, door, 0, 1.0f, 1.95f, OpeningKind.Door), new(Face.Front, 0, -side * hall.Width * 0.22f, 1.05f, 0.75f, 0.8f, OpeningKind.ShutteredWindow) };
        if (rng.Chance(0.6f)) openings.Add(new(Face.Back, 0, side * hall.Width * 0.18f, 1.1f, 0.7f, 0.7f, OpeningKind.ShutteredWindow));
        hall = hall with { BaysX = 3, BaysZ = 2, Openings = openings, ChimneyX = Chimney(hall, -side * hall.Width * 0.12f) };
        // Nothing breaks the line of the roof.
        hall = Facade.Dress(hall, style.Facade is { } facade ? facade with { Dormers = 0 } : null, recipe.Facades, seed, recipe.Look == Look.Rich);
        return new BuildingPlan { Name = name, Row = true, Kind = BuildingKind.House, Hall = hall, Half = Foundation(hall), DoorX = door, DoorWidth = 1, Clearance = 0.3f };
    }

    public static BuildingPlan Barn(BuildingStyle style, VillageRecipe recipe, string name, ulong seed)
    {
        var rng = new Rng(seed);
        var hall = RollHall(style.Barn, recipe, rng, recipe.BuildingScale);
        int nx = Math.Max(3, (int)MathF.Round(hall.Width / 3f)) | 1;
        var openings = new List<Opening> { new(Face.Front, 0, 0, 0, 2.7f, 2.65f, OpeningKind.BarnDoor) };
        if (hall.Hip < 0.05f) openings.Add(new Opening(Face.Right, 1, 0, 0.5f, 1, 1.1f, OpeningKind.Loft));
        hall = hall with { BaysX = nx, BaysZ = 2, Openings = openings };
        return new BuildingPlan { Name = name, Kind = BuildingKind.Barn, Hall = hall, Half = Foundation(hall), DoorX = 0, DoorWidth = 2.7f, Clearance = style.Barn.Overhang };
    }

    /// <summary>Chapels stand with the tower to the street, so their hall is turned: its length runs along Z.</summary>
    public static BuildingPlan Chapel(BuildingStyle style, VillageRecipe recipe, ulong seed)
    {
        var rng = new Rng(seed);
        var hall = RollHall(style.Chapel, recipe, rng, 1);
        float tower = 3.1f;
        var openings = new List<Opening>();
        foreach (var face in (Face[])[Face.Front, Face.Back])
            for (int i = 0; i < 3; i++) openings.Add(new Opening(face, 0, Bay(i, 3, hall.Width), 1.15f, 0.9f, 1.8f, OpeningKind.ChapelWindow));
        hall = hall with { BaysX = 3, BaysZ = 2, Openings = openings };
        return new BuildingPlan
        {
            Name = "Chapel", Kind = BuildingKind.Chapel, Hall = hall, TowerWidth = tower, TowerHeight = hall.RidgeHeight + 1.3f,
            Half = new Vector2(hall.Depth, hall.Width + tower) / 2 + new Vector2(PlinthMargin), DoorX = 0, DoorWidth = 1.3f, Clearance = 0.8f,
        };
    }

    public static BuildingPlan Mill(BuildingStyle style, VillageRecipe recipe, ulong seed)
    {
        bool post = style.Mill == MillKind.Post;
        var rng = new Rng(seed);
        // The post mill's hall is the turning body above the trestle; the tower mill only uses its roof material.
        var hall = RollHall(style.Barn, recipe, rng, 1) with { Width = 3.8f, Depth = 4.4f, WallHeight = 4.4f, Pitch = 1.15f, Hip = 0, Sag = 0, BaysX = 1, BaysZ = 1 };
        // Its gable is right behind the sails.
        hall = hall with { Style = hall.Style with { Prow = 0, GableOverhang = MathF.Min(hall.Style.GableOverhang, 0.5f) } };
        if (style.Mill is MillKind.WindPump or MillKind.Lookout)
            return new BuildingPlan
            {
                Name = style.Mill == MillKind.Lookout ? "Lookout" : "Windmill", Kind = style.Mill == MillKind.Lookout ? BuildingKind.Lookout : BuildingKind.WindPump, Hall = hall with { Style = hall.Style with { Roof = style.SmallRoof } },
                Half = new Vector2(1.9f), DoorX = 0, DoorWidth = 1.1f, Clearance = 1.6f,
            };
        return new BuildingPlan
        {
            Name = "Windmill", Kind = post ? BuildingKind.PostMill : BuildingKind.TowerMill, Hall = hall,
            Half = post ? new Vector2(2.6f, 2.6f) : new Vector2(3.1f, 3.1f), DoorX = 0, DoorWidth = 1.1f, Clearance = 3f,
        };
    }

    /// <summary>The wheel turns behind it, so there is no door or window low on that side.</summary>
    public static BuildingPlan Watermill(BuildingStyle style, VillageRecipe recipe, ulong seed)
    {
        var rng = new Rng(seed);
        var walls = style.Chapel.Walls == WallKind.Stone ? WallKind.Stone : style.House.Walls;
        var look = style.Barn with { Walls = walls, Gable = WallKind.Boards, Length = [7.4f, 8.2f], Depth = [5.6f, 6.2f], WallHeight = [3.2f, 3.5f], Hip = [0, 0] };
        var hall = RollHall(look, recipe, rng, 1);
        float door = Bay(1, 4, hall.Width);
        hall = hall with
        {
            BaysX = 4, BaysZ = 2,
            Openings =
            [
                new(Face.Front, 0, door, 0, 1.3f, 2.1f, OpeningKind.Door), new(Face.Front, 0, Bay(3, 4, hall.Width), 1.1f, 0.85f, 0.95f, OpeningKind.ShutteredWindow),
                new(Face.Right, 0, Bay(0, 2, hall.Depth), 1.1f, 0.85f, 0.95f, OpeningKind.ShutteredWindow), new(Face.Left, 0, Bay(1, 2, hall.Depth), 1.1f, 0.85f, 0.95f, OpeningKind.ShutteredWindow),
                new(Face.Right, 1, 0, 0.5f, 1, 1.1f, OpeningKind.Loft), new(Face.Left, 1, 0, 0.5f, 0.8f, 0.9f, OpeningKind.Loft),
            ],
        };
        return new BuildingPlan { Name = "Watermill", Kind = BuildingKind.WaterMill, Hall = hall, Half = Foundation(hall), DoorX = door, DoorWidth = 1.3f, Clearance = look.Overhang };
    }

    /// <summary>One small room for nets, barrels and oars, built like the style's barns.</summary>
    public static BuildingPlan FishingHut(BuildingStyle style, VillageRecipe recipe, string name, ulong seed)
    {
        var rng = new Rng(seed);
        var look = style.Barn with { Length = [4.8f, 5.8f], Depth = [3.7f, 4.2f], WallHeight = [2.2f, 2.35f], Hip = [0, 0], Overhang = MathF.Min(style.Barn.Overhang, 0.4f), GableOverhang = MathF.Min(style.Barn.GableOverhang, 0.35f), Props = false, OpenFire = false };
        var hall = RollHall(look, recipe, rng, 1);
        int side = rng.Chance(0.5f) ? 1 : -1;
        float door = side * hall.Width / 5;
        hall = hall with
        {
            BaysX = 2, BaysZ = 1,
            Openings =
            [
                new(Face.Front, 0, door, 0, 1.2f, 2.0f, OpeningKind.Door), new(Face.Front, 0, -side * hall.Width / 4, 1.05f, 0.8f, 0.8f, OpeningKind.ShutteredWindow),
                new(side > 0 ? Face.Left : Face.Right, 0, 0, 1.05f, 0.8f, 0.8f, OpeningKind.ShutteredWindow),
            ],
        };
        return new BuildingPlan { Name = name, Kind = BuildingKind.FishingHut, Hall = hall, Half = Foundation(hall), DoorX = door, DoorWidth = 1.2f, Clearance = look.Overhang };
    }

    /// <summary>Tall, with its gable to the quay, and loading doors one above the other under a hoist. Where nobody builds upper floors it is a low, wide shed.</summary>
    public static BuildingPlan Warehouse(BuildingStyle style, VillageRecipe recipe, string name, ulong seed)
    {
        var rng = new Rng(seed);
        var walls = style.House.Walls;
        bool tall = !style.House.OpenFire && style.House.Round <= 0 && walls is not (WallKind.Turf or WallKind.Clay);
        var look = style.House with
        {
            Length = tall ? [7.6f, 8.8f] : [7.8f, 9], Depth = tall ? [8.6f, 9.2f] : [6.2f, 6.8f], WallHeight = tall ? [2.9f, 3.05f] : [2.9f, 3], Overhang = MathF.Min(style.House.Overhang, 0.35f), GableOverhang = MathF.Min(style.House.GableOverhang, 0.2f),
            Hip = [0, 0], Sag = [0, 0.08f], Props = false, Prow = 0, Round = 0, OpenFire = false,
        };
        var hall = RollHall(look, recipe, rng, 1) with { Storeys = tall ? 2 : 1 };
        const float sill = 0.12f;
        var openings = new List<Opening> { new(Face.Front, 0, 0, 0, 2.2f, 2.4f, OpeningKind.BarnDoor) };
        if (tall)
        {
            hall = hall with { FrontGable = MathF.Min(hall.RoofWidth, hall.RoofDepth - 0.2f) };
            openings.Add(new(Face.Front, 1, 0, sill, 1.5f, 1.95f, OpeningKind.BarnDoor));
            float high = hall.FrontGable / 2 * hall.Pitch;
            if (high > 2.2f) openings.Add(new(Face.Front, 2, 0, 0.12f, 0.95f, MathF.Min(1.25f, high * 0.42f), OpeningKind.Loft));
            // Small windows, because nobody lives here.
            foreach (int s in (int[])[1, -1]) for (int storey = 0; storey < 2; storey++) if (storey == 1 || rng.Chance(0.6f)) openings.Add(new(Face.Front, storey, s * hall.Width * 0.36f, 1.15f, 0.7f, 0.75f, OpeningKind.ShutteredWindow));
        }
        else foreach (int s in (int[])[1, -1]) openings.Add(new(Face.Front, 0, s * hall.Width * 0.34f, 1.2f, 0.7f, 0.7f, OpeningKind.ShutteredWindow));
        if (rng.Chance(0.7f)) openings.Add(new(Face.Back, 0, hall.Width * 0.3f, 1.15f, 0.7f, 0.75f, OpeningKind.ShutteredWindow));
        hall = hall with { BaysX = 4, BaysZ = 3, Openings = openings };
        hall = Facade.Dress(hall, style.Facade is { } facade ? facade with { Dormers = 0, StoneGround = MathF.Max(facade.StoneGround, 0.6f) } : null, recipe.Facades, seed, recipe.Look == Look.Rich);
        return new BuildingPlan { Name = name, Kind = BuildingKind.Warehouse, Hall = hall, Half = Foundation(hall), DoorX = 0, DoorWidth = 2.2f, Clearance = MathF.Max(look.Overhang, look.GableOverhang) + 0.1f };
    }

    /// <summary>Long and low, with a window for every other bed and a fire at one end. Built like the homes here, but never round and never pretty.</summary>
    public static BuildingPlan Barracks(BuildingStyle style, VillageRecipe recipe, string name, ulong seed)
    {
        var rng = new Rng(seed);
        var look = style.House with { Length = [12.4f, 13.4f], Depth = [5.9f, 6.3f], WallHeight = [2.5f, 2.6f], Overhang = MathF.Min(style.House.Overhang, 0.45f), GableOverhang = MathF.Min(style.House.GableOverhang, 0.35f), Hip = [0, 0], Sag = [0, 0.05f], Props = false, Prow = 0, Round = 0, OpenFire = false };
        var hall = RollHall(look, recipe, rng, 1);
        const int bays = 5;
        int side = rng.Chance(0.5f) ? 1 : -1;
        var openings = new List<Opening> { new(Face.Front, 0, 0, 0, 1.2f, 2, OpeningKind.Door) };
        for (int i = 0; i < bays; i++)
        {
            float at = Bay(i, bays, hall.Width);
            if (i != bays / 2) openings.Add(new(Face.Front, 0, at, 1.15f, 0.75f, 0.8f, OpeningKind.ShutteredWindow));
            if (i % 2 == 0) openings.Add(new(Face.Back, 0, at, 1.25f, 0.7f, 0.65f, OpeningKind.ShutteredWindow));
        }
        hall = hall with { BaysX = bays, BaysZ = 2, Openings = openings, ChimneyX = Chimney(hall, side * (hall.Width / 2 - 0.75f)) };
        hall = Facade.Dress(hall, style.Facade is { } facade ? facade with { Dormers = 0, FlowerBoxes = 0 } : null, recipe.Facades, seed, recipe.Look == Look.Rich);
        return new BuildingPlan { Name = name, Kind = BuildingKind.Barracks, Hall = hall, Half = Foundation(hall), DoorX = 0, DoorWidth = 1.2f, Clearance = MathF.Max(look.Overhang, look.GableOverhang) + 0.1f };
    }

    /// <summary>For weapons: stone where people build of stone, windows too small and too high to climb through, and no thatch that could be set on fire.</summary>
    public static BuildingPlan Armoury(BuildingStyle style, VillageRecipe recipe, ulong seed)
    {
        var rng = new Rng(seed);
        var look = style.Barn with
        {
            Walls = style.Chapel.Walls == WallKind.Stone ? WallKind.Stone : style.House.Walls, Gable = style.Chapel.Walls == WallKind.Stone ? WallKind.Stone : style.Barn.Gable,
            Roof = Math.Max(0, Array.FindIndex(style.Roofs, r => r != RoofKind.Thatch)), RoofThickness = 0.16f, Length = [7.4f, 8], Depth = [5.4f, 5.8f], WallHeight = [3, 3.1f], Hip = [0, 0], Sag = [0, 0], Overhang = MathF.Min(style.Barn.Overhang, 0.4f),
        };
        var hall = RollHall(look, recipe, rng, 1);
        const float sill = 1.9f, width = 0.5f, height = 0.6f;
        hall = hall with
        {
            BaysX = 3, BaysZ = 2,
            Openings =
            [
                new(Face.Front, 0, 0, 0, 1.3f, 2.1f, OpeningKind.Door), new(Face.Front, 0, Bay(0, 3, hall.Width), sill, width, height, OpeningKind.Window), new(Face.Front, 0, Bay(2, 3, hall.Width), sill, width, height, OpeningKind.Window),
                new(Face.Right, 0, 0, sill, width, height, OpeningKind.Window), new(Face.Left, 0, 0, sill, width, height, OpeningKind.Window),
            ],
        };
        return new BuildingPlan { Name = "Armoury", Kind = BuildingKind.Armoury, Hall = hall, Half = Foundation(hall), DoorX = 0, DoorWidth = 1.3f, Clearance = look.Overhang };
    }

    /// <summary>A workshop with a wide door, open up to the roof, and a forge under its chimney. No thatch over the sparks.</summary>
    public static BuildingPlan Smithy(BuildingStyle style, VillageRecipe recipe, ulong seed)
    {
        var rng = new Rng(seed);
        var walls = style.Chapel.Walls == WallKind.Stone ? WallKind.Stone : style.House.Walls;
        var look = style.Barn with
        {
            Walls = walls, Gable = WallKind.Boards, Roof = Math.Max(0, Array.FindIndex(style.Roofs, r => r != RoofKind.Thatch)), RoofThickness = 0.16f,
            Length = [7.8f, 8.6f], Depth = [5.8f, 6.3f], WallHeight = [3, 3.15f], Hip = [0, 0],
        };
        var hall = RollHall(look, recipe, rng, 1);
        int side = rng.Chance(0.5f) ? 1 : -1;
        const float sill = 1.1f, width = 0.85f, height = 0.95f;
        hall = hall with
        {
            BaysX = 3, BaysZ = 2, ChimneyX = side * (hall.Width / 2 - 1.55f),
            Openings =
            [
                new(Face.Front, 0, 0, 0, 2.2f, 2.45f, OpeningKind.BarnDoor), new(Face.Front, 0, Bay(side > 0 ? 0 : 2, 3, hall.Width), sill, width, height, OpeningKind.ShutteredWindow),
                new(Face.Back, 0, 0, sill, width, height, OpeningKind.ShutteredWindow), new(side > 0 ? Face.Left : Face.Right, 0, Bay(0, 2, hall.Depth), sill, width, height, OpeningKind.ShutteredWindow),
                new(Face.Right, 1, 0, 0.5f, 0.9f, 1, OpeningKind.Loft), new(Face.Left, 1, 0, 0.5f, 0.9f, 1, OpeningKind.Loft),
            ],
        };
        return new BuildingPlan { Name = "Smithy", Kind = BuildingKind.Smithy, Hall = hall, Half = Foundation(hall), DoorX = 0, DoorWidth = 2.2f, Clearance = look.Overhang, Sign = Trades.Smithy };
    }

    /// <summary>A long house with a taproom. It has guest rooms upstairs where the style builds that high, else at one end.</summary>
    public static BuildingPlan Tavern(BuildingStyle style, VillageRecipe recipe, ulong seed)
    {
        var rng = new Rng(seed);
        bool tall = style.House.UpperFloor > 0;
        var look = style.House with { Length = tall ? [11.2f, 12.4f] : [13, 14.4f], Depth = [6.6f, 7.2f], WallHeight = [2.7f, 2.8f], Hip = [0, 0] };
        var hall = RollHall(look, recipe, rng, 1) with { Storeys = tall ? 2 : 1, Jetty = tall ? Jetty(look.Walls) : 0, Porch = style.House.Porch > 0 };
        int nx = (int)MathF.Round(hall.Width / 1.9f), nz = tall ? 3 : 2, side = rng.Chance(0.5f) ? 1 : -1;
        // The kitchen is two bays wide and lies behind the chimney, so its wall meets no window. The door is on the taproom's side.
        int door = side > 0 ? 1 + rng.Index(nx / 2 - 1) : nx - 2 - rng.Index(nx / 2 - 1);
        var openings = new List<Opening> { new(Face.Front, 0, Bay(door, nx, hall.Width), 0, 1.1f, 2.05f, OpeningKind.Door) };
        for (int storey = 0; storey < hall.Storeys; storey++)
        {
            float width = hall.Width + storey * hall.Jetty * 2, depth = hall.Depth + storey * hall.Jetty * 2;
            foreach (var face in Enum.GetValues<Face>())
            {
                bool wide = face is Face.Front or Face.Back;
                int n = wide ? nx : nz;
                for (int i = 0; i < n; i++)
                    if (rng.Chance((face == Face.Front ? 0.95f : 0.45f) * Light(look)) && !(face == Face.Front && storey == 0 && i == door))
                        openings.Add(new Opening(face, storey, Bay(i, n, wide ? width : depth), 0.95f, 0.85f, 0.95f, Pane(look)));
            }
        }
        foreach (var face in (Face[])[Face.Right, Face.Left]) openings.Add(new Opening(face, hall.Storeys, 0, 0.55f, 0.7f, 0.8f, OpeningKind.Loft));
        hall = hall with { BaysX = nx, BaysZ = nz, Openings = openings, ChimneyX = Chimney(hall, side * (hall.Width / 2 - hall.Width / nx * 2 - 0.7f)) };
        hall = Facade.Dress(hall, style.Facade, recipe.Facades, seed, recipe.Look == Look.Rich);
        return new BuildingPlan
        {
            Name = "Tavern", Kind = BuildingKind.Tavern, Hall = hall, Half = Foundation(hall), DoorX = openings[0].Along, DoorWidth = 1.1f,
            Clearance = MathF.Max(MathF.Max(look.Overhang, look.GableOverhang) + hall.Jetty, look.Props ? LonghouseMesher.PropReach : 0), Sign = Trades.Tavern,
        };
    }

    /// <summary>The tower of a castle: stores below, the great hall above them, the lord's chamber on top, and a deck with a parapet for a roof.</summary>
    public static BuildingPlan Keep(BuildingStyle style, VillageRecipe recipe, ulong seed)
    {
        var rng = new Rng(seed);
        var kind = recipe.CastleKind();
        bool stone = Rampart.OfStone(kind);
        float size = recipe.Settlement switch { Settlement.Hamlet => 9.7f, Settlement.Town => 11.4f, _ => 10.5f } - (stone ? 0 : 1.6f);
        var hall = new HallPlan
        {
            Style = style.House with { Walls = stone ? WallKind.Stone : WallKind.Boards, Gable = WallKind.Boards, Lean = 0, Prow = 0, Props = false, OpenFire = false, Round = 0 },
            Width = size * rng.Range(1, 1.05f), Depth = size * rng.Range(0.93f, 0.99f), WallHeight = stone ? 3.6f : 3.1f, Storeys = stone && recipe.Settlement != Settlement.Hamlet ? 4 : 3, Pitch = 0, Thickness = stone ? 0.9f : 0.3f, BaysX = 4, BaysZ = 3,
        };
        float x = hall.Width * 0.21f, z = hall.Depth * 0.24f;
        var openings = new List<Opening> { new(Face.Front, 0, 0, 0, 1.3f, 2.2f, OpeningKind.Door) };
        void Loop(Face face, int storey, float along) => openings.Add(new(face, storey, along, 1.25f, 0.2f, 1.15f, OpeningKind.Loop));
        void Window(Face face, int storey, float along) => openings.Add(new(face, storey, along, 1.05f, 0.8f, 1.35f, OpeningKind.Window));
        // Whoever stands outside should not get in through a window.
        foreach (int s in (int[])[1, -1]) { Loop(Face.Front, 0, s * x * 1.15f); Loop(Face.Right, 0, s * z); Loop(Face.Left, 0, s * z); }
        for (int storey = 1; storey < hall.Storeys; storey++)
        {
            // Every other stair climbs behind the right half of the front.
            Window(Face.Front, storey, -x * 1.15f);
            if (storey % 2 == 1) Loop(Face.Front, storey, x * 1.15f); else Window(Face.Front, storey, x * 1.15f);
            foreach (int s in (int[])[1, -1]) { Window(Face.Right, storey, s * z); Loop(Face.Left, storey, s * hall.Depth * 0.27f); }
            // Seen from behind, the other stairs climb from right to left.
            Window(Face.Back, storey, -hall.Width * 0.27f);
            Loop(Face.Back, storey, hall.Width * 0.1f);
        }
        return new BuildingPlan
        {
            Name = "Keep", Kind = BuildingKind.Keep, Castle = kind, Hall = hall with { Openings = openings }, Half = new Vector2(hall.Width, hall.Depth) / 2 + new Vector2(KeepMesher.Foot),
            DoorX = 0, DoorWidth = 1.3f, Clearance = 0.3f,
        };
    }

    /// <summary>Halls around an open fire are dark: half as many windows, and never a shutter.</summary>
    private static float Light(HallStyle look) => look.OpenFire ? 0.5f : 1;
    private static OpeningKind Pane(HallStyle look) => look.OpenFire || !look.Shutters ? OpeningKind.Window : OpeningKind.ShutteredWindow;

    /// <summary>An open fire has none.</summary>
    private static float? Chimney(HallPlan hall, float x) => hall.Style.OpenFire ? null : x;

    /// <summary>Beams can carry a wider upper floor. Plaster hides stone, which stands on the wall below.</summary>
    private static float Jetty(WallKind walls) => walls is WallKind.Plaster or WallKind.Stone or WallKind.Clay or WallKind.Turf ? 0 : 0.28f;

    private static HallPlan RollHall(HallStyle style, VillageRecipe recipe, Rng rng, float scale) => new()
    {
        Style = style, Width = rng.Range(style.Length) * scale, Depth = rng.Range(style.Depth) * scale, WallHeight = rng.Range(style.WallHeight),
        Pitch = style.Flat ? 0 : MathF.Tan(Math.Clamp(rng.Range(style.Pitch) * recipe.RoofPitch, 25, 62) * MathF.PI / 180),
        Sag = rng.Range(style.Sag) * recipe.RoofSag, Hip = rng.Range(style.Hip) is > 0.12f and var hip && !style.Flat ? hip : 0,
    };

    private static Vector2 Foundation(HallPlan hall) => new Vector2(hall.Width, hall.Depth) / 2 + new Vector2(PlinthMargin);
    private static float Bay(int i, int count, float length) => ((i + 0.5f) / count - 0.5f) * length;
}
