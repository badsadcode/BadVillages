using System.Numerics;
using static BadVillages.Core.BuildingMesher;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>
/// Builds what is left of a building from the same <see cref="BuildingPlan"/> as the sound one, so a ruin stands on the same foundation with its
/// doors and windows in the same places. Ruins are hollow and open: there is one model for looking at and walking into.
/// </summary>
internal sealed class RuinMesher
{
    private const float Rafters = 0.95f;
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;
    /// <summary>Roofs that nobody looks after turn green and dark.</summary>
    private static readonly Vector3 Moss = new(0.72f, 0.78f, 0.6f), Weathered = new(0.86f, 0.86f, 0.82f);

    private readonly BuildingPlan _plan;
    private readonly BuildingStyle _style;
    private readonly int _lod;
    private readonly MeshBuilder _b;
    private readonly Collapse _fall;
    private readonly Vector3 _leaf;
    private readonly ulong _seed;
    private readonly Stonework _stones;
    /// <summary>How the openings of churches of stone end: 0 straight, 1 round, more pointed.</summary>
    private readonly float _arched;
    private bool Worn => _plan.Decay == Decay.Worn;

    /// <summary>Whether anything can be made of it. Wind pumps and lookouts are too slight to leave a ruin.</summary>
    public static bool Fits(BuildingPlan plan) => plan.Kind is not (BuildingKind.WindPump or BuildingKind.Lookout) && plan.Own is null;

    /// <summary>The stage a building really gets. Masonry without a wooden roof has nothing to lose at first.</summary>
    public static Decay StageOf(BuildingPlan plan, Decay wanted) => wanted == Decay.Worn && plan.Kind is BuildingKind.Keep or BuildingKind.TowerMill ? Decay.Broken : wanted;

    public static MeshData Build(BuildingPlan plan, BuildingStyle style, int lod)
    {
        var ruin = new RuinMesher(plan, style, lod);
        ruin.Build();
        return plan.Warp?.Bend(ruin._b.Build(), lod) ?? ruin._b.Build();
    }

    private RuinMesher(BuildingPlan plan, BuildingStyle style, int lod)
    {
        (_plan, _style, _lod) = (plan, style, lod);
        _seed = plan.Name.Aggregate(977UL, (s, c) => Rng.Key(s, c));
        _b = new MeshBuilder { Detail = lod == 0 ? plan.Detail : null };
        var h = plan.Hall;
        _fall = new Collapse(plan.Decay, _seed, new Vector2(h.Width, h.Depth) / 2, MathF.Min(h.TopHeight, 7.5f));
        _leaf = PropMesher.LeafTint(Image.Color(style.Colors["leaf"]), 0.62f, -0.04f);
        // A keep is built like the castle's walls.
        var stone = plan.Kind == BuildingKind.Keep && Rampart.OfStone(plan.Castle) ? Atlas.MasonryColor(plan.Castle, style) : Image.Color(style.Colors["stone"]);
        _stones = new(_b, _leaf, lod, Stonework.Match(stone) * Weathered * (plan.Kind == BuildingKind.Keep && plan.Castle == CityWall.Brick ? 0.85f : 1));
        _arched = plan.Kind == BuildingKind.Chapel && style.Crosses && h.Style.Walls == WallKind.Stone ? style.Steeple == SteepleKind.Low ? 1 : 1.6f : 0;
    }

    /// <summary>Under an arch there has to be more room than under a lintel.</summary>
    private float PassageHeight => _arched > 0 ? 2.4f : 2.1f;

    private Hole Cut(Opening o, float limit = float.PositiveInfinity) => new(o.Along - o.Width / 2, o.Along + o.Width / 2, o.Sill, MathF.Min(o.Sill + o.Height, limit), Arched(o) ? _arched : 0);
    private bool Arched(Opening o) => _arched > 0 && o.Kind is OpeningKind.Door or OpeningKind.ChapelWindow or OpeningKind.Window or OpeningKind.Loft;

    /// <summary>Everything on a wall that is not its two faces.</summary>
    private void Dress(RuinWall wall, Crumble crumble) => wall.Dress(_b, _stones, crumble == Crumble.Steps, Worn || crumble is Crumble.Courses or Crumble.Splinters ? 0 : 0.55f);

    private void Build()
    {
        var h = _plan.Hall;
        switch (_plan.Kind)
        {
            case BuildingKind.Chapel:
                ChapelPlinths(_b, _plan, _lod);
                using (_b.Push(ChapelHall(_plan))) Hall(h, new Opening(Face.Right, 0, 0, 0, 1.1f, PassageHeight, OpeningKind.Door));
                Belfry();
                break;
            case BuildingKind.PostMill:
                Trestle(_b, _plan, _lod);
                if (_plan.Decay == Decay.Ruined) break;
                using (_b.Push(MillBody(_plan, out var body))) Hall(body);
                break;
            case BuildingKind.TowerMill: MillTower(); break;
            case BuildingKind.Keep: new KeepMesher(_plan, _style).Foundation(_b, _lod); Hall(h); break;
            case BuildingKind.House when h.Round: HutMesher.Plinth(_b, h, _lod); Hut(h); break;
            default:
                using (_b.Push(HallAt(_plan)))
                {
                    Plinth(_b, new Vector2(h.Width, h.Depth) / 2 + new Vector2(BuildingPlan.PlinthMargin), _lod);
                    WingPlinths(_b, h, _lod);
                    FrontMesher.Deck(_b, h, _lod);
                    if (h.Porch && _lod == 0) PorchFloor(_b, h);
                    Hall(h, [.. h.Wings.Select(Passage)]);
                }
                break;
        }
    }

    /// <summary>The way from the hall into a wing.</summary>
    private static Opening Passage(Wing w) => new(w.Side, 0, w.Side is Face.Front or Face.Left ? w.Along : -w.Along, 0, 1.1f, 2, OpeningKind.Door);

