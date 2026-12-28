using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>Turns a <see cref="BuildingPlan"/> into triangles. Level 0 has all details, 2 is only the silhouette with doors and windows.</summary>
public static class BuildingMesher
{
    public readonly record struct Wall(Vector3 Origin, Vector3 Right, Vector3 Out, float Width)
    {
        /// <summary>Metres rightwards from the middle, upwards from the floor and outwards from the wall.</summary>
        public Vector3 At(float x, float y, float out_ = 0) => Origin + Right * x + Vector3.UnitY * y + Out * out_;
    }

    public static MeshData Build(BuildingPlan plan, BuildingStyle style, int lod)
    {
        if (plan.Decay != Decay.None) return RuinMesher.Build(plan, style, lod);
        var b = new MeshBuilder { Detail = lod == 0 ? plan.Detail : null };
        switch (plan.Kind)
        {
            case BuildingKind.Chapel: Chapel(b, plan, style, lod); break;
            case BuildingKind.PostMill: PostMill(b, plan, lod); break;
            case BuildingKind.TowerMill: TowerMill(b, plan, lod); break;
            case BuildingKind.WindPump: LandmarkMesher.WindPump(b, lod); break;
            case BuildingKind.Lookout: LandmarkMesher.Lookout(b, plan, lod); break;
            case BuildingKind.House when plan.Hall.Round: HutMesher.Hut(b, plan.Hall, lod); break;
            case BuildingKind.Keep: new KeepMesher(plan, style).Exterior(b, lod); break;
            case BuildingKind.House when plan.Own is not null:
                using (b.Push(HallAt(plan)))
                {
                    BlockMesher.Plinths(b, plan.Hall, lod);
                    Hall(b, plan.Hall, lod, true);
                }
                break;
            default:
                using (b.Push(HallAt(plan)))
                {
                    Plinth(b, Foot(plan.Hall), lod);
                    WingPlinths(b, plan.Hall, lod);
                    FrontMesher.Deck(b, plan.Hall, lod);
                    Hall(b, plan.Hall, lod);
                }
                FacadeMesher.Sign(b, plan, lod);
                if (plan.Kind == BuildingKind.Warehouse) PortMesher.Hoist(b, plan, lod);
                break;
        }
        return plan.Warp?.Bend(b.Build(), lod) ?? b.Build();
    }

    /// <summary>The mill's sails, turning around their Z axis at the origin.</summary>
    public static MeshData Sails(int lod)
    {
        var b = new MeshBuilder();
        for (int i = 0; i < 4; i++)
            using (b.Push(Matrix4x4.CreateRotationZ(MathF.PI / 2 * i)))
            {
                if (lod < 2) b.Beam(new(0, 0, 0), new(0, SailLength, 0), Vector3.UnitX, 0.16f, 0.14f);
                Vector3 o = new(0.06f, 0.9f, -0.05f), across = new(1.15f, 0, lod < 2 ? -0.18f : 0), up = new(0, SailLength - 0.95f, 0);
                b.Picture(Atlas.Sail, o + across, -across, up);
                b.Picture(Atlas.Sail, o, across, up);
            }
        if (lod < 2) b.Box(Atlas.Iron, new(-0.25f, -0.25f, -0.35f), new(0.25f, 0.25f, 0.3f), Sides.All);
        return b.Build();
    }

    public const float SailLength = 5.4f;
    public const float WheelRadius = 2, WheelWidth = 0.95f;

