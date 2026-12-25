using System.Numerics;

namespace BadVillages.Core;

/// <summary>How the timbers of a framed wall are arranged.</summary>
public enum Framing { Braces, Crosses, Studs, Chevrons }

/// <summary>What a style's houses can look like. Colours of walls and roofs multiply the material, so white changes nothing.</summary>
public sealed record FacadeStyle
{
    public string[] Walls { get; init; } = ["#ffffff"];
    public string[] Roofs { get; init; } = ["#ffffff"];
    /// <summary>Paint for shutters and window crowns, besides the style's own.</summary>
    public string[] Paints { get; init; } = [];
    public Framing[] Framings { get; init; } = [Framing.Braces];
    /// <summary>Chances, 0 to 1.</summary>
    public float StoneGround { get; init; }
    public float Dormers { get; init; }
    public float FlowerBoxes { get; init; }
    public float Crowns { get; init; }
    public float Finials { get; init; }
    public float NoShutters { get; init; }
    public float Shields { get; init; }
    /// <summary>Carved heads instead of crossed boards.</summary>
    public bool Dragons { get; init; }
}

/// <summary>How one building differs from its neighbours without being built differently.</summary>
public sealed record Facade
{
    public static readonly Facade Plain = new();

    public Vector3 Walls { get; init; } = Vector3.One;
    public Vector3 Roof { get; init; } = Vector3.One;
    /// <summary>Colour of the shutters, or null for the ones in the style's texture.</summary>
    public Vector3? Paint { get; init; }
    /// <summary>Painted shutters come from the texture with their boards and battens, which only the rich look has.</summary>
    public bool BoardedShutters { get; init; }
    public Framing Framing { get; init; }
    /// <summary>A stone ground floor under a framed upper one.</summary>
    public bool StoneGround { get; init; }
    public bool FlowerBoxes { get; init; }
    /// <summary>Carved boards over the windows.</summary>
    public bool Crowns { get; init; }
    /// <summary>Crossed boards at the ends of the ridge.</summary>
    public bool Finials { get; init; }
    /// <summary>The finials are dragons.</summary>
    public bool Dragons { get; init; }
    /// <summary>Round shields on the front wall.</summary>
    public bool Shields { get; init; }
    /// <summary>Middles of the dormers in the front slope of the roof.</summary>
    public IReadOnlyList<float> Dormers { get; init; } = [];

    /// <summary>Dresses a hall. It has its own random stream, so variety never changes a house's size or windows.</summary>
    /// <param name="variety">0 leaves every house as its style draws it, 1 uses everything the style knows.</param>
    public static HallPlan Dress(HallPlan hall, FacadeStyle? style, float variety, ulong seed, bool rich = false)
    {
        if (style is null || variety <= 0) return hall;
        var rng = new Rng(Rng.Key(seed, 5000));
        // Everything is rolled in a fixed order, so moving the slider adds features instead of shuffling them.
        float Roll() => rng.Value() / variety;
        T? Pick<T>(IReadOnlyList<T> from) { float roll = Roll(); int i = rng.Index(Math.Max(from.Count, 1)); return roll < 1 && from.Count > 0 ? from[i] : default; }
        static Vector3 Tint(string? hex) => hex is null ? Vector3.One : Linear(hex);

        var facade = new Facade
        {
            Walls = Tint(Pick(style.Walls)), Roof = Tint(Pick(style.Roofs)), Paint = Pick(style.Paints) is { } paint ? Linear(paint) : null, Framing = Pick(style.Framings),
            StoneGround = Roll() < style.StoneGround && hall.Storeys > 1 && (hall.Style.Walls == WallKind.Timber || hall.Style is { Walls: WallKind.Boards, Balcony: > 0 }),
            BoardedShutters = rich, FlowerBoxes = Roll() < style.FlowerBoxes, Crowns = Roll() < style.Crowns, Finials = Roll() < style.Finials && hall.Hip <= 0,
        };
        bool bare = Roll() < style.NoShutters, dormers = Roll() < style.Dormers;
        float shift = rng.Signed();
        facade = facade with { Dragons = style.Dragons && facade.Finials, Shields = Roll() < style.Shields };
        if (bare && !facade.FlowerBoxes)
            hall = hall with { Openings = [.. hall.Openings.Select(o => o.Kind == OpeningKind.ShutteredWindow ? o with { Kind = OpeningKind.Window } : o)] };
        if (dormers) facade = facade with { Dormers = PlaceDormers(hall, shift) };
        return hall with { Facade = facade };
    }

    public const float DormerWidth = 1.3f, DormerHeight = 0.95f, DormerPitch = 0.8f, DormerSetback = 0.45f;

    private static List<float> PlaceDormers(HallPlan hall, float shift)
    {
        if (hall.FrontGable > 0 || hall.Round) return [];
        var roof = BuildingMesher.RoofOf(hall);
        // Its little ridge has to end in the slope, well below the main one.
        if ((hall.RoofDepth / 2 - DormerSetback) * hall.Pitch - hall.Sag < DormerHeight + DormerWidth / 2 * DormerPitch + 0.6f) return [];
        float room = roof.HalfLength - hall.Hip * roof.HalfSpan - DormerWidth / 2 - 0.7f;
        float[] wanted = room > 3 ? [-room * 0.62f, room * 0.62f] : room > 0 ? [shift * room] : [];
        return [.. wanted.Where(x => (hall.ChimneyX is not { } c || MathF.Abs(c - x) > 1.3f) && !(hall.Porch && hall.Storeys == 1 && MathF.Abs(hall.Openings[0].Along - x) < 2))];
    }

    /// <summary>Vertex colours are linear.</summary>
    private static Vector3 Linear(string hex) => Image.Color(hex) is var c ? new(MathF.Pow(c.X, 2.2f), MathF.Pow(c.Y, 2.2f), MathF.Pow(c.Z, 2.2f)) : default;
}