    // ---------------------------------------------------------------- walls

    private (Skin Outside, Skin Inside, Skin Core, Crumble Crumble) Stuff(HallPlan h, WallKind kind, float height, Vector3 tint)
    {
        if (_plan.Kind == BuildingKind.Keep && Rampart.OfStone(_plan.Castle))
        {
            var mason = new RampartMesher(_plan.Castle, 6, _style);
            Skin stones = (b, o, r, u, s) => mason.Stones(b, o, r, u, s, _lod);
            return (stones, stones.Tinted(new(0.85f)), stones.Tinted(new(0.82f)), Crumble.Steps);
        }
        var strip = Atlas.For(kind);
        // As many rows as on the sound wall, but from far away one stretched row does.
        var skin = Skins.Of(strip, _lod == 2 ? height : height / Math.Max(1, (int)MathF.Round(height / strip.Height / 1.15f)));
        Skin stone = Skins.Of(Atlas.Stone, _lod == 2 ? height : 0), wood = Skins.Of(Atlas.Wood);
        return kind switch
        {
            WallKind.Stone => (skin.Tinted(Weathered), skin.Tinted(new(0.8f)), stone.Tinted(new(0.85f)), Crumble.Steps),
            WallKind.Logs => (skin.Tinted(tint * Weathered), skin.Tinted(new(0.72f)), wood.Tinted(new(0.8f)), Crumble.Courses),
            WallKind.Boards => (skin.Tinted(tint * Weathered), skin.Tinted(new(0.7f)), wood.Tinted(new(0.85f)), Crumble.Splinters),
            WallKind.Clay or WallKind.Turf => (skin.Tinted(tint * Weathered), skin.Tinted(new(0.8f)), skin.Tinted(new(0.75f)), Crumble.Smooth),
            WallKind.Timber => (skin.Tinted(tint * Weathered), skin.Tinted(new(0.85f)), skin.Tinted(new(0.62f)), Crumble.Smooth),
            _ => (skin.Tinted(tint * Weathered), skin.Tinted(new(0.85f)), stone.Tinted(new(0.85f)), Crumble.Steps),
        };
    }

    /// <summary>One block under one roof, with everything around and in it.</summary>
    private void Hall(HallPlan h, params Opening[] more) { Block(h, Enum.GetValues<Face>(), Matrix4x4.Identity, RoofOf(h), more); foreach (var w in h.Wings) Wing(w, h); }

    private void Wing(Wing w, HallPlan main)
    {
        var there = w.ToMain(main);
        using (_b.Push(there)) Block(w.Hall, [Face.Right, Face.Front, Face.Back], there, w.Roof(main, _lod), []);
    }

    /// <param name="there">From its own coordinates to those the collapse is measured in.</param>
    private void Block(HallPlan h, Face[] faces, Matrix4x4 there, RoofShape roof, Opening[] more)
    {
        bool wing = faces.Length == 3, keep = _plan.Kind == BuildingKind.Keep;
        float Left(Vector3 p) => Vector3.Transform(p, there) is var q ? _fall.At(new(q.X, q.Z)) : 0;
        float t = MathF.Max(h.Thickness, InteriorPlan.WallThickness);
        int mark = _b.Mark;
        for (int storey = 0; storey < h.Storeys; storey++)
        {
            float width = h.Width + storey * h.Jetty * 2, depth = h.Depth + storey * h.Jetty * 2, floor = storey * h.WallHeight;
            var kind = h.WallsOf(storey);
            var stuff = Stuff(h, kind, h.WallHeight, OuterTint(h, storey));
            foreach (var face in faces)
            {
                // The walls at the ends stand between the long ones. They are cut there, not where they would end.
                bool end = face is Face.Right or Face.Left;
                var wall = WallOf(face, width, depth, floor);
                var part = end ? wall with { Width = wall.Width - 2 * t } : wall;
                var holes = h.Openings.Where(o => o.Face == face && o.Storey == storey).Concat(storey == 0 ? more.Where(o => o.Face == face) : []).ToList();
                float Top(float x) => Left(wall.At(x, 0, -t / 2)) - floor;
                var left = new RuinWall(part, t, holes.Select(o => Cut(o, h.WallHeight - 0.05f)), Top, _ => h.WallHeight, stuff.Crumble, Rng.Key(_seed, (int)face * 7 + storey * 31 + (wing ? 900 : 0)), _lod);
                left.Build(_b, stuff.Outside, stuff.Inside, stuff.Core);
                Dress(left, stuff.Crumble);
                if (!keep && kind is WallKind.Timber or WallKind.Boards) Posts(h, wall, face, storey, t, Top, holes, left.Whole);
                if (left.Whole && _lod == 0 && kind == WallKind.Logs && !wing) LogCorners(_b, wall, h.WallHeight);
                if (_lod == 0 && !keep) foreach (var o in holes) Frame(o, wall, left, t);
                if (storey == 0) left.Ivy(_b, _leaf, Rng.Key(_seed, 40 + (int)face + (wing ? 10 : 0)), Worn ? 0.42f : 0.56f, _lod);
            }
        }
        foreach (var face in faces) if (face is Face.Right or Face.Left && !h.Style.Flat && !keep) Tip(h, roof, face, Left);
        LeanOut(_b, mark, h, wing);
        Floor(h, wing, Left);
        if (_lod < 2) for (int storey = 1; storey < h.Storeys; storey++) Joists(h, storey * h.WallHeight - 0.02f, storey, Left, Worn ? 0.75f : 0.25f, Atlas.Boards, 0.05f, new(0.7f));
        if (_plan.Decay < Decay.Ruined && !keep)
        {
            if (h.Style.Flat) Joists(h, h.TopHeight, h.Storeys, Left, Worn ? 0.68f : 0.2f, Atlas.For(h.Style.Walls), 0.2f, h.Facade.Walls * Weathered);
            else Cover(h, roof, Left);
        }
        if (!wing) Stack(h, Left);
        if (_plan.Decay > Decay.Worn) Rubble(h, wing, Left);
    }