    /// <summary>A mill's water wheel, turning around its Z axis at the origin. Its shaft reaches into the mill on one side.</summary>
    public static MeshData Wheel(int lod, bool shaftBehind)
    {
        var b = new MeshBuilder();
        int sides = lod == 0 ? 14 : lod == 1 ? 10 : 8, paddles = lod == 0 ? 14 : lod == 1 ? 10 : 6;
        const float inner = WheelRadius - 0.3f, half = WheelWidth / 2;
        foreach (int s in (int[])[1, -1])
            using (b.Push(Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 0, s * (half - 0.05f))))
            {
                b.Lathe([new(WheelRadius, -0.05f), new(WheelRadius, 0.05f)], sides, Atlas.Wood);
                b.Lathe([new(WheelRadius, 0.05f), new(inner, 0.05f)], sides, Atlas.Wood);
                b.Lathe([new(inner, -0.05f), new(WheelRadius, -0.05f)], sides, Atlas.Wood);
            }
        for (int i = 0; i < paddles; i++)
            using (b.Push(Matrix4x4.CreateRotationZ(MathF.Tau * i / paddles)))
                b.Box(Atlas.PlainWood, new(-0.03f, WheelRadius - 0.45f, -half + 0.06f), new(0.03f, WheelRadius + 0.06f, half - 0.06f), Sides.Left | Sides.Right);
        for (int i = 0; i < (lod == 2 ? 2 : 3); i++)
        {
            float a = MathF.PI * i / (lod == 2 ? 2 : 3);
            Vector3 d = new Vector3(MathF.Sin(a), MathF.Cos(a), 0) * (inner + 0.1f);
            foreach (float z in lod == 2 ? (float[])[0] : [half - 0.05f, -half + 0.05f]) b.Beam(new Vector3(0, 0, z) - d, new Vector3(0, 0, z) + d, Vector3.UnitZ, 0.09f, 0.15f, false);
        }
        const float shaft = 2.9f;
        b.Beam(new(0, 0, shaftBehind ? -shaft : -half - 0.25f), new(0, 0, shaftBehind ? half + 0.25f : shaft), Vector3.UnitX, 0.26f, 0.26f, lod < 2);
        return b.Build();
    }

    /// <summary>Middle of the sails relative to the mill's floor. They face away from the door.</summary>
    public static Vector3 SailHub(BuildingPlan mill) => mill.Warp?.At(Hub(mill)) ?? Hub(mill);
    private static Vector3 Hub(BuildingPlan mill) => mill.Kind == BuildingKind.WindPump ? LandmarkMesher.PumpHub : mill.Kind == BuildingKind.PostMill ? new(0, 6.6f, -2.85f) : new(0, 8.6f, -2.75f);

    // ---------------------------------------------------------------- halls

    public static Wall WallOf(Face face, float width, float depth, float floor) => face switch
    {
        Face.Front => new(new(0, floor, depth / 2), Vector3.UnitX, Vector3.UnitZ, width),
        Face.Back => new(new(0, floor, -depth / 2), -Vector3.UnitX, -Vector3.UnitZ, width),
        Face.Right => new(new(width / 2, floor, 0), -Vector3.UnitZ, Vector3.UnitX, depth),
        _ => new(new(-width / 2, floor, 0), Vector3.UnitZ, -Vector3.UnitX, depth),
    };

    /// <param name="blocks">Whether its wings are blocks of an own house, which may stand in front of its walls.</param>
    private static void Hall(MeshBuilder b, HallPlan h, int lod, bool blocks = false)
    {
        var s = h.Style;
        var roof = RoofOf(h);
        int mark = b.Mark;
        for (int storey = 0; storey < h.Storeys; storey++)
        {
            float width = h.Width + storey * h.Jetty * 2, depth = h.Depth + storey * h.Jetty * 2;
            if (blocks && storey == 0) BlockMesher.Walls(b, h, 0, lod);
            else foreach (var face in Enum.GetValues<Face>())
            {
                var wall = WallOf(face, width, depth, storey * h.WallHeight);
                var walls = h.WallsOf(storey);
                using (b.Shade(OuterTint(h, storey))) b.Panel(Atlas.For(walls), wall.At(-wall.Width / 2, 0), wall.Right, Vector3.UnitY, wall.Width, h.WallHeight, (int)face * 1.7f + storey);
                int bays = face is Face.Front or Face.Back ? h.BaysX : h.BaysZ;
                if (walls is WallKind.Timber or WallKind.Boards) Frame(b, h, wall, face, storey, bays, lod);
                if (s.Walls == WallKind.Logs && lod == 0) LogCorners(b, wall, h.WallHeight);
                WallDetail.Dress(b, h, wall, face, storey);
            }
            if (storey > 0 && lod < 2)
                using (b.Shade(0.45f)) b.Panel(Atlas.Boards, new(-width / 2, storey * h.WallHeight, -depth / 2), Vector3.UnitX, Vector3.UnitZ, width, depth);
        }
        LonghouseMesher.Props(b, h, lod);
        LonghouseMesher.Shields(b, h, lod);
        Gable(b, h, roof, Face.Right, lod);
        Gable(b, h, roof, Face.Left, lod);
        foreach (var o in blocks ? h.Openings.Where(o => o.Storey > 0) : h.Openings)
        {
            int storey = Math.Min(o.Storey, h.Storeys - 1);
            var wall = WallOf(o.Face, h.Width + storey * h.Jetty * 2, h.Depth + storey * h.Jetty * 2, o.Storey * h.WallHeight);
            Opening(b, o, wall, lod, h.Facade);
        }
        LeanOut(b, mark, h);
        if (blocks && BlockMesher.Gaps(h, 0) is { Count: > 0 } gaps) roof = roof with { Gaps = gaps };
        if (s.Flat) FrontMesher.FlatRoof(b, h, lod, covered: blocks && h.Storeys == 1 ? BlockMesher.Covered(h, 0) : null); else using (b.Shade(h.Facade.Roof)) roof.Build(b, Atlas.Roof(s.Roof), lod, true);
        FacadeMesher.Roof(b, h, roof, lod);
        if (lod < 2) Chimney(b, h, lod);
        if (h.Porch) Porch(b, h, lod);
        if (!blocks) { foreach (var wing in h.Wings) using (b.Push(wing.ToMain(h))) WingHall(b, wing, h, lod); return; }
        for (int i = 1; i <= h.Wings.Count; i++)
            using (b.Push(h.Wings[i - 1].ToMain(h)))
            {
                mark = b.Mark;
                BlockMesher.Walls(b, h, i, lod);
                LeanOut(b, mark, h.Wings[i - 1].Hall);
                BlockMesher.Roof(b, h, i, lod);
            }
    }

    /// <summary>Where the main hall stands. Only wings move it out of the middle, and only own houses turn it.</summary>
    internal static Matrix4x4 HallAt(BuildingPlan plan) => plan.HallTurn != 0 ? Matrix4x4.CreateRotationY(plan.HallTurn * MathF.PI / 2) * Matrix4x4.CreateTranslation(plan.Shift.X, 0, plan.Shift.Y) : Matrix4x4.CreateTranslation(plan.Shift.X, 0, plan.Shift.Y);
    private static Vector2 Foot(HallPlan h) => new Vector2(h.Width, h.Depth) / 2 + new Vector2(BuildingPlan.PlinthMargin);

    /// <summary>Foundations of the wings, from where that of the hall ends.</summary>
    internal static void WingPlinths(MeshBuilder b, HallPlan main, int lod)
    {
        const float margin = BuildingPlan.PlinthMargin;
        foreach (var wing in main.Wings)
            using (b.Push(wing.ToMain(main)))
            {
                var h = wing.Hall;
                b.Box(Atlas.Stone, new(-h.Width / 2 + margin, -BuildingPlan.FoundationDepth, -h.Depth / 2 - margin), new(h.Width / 2 + margin, 0, h.Depth / 2 + margin), Sides.Front | Sides.Back | Sides.Right | (lod == 2 ? 0 : Sides.Top));
            }
    }

    private static readonly Face[] WingFaces = [Face.Right, Face.Front, Face.Back];

    private static void WingHall(MeshBuilder b, Wing wing, HallPlan main, int lod)
    {
        var h = wing.Hall;
        int mark = b.Mark;
        foreach (var face in WingFaces)
        {
            var wall = WallOf(face, h.Width, h.Depth, 0);
            using (b.Shade(OuterTint(h, 0))) b.Panel(Atlas.For(h.Style.Walls), wall.At(-wall.Width / 2, 0), wall.Right, Vector3.UnitY, wall.Width, h.WallHeight, (int)face * 1.3f + 0.6f);
            if (h.Style.Walls is WallKind.Timber or WallKind.Boards) Frame(b, h, wall, face, 0, face == Face.Right ? h.BaysZ : h.BaysX, lod);
            if (h.Style.Walls == WallKind.Logs && lod == 0) LogCorners(b, wall, h.WallHeight, FreeEnds(face));
            WallDetail.Dress(b, h, wall, face, 0, only: FreeEnds(face));
        }
        foreach (var o in h.Openings) Opening(b, o, WallOf(o.Face, h.Width, h.Depth, 0), lod, h.Facade);
        LeanOut(b, mark, h, true);
        WingRoof(b, wing, main, lod);
    }

    /// <summary>Which ends of a wing's wall are corners outdoors: 1 the right one, -1 the left one, 0 both.</summary>
    internal static int FreeEnds(Face face) => face switch { Face.Front => 1, Face.Back => -1, _ => 0 };

    internal static void WingRoof(MeshBuilder b, Wing wing, HallPlan main, int lod)
    {
        var h = wing.Hall;
        if (h.Style.Flat) { FrontMesher.FlatRoof(b, h, lod, true); return; }
        var roof = wing.Roof(main, lod);
        int mark = b.Mark;
        Gable(b, h, roof, Face.Right, lod);
        LeanOut(b, mark, h, true);
        using (b.Shade(h.Facade.Roof)) roof.Build(b, Atlas.Roof(h.Style.Roof), lod, true);
    }

    /// <summary>Lets the outer walls added since <paramref name="mark"/> lean out. Their inner faces stay upright, so rooms do not change.</summary>
    /// <param name="wing">Its left end stands against the hall and stays there.</param>
    internal static void LeanOut(MeshBuilder b, int mark, HallPlan h, bool wing = false)
    {
        float lean = h.Lean;
        if (lean <= 0) return;
        b.Reshape(mark, p =>
        {
            if (p.Y <= 0) return p;
            float out_ = h.Jetty * Math.Clamp((int)(p.Y / h.WallHeight), 0, h.Storeys - 1), far = lean * MathF.Min(1, p.Y / h.TopHeight);
            float Push(float at, float half) => MathF.Sign(at) * far * Math.Clamp((MathF.Abs(at) - half) / InteriorPlan.WallThickness + 1, 0, 1);
            return p + new Vector3(wing && p.X < 0 ? 0 : Push(p.X, h.Width / 2 + out_), 0, Push(p.Z, h.Depth / 2 + out_));
        });
    }

    /// <summary>Paint is for plaster and logs, not for stone.</summary>
    internal static Vector3 OuterTint(HallPlan h, int storey) => h.WallsOf(storey) == WallKind.Stone ? Vector3.One : h.Facade.Walls;

    /// <summary>Boards take the colour of the walls only where the walls are boards too.</summary>
    internal static Vector3 GableTint(HallPlan h) => h.Style.Gable is WallKind.Timber or WallKind.Plaster or WallKind.Clay || (h.Style.Gable, h.Style.Walls) == (WallKind.Boards, WallKind.Boards) ? h.Facade.Walls : Vector3.One;

    internal static RoofShape RoofOf(HallPlan h) => new(h.RoofWidth, h.RoofDepth, h.TopHeight, h.Pitch, h.Style.Overhang, h.Style.GableOverhang, h.Style.RoofThickness, h.Sag, h.Hip) { Flare = h.Style.Flare, Prow = h.Style.Prow };

    internal static void Chimney(MeshBuilder b, HallPlan h, int lod)
    {
        if (h.ChimneyX is { } x)
        {
            if (h.Style.Flue != FlueKind.Stack) { FrontMesher.Flue(b, h, x, lod); return; }
            if (b.Detail is not null) { WallDetail.Chimney(b, h, x); return; }
            float top = h.RidgeHeight + h.Style.RoofThickness + (h.Style.ChimneyTop ?? 0.75f);
            b.Box(Atlas.Stone, new(x - 0.36f, h.TopHeight + h.RoofDepth * 0.25f * h.Pitch, -0.36f), new(x + 0.36f, top, 0.36f), Sides.Around);
            if (lod == 0) b.Box(Atlas.Stone, new(x - 0.44f, top, -0.44f), new(x + 0.44f, top + 0.16f, 0.44f), Sides.Around);
            b.Picture(Atlas.Dark, new(x - 0.44f, top + (lod == 0 ? 0.16f : 0), 0.44f), Vector3.UnitX * 0.88f, -Vector3.UnitZ * 0.88f);
        }
    }

    internal static void Gable(MeshBuilder b, HallPlan h, RoofShape roof, Face face, int lod)
    {
        var wall = WallOf(face, h.RoofWidth, h.RoofDepth, h.TopHeight);
        float half = wall.Width / 2, peak = roof.UnderAt(h.RoofWidth / 2, 0) - h.TopHeight;
        if (peak < 0.05f) return;
        var strip = Atlas.For(h.Style.Gable);
        // Where a hip cuts the tip off, the top is an edge instead of a point.
        float flat = MathF.Max(0, half - peak / h.Pitch);
        using (b.Shade(GableTint(h)))
        if (flat < 0.02f)
            b.Triangle(wall.At(-half, 0), wall.At(half, 0), wall.At(0, peak), strip.Uv(0, 0), strip.Uv(wall.Width, 0), strip.Uv(half, MathF.Min(1, peak / strip.Height)));
        else
        {
            float v = MathF.Min(1, peak / strip.Height);
            b.Quad(wall.At(-half, 0), wall.At(half, 0), wall.At(flat, peak), wall.At(-flat, peak), strip.Uv(0, 0), strip.Uv(wall.Width, 0), strip.Uv(half + flat, v), strip.Uv(half - flat, v));
        }
        if (lod == 2) return;
        if (h.Style.Gable == WallKind.Timber)
        {
            FlatBeam(b, wall, new(0, 0), new(0, peak - 0.05f), 0.18f, lod);
            FlatBeam(b, wall, new(-half * 0.55f, 0), new(0, peak * 0.55f), 0.15f, lod);
            FlatBeam(b, wall, new(half * 0.55f, 0), new(0, peak * 0.55f), 0.15f, lod);
        }
        if (h.Style.Gable != WallKind.Stone) FlatBeam(b, wall, new(-half, 0), new(half, 0), 0.2f, lod);
    }

    /// <summary>Posts between the bays, rails above and below, and braces where the corner bays have no opening.</summary>
    /// <param name="open">Whether doors can be walked through, so nothing may run across them.</param>
    internal static void Frame(MeshBuilder b, HallPlan h, Wall wall, Face face, int storey, int bays, int lod, bool open = false)
    {
        float half = wall.Width / 2, top = h.WallHeight;
        bool timber = h.Style.Walls == WallKind.Timber;
        FlatBeam(b, wall, new(-half, top - 0.1f), new(half, top - 0.1f), 0.2f, lod);
        var here = h.Openings.Where(o => o.Face == face && o.Storey == storey).ToList();
        float from = -half;
        if (open)
            foreach (var door in here.Where(o => o.Sill == 0).OrderBy(o => o.Along))
            {
                FlatBeam(b, wall, new(from, 0.1f), new(door.Along - door.Width / 2, 0.1f), 0.2f, lod);
                from = door.Along + door.Width / 2;
            }
        FlatBeam(b, wall, new(from, 0.1f), new(half, 0.1f), 0.2f, lod);
        for (int i = 0; i <= bays; i++)
        {
            float x = Math.Clamp(((float)i / bays - 0.5f) * wall.Width, -half + 0.1f, half - 0.1f);
            if (here.Any(o => MathF.Abs(o.Along - x) < o.Width / 2 + 0.05f) || (lod == 2 && i != 0 && i != bays && !timber)) continue;
            FlatBeam(b, wall, new(x, 0), new(x, top), 0.2f, lod);
        }
        if (!timber || lod == 2) return;
        for (int i = 0; i < bays; i++)
        {
            float x0 = ((float)i / bays - 0.5f) * wall.Width, x1 = ((float)(i + 1) / bays - 0.5f) * wall.Width;
            var inBay = here.FirstOrDefault(o => o.Along > x0 && o.Along < x1);
            float middle = (x0 + x1) / 2;
            if (inBay is not null)
            {
                // Some patterns go on below the windows.
                if (lod > 0 || inBay.Sill < 0.8f || h.Facade.Framing is not (Framing.Crosses or Framing.Studs)) continue;
                float sill = inBay.Sill - 0.1f;
                // A flower box hides this one.
                if (!(h.Facade.FlowerBoxes && inBay is { Face: Face.Front, Kind: OpeningKind.ShutteredWindow })) FlatBeam(b, wall, new(x0, sill), new(x1, sill), 0.12f, 1);
                if (h.Facade.Framing == Framing.Studs) FlatBeam(b, wall, new(middle, 0.2f), new(middle, sill), 0.12f, 1);
                else { FlatBeam(b, wall, new(x0, sill), new(x1, 0.2f), 0.12f, 1); FlatBeam(b, wall, new(x1, sill), new(x0, 0.2f), 0.12f, 1); }
                continue;
            }
            // The richer patterns do without the narrow sides of their timbers.
            switch (h.Facade.Framing)
            {
                case Framing.Crosses:
                    FlatBeam(b, wall, new(x0, top - 0.2f), new(x1, 0.2f), 0.15f, 1); FlatBeam(b, wall, new(x1, top - 0.2f), new(x0, 0.2f), 0.15f, 1);
                    break;
                case Framing.Studs:
                    foreach (float x in (float[])[x0 + (x1 - x0) / 3, x1 - (x1 - x0) / 3]) FlatBeam(b, wall, new(x, 0.2f), new(x, top - 0.2f), 0.14f, 1);
                    FlatBeam(b, wall, new(x0, top * 0.5f), new(x1, top * 0.5f), 0.14f, 1);
                    break;
                case Framing.Chevrons:
                    FlatBeam(b, wall, new(x0, 0.2f), new(middle, top * 0.62f), 0.15f, 1); FlatBeam(b, wall, new(x1, 0.2f), new(middle, top * 0.62f), 0.15f, 1);
                    FlatBeam(b, wall, new(middle, top * 0.62f), new(middle, top - 0.2f), 0.15f, 1);
                    break;
                default:
                    bool lean = i < bays / 2f;
                    FlatBeam(b, wall, new(lean ? x0 : x1, top - 0.2f), new(lean ? x1 : x0, 0.2f), 0.16f, lod);
                    break;
            }
        }
    }

    /// <summary>A timber set into a wall: three faces close by, one further away.</summary>
    internal static void FlatBeam(MeshBuilder b, Wall wall, Vector2 from, Vector2 to, float width, int lod)
    {
        if (b.Detail is not null) { WallDetail.Timber(b, wall, from, to, width); return; }
        const float outward = 0.05f;
        var d = Vector2.Normalize(to - from);
        var n = new Vector2(-d.Y, d.X) * width / 2;
        float length = Vector2.Distance(from, to);
        var s = Atlas.Wood;
        Vector3 P(Vector2 p, float o) => wall.At(p.X, p.Y, o);
        b.Quad(P(from - n, outward), P(to - n, outward), P(to + n, outward), P(from + n, outward), s.Uv(0, 0), s.Uv(length, 0), s.Uv(length, 1), s.Uv(0, 1));
        if (lod > 0) return;
        b.Quad(P(from + n, outward), P(to + n, outward), P(to + n, 0), P(from + n, 0), s.Uv(0, 0.8f), s.Uv(length, 0.8f), s.Uv(length, 1), s.Uv(0, 1));
        b.Quad(P(from - n, 0), P(to - n, 0), P(to - n, outward), P(from - n, outward), s.Uv(0, 0), s.Uv(length, 0), s.Uv(length, 0.2f), s.Uv(0, 0.2f));
    }

    /// <summary>Log ends crossing at the corners.</summary>
    internal static void LogCorners(MeshBuilder b, Wall wall, float height, int only = 0)
    {
        if (b.Detail is not null) return; // its logs are round and have ends of their own
        const float reach = 0.24f, thick = 0.2f;
        foreach (int side in (int[])[1, -1])
        {
            if (only == -side || only == BlockMesher.NoCorner) continue;
            float x = wall.Width / 2 * side;
            var (left, right) = side > 0 ? (x, x + reach) : (x - reach, x);
            b.Panel(Atlas.Wall, wall.At(left, 0, 0.002f), wall.Right, Vector3.UnitY, reach, height);
            b.Panel(Atlas.Wall, wall.At(right, 0, -thick), -wall.Right, Vector3.UnitY, reach, height);
            var end = wall.At(x + reach * side, 0, side > 0 ? 0 : -thick);
            b.Picture(Atlas.LogEnds, end, -wall.Out * thick * side, Vector3.UnitY * height);
        }
    }

    internal static void Opening(MeshBuilder b, Opening o, Wall wall, int lod, Facade? facade = null)
    {
        var tile = o.Kind switch
        {
            OpeningKind.Door => Atlas.Door, OpeningKind.ChapelDoor => Atlas.ChapelDoor, OpeningKind.BarnDoor => Atlas.BarnDoor,
            OpeningKind.ChapelWindow => Atlas.ChapelWindow, OpeningKind.Loft => Atlas.Loft, OpeningKind.Loop => Atlas.Dark, _ => Atlas.Window,
        };
        if (o.Kind == OpeningKind.Loop) { b.Picture(tile, wall.At(o.Along - o.Width / 2, o.Sill, 0.015f), wall.Right * o.Width, Vector3.UnitY * o.Height); return; }
        float left = o.Along - o.Width / 2, depth = lod == 0 ? 0.09f : 0.06f;
        b.Picture(tile, wall.At(left, o.Sill, depth), wall.Right * o.Width, Vector3.UnitY * o.Height);
        if (lod > 0) return;
        Vector3 up = Vector3.UnitY * o.Height, across = wall.Right * o.Width, back = -wall.Out * depth;
        b.Picture(Atlas.PlainWood, wall.At(left + o.Width, o.Sill, depth), back, up);
        b.Picture(Atlas.PlainWood, wall.At(left, o.Sill), -back, up);
        b.Picture(Atlas.PlainWood, wall.At(left, o.Sill + o.Height, depth), across, back);
        WallDetail.Surround(b, o, wall);
        if (o.Kind is OpeningKind.Window or OpeningKind.ShutteredWindow) FacadeMesher.Trim(b, o, wall, facade ?? Facade.Plain);
    }

    internal static void PorchFloor(MeshBuilder b, HallPlan h) =>
        b.Box(Atlas.Stone, new(h.Openings[0].Along - 1, -BuildingPlan.FoundationDepth, h.Depth / 2), new(h.Openings[0].Along + 1, 0, h.Depth / 2 + PorchReach));

    private const float PorchReach = 1.25f;

    internal static void Porch(MeshBuilder b, HallPlan h, int lod, bool enterable = false)
    {
        const float width = 2f, reach = PorchReach, height = 2.15f;
        float x = h.Openings[0].Along, z = h.Depth / 2;
        if (lod < 2)
            foreach (int side in (int[])[1, -1])
                b.Beam(new(x + side * (width / 2 - 0.1f), -0.02f, z + reach - 0.1f), new(x + side * (width / 2 - 0.1f), height, z + reach - 0.1f), Vector3.UnitX, 0.16f, 0.16f, false);
        if (lod == 0 && !enterable) PorchFloor(b, h);
        // Its little gable roof runs back into the main one, but not into a room.
        float back = !enterable ? 1.6f : b.Detail is not null && h.Storeys > 1 ? 0.12f - h.Jetty : 0.12f, length = reach + back;
        using (b.Push(Matrix4x4.CreateRotationY(-MathF.PI / 2) * Matrix4x4.CreateTranslation(x, 0, z + reach - length / 2)))
        {
            var roof = new RoofShape(length, width, height, 0.8f, 0.2f, 0.15f, 0.12f, 0, 0);
            roof.Build(b, Atlas.Roof(h.Style.Roof), Math.Max(lod, 1), false);
            b.Triangle(new(length / 2 - 0.05f, height, width / 2), new(length / 2 - 0.05f, height, -width / 2), new(length / 2 - 0.05f, height + width / 2 * 0.8f, 0),
                Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(width, 0), Atlas.Boards.Uv(width / 2, 0.5f));
        }
    }

    internal static void Plinth(MeshBuilder b, Vector2 half, int lod, float depth = BuildingPlan.FoundationDepth) =>
        b.Box(Atlas.Stone, new(-half.X, -depth, -half.Y), new(half.X, 0, half.Y), lod == 2 ? Sides.Around : Sides.NoBottom);

    // ---------------------------------------------------------------- landmarks

    private static void Chapel(MeshBuilder b, BuildingPlan plan, BuildingStyle style, int lod)
    {
        var h = plan.Hall;
        float half = plan.TowerWidth / 2;
        ChapelPlinths(b, plan, lod);
        // Turned a quarter, the hall's right end points to the front, where the tower covers it.
        using (b.Push(ChapelHall(plan))) Hall(b, h, lod);
        Tower(b, plan, style, lod, 0);
    }

    /// <summary>Where the chapel's hall stands: turned a quarter, behind the tower.</summary>
    internal static Matrix4x4 ChapelHall(BuildingPlan plan) => Matrix4x4.CreateRotationY(-MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 0, -plan.TowerWidth / 2);

    internal static void ChapelPlinths(MeshBuilder b, BuildingPlan plan, int lod)
    {
        float half = plan.TowerWidth / 2;
        // Two foundations, so the corners beside the tower stay lawn.
        using (b.Push(Matrix4x4.CreateTranslation(0, 0, -half))) Plinth(b, new Vector2(plan.Half.X, plan.Hall.Width / 2 + BuildingPlan.PlinthMargin), lod);
        using (b.Push(Matrix4x4.CreateTranslation(0, 0, TowerZ(plan)))) Plinth(b, new Vector2(half + BuildingPlan.PlinthMargin), lod);
    }

    internal static float TowerZ(BuildingPlan plan) => plan.Half.Y - BuildingPlan.PlinthMargin - plan.TowerWidth / 2;

    /// <summary>Towers of wooden churches are boarded; the others are built like the nave.</summary>
    internal static Strip TowerWalls(HallStyle nave) => nave.PlasteredTower ? Atlas.Wall : nave.Walls switch { WallKind.Stone => Atlas.Stone, WallKind.Clay => Atlas.Wall, _ => Atlas.Boards };

    /// <param name="from">Height where it starts. Above 0 it is only the part over the entrance room.</param>
    internal static void Tower(MeshBuilder b, BuildingPlan plan, BuildingStyle style, int lod, float from)
    {
        var h = plan.Hall;
        float t = plan.TowerWidth, height = plan.TowerHeight, half = t / 2, middle = TowerZ(plan);
        var strip = TowerWalls(h.Style);
        bool stone = strip != Atlas.Boards;
        using (b.Push(Matrix4x4.CreateTranslation(0, 0, middle)))
        {
            b.Box(strip, new(-half, from, -half), new(half, height, half), Sides.Around);
            foreach (var face in Enum.GetValues<Face>())
            {
                var wall = WallOf(face, t, t, 0);
                if (face == Face.Front)
                {
                    if (from == 0) Opening(b, new Opening(face, 0, 0, 0, 1.3f, 2.4f, OpeningKind.ChapelDoor), wall, lod);
                    if (lod < 2 && style.Crosses) Opening(b, new Opening(face, 0, 0, 3.6f, 0.8f, 1.5f, OpeningKind.ChapelWindow), wall, lod);
                }
                Opening(b, new Opening(face, 0, 0, height - 1.75f, 1.2f, 1.2f, OpeningKind.Loft), wall, lod);
                if (stone && lod == 0)
                    foreach (int side in (int[])[1, -1])
                        using (b.Shade(1.12f)) b.Panel(strip, wall.At(side * (half - 0.2f) - 0.25f, from, 0.07f), wall.Right, Vector3.UnitY, 0.5f, height - from);
                if (!stone && lod < 2)
                {
                    FlatBeam(b, wall, new(-half + 0.1f, from), new(-half + 0.1f, height), 0.22f, lod);
                    FlatBeam(b, wall, new(half - 0.1f, from), new(half - 0.1f, height), 0.22f, lod);
                    FlatBeam(b, wall, new(-half, height - 2.3f), new(half, height - 2.3f), 0.2f, lod);
                }
            }
            float tip;
            int steeple = b.Mark;
            if (lod < 2) using (b.Shade(0.4f)) b.Picture(Atlas.PlainWood, new(-half * 1.2f, height - 0.14f, -half * 1.2f), new(half * 2.4f, 0, 0), new(0, 0, half * 2.4f));
            var cover = Atlas.Roof(h.Style.Roof);
            float r = half * MathF.Sqrt(2);
            if (style.Steeple >= SteepleKind.Battlements) tip = LandmarkMesher.Steeple(b, style, cover, half, height, h.WallHeight, lod);
            else if (style.Steeple == SteepleKind.Onion)
            {
                // Skirt, onion, neck and a small second bulb.
                Pyramid(b, cover, r * 1.22f, r * 0.62f, height - 0.15f, height + 0.95f);
                tip = height + 4.6f;
                Vector2[] profile = lod == 2 ? [new(1.15f, height + 0.9f), new(1.75f, height + 2), new(0.3f, height + 3.6f), new(0, tip)]
                    : [new(1.2f, height + 0.9f), new(1.65f, height + 1.35f), new(1.8f, height + 1.9f), new(1.5f, height + 2.5f), new(0.8f, height + 3.05f), new(0.32f, height + 3.5f), new(0.1f, height + 4.2f), new(0, tip)];
                b.Lathe(profile, lod == 0 ? 10 : lod == 1 ? 7 : 5, cover, MathF.PI / 8);
            }
            else if (style.Steeple == SteepleKind.Stave)
            {
                tip = height + 6.4f;
                Pyramid(b, cover, r * 1.32f, r * 0.72f, height - 0.15f, height + 1.15f);
                Stage(0.66f, height + 0.9f, height + 2.1f);
                Pyramid(b, cover, r * 0.98f, r * 0.46f, height + 2, height + 3);
                Stage(0.4f, height + 2.8f, height + 3.7f);
                Pyramid(b, cover, r * 0.64f, 0, height + 3.6f, tip);
                void Stage(float share, float from, float to) => b.Box(Atlas.Boards, new(-half * share, from, -half * share), new(half * share, to, half * share), Sides.Around);
            }
            else if (style.Steeple == SteepleKind.Low)
            {
                tip = height + 1.5f;
                Pyramid(b, cover, r * 1.16f, 0, height - 0.15f, tip);
            }
            else
            {
                Pyramid(b, cover, r * 1.18f, r * 0.86f, height - 0.15f, height + 0.7f);
                tip = height + 6.2f;
                Pyramid(b, cover, r * 0.86f, 0, height + 0.7f, tip);
            }
            if (lod < 2 && style.Steeple < SteepleKind.Battlements)
            {
                b.Beam(new(0, tip - 0.3f, 0), new(0, tip + 1.1f, 0), Vector3.UnitX, 0.1f, 0.1f);
                b.Beam(new(-0.35f, tip + 0.72f, 0), new(0.35f, tip + 0.72f, 0), Vector3.UnitY, 0.1f, 0.1f);
            }
            // In a picture book it has been standing in the wind.
            if (h.Style.Lean > 0) b.Reshape(steeple, p => p with { X = p.X + h.Style.Lean * 5 * MathF.Pow(MathF.Max(0, p.Y - height) / (tip - height), 2) });
        }
    }

    /// <summary>A flat-shaded four-sided frustum; radii are to the corners.</summary>
    internal static void Pyramid(MeshBuilder b, Strip s, float low, float high, float y0, float y1)
    {
        for (int i = 0; i < 4; i++)
        {
            Vector3 P(int k, float r, float y) { float a = MathF.PI / 2 * k - MathF.PI / 4; return new(MathF.Sin(a) * r, y, MathF.Cos(a) * r); }
            float w = low * MathF.Sqrt(2), n = high / low * w, v = MathF.Min(1, new Vector2(low - high, y1 - y0).Length() / s.Height);
            b.Quad(P(i, low, y0), P(i + 1, low, y0), P(i + 1, high, y1), P(i, high, y1), s.Uv(-w / 2, 0), s.Uv(w / 2, 0), s.Uv(n / 2, v), s.Uv(-n / 2, v));
        }
    }

    internal static void Trestle(MeshBuilder b, BuildingPlan plan, int lod)
    {
        const float lift = MillLift;
        if (lod < 2)
        {
            // Four stone piers, crossed sills, the great post and its braces.
            foreach (var (x, z) in ((float, float)[])[(2.1f, 0), (-2.1f, 0), (0, 2.1f), (0, -2.1f)])
            {
                b.Box(Atlas.Stone, new(x - 0.45f, -BuildingPlan.FoundationDepth, z - 0.45f), new(x + 0.45f, 0.3f, z + 0.45f));
                b.Beam(new(x * 0.95f, 0.5f, z * 0.95f), new(x * 0.1f, lift, z * 0.1f), Vector3.Cross(new(x, 0, z), Vector3.UnitY), 0.24f, 0.24f, false);
            }
            b.Beam(new(-2.4f, 0.42f, 0), new(2.4f, 0.42f, 0), Vector3.UnitZ, 0.3f, 0.26f);
            b.Beam(new(0, 0.5f, -2.4f), new(0, 0.5f, 2.4f), Vector3.UnitX, 0.3f, 0.26f);
        }
        else b.Box(Atlas.Stone, new(-1.6f, -BuildingPlan.FoundationDepth, -1.6f), new(1.6f, 0.3f, 1.6f));
        b.Beam(new(0, 0.3f, 0), new(0, lift, 0), Vector3.UnitX, 0.6f, 0.6f, false);
    }

    /// <summary>Floor of the body above the trestle's foundation.</summary>
    private const float MillLift = 2.1f;

    /// <summary>The turning body on the trestle, and where it stands.</summary>
    internal static Matrix4x4 MillBody(BuildingPlan plan, out HallPlan body)
    {
        var h = plan.Hall;
        body = h with { Width = h.Depth, Depth = h.Width, Openings = [new(Face.Left, 0, 0, 0.05f, 1, 1.95f, OpeningKind.Door), new(Face.Front, 0, 0, 2.4f, 0.7f, 0.7f, OpeningKind.Window), new(Face.Back, 0, 0, 2.4f, 0.7f, 0.7f, OpeningKind.Window)] };
        return Matrix4x4.CreateRotationY(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, MillLift, 0);
    }

    private static void PostMill(MeshBuilder b, BuildingPlan plan, int lod)
    {
        const float lift = MillLift;
        var h = plan.Hall;
        Trestle(b, plan, lod);
        using (b.Push(MillBody(plan, out var body)))
        {
            Hall(b, body, lod);
            using (b.Shade(0.45f)) b.Panel(Atlas.Boards, new(-body.Width / 2, 0, -body.Depth / 2), Vector3.UnitX, Vector3.UnitZ, body.Width, body.Depth);
        }
        // Ladder from the door down to the ground in front of the foundation.
        float top = lift + 0.05f, start = h.Depth / 2, end = plan.Half.Y + MillStairReach;
        if (lod < 2)
        {
            foreach (int side in (int[])[1, -1]) b.Beam(new(side * 0.55f, top, start), new(side * 0.55f, -0.75f, end), Vector3.UnitX, 0.09f, 0.26f, false);
            int treads = lod == 0 ? 11 : 6;
            for (int i = 0; i < treads; i++)
            {
                float t = i / (float)treads, y = top + (-0.75f - top) * t, z = start + (end - start) * t;
                b.Box(Atlas.PlainWood, new(-0.52f, y - 0.05f, z), new(0.52f, y, z + 0.27f), Sides.Front | Sides.Top | Sides.Back);
            }
        }
        b.Beam(new(0, Hub(plan).Y, -h.Depth / 2 + 0.2f), Hub(plan), Vector3.UnitX, 0.3f, 0.3f, false);
    }

    /// <summary>How far the post mill's ladder reaches past its foundation, at 0.75 m below the floor.</summary>
    public const float MillStairReach = 1.5f;

    private static void TowerMill(MeshBuilder b, BuildingPlan plan, int lod)
    {
        int sides = lod == 0 ? 12 : lod == 1 ? 8 : 6;
        const float height = 8;
        b.Lathe([new(3.1f, -BuildingPlan.FoundationDepth), new(3.1f, 0)], sides, Atlas.Stone);
        using (b.Shade(1.05f)) b.Lathe([new(3.1f, 0), new(2.95f, 0.02f)], sides, Atlas.Stone);
        b.Lathe([new(2.95f, 0), new(2.7f, 1.6f)], sides, Atlas.Stone);
        b.Lathe([new(2.7f, 1.6f), new(2.15f, height)], sides, Atlas.Wall);
        b.Lathe([new(2.55f, height - 0.15f), new(1.75f, height + 1.3f), new(0, height + 2.7f)], sides, Atlas.Roof(plan.Hall.Style.Roof));
        if (lod < 2) using (b.Shade(0.45f)) b.Lathe([new(2.1f, height - 0.1f), new(2.55f, height - 0.15f)], sides, Atlas.Boards);

        foreach (var (angle, y, width, tall, kind) in ((float, float, float, float, OpeningKind)[])
                 [(0, 0, 1.1f, 2.1f, OpeningKind.Door), (0, 4.4f, 0.8f, 0.9f, OpeningKind.Window), (MathF.PI / 2, 2.6f, 0.8f, 0.9f, OpeningKind.Window), (-MathF.PI / 2, 5.4f, 0.8f, 0.9f, OpeningKind.Window)])
        {
            // A dormer-like box, because the wall behind it leans and curves.
            float r = y < 1.6f ? 2.95f : 2.7f - (y - 1.6f) * 0.09f;
            using var _ = b.Push(Matrix4x4.CreateRotationY(angle));
            b.Picture(kind == OpeningKind.Door ? Atlas.Door : Atlas.Window, new(-width / 2, y, r + 0.05f), Vector3.UnitX * width, Vector3.UnitY * tall);
            if (lod == 0) b.Box(Atlas.PlainWood, new(-width / 2 - 0.08f, y - 0.01f, r - 0.6f), new(width / 2 + 0.08f, y + tall + 0.08f, r + 0.04f));
            else if (lod == 1) b.Box(Atlas.PlainWood, new(-width / 2, y, r - 0.6f), new(width / 2, y + tall, r + 0.05f), Sides.Left | Sides.Right | Sides.Top);
        }
        b.Beam(new(0, Hub(plan).Y, -1), Hub(plan), Vector3.UnitX, 0.32f, 0.32f, false);
    }
}