    /// <summary>The triangle under the roof.</summary>
    private void Tip(HallPlan h, RoofShape roof, Face face, Func<Vector3, float> left)
    {
        const float t = InteriorPlan.WallThickness;
        var wall = WallOf(face, h.RoofWidth, h.RoofDepth, h.TopHeight);
        float x = h.RoofWidth / 2;
        float Limit(float z) => MathF.Max(0, roof.UnderAt(x, z) - h.TopHeight);
        if (Limit(0) < 0.05f) return;
        var stuff = Stuff(h, h.Style.Gable, MathF.Max(1, Atlas.For(h.Style.Gable).Height), GableTint(h));
        var loft = h.Openings.Where(o => o.Face == face && o.Storey == h.Storeys).ToList();
        // Cut at the peak, and where a hip begins.
        float flat = MathF.Max(0, wall.Width / 2 - Limit(0) / h.Pitch);
        var part = new RuinWall(wall, t, loft.Select(o => Cut(o)), z => left(wall.At(z, 0)) - h.TopHeight, Limit, stuff.Crumble, Rng.Key(_seed, 60 + (int)face), _lod, 0, [0, flat, -flat]);
        part.Build(_b, stuff.Outside, stuff.Inside, stuff.Core);
        Dress(part, stuff.Crumble);
        if (_lod == 0) foreach (var o in loft) Frame(o, wall, part, t);
    }

    /// <summary>Posts last longer than what is between them.</summary>
    private void Posts(HallPlan h, Wall wall, Face face, int storey, float t, Func<float, float> top, List<Opening> holes, bool whole)
    {
        int bays = face is Face.Front or Face.Back ? h.BaysX : h.BaysZ;
        float half = wall.Width / 2, before = -1;
        for (int i = 0; i <= bays; i++)
        {
            float x = Math.Clamp(((float)i / bays - 0.5f) * wall.Width, -half + 0.1f, half - 0.1f);
            if (holes.Any(o => MathF.Abs(o.Along - x) < o.Width / 2 + 0.05f)) { continue; }
            if (_lod == 2 && i != 0 && i != bays) continue;
            float stands = MathF.Min(h.WallHeight, top(x) + 0.35f + 1.5f * Noise.Hash(i + (int)face * 9, storey, _seed));
            if (stands < 0.4f) { before = -1; continue; }
            _b.Box(Atlas.Wood, wall.At(x - 0.1f, 0, 0.05f), wall.At(x + 0.1f, stands, 0.05f), t);
            if (before >= h.WallHeight && stands >= h.WallHeight || whole && i > 0)
            {
                float from = i == 0 ? x : ((float)(i - 1) / bays - 0.5f) * wall.Width;
                _b.Box(Atlas.Wood, wall.At(MathF.Max(from, -half), h.WallHeight - 0.2f, 0.045f), wall.At(MathF.Min(x, half), h.WallHeight, 0.045f), t);
            }
            before = stands;
        }
    }

    /// <summary>What is left around a hole where a door or a window was.</summary>
    private void Frame(Opening o, Wall wall, RuinWall left, float t)
    {
        if (o.Kind == OpeningKind.Loop || Arched(o)) return;
        float x0 = o.Along - o.Width / 2, x1 = o.Along + o.Width / 2, top = o.Sill + o.Height;
        bool l = left.Solid(x0 - 0.1f, top), r = left.Solid(x1 + 0.1f, top);
        if (l) _b.Box(Atlas.Wood, wall.At(x0, o.Sill, 0.03f), wall.At(x0 + 0.07f, top, 0.03f), t + 0.06f);
        if (r) _b.Box(Atlas.Wood, wall.At(x1 - 0.07f, o.Sill, 0.03f), wall.At(x1, top, 0.03f), t + 0.06f);
        if (l && r) _b.Box(Atlas.Wood, wall.At(x0 - 0.12f, top - 0.02f, 0.035f), wall.At(x1 + 0.12f, top + 0.1f, 0.035f), t + 0.07f);
        // One shutter hangs on.
        if (!Worn || o.Kind != OpeningKind.ShutteredWindow || Noise.Hash((int)(o.Along * 10), (int)o.Face + o.Storey * 5, _seed) > 0.4f) return;
        Vector3 hinge = wall.At(x0, o.Sill, 0.04f), across = Vector3.Normalize(-wall.Right + wall.Out * 0.5f) * o.Width / 2, up = Vector3.Normalize(Y + wall.Right * 0.12f) * o.Height;
        _b.Picture(Atlas.Shutter, hinge + across, -across, up);
        _b.Picture(Atlas.Shutter, hinge, across, up);
    }

    // ---------------------------------------------------------------- floors and roofs

    private void Floor(HallPlan h, bool wing, Func<Vector3, float> left)
    {
        float x = h.Width / 2 - 0.1f, z = h.Depth / 2 - 0.1f, from = wing ? -h.Width / 2 - 0.1f : -x;
        if (Worn) { using (_b.Shade(0.6f)) _b.Panel(Atlas.Boards, new(from, InteriorPlan.FloorLift, z), X, -Z, x - from, z * 2); return; }
        // Earth, and grass where the light comes in.
        float cell = _lod == 0 ? 1.3f : _lod == 1 ? 2.2f : 4;
        int nx = Math.Max(1, (int)MathF.Round((x - from) / cell)), nz = Math.Max(1, (int)MathF.Round(2 * z / cell));
        Vector3 At(int i, int k) => new(from + (x - from) * i / nx, InteriorPlan.FloorLift + (i > 0 && i < nx && k > 0 && k < nz ? 0.12f * Noise.Hash(i, k, _seed) : 0), z - 2 * z * k / nz);
        float green = _plan.Decay == Decay.Ruined ? 0.35f : 0.68f;
        for (int i = 0; i < nx; i++)
            for (int k = 0; k < nz; k++)
            {
                var tile = Noise.Hash(i, k, _seed + 3) > green ? Atlas.Grass : Atlas.Soil;
                using (_b.Shade(0.8f + 0.2f * Noise.Hash(i, k, _seed + 4))) _b.Quad(At(i, k), At(i + 1, k), At(i + 1, k + 1), At(i, k + 1), tile.Uv(0, 0), tile.Uv(1, 0), tile.Uv(1, 1), tile.Uv(0, 1));
            }
    }

    /// <summary>Beams from front to back where both walls still carry them, and what lies on top of them.</summary>
    /// <param name="share">Of the boards that are left.</param>
    private void Joists(HallPlan h, float y, int storey, Func<Vector3, float> left, float share, Strip strip, float thick, Vector3 tint)
    {
        const float t = InteriorPlan.WallThickness;
        float jut = h.Jetty * Math.Min(storey, h.Storeys - 1), half = h.Width / 2 + jut - t, z = h.Depth / 2 + jut - t * 0.5f;
        int n = Math.Max(2, (int)MathF.Round(half * 2 / Rafters)), rows = Math.Max(2, (int)MathF.Round(z * 2 / 0.8f));
        bool Holds(int i) => (-half + 2 * half * i / n) is var x && left(new(x, 0, z)) >= y - 0.1f && left(new(x, 0, -z)) >= y - 0.1f && (_plan.Decay == Decay.Worn || Noise.Hash(i, storey, _seed + 21) > 0.2f);
        bool[] beams = [.. Enumerable.Range(0, n + 1).Select(Holds)];
        if (_lod < 2)
            for (int i = 0; i <= n; i++)
                if (beams[i] && (-half + 2 * half * i / n) is var x) _b.Beam(new(x, y - thick - 0.09f, -z), new(x, y - thick - 0.09f, z), X, 0.14f, 0.17f, false);
        bool Lies(int i, int k) => i >= 0 && i < n && k >= 0 && k < rows && beams[i] && beams[i + 1] && Noise.Fbm(i * 0.55f, k * 0.5f + storey * 5, _seed + 22, 2) * 0.8f + 0.5f + 0.25f * (Noise.Hash(i, k, _seed + 23) - 0.5f) < share;
        for (int i = 0; i < n; i++)
            for (int k = 0; k < rows; k++)
            {
                if (!Lies(i, k)) continue;
                Vector3 At(int a, int c, float lift) => new(-half + 2 * half * a / n, y - thick + lift, z - 2 * z * c / rows);
                Slab(strip, At, i, k, thick, Lies, (a, c) => strip.Uv(-half + 2 * half * a / n, 0.05f + 0.9f * c / rows), tint, true);
            }
    }

    /// <summary>One piece of a slab with all sides that can be seen. <paramref name="at"/> runs to the right with its first number and away with its second.</summary>
    private void Slab(Strip strip, Func<int, int, float, Vector3> at, int i, int k, float thick, Func<int, int, bool> lies, Func<int, int, Vector2> uv, Vector3 tint, bool right)
    {
        Vector3 a = at(i, k, thick), c = at(i + 1, k, thick), d = at(i + 1, k + 1, thick), e = at(i, k + 1, thick), a0 = at(i, k, 0.012f), c0 = at(i + 1, k, 0.012f), d0 = at(i + 1, k + 1, 0.012f), e0 = at(i, k + 1, 0.012f);
        void Quad(Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector2 up, Vector2 uq, Vector2 ur, Vector2 us) 
        {
            if (!right) (p, q, r, s, up, uq, ur, us) = (q, p, s, r, uq, up, us, ur);
            // Where two roofs meet, a piece can be folded.
            if (MeshBuilder.Twisted(p, q, r, s)) { _b.Triangle(p, q, r, up, uq, ur); _b.Triangle(p, r, s, up, ur, us); } else _b.Quad(p, q, r, s, up, uq, ur, us);
        }
        using (_b.Shade(tint * (0.88f + 0.24f * Noise.Hash(i, k, _seed + 31)))) Quad(a, c, d, e, uv(i, k), uv(i + 1, k), uv(i + 1, k + 1), uv(i, k + 1));
        if (_lod == 2) return;
        var boards = Atlas.Boards;
        using (_b.Shade(0.5f)) Quad(c0, a0, e0, d0, boards.Uv(1, 0), boards.Uv(0, 0), boards.Uv(0, 0.3f), boards.Uv(1, 0.3f));
        using var _ = _b.Shade(tint * 0.62f);
        void Edge(Vector3 p, Vector3 q, Vector3 r, Vector3 s) => Quad(p, q, r, s, strip.Uv(0, 0.02f), strip.Uv(1, 0.02f), strip.Uv(1, 0.09f), strip.Uv(0, 0.09f));
        if (!lies(i, k - 1)) Edge(a0, c0, c, a);
        if (!lies(i + 1, k)) Edge(c0, d0, d, c);
        if (!lies(i, k + 1)) Edge(d0, e0, e, d);
        if (!lies(i - 1, k)) Edge(e0, a0, a, e);
    }

    /// <summary>Rafters where the walls still carry them, and patches of the roof on top.</summary>
    private void Cover(HallPlan h, RoofShape roof, Func<Vector3, float> left)
    {
        var strip = Atlas.Roof(h.Style.Roof);
        float from = -roof.HalfLength, to = roof.HalfLength, high = h.TopHeight, slope = roof.HalfSpan * MathF.Sqrt(1 + h.Pitch * h.Pitch);
        // From far away, patches are twice as large.
        float coarse = _lod == 2 ? 2 : 1;
        int n = Math.Max(3, (int)MathF.Round((to - from) / Rafters / coarse)), rows = Math.Max(_lod == 2 ? 2 : 3, (int)MathF.Round(slope / 0.85f / coarse));
        float Along(int i) => from + (to - from) * i / n;
        bool Carried(int i, int side) => Math.Clamp(Along(i), -h.RoofWidth / 2 + 0.1f, h.RoofWidth / 2 - 0.1f) is var x && left(new(x, 0, side * h.RoofDepth / 2)) >= high - 0.05f;
        bool Pair(int i) => Carried(i, 1) && Carried(i, -1) && (Worn || i == 0 || i == n || Noise.Hash(i, 3, _seed + 41) > 0.22f);
        bool[] pairs = [.. Enumerable.Range(0, n + 1).Select(Pair)];
        var timber = Weathered * 0.85f;
        if (_lod < 2)
            using (_b.Shade(timber))
            {
                for (int i = 0; i <= n; i++)
                    foreach (int side in (int[])[1, -1])
                    {
                        // Without its partner a rafter still leans there for a while, broken off somewhere.
                        if (!pairs[i] && (!Carried(i, side) || Noise.Hash(i, side + 5, _seed + 42) < 0.45f)) continue;
                        float end = roof.UpTo(Along(i)) * (pairs[i] ? 1 : 0.35f + 0.4f * Noise.Hash(i, side + 7, _seed + 43));
                        if (end < 0.12f) continue;
                        Vector3 low = roof.Place(Along(i), 0.02f, side, 0), top = roof.Place(Along(i), end, side, 0), down = new(0, -0.08f, 0);
                        _b.Beam(low + down, top + down, X, 0.12f, 0.15f, _lod == 0);
                    }
                for (int i = 0; i < n; i++)
                    if (pairs[i] && pairs[i + 1] && roof.UpTo(Along(i)) > 0.98f && roof.UpTo(Along(i + 1)) > 0.98f)
                        _b.Beam(roof.Place(Along(i), 1, 1, 0) - Y * 0.1f, roof.Place(Along(i + 1), 1, 1, 0) - Y * 0.1f, Z, 0.14f, 0.2f, false);
            }
        float share = Worn ? 0.74f : 0.3f;
        foreach (int side in (int[])[1, -1])
        {
            float sheltered = Noise.Hash(side, 9, _seed) * 0.16f;
            bool Lies(int i, int k)
            {
                if (i < 0 || i >= n || k < 0 || k >= rows || !pairs[i] || !pairs[i + 1] || roof.UpTo((Along(i) + Along(i + 1)) / 2) < (k + 0.4f) / rows) return false;
                // Water gets in at the ridge, and holes grow from there.
                float wet = 0.5f + 0.75f * Noise.Fbm(i * 0.42f * coarse, k * 0.45f * coarse + side * 9, _seed + 44, 2) + 0.2f * (Noise.Hash(i, k + side * 40, _seed + 45) - 0.5f) + 0.16f * (k / (float)rows - 0.4f);
                return wet < share + sheltered;
            }
            Vector3 At(int i, int k, float lift) => roof.Place(Along(i), MathF.Min(k / (float)rows, roof.UpTo(Along(i))), side, lift);
            for (int i = 0; i < n; i++)
                for (int k = 0; k < rows; k++)
                    if (Lies(i, k)) Slab(strip, At, i, k, roof.Thickness, Lies, (a, c) => strip.Uv(Along(a) * side, c / (float)rows), h.Facade.Roof * Moss, side > 0);
        }
    }

    /// <summary>The chimney, which is often the last thing to stand.</summary>
    private void Stack(HallPlan h, Func<Vector3, float> left)
    {
        if (h.ChimneyX is not { } x || h.Style.Flue is FlueKind.Pipe) return;
        float full = h.RidgeHeight + h.Style.RoofThickness + (h.Style.ChimneyTop ?? 0.75f), top = Worn ? full : full * (_plan.Decay == Decay.Broken ? 0.86f : 0.5f + 0.3f * Noise.Hash(1, 1, _seed)), breast = MathF.Min(1.55f, top);
        _b.Box(Atlas.Stone, new(x - 0.62f, 0, -0.5f), new(x + 0.62f, breast, 0.5f));
        _b.Picture(Atlas.Dark, new(x - 0.38f, 0.12f, 0.505f), X * 0.76f, Y * 0.85f);
        // The last courses are gone on one side.
        _b.Box(Atlas.Stone, new(x - 0.36f, breast, -0.36f), new(x + 0.36f, top - 0.35f, 0.36f));
        _b.Box(Atlas.Stone, new(x - 0.36f, top - 0.35f, -0.36f), new(x + (Worn ? 0.36f : 0.05f), top, Worn ? 0.36f : 0.2f));
    }

    // ---------------------------------------------------------------- what has fallen

    private void Rubble(HallPlan h, bool wing, Func<Vector3, float> left)
    {
        if (_lod == 2) return;
        var rng = new Rng(Rng.Key(_seed, wing ? 71 : 70));
        var kind = h.WallsOf(0);
        bool wood = kind is WallKind.Logs or WallKind.Boards;
        var strip = kind == WallKind.Stone || _plan.Kind == BuildingKind.Keep ? Atlas.Stone : kind == WallKind.Plaster ? Atlas.Stone : Atlas.For(kind);
        float x = h.Width / 2 - 0.75f, z = h.Depth / 2 - 0.75f;
        int count = (int)(2 + h.Width * h.Depth / 11);
        // Where people come in, from outside or from the next room.
        Opening[] ways = [.. h.Openings.Where(o => o.Storey == 0 && o.Sill < 0.1f), .. wing ? [new Opening(Face.Left, 0, 0, 0, 1.1f, 2, OpeningKind.Door)] : _plan.Kind == BuildingKind.Chapel ? [new Opening(Face.Right, 0, 0, 0, 1.1f, 2, OpeningKind.Door)] : h.Wings.Select(Passage)];
        for (int i = 0; i < count; i++)
        {
            var at = new Vector3(rng.Range(-x, x), 0.02f, rng.Range(-z, z));
            // Heaps lie against the walls they came from.
            if (rng.Chance(0.7f)) { if (rng.Chance(z / (x + z))) at.X = rng.Chance(0.5f) ? x : -x; else at.Z = rng.Chance(0.5f) ? z : -z; }
            if (_plan.Hall.Openings.Where(o => o.Sill == 0).Any(o => MathF.Abs(o.Along - at.X) < 1.1f && at.Z > 0) || InTheWay(at, 1.1f, 1.7f)) continue;
            float r = rng.Range(0.5f, 1.05f), high = r * rng.Range(0.32f, 0.55f);
            if (!wood) Heap(_b, strip, at, r, high, Rng.Key(_seed, 200 + i), _lod);
        }
        int beams = h.Style.Walls == WallKind.Stone && h.Style.Flat ? 1 : wood ? 5 : 3;
        for (int i = 0; i < beams + (int)(h.Width / 4); i++)
        {
            float length = rng.Range(1.4f, MathF.Min(3.4f, h.Depth * 0.7f)), yaw = rng.Range(0, MathF.PI), reach = length / 2;
            Vector3 at = new(rng.Range(-1, 1) * MathF.Max(0, x + 0.4f - reach), 0, rng.Range(-1, 1) * MathF.Max(0, z + 0.4f - reach)), way = new Vector3(MathF.Cos(yaw), 0, MathF.Sin(yaw)) * reach;
            float lifted = rng.Range(0.1f, 0.75f);
            bool Blocks(Vector3 middle) => Enumerable.Range(0, 13).Any(k => InTheWay(middle + way * (k / 6f - 1), 0.55f, 1.4f));
            // One that fell into a doorway was pulled aside, or carried off.
            if (Blocks(at)) at = new(-at.X, 0, -at.Z);
            if (Blocks(at)) continue;
            using (_b.Shade(0.75f)) _b.Beam(at - way + Y * 0.1f, at + way + Y * lifted, Y, 0.15f, 0.15f);
        }

        bool InTheWay(Vector3 p, float beside, float inside) => ways.Any(o => WallOf(o.Face, h.Width, h.Depth, 0) is var wall && p - wall.At(o.Along, 0) is var d && MathF.Abs(Vector3.Dot(d, wall.Right)) < beside && Vector3.Dot(d, wall.Out) > -inside);
    }

    /// <summary>A low heap of what a wall was made of, with a few larger pieces on it.</summary>
    internal static void Heap(MeshBuilder b, Strip strip, Vector3 at, float radius, float height, ulong seed, int lod, Vector3? tint = null)
    {
        int sides = lod == 0 ? 8 : 5;
        using var _ = b.Shade((tint ?? Vector3.One) * 0.85f);
        Vector3 Rim(int i) { i %= sides; float a = MathF.Tau * i / sides, r = radius * (0.75f + 0.45f * Noise.Hash(i, 1, seed)); return at + new Vector3(MathF.Sin(a) * r, -0.03f, MathF.Cos(a) * r); }
        Vector3 Mid(int i) { i %= sides; float a = MathF.Tau * i / sides, r = radius * (0.35f + 0.25f * Noise.Hash(i, 2, seed)); return at + new Vector3(MathF.Sin(a) * r, height * (0.55f + 0.4f * Noise.Hash(i, 3, seed)), MathF.Cos(a) * r); }
        var top = at + Y * height;
        for (int i = 0; i < sides; i++)
        {
            float u = i * 0.6f;
            using (b.Shade(0.85f + 0.3f * Noise.Hash(i, 4, seed)))
            {
                b.Quad(Rim(i), Rim(i + 1), Mid(i + 1), Mid(i), strip.Uv(u, 0.1f), strip.Uv(u + 0.6f, 0.1f), strip.Uv(u + 0.5f, 0.45f), strip.Uv(u + 0.1f, 0.45f));
                b.Triangle(Mid(i), Mid(i + 1), top, strip.Uv(u, 0.45f), strip.Uv(u + 0.5f, 0.45f), strip.Uv(u + 0.25f, 0.7f));
            }
        }
        if (lod > 0) return;
        var rng = new Rng(seed);
        for (int i = 0; i < 4; i++)
        {
            float a = rng.Range(0, MathF.Tau), r = radius * rng.Range(0.3f, 1.05f);
            var half = new Vector3(rng.Range(0.1f, 0.24f), rng.Range(0.07f, 0.14f), rng.Range(0.09f, 0.17f));
            using (b.Push(Matrix4x4.CreateFromYawPitchRoll(rng.Range(0, MathF.Tau), rng.Signed() * 0.4f, rng.Signed() * 0.4f) * Matrix4x4.CreateTranslation(at + new Vector3(MathF.Sin(a) * r, height * MathF.Max(0.08f, 0.85f - r / radius * 0.75f), MathF.Cos(a) * r)))) b.Box(strip, -half, half, Sides.All);
        }
    }

    // ---------------------------------------------------------------- round and tall ones

    private void Hut(HallPlan h)
    {
        const int n = HutMesher.Sides;
        const float t = InteriorPlan.WallThickness;
        var stuff = Stuff(h, h.Style.Walls, h.WallHeight, OuterTint(h, 0));
        float r = h.Width / 2;
        bool[] stands = new bool[n];
        for (int i = 0; i < n; i++)
        {
            var wall = HutMesher.Side(i, r);
            var holes = h.Openings.Where(o => HutMesher.Side(o.Face) == i).ToList();
            var left = new RuinWall(wall, t, holes.Select(o => Cut(o, h.WallHeight - 0.05f)), x => wall.At(x, 0) is var p ? _fall.At(new(p.X, p.Z)) : 0, _ => h.WallHeight, stuff.Crumble, Rng.Key(_seed, i), _lod);
            left.Build(_b, stuff.Outside, stuff.Inside, stuff.Core, !left.Whole);
            Dress(left, stuff.Crumble);
            stands[i] = left.Whole;
            if (_lod == 0) foreach (var o in holes) Frame(o, wall, left, t);
            left.Ivy(_b, _leaf, Rng.Key(_seed, 40 + i), Worn ? 0.35f : 0.5f, _lod);
        }
        Floor(h with { Width = h.Width * 0.7f, Depth = h.Width * 0.7f }, false, _ => 0);
        if (_plan.Decay < Decay.Ruined)
        {
            float eave = r + h.Style.Overhang, thick = h.Style.RoofThickness;
            var strip = Atlas.Roof(h.Style.Roof);
            float reach = MathF.Min(1, eave * MathF.Sqrt(1 + h.Pitch * h.Pitch) / strip.Height);
            const int rows = 5;
            Vector2 At(float s, float lift) => new(eave * (1 - s), HutMesher.Under(h, eave * (1 - s)) + lift);
            bool Lies(int i, int k) => (i + n) % n is var at && k >= 0 && k < rows && stands[at] && Noise.Hash(at / 2, k / 2, _seed + 51) * 0.55f + Noise.Hash(at, k, _seed + 52) * 0.3f + 0.12f * k / rows < (Worn ? 0.56f : 0.24f);
            for (int i = 0; i < n; i++)
            {
                if (!stands[i]) continue;
                var side = HutMesher.Side(i, 1).Out;
                Vector3 On(float s) => At(s, -0.07f) is var p ? side * p.X + Y * p.Y : default;
                if (_lod < 2) _b.Beam(On(0.02f), On(Worn || i % 3 > 0 ? 0.98f : 0.6f), Vector3.Cross(side, Y), 0.09f, 0.09f, false);
                for (int k = 0; k < rows; k++)
                {
                    if (!Lies(i, k)) continue;
                    float a = k / (float)rows, c = MathF.Min(0.985f, (k + 1f) / rows);
                    using (_b.Shade(h.Facade.Roof * Moss * (0.9f + 0.2f * Noise.Hash(i, k, _seed + 53)))) HutMesher.Band(_b, strip, i, At(a, thick), At(c, thick), a * reach, c * reach);
                    using (_b.Shade(0.5f)) HutMesher.Band(_b, Atlas.Boards, i, At(c, 0.01f), At(a, 0.01f), 0, 0.3f);
                    if (_lod == 2) continue;
                    using var _ = _b.Shade(h.Facade.Roof * Moss * 0.62f);
                    if (!Lies(i, k - 1)) HutMesher.Band(_b, strip, i, At(a, 0.01f), At(a, thick), 0, 0.07f);
                    if (!Lies(i, k + 1)) HutMesher.Band(_b, strip, i, At(c, thick), At(c, 0.01f), 0, 0.07f);
                    foreach (int s in (int[])[1, -1])
                    {
                        if (Lies(i + s, k)) continue;
                        Vector3 Rim(float share, float lift) => At(share, lift) is var p ? HutMesher.Side(i, p.X, p.Y) is var w ? w.At(s * w.Width / 2, 0) : default : default;
                        Vector3 p0 = Rim(a, 0.01f), p1 = Rim(c, 0.01f), p2 = Rim(c, thick), p3 = Rim(a, thick);
                        if (s > 0) _b.Quad(p0, p1, p2, p3, strip.Uv(0, 0.02f), strip.Uv(1, 0.02f), strip.Uv(1, 0.09f), strip.Uv(0, 0.09f)); else _b.Quad(p1, p0, p3, p2, strip.Uv(1, 0.02f), strip.Uv(0, 0.02f), strip.Uv(0, 0.09f), strip.Uv(1, 0.09f));
                    }
                }
            }
        }
        if (_plan.Decay > Decay.Worn) Rubble(h with { Width = h.Width * 0.72f, Depth = h.Width * 0.72f }, false, _ => 0);
    }

    /// <summary>A chapel's tower: four walls, with its spire as long as it is only worn.</summary>
    private void Belfry()
    {
        var h = _plan.Hall;
        float t = 0.35f, wide = _plan.TowerWidth, height = _plan.TowerHeight, half = wide / 2, spire = MathF.Min(3.2f, h.WallHeight);
        var strip = TowerWalls(h.Style);
        var stuff = Stuff(h, strip == Atlas.Stone ? WallKind.Stone : strip == Atlas.Boards ? WallKind.Boards : h.Style.Walls is WallKind.Clay ? WallKind.Clay : WallKind.Plaster, height, strip == Atlas.Boards ? Vector3.One : h.Facade.Walls);
        // It falls on its own.
        var fall = new Collapse(_plan.Decay, Rng.Key(_seed, 5), new(half), _plan.Decay == Decay.Ruined ? 5 : height * 0.85f);
        using (_b.Push(Matrix4x4.CreateTranslation(0, 0, TowerZ(_plan))))
        {
            foreach (var face in Enum.GetValues<Face>())
            {
                var wall = WallOf(face, wide, wide, 0);
                var part = face is Face.Right or Face.Left ? wall with { Width = wide - 2 * t } : wall;
                var holes = new List<Opening> { new(face, 0, 0, height - 1.75f, 1.2f, 1.2f, OpeningKind.Loft) };
                if (face == Face.Front) { holes.Add(new(face, 0, 0, 0, 1.3f, _arched > 0 ? 2.75f : 2.4f, OpeningKind.Door)); if (_style.Crosses) holes.Add(new(face, 0, 0, 3.6f, 0.8f, 1.5f, OpeningKind.Window)); }
                if (face == Face.Back) holes.Add(new(face, 0, 0, 0, 1.1f, PassageHeight, OpeningKind.Door));
                float limit = Worn ? spire : height;
                var left = new RuinWall(part, t, holes.Where(o => o.Sill < limit).Select(o => Cut(o)), x => wall.At(x, 0, -t / 2) is var p ? fall.At(new(p.X, p.Z)) : 0, _ => limit, stuff.Crumble, Rng.Key(_seed, 80 + (int)face), _lod);
                left.Build(_b, stuff.Outside, stuff.Inside, stuff.Core);
                Dress(left, stuff.Crumble);
                if (_lod == 0) foreach (var o in holes.Where(o => o.Sill < 0.1f)) Frame(o, wall, left, t);
                left.Ivy(_b, _leaf, Rng.Key(_seed, 90 + (int)face), Worn ? 0.45f : 0.62f, _lod);
            }
            using (_b.Shade(0.6f)) _b.Panel(Atlas.Stone, new(-half + 0.1f, InteriorPlan.FloorLift, half - 0.1f), X, -Z, wide - 0.2f, wide - 0.2f);
            if (!Worn && _lod < 2) Heap(_b, strip == Atlas.Boards ? Atlas.Boards : Atlas.Stone, new(half - 0.95f, 0.02f, -half + 0.95f), 0.8f, 0.5f, _seed, _lod);
        }
        if (Worn) Tower(_b, _plan, _style, _lod, spire);
    }

    /// <summary>A tower mill without cap and sails.</summary>
    private void MillTower()
    {
        const float height = 8, r = 2.95f, t = 0.45f;
        const int n = HutMesher.Sides;
        _b.Lathe([new(3.1f, -BuildingPlan.FoundationDepth), new(3.1f, 0)], n, Atlas.Stone);
        _b.Lathe([new(3.1f, 0), new(2, 0.02f)], n, Atlas.Stone);
        _b.Lathe([new(2.7f, 0.03f), new(0, 0.05f)], n, Atlas.Soil);
        var fall = new Collapse(_plan.Decay, _seed, new(r), _plan.Decay == Decay.Ruined ? 6 : height);
        Skin plaster = Skins.Of(Atlas.Wall), stone = Skins.Of(Atlas.Stone);
        Skin outside = (b, o, right, up, s) => { if (s[0].Y < 1.55f) stone(b, o, right, up, s); else plaster(b, o, right, up, s); };
        int mark = _b.Mark;
        for (int i = 0; i < n; i++)
        {
            var wall = HutMesher.Side(i, r);
            Hole[] holes = i switch { 0 => [new(-0.55f, 0.55f, 0, 2.1f), new(-0.4f, 0.4f, 4.4f, 5.3f)], 3 => [new(-0.4f, 0.4f, 2.6f, 3.5f)], 9 => [new(-0.4f, 0.4f, 5.4f, 6.3f)], _ => [] };
            float Top(float x) => wall.At(x, 0) is var p ? fall.At(new(p.X, p.Z)) : 0;
            var low = new RuinWall(wall, t, holes.Where(h => h.Y0 < 1.6f), Top, _ => 1.6f, Crumble.Steps, Rng.Key(_seed, i), _lod);
            low.Build(_b, stone, stone.Tinted(new(0.8f)), stone.Tinted(new(0.85f)), !low.Whole);
            // The same strips go on above, as far as they stand.
            var high = new RuinWall(wall, t, holes, Top, _ => height, Crumble.Steps, Rng.Key(_seed, i), _lod, 1.6f);
            high.Build(_b, outside, stone.Tinted(new(0.8f)), stone.Tinted(new(0.85f)), true);
            Dress(high.Whole ? low : high, Crumble.Steps);
            low.Ivy(_b, _leaf, Rng.Key(_seed, 40 + i), 0.55f, _lod);
        }
        // Mills get narrower towards the top.
        _b.Reshape(mark, p => { float s = 1 - 0.27f * MathF.Max(0, p.Y) / height; return new(p.X * s, p.Y, p.Z * s); });
        if (_lod < 2) for (int i = 0; i < 4; i++) Heap(_b, Atlas.Stone, new Vector3(MathF.Sin(i * 1.4f + 1), 0, MathF.Cos(i * 1.4f + 1)) * 1.6f + Y * 0.04f, 0.75f, 0.4f, Rng.Key(_seed, 300 + i), _lod);
    }
}

internal static class RuinShapes
{
    /// <summary>A timber through a wall: from its lower left to its upper right corner on the outside, going back by <paramref name="deep"/>.</summary>
    public static void Box(this MeshBuilder b, Strip s, Vector3 low, Vector3 high, float deep)
    {
        var flat = (high - low) with { Y = 0 };
        float wide = flat.Length(), tall = high.Y - low.Y;
        if (wide < 0.01f || tall < 0.01f) return;
        Vector3 right = flat / wide, up = Vector3.UnitY, back = -Vector3.Cross(right, up), a = low, c = low + right * wide;
        bool post = tall > wide;
        void Face(Vector3 o, Vector3 r, Vector3 u)
        {
            float w = r.Length(), h = u.Length();
            // Grain runs along the longer side.
            if (h >= w) b.Quad(o, o + r, o + r + u, o + u, s.Uv(0, 0), s.Uv(0, 1), s.Uv(h, 1), s.Uv(h, 0)); else b.Quad(o, o + r, o + r + u, o + u, s.Uv(0, 0), s.Uv(w, 0), s.Uv(w, 1), s.Uv(0, 1));
        }
        Vector3 across = right * wide, rise = up * tall, d = back * deep;
        Face(a, across, rise); Face(c + d, -across, rise); Face(c, d, rise); Face(a + d, -d, rise); Face(a + rise, across, d); Face(a + d, across, -d);
    }
}
