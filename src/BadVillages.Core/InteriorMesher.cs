using System.Numerics;
using static BadVillages.Core.BuildingMesher;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>Turns an <see cref="InteriorPlan"/> and its building into triangles. The outside matches <see cref="BuildingMesher"/> at level 0.</summary>
internal sealed partial class InteriorMesher(InteriorPlan plan, BuildingStyle style)
{
    private const float Lift = InteriorPlan.FloorLift, Slab = 0.1f, Proud = 0.09f, DoorFrame = 0.11f;

    /// <summary>A rectangle in a wall: metres from its middle, and heights.</summary>
    private readonly record struct Hole(float X0, float X1, float Y0, float Y1);

    private readonly HallPlan _hall = plan.Hall;
    /// <summary>Thickness of the outer walls.</summary>
    private readonly float T = plan.Hall.Thickness;
    private readonly KeepMesher? _keep = plan.Building.Kind == BuildingKind.Keep ? new(plan.Building, style) : null;
    private bool IsChapel => plan.Building.Kind == BuildingKind.Chapel;
    public Matrix4x4 ToBuilding => IsChapel ? ChapelHall(plan.Building) : HallAt(plan.Building);
    private Strip Walls => Atlas.For(_hall.Style.Walls);
    private float InnerTop => plan.OpenRoof ? T * _hall.Pitch : 0;

    /// <param name="hearth">Whether the fire on the ground floor is part of its storey. <see cref="Fireside"/> has it on its own.</param>
    public List<InteriorPart> Parts(bool hearth = true)
    {
        var parts = new List<InteriorPart>();
        for (int storey = 0; storey < _hall.Storeys; storey++)
        {
            var b = new MeshBuilder { Detail = plan.Building.Detail };
            if (storey == 0)
            {
                if (IsChapel) { ChapelPlinths(b, plan.Building, 0); EntranceRoom(b); }
                else if (_hall.Round) HutMesher.Plinth(b, _hall, 0);
                else if (_keep is not null) _keep.Foundation(b, 0);
                else if (Blocks) using (b.Push(ToBuilding)) BlockMesher.Plinths(b, _hall, 0);
                else using (b.Push(ToBuilding)) { Plinth(b, new Vector2(_hall.Width, _hall.Depth) / 2 + new Vector2(BuildingPlan.PlinthMargin), 0); WingPlinths(b, _hall, 0); FrontMesher.Deck(b, _hall, 0); }
                if (_hall.Porch) using (b.Push(IsChapel ? Matrix4x4.Identity : ToBuilding)) PorchFloor(b, _hall);
                FacadeMesher.Sign(b, plan.Building, 0);
                if (plan.Building.Kind == BuildingKind.Warehouse) using (b.Push(ToBuilding)) PortMesher.Hoist(b, plan.Building, 0);
                if (!_hall.Round && !IsChapel && _keep is null && !Blocks) using (b.Push(ToBuilding)) { LonghouseMesher.Props(b, _hall, 0); LonghouseMesher.Shields(b, _hall, 0); }
            }
            if (_hall.Round) RoundRoom(b, hearth);
            else using (b.Push(ToBuilding))
            {
                Storey(b, storey, hearth);
                if (Blocks) { for (int i = 1; storey == 0 && i <= _hall.Wings.Count; i++) using (b.Push(_hall.Wings[i - 1].ToMain(_hall))) { int mark = b.Mark; BlockWalls(b, i); LeanOut(b, mark, _hall.Wings[i - 1].Hall); } }
                else if (storey == 0) foreach (var wing in _hall.Wings) using (b.Push(wing.ToMain(_hall))) WingRoom(b, wing);
            }
            parts.Add(new InteriorPart("Storey" + storey, storey, b.Build()));
        }
        var roof = new MeshBuilder { Detail = plan.Building.Detail };
        if (_hall.Round) RoundRoof(roof);
        else if (_keep is not null)
        {
            var hatch = plan.To(_hall.Storeys);
            Ceiling(roof, InteriorPlan.Inside(_hall, _hall.Storeys - 1), _hall.TopHeight - Slab, hatch?.Hole);
            _keep.Crown(roof, 0, hatch?.Hole);
            if (hatch is not null) StairHole(roof, hatch, _hall.TopHeight);
        }
        else using (roof.Push(ToBuilding))
        {
            Roof(roof);
            foreach (var (wing, i) in _hall.Wings.Select((w, i) => (w, i + 1)))
            {
                using (roof.Push(wing.ToMain(_hall))) if (Blocks) BlockMesher.Roof(roof, _hall, i, 0); else WingRoof(roof, wing, _hall, 0);
                using (roof.Shade(0.75f)) if (wing.Inside(_hall) is var r) roof.Panel(Atlas.Boards, new(r.MinX, _hall.WallHeight - Slab, r.MinZ), Vector3.UnitX, Vector3.UnitZ, r.Width, r.Depth, r.MinX);
            }
        }
        if (IsChapel)
        {
            float half = plan.Building.TowerWidth / 2, z = TowerZ(plan.Building);
            Tower(roof, plan.Building, style, 0, _hall.WallHeight);
            Ceiling(roof, new Rect(-half + T, z - half, half - T, z + half - T), _hall.WallHeight - Slab);
        }
        parts.Add(new InteriorPart("Roof", _hall.Storeys, roof.Build()));
        return parts;
    }

    // ---------------------------------------------------------------- walls

    private Wall InnerOf(Wall w) => new(w.Origin - w.Out * T, -w.Right, -w.Out, w.Width - 2 * T);

    /// <summary>The hole an opening leaves in the wall, or null if it stays shut. Windows keep their frame inside the hole, doors get theirs around it.</summary>
    private static Hole? HoleOf(Opening o) => o.Kind switch
    {
        OpeningKind.Loft or OpeningKind.ChapelWindow => null,
        OpeningKind.Window or OpeningKind.ShutteredWindow => new Hole(o.Along - o.Width * 0.37f, o.Along + o.Width * 0.37f, o.Sill + o.Height * 0.13f, o.Sill + o.Height * 0.87f),
        _ => new Hole(o.Along - o.Width / 2, o.Along + o.Width / 2, o.Sill, o.Sill + o.Height),
    };

    private void Storey(MeshBuilder b, int storey, bool withHearth)
    {
        var h = _hall;
        float width = h.Width + storey * h.Jetty * 2, depth = h.Depth + storey * h.Jetty * 2, floor = storey * h.WallHeight;
        int mark = b.Mark;
        if (Blocks && storey == 0) BlockWalls(b, 0);
        else foreach (var face in Enum.GetValues<Face>())
        {
            var wall = WallOf(face, width, depth, floor);
            var here = h.Openings.Where(o => o.Face == face && o.Storey == storey).ToList();
            var holes = here.Select(HoleOf).OfType<Hole>().ToList();
            var niches = here.Where(o => o.Kind == OpeningKind.ChapelWindow).ToList();
            bool arch = IsChapel && face == Face.Right;
            if (arch) holes.Add(new Hole(-InteriorPlan.ArchWidth / 2, InteriorPlan.ArchWidth / 2, 0, InteriorPlan.ArchHeight));
            // Doorways into the wings. Along the back and the right wall, seen from outside, X and Z count down.
            var ways = storey > 0 ? [] : plan.Passages.Where(p => h.Wings[p.Wing].Side == face).Select(p => face is Face.Front or Face.Left ? p.At : -p.At)
                .Select(at => new Hole(at - InteriorPlan.DoorwayWidth / 2, at + InteriorPlan.DoorwayWidth / 2, 0, MathF.Min(InteriorPlan.DoorwayHeight, h.WallHeight - 0.12f))).ToList();
            holes.AddRange(ways);
            if (_keep is not null) _keep.Wall(b, wall, storey, [.. holes.Select(o => new Vector4(o.X0, o.X1, o.Y0, o.Y1))], 0);
            else using (b.Shade(OuterTint(h, storey))) Sheet(b, Atlas.For(h.WallsOf(storey)), wall, 0, h.WallHeight, h.WallHeight, holes, (int)face * 1.7f + storey);
            float top = h.WallHeight + (face is Face.Front or Face.Back ? InnerTop : 0);
            using (b.Shade(0.94f)) Sheet(b, Walls, InnerOf(wall), 0, top, top, [.. holes.Select(Mirror), .. niches.Select(o => new Hole(-o.Along - o.Width / 2, -o.Along + o.Width / 2, o.Sill, o.Sill + o.Height))], (int)face * 2.3f + storey);
            if (_keep is null && h.WallsOf(storey) is (WallKind.Timber or WallKind.Boards)) Frame(b, arch ? h with { Openings = [.. h.Openings, new Opening(face, 0, 0, 0, InteriorPlan.ArchWidth, InteriorPlan.ArchHeight, OpeningKind.Door)] }
                : ways.Count > 0 ? h with { Openings = [.. h.Openings, .. ways.Select(w => new Opening(face, 0, (w.X0 + w.X1) / 2, 0, w.X1 - w.X0, w.Y1, OpeningKind.Door))] } : h, wall, face, storey, face is Face.Front or Face.Back ? h.BaysX : h.BaysZ, 0, true);
            if (h.Style.Walls == WallKind.Logs && _keep is null) LogCorners(b, wall, h.WallHeight);
            if (_keep is null) WallDetail.Dress(b, h, wall, face, storey, [.. ways.Select(w => new Vector4(w.X0, w.X1, w.Y0, w.Y1)), .. arch ? [new Vector4(-InteriorPlan.ArchWidth / 2, InteriorPlan.ArchWidth / 2, 0, InteriorPlan.ArchHeight)] : Array.Empty<Vector4>()]);
            foreach (var o in here) OpenUp(b, o, wall, h.Facade);
            if (arch) Reveal(b, wall, holes[^1], 0, false);
            foreach (var way in ways) Reveal(b, wall, way, 0, false);
        }
        _keep?.Dress(b, storey, 0);
        var inside = InteriorPlan.Inside(h, storey);
        using (b.Shade(_keep is null ? 1 : 0.35f)) Ring(b, Rect.Around(Vector2.Zero, new Vector2(width, depth) / 2), inside, floor + h.WallHeight, true, _keep is null ? Atlas.PlainWood : Atlas.Lime);
        LeanOut(b, mark, h);
        if (storey > 0)
        {
            // Under the jetty, then the ceiling of the room below with the hole for the stair.
            using (b.Shade(0.45f)) Ring(b, Rect.Around(Vector2.Zero, new Vector2(width, depth) / 2), Rect.Around(Vector2.Zero, new Vector2(width / 2 - h.Jetty, depth / 2 - h.Jetty)), floor, false, Atlas.PlainWood);
            Ceiling(b, InteriorPlan.Inside(h, storey - 1), floor - Slab, plan.To(storey)?.Hole);
            if (plan.To(storey) is { } s) StairHole(b, s, floor);
        }
        foreach (var room in plan.Rooms.Where(r => r.Storey == storey && r.Use != RoomUse.Entrance)) Floor(b, room, plan.To(storey)?.Hole);
        foreach (var p in plan.Partitions.Where(p => p.Storey == storey)) Between(b, p);
        foreach (var (_, way) in plan.Doorways().Where(d => d.Storey == storey))
            b.Quad(new(way.MinX, floor + Lift, way.MaxZ), new(way.MaxX, floor + Lift, way.MaxZ), new(way.MaxX, floor + Lift, way.MinZ), new(way.MinX, floor + Lift, way.MinZ),
                Atlas.PlainWood.Uv(0, 0), Atlas.PlainWood.Uv(1, 0), Atlas.PlainWood.Uv(1, 1), Atlas.PlainWood.Uv(0, 1));
        if (plan.Hearth is not null && (withHearth || storey > 0)) HearthOn(b, storey);
        if (plan.To(storey + 1) is { } stair) Stairs(b, stair);
    }

    /// <summary>The fire on the ground floor by itself, in the building's coordinates. Together with parts made without it, it is the same as parts made with it.</summary>
    public MeshData? Fireside()
    {
        if (plan.Hearth is null) return null;
        var b = new MeshBuilder { Detail = plan.Building.Detail };
        if (_hall.Round) RoundFire(b); else using (b.Push(ToBuilding)) HearthOn(b, 0);
        return b.Build();
    }

    /// <summary>What it is, where its flames are, and where its chimney goes on, both in the plan's coordinates.</summary>
    public (string Type, string[] Tags, Vector3 Flames, Vector3? Chimney) AboutFireside()
    {
        var hearth = plan.Hearth!;
        var c = hearth.Area.Center;
        if (_hall.Round || _hall.ChimneyX is null) return ("fire_pit", ["stone", "iron"], new(c.X, 0.3f, c.Y), null);
        // The chimney goes on above the ceiling, or in the open where there is none.
        Vector3 chimney = new(hearth.ChimneyX, _hall.WallHeight - (plan.OpenRoof ? 0 : Slab), 0);
        // Metres from the back, as below.
        Vector3 In(float deep, float y) => new((hearth.Mouth > 0 ? hearth.Area.MinX : hearth.Area.MaxX) + deep * hearth.Mouth, y, 0);
        float length = hearth.Area.Width;
        return plan.Building.Kind == BuildingKind.Smithy ? ("forge", ["stone", "smith"], In(length * 0.55f, 0.95f), chimney)
            : style.Stove ? ("stove", ["plaster", "stone"], In(length - 0.27f, 0.62f), chimney)
            : Look == HearthKind.Clay ? ("stove", ["clay", "low"], In(length - 0.25f, 0.3f), chimney) : Look == HearthKind.Iron ? ("stove", ["iron"], In(IronAt(length) + 0.3f, 0.55f), chimney) : ("fireplace", ["stone", "plaster"], In(length * 0.55f, 0.45f), chimney);
    }

    private HearthKind Look => plan.Set?.Hearth ?? HearthKind.Open;
    /// <summary>How far an iron stove stands from the back of its place.</summary>
    private static float IronAt(float length) => length - 0.48f;

    private void HearthOn(MeshBuilder b, int storey)
    {
        var hearth = plan.Hearth!;
        float floor = storey * _hall.WallHeight, top = floor + _hall.WallHeight;
        if (_hall.ChimneyX is null) LonghouseMesher.LongFire(b, hearth.Area, Lift);
        else if (plan.Building.Kind == BuildingKind.Smithy) Forge(b, hearth);
        else if (storey == 0) Fireplace(b, hearth);
        else b.Box(Atlas.Lime, new(hearth.ChimneyX - 0.36f, floor, -0.36f), new(hearth.ChimneyX + 0.36f, top, 0.36f), Sides.Around);
        // Only seen while the storey above is hidden.
        if (_hall.ChimneyX is not null) b.Box(Atlas.Dark, new(hearth.ChimneyX - 0.36f, floor, -0.36f), new(hearth.ChimneyX + 0.36f, storey == 0 && !plan.OpenRoof ? top - Slab : top, 0.36f), Sides.Top);
    }

    /// <summary>The walls of a wing, in its own coordinates. Its floor is laid with the other rooms'.</summary>
    private void WingRoom(MeshBuilder b, Wing wing)
    {
        var h = wing.Hall;
        int mark = b.Mark;
        foreach (var face in (Face[])[Face.Right, Face.Front, Face.Back])
        {
            var wall = WallOf(face, h.Width, h.Depth, 0);
            var here = h.Openings.Where(o => o.Face == face).ToList();
            var holes = here.Select(HoleOf).OfType<Hole>().ToList();
            using (b.Shade(OuterTint(h, 0))) Sheet(b, Atlas.For(h.Style.Walls), wall, 0, h.WallHeight, h.WallHeight, holes, (int)face * 1.3f + 0.6f);
            // The long walls run on to the hall, so only their far end is cut short by a corner.
            var inner = InnerOf(wall);
            float shift = 0;
            if (face != Face.Right)
            {
                shift = face == Face.Front ? -T / 2 : T / 2;
                inner = inner with { Origin = inner.Origin + wall.Right * shift, Width = wall.Width - T };
            }
            using (b.Shade(0.94f)) Sheet(b, Walls, inner, 0, h.WallHeight, h.WallHeight, [.. holes.Select(o => new Hole(-o.X1 + shift, -o.X0 + shift, o.Y0, o.Y1))], (int)face * 1.9f + 0.4f);
            if (h.Style.Walls is WallKind.Timber or WallKind.Boards) Frame(b, h, wall, face, 0, face == Face.Right ? h.BaysZ : h.BaysX, 0, true);
            if (h.Style.Walls == WallKind.Logs) LogCorners(b, wall, h.WallHeight, FreeEnds(face));
            WallDetail.Dress(b, h, wall, face, 0, only: FreeEnds(face));
            foreach (var o in here) OpenUp(b, o, wall, h.Facade);
        }
        Ring(b, new Rect(-h.Width / 2, -h.Depth / 2, h.Width / 2, h.Depth / 2), new Rect(-h.Width / 2, -h.Depth / 2 + T, h.Width / 2 - T, h.Depth / 2 - T), h.WallHeight, true, Atlas.PlainWood);
        LeanOut(b, mark, h, true);
    }

    private static Hole Mirror(Hole o) => new(-o.X1, -o.X0, o.Y0, o.Y1);

    /// <summary>A wall face with holes, textured as if it were whole.</summary>
    /// <param name="full">Height of the complete wall, if this is only its lower part.</param>
    private static void Sheet(MeshBuilder b, Strip s, Wall wall, float y0, float y1, float full, IReadOnlyList<Hole> holes, float offset)
    {
        float half = wall.Width / 2;
        int rows = Math.Max(1, (int)MathF.Round(full / s.Height / 1.15f));
        float row = full / rows;
        var xs = new SortedSet<float> { -half, half };
        foreach (var h in holes) { xs.Add(h.X0); xs.Add(h.X1); }
        var cuts = xs.ToArray();
        for (int i = 0; i < cuts.Length - 1; i++)
        {
            float middle = (cuts[i] + cuts[i + 1]) / 2, from = y0;
            foreach (var h in holes.Where(h => middle > h.X0 && middle < h.X1).OrderBy(h => h.Y0)) { Column(cuts[i], cuts[i + 1], from, h.Y0); from = h.Y1; }
            Column(cuts[i], cuts[i + 1], from, y1);
        }

        void Column(float a, float c, float low, float high)
        {
            for (int r = 0; r < rows; r++)
            {
                float p = MathF.Max(low, r * row), q = MathF.Min(high, (r + 1) * row);
                if (q - p < 0.002f) continue;
                float V(float y) => (y / row - r) is var t && r % 2 == 0 ? t : 1 - t;
                float u0 = offset + a + half, u1 = offset + c + half;
                b.Quad(wall.At(a, p), wall.At(c, p), wall.At(c, q), wall.At(a, q), s.Uv(u0, V(p)), s.Uv(u1, V(p)), s.Uv(u1, V(q)), s.Uv(u0, V(q)));
            }
        }
    }

    /// <summary>The thickness of the wall around a hole, from <paramref name="front"/> metres in front of it to its inner face.</summary>
    private void Reveal(MeshBuilder b, Wall wall, Hole h, float front, bool sill)
    {
        if (_keep is not null)
        {
            // Through masonry, or a wall of whole logs.
            var strip = Walls;
            float thick = front + T, wide = h.X1 - h.X0, high = h.Y1 - h.Y0, low = h.Y0 + (sill ? 0 : Lift);
            using (b.Shade(0.9f)) { b.Panel(strip, wall.At(h.X0, h.Y0, front), -wall.Out, Vector3.UnitY, thick, high); b.Panel(strip, wall.At(h.X1, h.Y0, -T), wall.Out, Vector3.UnitY, thick, high); }
            using (b.Shade(0.7f)) b.Panel(strip, wall.At(h.X0, h.Y1, -T), wall.Right, wall.Out, wide, thick);
            b.Panel(strip, wall.At(h.X0, low, front), wall.Right, -wall.Out, wide, thick);
            return;
        }
        Vector3 deep = wall.Out * (front + T), up = Vector3.UnitY * (h.Y1 - h.Y0), across = wall.Right * (h.X1 - h.X0);
        b.Picture(Atlas.PlainWood, wall.At(h.X0, h.Y0, front), -deep, up);
        b.Picture(Atlas.PlainWood, wall.At(h.X1, h.Y0, -T), deep, up);
        using (b.Shade(0.8f)) b.Picture(Atlas.PlainWood, wall.At(h.X0, h.Y1, -T), across, deep);
        if (sill) b.Picture(Atlas.PlainWood, wall.At(h.X0, h.Y0, front), across, -deep);
        else b.Picture(Atlas.PlainWood, wall.At(h.X0, h.Y0 + Lift, front), across, -deep);
    }

    private void OpenUp(MeshBuilder b, Opening o, Wall wall, Facade facade)
    {
        float left = o.Along - o.Width / 2, right = left + o.Width, top = o.Sill + o.Height;
        switch (o.Kind)
        {
            case OpeningKind.Loft:
                BuildingMesher.Opening(b, o, wall, 0);
                return;
            case OpeningKind.Loop:
                Reveal(b, wall, HoleOf(o)!.Value, 0, true);
                return;
            case OpeningKind.ChapelWindow:
                BuildingMesher.Opening(b, o, wall, 0);
                // Seen from inside, at the back of a niche.
                b.Picture(Atlas.ChapelWindow, wall.At(right, o.Sill, -0.06f), -wall.Right * o.Width, Vector3.UnitY * o.Height);
                Reveal(b, wall, new Hole(left, right, o.Sill, top), -0.06f, true);
                return;
            case OpeningKind.Window or OpeningKind.ShutteredWindow:
                var hole = HoleOf(o)!.Value;
                // The closed model's window without its panes.
                Border(b, Atlas.Window, wall, new Hole(left, right, o.Sill, top), hole, Proud);
                Outline(b, wall, new Hole(left, right, o.Sill, top));
                Reveal(b, wall, hole, Proud, true);
                float x = (hole.X0 + hole.X1) / 2, y = (hole.Y0 + hole.Y1) / 2;
                b.Beam(wall.At(hole.X0, y, 0.03f), wall.At(hole.X1, y, 0.03f), Vector3.UnitY, 0.045f, 0.035f, false);
                b.Beam(wall.At(x, hole.Y0, 0.03f), wall.At(x, hole.Y1, 0.03f), wall.Right, 0.045f, 0.035f, false);
                WallDetail.Surround(b, o, wall);
                FacadeMesher.Trim(b, o, wall, facade);
                return;
            default:
                var frame = new Hole(left - DoorFrame, right + DoorFrame, 0, top + DoorFrame);
                Border(b, Atlas.Door, wall, frame, new Hole(left, right, 0, top), Proud);
                Outline(b, wall, frame);
                Reveal(b, wall, new Hole(left, right, 0, top), Proud, false);
                WallDetail.Surround(b, o, wall);
                return;
        }
    }

    /// <summary>What is left of a picture around a hole.</summary>
    private static void Border(MeshBuilder b, Tile t, Wall wall, Hole outer, Hole inner, float out_)
    {
        Part(outer.X0, inner.X0, outer.Y0, outer.Y1); Part(inner.X1, outer.X1, outer.Y0, outer.Y1);
        Part(inner.X0, inner.X1, inner.Y1, outer.Y1);
        if (inner.Y0 > outer.Y0) Part(inner.X0, inner.X1, outer.Y0, inner.Y0);

        void Part(float x0, float x1, float y0, float y1)
        {
            Vector2 Uv(float x, float y) => t.Uv((x - outer.X0) / (outer.X1 - outer.X0), (y - outer.Y0) / (outer.Y1 - outer.Y0));
            b.Quad(wall.At(x0, y0, out_), wall.At(x1, y0, out_), wall.At(x1, y1, out_), wall.At(x0, y1, out_), Uv(x0, y0), Uv(x1, y0), Uv(x1, y1), Uv(x0, y1));
        }
    }

    /// <summary>The outer edges of a frame that stands proud of the wall.</summary>
    private static void Outline(MeshBuilder b, Wall wall, Hole h)
    {
        Vector3 up = Vector3.UnitY * (h.Y1 - h.Y0), back = -wall.Out * Proud;
        b.Picture(Atlas.PlainWood, wall.At(h.X1, h.Y0, Proud), back, up);
        b.Picture(Atlas.PlainWood, wall.At(h.X0, h.Y0), -back, up);
        b.Picture(Atlas.PlainWood, wall.At(h.X0, h.Y1, Proud), wall.Right * (h.X1 - h.X0), back);
    }

    /// <summary>A flat frame between two rectangles.</summary>
    private static void Ring(MeshBuilder b, Rect outer, Rect inner, float y, bool up, Tile t)
    {
        Part(outer.MinX, outer.MinZ, outer.MaxX, inner.MinZ); Part(outer.MinX, inner.MaxZ, outer.MaxX, outer.MaxZ);
        Part(outer.MinX, inner.MinZ, inner.MinX, inner.MaxZ); Part(inner.MaxX, inner.MinZ, outer.MaxX, inner.MaxZ);

        void Part(float x0, float z0, float x1, float z1)
        {
            if (x1 - x0 < 0.002f || z1 - z0 < 0.002f) return;
            if (up) b.Picture(t, new(x0, y, z1), new(x1 - x0, 0, 0), new(0, 0, z0 - z1));
            else b.Picture(t, new(x0, y, z0), new(x1 - x0, 0, 0), new(0, 0, z1 - z0));
        }
    }

    /// <summary>A partition with its doorways, up to the ceiling.</summary>
    private void Between(MeshBuilder b, Partition p)
    {
        const float half = InteriorPlan.PartitionThickness / 2, door = InteriorPlan.DoorwayWidth / 2;
        float floor = p.Storey * _hall.WallHeight, middle = (p.From + p.To) / 2, height = _hall.WallHeight;
        // Its face towards +X or +Z, and the one behind.
        var front = p.AlongZ ? new Wall(new(p.At + half, floor, middle), -Vector3.UnitZ, Vector3.UnitX, p.To - p.From) : new Wall(new(middle, floor, p.At + half), Vector3.UnitX, Vector3.UnitZ, p.To - p.From);
        var back = new Wall(front.Origin - front.Out * half * 2, -front.Right, -front.Out, front.Width);
        var holes = p.Doorways.Select(d => (p.AlongZ ? middle - d : d - middle) is var x ? new Hole(x - door, x + door, 0, InteriorPlan.DoorwayHeight) : default).ToList();
        Sheet(b, Walls, front, 0, height, height, holes, 3);
        Sheet(b, Walls, back, 0, height, height, [.. holes.Select(Mirror)], 5);
        var top = p.AlongZ ? new Rect(p.At - half, p.From, p.At + half, p.To) : new Rect(p.From, p.At - half, p.To, p.At + half);
        b.Picture(Atlas.PlainWood, new(top.MinX, floor + height, top.MaxZ), new(top.Width, 0, 0), new(0, 0, -top.Depth));
        foreach (var h in holes)
        {
            // A frame of three timbers, a little thicker than the wall.
            Vector3 Mid(float x, float y) => front.At(x, y, -half);
            foreach (float x in (float[])[h.X0 + 0.02f, h.X1 - 0.02f]) b.Beam(Mid(x, 0), Mid(x, h.Y1 + 0.05f), front.Right, 0.1f, half * 2 + 0.06f, false);
            b.Beam(Mid(h.X0 - 0.03f, h.Y1 + 0.03f), Mid(h.X1 + 0.03f, h.Y1 + 0.03f), Vector3.UnitY, 0.12f, half * 2 + 0.06f);
        }
    }

    // ---------------------------------------------------------------- floors and ceilings

    private void Floor(MeshBuilder b, Room room, Rect? hole)
    {
        float y = plan.FloorOf(room.Storey);
        foreach (var r in Without(room.Area, hole))
            if (room.Use is RoomUse.Barn or RoomUse.Forge) b.Picture(Atlas.Soil, new(r.MinX, y, r.MaxZ), new(r.Width, 0, 0), new(0, 0, -r.Depth));
            else b.Panel(room.Use is RoomUse.Nave or RoomUse.Entrance || _keep is not null && room.Storey == 0 ? Atlas.Stone : Atlas.Boards, new(r.MinX, y, r.MaxZ), Vector3.UnitX, -Vector3.UnitZ, r.Width, r.Depth, r.MinX);
    }

    private void Ceiling(MeshBuilder b, Rect area, float y, Rect? hole = null)
    {
        using (b.Shade(0.75f))
            foreach (var r in Without(area, hole)) b.Panel(Atlas.Boards, new(r.MinX, y, r.MinZ), Vector3.UnitX, Vector3.UnitZ, r.Width, r.Depth, r.MinX);
        if (area.Width < 3) return;
        for (int i = 1; i < _hall.BaysX; i++)
        {
            float x = area.MinX + area.Width * i / _hall.BaysX;
            if (plan.Hearth is { } fire && MathF.Abs(x - fire.ChimneyX) < 0.46f) continue;
            if (hole is { } gap && x > gap.MinX - 0.1f && x < gap.MaxX + 0.1f) { if (gap.Center.Y > area.Center.Y) Beam(area.MinZ, gap.MinZ); else Beam(gap.MaxZ, area.MaxZ); }
            else Beam(area.MinZ, area.MaxZ);
            void Beam(float from, float to) => b.Box(Atlas.Wood, new(x - 0.08f, y - 0.13f, from), new(x + 0.08f, y, to), Sides.Right | Sides.Left | Sides.Bottom);
        }
    }

    /// <summary>A rectangle cut into pieces around a hole.</summary>
    internal static IEnumerable<Rect> Without(Rect r, Rect? hole)
    {
        if (hole is not { } h || !r.Overlaps(h)) return [r];
        h = new Rect(MathF.Max(h.MinX, r.MinX), MathF.Max(h.MinZ, r.MinZ), MathF.Min(h.MaxX, r.MaxX), MathF.Min(h.MaxZ, r.MaxZ));
        return new Rect[] { r with { MaxX = h.MinX }, r with { MinX = h.MaxX }, new(h.MinX, r.MinZ, h.MaxX, h.MinZ), new(h.MinX, h.MaxZ, h.MaxX, r.MaxZ) }.Where(p => p.Width > 0.005f && p.Depth > 0.005f);
    }

    // ---------------------------------------------------------------- stair

    /// <summary>What stands against the front wall is built against the back wall and turned around.</summary>
    private static Matrix4x4 Turned(Stair stair, float floor) => stair.Front
        ? Matrix4x4.CreateTranslation(-stair.Area.Center.X, floor, -stair.Area.Center.Y) * Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(stair.Area.Center.X, 0, stair.Area.Center.Y)
        : Matrix4x4.CreateTranslation(0, floor, 0);

    private void Stairs(MeshBuilder b, Stair stair)
    {
        using var _ = b.Push(Turned(stair, stair.From * _hall.WallHeight));
        if (stair.Front) stair = stair with { Up = -stair.Up };
        var a = stair.Area;
        float height = _hall.WallHeight, run = a.Width;
        int count = (int)MathF.Round(height / 0.21f);
        float X(float t) => stair.Up > 0 ? a.MinX + run * t : a.MaxX - run * t;
        for (int i = 0; i < count - 1; i++)
        {
            float y = height * (i + 1) / count + Lift, x0 = X(i / (float)count), x1 = X((i + 1.15f) / count);
            b.Box(Atlas.PlainWood, new(MathF.Min(x0, x1), y - 0.04f, a.MinZ + 0.03f), new(MathF.Max(x0, x1), y, a.MaxZ - 0.03f), Sides.All);
        }
        foreach (float z in (float[])[a.MinZ + 0.03f, a.MaxZ - 0.03f])
            b.Beam(new(X(0.02f), 0.06f, z), new(X(0.98f), height - 0.12f, z), Vector3.UnitZ, 0.05f, 0.24f);
        // A handrail on the open side.
        foreach (float t in (float[])[0.06f, 0.5f]) b.Beam(new(X(t), height * t, a.MaxZ - 0.03f), new(X(t), height * t + 0.95f, a.MaxZ - 0.03f), Vector3.UnitX, 0.05f, 0.05f, false);
        b.Beam(new(X(0.02f), height * 0.02f + 0.92f, a.MaxZ - 0.03f), new(X(0.56f), height * 0.56f + 0.92f, a.MaxZ - 0.03f), Vector3.UnitZ, 0.05f, 0.06f);
    }

    private void StairHole(MeshBuilder b, Stair stair, float floor)
    {
        using var _ = b.Push(Turned(stair, 0));
        if (stair.Front) stair = stair with { Up = -stair.Up };
        var h = stair.Hole;
        float low = floor - Slab, high = floor + Lift;
        Vector3 up = new(0, high - low, 0), x = new(h.Width, 0, 0), z = new(0, 0, h.Depth);
        b.Picture(Atlas.PlainWood, new(h.MinX, low, h.MinZ), x, up); b.Picture(Atlas.PlainWood, new(h.MaxX, low, h.MaxZ), -x, up);
        b.Picture(Atlas.PlainWood, new(h.MaxX, low, h.MinZ), z, up); b.Picture(Atlas.PlainWood, new(h.MinX, low, h.MaxZ), -z, up);
        // A railing on every side but the one the stair arrives at.
        float back = stair.Up > 0 ? h.MinX : h.MaxX, front = stair.Up > 0 ? h.MaxX : h.MinX;
        Rail(new(back, high, h.MaxZ + 0.04f), new(front, high, h.MaxZ + 0.04f));
        Rail(new(back, high, h.MinZ), new(back, high, h.MaxZ + 0.04f));

        void Rail(Vector3 from, Vector3 to)
        {
            var side = Vector3.Cross(Vector3.Normalize(to - from), Vector3.UnitY);
            foreach (float y in (float[])[0.45f, 0.9f]) b.Beam(from + Vector3.UnitY * y, to + Vector3.UnitY * y, side, 0.05f, 0.06f);
            int posts = Math.Max(1, (int)MathF.Round(Vector3.Distance(from, to) / 0.9f));
            for (int i = 0; i <= posts; i++) { var p = Vector3.Lerp(from, to, i / (float)posts); b.Beam(p, p + Vector3.UnitY * 0.95f, side, 0.06f, 0.06f); }
        }
    }

    // ---------------------------------------------------------------- hearth

    private void Fireplace(MeshBuilder b, Hearth hearth)
    {
        var a = hearth.Area;
        float top = _hall.WallHeight - Slab, cx = hearth.ChimneyX;
        // Local X runs from the back of the hearth to its mouth.
        float length = a.Width, back = hearth.Mouth > 0 ? a.MinX : a.MaxX, stack = (cx - back) * hearth.Mouth;
        using var _ = b.Push(hearth.Mouth > 0 ? Matrix4x4.CreateTranslation(back, 0, 0) : Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(back, 0, 0));
        float w = a.Depth / 2;
        if (style.Stove)
        {
            // A whitewashed stove with a place to sleep on top. The fire burns in an arch in front.
            const float high = 1.25f, mouth = 0.24f, sill = 0.45f, arch = 0.95f;
            var face = new Wall(new(length, 0, 0), -Vector3.UnitZ, Vector3.UnitX, w * 2);
            Lime(new(0, 0, -w), new(length, high, w), Sides.Front | Sides.Back | Sides.Left | Sides.Top);
            foreach (var (x0, x1, y0, y1) in ((float, float, float, float)[])[(-w, -mouth, 0, high), (mouth, w, 0, high), (-mouth, mouth, 0, sill), (-mouth, mouth, arch, high)])
                b.Picture(Atlas.Lime, face.At(x0, y0), face.Right * (x1 - x0), Vector3.UnitY * (y1 - y0));
            const float deep = 0.5f;
            b.Picture(Atlas.Dark, face.At(-mouth, sill, -deep), face.Right * mouth * 2, Vector3.UnitY * (arch - sill));
            b.Picture(Atlas.Dark, face.At(-mouth, sill, 0), -face.Out * deep, Vector3.UnitY * (arch - sill));
            b.Picture(Atlas.Dark, face.At(mouth, sill, -deep), face.Out * deep, Vector3.UnitY * (arch - sill));
            b.Picture(Atlas.Dark, face.At(-mouth, sill, 0), face.Right * mouth * 2, -face.Out * deep);
            b.Picture(Atlas.Dark, face.At(-mouth, arch, -deep), face.Right * mouth * 2, face.Out * deep);
            b.Box(Atlas.Stone, new(length, sill - 0.1f, -mouth - 0.12f), new(length + 0.1f, sill, mouth + 0.12f), Sides.All);
            Furniture.Fire(b, new(length - 0.27f, sill, 0), 0.75f);
            Lime(new(stack - 0.36f, high, -0.36f), new(stack + 0.36f, top, 0.36f), Sides.Around);
            foreach (int s in (int[])[1, -1]) b.Box(Atlas.Accent, new(length, high - 0.09f, s > 0 ? 0 : -w), new(length + 0.012f, high - 0.04f, s > 0 ? w : 0), Sides.Right);
        }
        else if (Look == HearthKind.Clay)
        {
            // A low range of smoothed clay: the fire in an arch in front, two pots on top, and a flue to the ceiling.
            const float high = 0.72f, mouth = 0.2f, sill = 0.14f, arch = 0.5f, deep = 0.42f;
            Vector3 clay = new(0.86f, 0.68f, 0.48f);
            var face = new Wall(new(length, 0, 0), -Vector3.UnitZ, Vector3.UnitX, w * 2);
            using (b.Shade(clay))
            {
                Lime(new(0, 0, -w), new(length, high, w), Sides.Front | Sides.Back | Sides.Left | Sides.Top);
                foreach (var (x0, x1, y0, y1) in ((float, float, float, float)[])[(-w, -mouth, 0, high), (mouth, w, 0, high), (-mouth, mouth, 0, sill), (-mouth, mouth, arch, high)])
                    b.Picture(Atlas.Lime, face.At(x0, y0), face.Right * (x1 - x0), Vector3.UnitY * (y1 - y0));
                using (b.Shade(1.08f)) Lime(new(-0.02f, high, -w - 0.02f), new(length + 0.03f, high + 0.05f, w + 0.02f), Sides.All);
                Lime(new(stack - 0.2f, high, -0.2f), new(stack + 0.2f, top, 0.2f), Sides.Around);
            }
            b.Picture(Atlas.Dark, face.At(-mouth, sill, -deep), face.Right * mouth * 2, Vector3.UnitY * (arch - sill));
            b.Picture(Atlas.Dark, face.At(-mouth, sill, 0), -face.Out * deep, Vector3.UnitY * (arch - sill));
            b.Picture(Atlas.Dark, face.At(mouth, sill, -deep), face.Out * deep, Vector3.UnitY * (arch - sill));
            b.Picture(Atlas.Dark, face.At(-mouth, sill, 0), face.Right * mouth * 2, -face.Out * deep);
            b.Picture(Atlas.Dark, face.At(-mouth, arch, -deep), face.Right * mouth * 2, face.Out * deep);
            Furniture.Fire(b, new(length - 0.25f, sill, 0), 0.62f);
            foreach (int s in (int[])[1, -1])
                using (b.Push(Matrix4x4.CreateTranslation(length - 0.27f, high + 0.05f, s * (w - 0.24f))))
                {
                    b.Lathe([new(0.09f, 0), new(0.15f, 0.07f), new(0.13f, 0.16f), new(0.15f, 0.175f)], 9, Atlas.Iron);
                    b.Lathe([new(0.15f, 0.175f), new(0.03f, 0.2f), new(0.03f, 0.225f), new(0, 0.23f)], 9, s > 0 ? Atlas.PlainWood : Atlas.Iron);
                }
        }
        else if (Look == HearthKind.Iron)
        {
            // Round and hot, on a slab of stone, with its pipe going up through the ceiling.
            float at = IronAt(length);
            b.Box(Atlas.Stone, new(0, 0, -w), new(length, 0.08f, w));
            using (b.Push(Matrix4x4.CreateTranslation(at, 0.08f, 0)))
            {
                for (int i = 0; i < 4; i++) { Vector3 d = new(MathF.Sin(i * MathF.PI / 2 + 0.785f), 0, MathF.Cos(i * MathF.PI / 2 + 0.785f)); b.Beam(d * 0.24f, d * 0.17f + Vector3.UnitY * 0.2f, Vector3.Cross(d, Vector3.UnitY), 0.05f, 0.05f, false); }
                b.Lathe([new(0, 0.16f), new(0.2f, 0.18f), new(0.24f, 0.24f), new(0.2f, 0.32f), new(0.27f, 0.5f), new(0.25f, 0.68f), new(0.18f, 0.8f), new(0.23f, 0.82f), new(0.22f, 0.86f), new(0.08f, 0.88f)], 12, Atlas.Iron);
                b.Box(Atlas.Iron, new(0.2f, 0.34f, -0.13f), new(0.275f, 0.62f, 0.13f));
                // The glow behind the bars of its door.
                b.Box(Atlas.Gold, new(0.27f, 0.4f, -0.09f), new(0.282f, 0.56f, 0.09f), Sides.Right);
                foreach (float z in (float[])[-0.06f, 0, 0.06f]) b.Box(Atlas.Iron, new(0.275f, 0.39f, z - 0.009f), new(0.295f, 0.57f, z + 0.009f));
                using (b.Push(Matrix4x4.CreateTranslation(0.05f, 0.86f, 0.02f))) b.Lathe([new(0.08f, 0), new(0.1f, 0.06f), new(0.05f, 0.12f), new(0, 0.13f)], 8, Atlas.Iron);
            }
            // Up behind the kettle, and over to where the chimney is.
            float pipe = at - 0.1f, elbow = MathF.Min(1.75f, top - 0.3f);
            Pipe(new(pipe, 0.9f, 0), elbow + 0.05f - 0.9f, 0);
            if (MathF.Abs(stack - pipe) > 0.03f) Pipe(new(pipe, elbow, 0), MathF.Abs(stack - pipe), stack > pipe ? -1 : 1);
            Pipe(new(stack, elbow - 0.05f, 0), top - elbow + 0.05f, 0);
            // Upright, or lying along X.
            void Pipe(Vector3 from, float length, int lying)
            {
                using var _ = b.Push(Matrix4x4.CreateRotationZ(lying * MathF.PI / 2) * Matrix4x4.CreateTranslation(from));
                b.Lathe([new(0, 0), new(0.075f, 0), new(0.075f, length), new(0, length)], 9, Atlas.Iron);
            }
        }
        else
        {
            // An open fireplace: stone cheeks and a plastered hood narrowing into the chimney.
            const float cheek = 0.16f, open = 1.25f, lintel = 1.45f;
            b.Box(Atlas.Stone, new(0, 0, -w), new(length, 0.25f, w));
            foreach (int s in (int[])[1, -1]) b.Box(Atlas.Stone, new(0, 0.25f, s > 0 ? w - cheek : -w), new(length - 0.12f, open, s > 0 ? w : -w + cheek), Sides.Around);
            using (b.Shade(0.45f)) b.Box(Atlas.Stone, new(0, 0.25f, -w), new(0.1f, open, w), Sides.Right);
            b.Box(Atlas.Stone, new(0, 0.25f, -w), new(0.1f, open, w), Sides.Left);
            b.Box(Atlas.Wood, new(0, open, -w), new(length, lintel, w), Sides.Around);
            b.Box(Atlas.Dark, new(0, open, -w), new(length, lintel, w), Sides.Bottom);
            Vector3[] low = [new(0, lintel, w), new(length, lintel, w), new(length, lintel, -w), new(0, lintel, -w)];
            float x0 = MathF.Max(0, stack - 0.36f), x1 = MathF.Min(length, stack + 0.36f);
            Vector3[] high = [new(x0, top, 0.36f), new(x1, top, 0.36f), new(x1, top, -0.36f), new(x0, top, -0.36f)];
            for (int i = 0; i < 4; i++)
            {
                int k = (i + 1) % 4;
                b.Quad(low[i], low[k], high[k], high[i], Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(0.8f, 1), Atlas.Lime.Uv(0.2f, 1));
            }
            Furniture.Fire(b, new(length * 0.55f, 0.25f, 0), 1);
            // A pot on a hook.
            b.Beam(new(length * 0.55f, 0.86f, 0), new(length * 0.55f, open, 0), Vector3.UnitX, 0.02f, 0.02f, false);
            using (b.Push(Matrix4x4.CreateTranslation(length * 0.55f, 0.66f, 0))) b.Lathe([new(0.06f, 0), new(0.14f, 0.06f), new(0.15f, 0.16f), new(0.12f, 0.2f), new(0, 0.18f)], 8, Atlas.Iron);
        }

        void Lime(Vector3 min, Vector3 max, Sides sides) => b.Box(Atlas.Lime, min, max, sides);
    }

    /// <summary>A raised bed of coals between stone cheeks, with a hood into the chimney.</summary>
    private void Forge(MeshBuilder b, Hearth hearth)
    {
        var a = hearth.Area;
        const float bed = 0.78f, open = 1.55f, lintel = 1.72f, hood = 2.35f, cheek = 0.2f;
        float length = a.Width, back = hearth.Mouth > 0 ? a.MinX : a.MaxX, stack = (hearth.ChimneyX - back) * hearth.Mouth, w = a.Depth / 2;
        using var _ = b.Push(hearth.Mouth > 0 ? Matrix4x4.CreateTranslation(back, 0, 0) : Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(back, 0, 0));
        b.Box(Atlas.Stone, new(0, 0, -w), new(length, bed, w));
        b.Box(Atlas.Stone, new(0, bed, -w), new(cheek, open, w), Sides.Around);
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.Stone, new(length - 0.24f, bed, s > 0 ? w - cheek : -w), new(length - 0.04f, open, s > 0 ? w : -w + cheek), Sides.Around);
        b.Box(Atlas.Wood, new(0, open, -w), new(length, lintel, w), Sides.Around);
        b.Box(Atlas.Dark, new(0, open, -w), new(length, lintel, w), Sides.Bottom);
        // Coals, glowing in the middle.
        using (b.Push(Matrix4x4.CreateTranslation(length * 0.55f, bed, 0)))
        {
            b.Lathe([new(0.34f, 0), new(0.26f, 0.09f), new(0, 0.13f)], 8, Atlas.Dark);
            using (b.Shade(new Vector3(1, 0.42f, 0.18f))) b.Lathe([new(0.17f, 0.105f), new(0.12f, 0.16f), new(0, 0.19f)], 7, Atlas.Gold);
        }
        b.Beam(new(length * 0.6f, bed + 0.17f, 0.05f), new(length + 0.18f, bed + 0.2f, 0.34f), Vector3.UnitY, 0.035f, 0.035f);
        Vector3[] low = [new(0, lintel, w), new(length, lintel, w), new(length, lintel, -w), new(0, lintel, -w)];
        float x0 = stack - 0.36f, x1 = stack + 0.36f;
        Vector3[] high = [new(x0, hood, 0.36f), new(x1, hood, 0.36f), new(x1, hood, -0.36f), new(x0, hood, -0.36f)];
        using (b.Shade(0.8f))
            for (int i = 0; i < 4; i++)
                b.Quad(low[i], low[(i + 1) % 4], high[(i + 1) % 4], high[i], Atlas.Stone.Uv(0, 0), Atlas.Stone.Uv(w * 2, 0), Atlas.Stone.Uv(w * 2 - 0.3f, 0.5f), Atlas.Stone.Uv(0.3f, 0.5f));
        b.Box(Atlas.Stone, new(x0, hood, -0.36f), new(x1, _hall.WallHeight, 0.36f), Sides.Around);
    }

    // ---------------------------------------------------------------- roof

    private void Roof(MeshBuilder b)
    {
        var h = _hall;
        var roof = RoofOf(h);
        int mark = b.Mark;
        foreach (var face in (Face[])[Face.Right, Face.Left])
        {
            Gable(b, h, roof, face, 0);
            if (plan.OpenRoof) InnerGable(b, roof, face);
        }
        foreach (var o in h.Openings.Where(o => o.Storey >= h.Storeys))
        {
            var wall = WallOf(o.Face, h.RoofWidth, h.RoofDepth, o.Storey * h.WallHeight);
            BuildingMesher.Opening(b, o, wall, 0);
            if (plan.OpenRoof) b.Picture(Atlas.Loft, wall.At(o.Along + o.Width / 2, o.Sill, -T - 0.03f), -wall.Right * o.Width, Vector3.UnitY * o.Height);
        }
        if (h.Style.Flat)
        {
            FrontMesher.FlatRoof(b, h, 0, covered: Blocks && h.Storeys == 1 ? BlockMesher.Covered(h, 0) : null);
            FacadeMesher.Roof(b, h, roof, 0);
            Chimney(b, h, 0);
            Ceiling(b, InteriorPlan.Inside(h, h.Storeys - 1), h.TopHeight - Slab);
            return;
        }
        LeanOut(b, mark, h);
        // The eaves would hang into the wings.
        var gaps = Blocks ? BlockMesher.Gaps(h, 0) : h.Storeys > 1 ? [] : h.Wings.Where(w => !w.AtEnd).Select(w => (w.Side == Face.Front ? 1 : -1, w.Along - w.Hall.Depth / 2, w.Along + w.Hall.Depth / 2)).ToList();
        using (b.Shade(h.Facade.Roof)) (gaps.Count > 0 ? roof with { Gaps = gaps } : roof).Build(b, Atlas.Roof(h.Style.Roof), 0, true);
        FacadeMesher.Roof(b, h, roof, 0);
        Chimney(b, h, 0);
        if (h.Porch) Porch(b, h, 0, true);
        if (!plan.OpenRoof) { Ceiling(b, InteriorPlan.Inside(h, h.Storeys - 1), h.TopHeight - Slab); return; }

        roof.Underside(b);
        if (plan.Hearth is { } forge && h.ChimneyX is not null) b.Box(Atlas.Stone, new(forge.ChimneyX - 0.36f, h.TopHeight, -0.36f), new(forge.ChimneyX + 0.36f, h.RidgeHeight, 0.36f), Sides.Around);
        // Ties across the hall, with a post up to the ridge.
        for (int i = 1; i < h.BaysX + 1; i++)
        {
            float x = (i / (h.BaysX + 1f) - 0.5f) * h.Width;
            if (plan.Hearth is { } fire && MathF.Abs(x - fire.ChimneyX) < 0.5f) continue;
            float half = h.Depth / 2 - T, y = h.TopHeight, sag = h.Sag * (1 - x * x / (roof.HalfLength * roof.HalfLength));
            b.Beam(new(x, y, -half), new(x, y, half), Vector3.UnitX, 0.2f, 0.22f, false);
            b.Beam(new(x, y, 0), new(x, roof.UnderAt(x, 0) - sag, 0), Vector3.UnitX, 0.18f, 0.18f, false);
            foreach (int s in (int[])[1, -1])
            {
                b.Beam(new(x, y + 0.1f, s * half * 0.45f), new(x, y + half * 0.5f, 0), Vector3.UnitX, 0.12f, 0.12f, false);
                // The walls of a longhouse are so low that a brace would cross its windows and doorways.
                if (h.Style.OpenFire && h.Openings.Any(o => o.Face == (s > 0 ? Face.Front : Face.Back) && MathF.Abs(s * o.Along - x) < o.Width / 2 + 0.1f)) continue;
                if (plan.Building.Own?.Ways.Any(w => MathF.Abs(w.Center.Y - s * h.Depth / 2) < 0.05f && MathF.Abs(w.Center.X - x) < InteriorPlan.DoorwayWidth / 2 + 0.1f) == true) continue;
                if (plan.Passages.Any(p => h.Wings[p.Wing].Side == (s > 0 ? Face.Front : Face.Back) && MathF.Abs(p.At - x) < InteriorPlan.DoorwayWidth / 2 + 0.1f)) continue;
                b.Beam(new(x, y - 0.7f, s * half), new(x, y, s * (half - 0.7f)), Vector3.UnitX, 0.12f, 0.12f, false);
            }
        }
    }

    private void InnerGable(MeshBuilder b, RoofShape roof, Face face)
    {
        var h = _hall;
        var wall = InnerOf(WallOf(face, h.RoofWidth, h.RoofDepth, h.TopHeight));
        var s = Atlas.For(h.Style.Gable);
        float half = wall.Width / 2, side = T * h.Pitch, peak = roof.UnderAt(h.RoofWidth / 2 - T, 0) - h.TopHeight, flat = MathF.Max(0, half - (peak - side) / h.Pitch);
        Vector2[] outline = flat < 0.02f ? [new(-half, 0), new(half, 0), new(half, side), new(0, peak), new(-half, side)] : [new(-half, 0), new(half, 0), new(half, side), new(flat, peak), new(-flat, peak), new(-half, side)];
        using (b.Shade(0.85f)) b.Polygon([.. outline.Select(p => wall.At(p.X, p.Y))], [.. outline.Select(p => s.Uv(p.X, MathF.Min(1, p.Y / MathF.Max(peak, s.Height))))]);
    }

    // ---------------------------------------------------------------- the chapel's entrance

    /// <summary>The tower's lowest room, up to the height of the nave's walls. In the building's coordinates.</summary>
    private void EntranceRoom(MeshBuilder b)
    {
        var p = plan.Building;
        float t = p.TowerWidth, half = t / 2, z = TowerZ(p), height = _hall.WallHeight;
        var strip = TowerWalls(_hall.Style);
        bool stone = strip != Atlas.Boards;
        var door = new Hole(-0.65f, 0.65f, 0, 2.4f);
        using (b.Push(Matrix4x4.CreateTranslation(0, 0, z)))
        {
            foreach (var face in (Face[])[Face.Front, Face.Right, Face.Left])
            {
                var wall = WallOf(face, t, t, 0);
                Sheet(b, strip, wall, 0, height, p.TowerHeight, face == Face.Front ? [door] : [], 0);
                var inner = face == Face.Front ? InnerOf(wall) : InnerOf(wall) with { Origin = InnerOf(wall).Origin - Vector3.UnitZ * T / 2, Width = t - T };
                using (b.Shade(0.94f)) Sheet(b, strip, inner, 0, height, height, face == Face.Front ? [door] : [], 2);
                foreach (int side in (int[])[1, -1])
                    if (stone) using (b.Shade(1.12f)) b.Panel(strip, wall.At(side * (half - 0.2f) - 0.25f, 0, 0.07f), wall.Right, Vector3.UnitY, 0.5f, height);
                    else FlatBeam(b, wall, new(side * (half - 0.1f), 0), new(side * (half - 0.1f), height), 0.22f, 0);
            }
            var front = WallOf(Face.Front, t, t, 0);
            Archway(b, front);
            Outline(b, front, door);
            Ring(b, Rect.Around(Vector2.Zero, new Vector2(half)), new Rect(-half + T, -half, half - T, half - T), height, true, Atlas.PlainWood);
        }
        b.Panel(Atlas.Stone, new(-half + T, Lift, z + half - T), Vector3.UnitX, -Vector3.UnitZ, t - 2 * T, t - T);
    }

    /// <summary>The arch painted on the closed model's chapel door, in the picture's own coordinates.</summary>
    private static List<Vector2> Arch()
    {
        var points = new List<Vector2> { new(0.92f, 0) };
        for (int i = 0; i <= 8; i++) { float a = MathF.PI * i / 8; points.Add(new Vector2(0.5f + 0.42f * MathF.Cos(a), 0.76f + 0.21f * MathF.Sin(a))); }
        points.Add(new(0.08f, 0));
        return points;
    }

    private void Archway(MeshBuilder b, Wall wall)
    {
        const float width = 1.3f, height = 2.4f;
        var arch = Arch();
        var tile = Atlas.ChapelDoor;
        Vector3 At(Vector2 p, float o) => wall.At((p.X - 0.5f) * width, p.Y * height, o);
        foreach (var (depth, front) in ((float, bool)[])[(Proud, true), (-T, false)])
        {
            Flat(new(0, 0), new(0.08f, 0), new(0.08f, 1), new(0, 1));
            Flat(new(0.92f, 0), new(1, 0), new(1, 1), new(0.92f, 1));
            for (int i = 1; i < arch.Count - 2; i++) Flat(arch[i + 1], arch[i], arch[i] with { Y = 1 }, arch[i + 1] with { Y = 1 });

            void Flat(Vector2 p, Vector2 q, Vector2 r, Vector2 s)
            {
                if (front) b.Quad(At(p, depth), At(q, depth), At(r, depth), At(s, depth), tile.Uv(p.X, p.Y), tile.Uv(q.X, q.Y), tile.Uv(r.X, r.Y), tile.Uv(s.X, s.Y));
                else b.Quad(At(q, depth), At(p, depth), At(s, depth), At(r, depth), tile.Uv(q.X, q.Y), tile.Uv(p.X, p.Y), tile.Uv(s.X, s.Y), tile.Uv(r.X, r.Y));
            }
        }
        var stone = Atlas.PlainWood;
        for (int i = 0; i < arch.Count - 1; i++)
            b.Quad(At(arch[i], -T), At(arch[i], Proud), At(arch[i + 1], Proud), At(arch[i + 1], -T), stone.Uv(0, 0), stone.Uv(1, 0), stone.Uv(1, 1), stone.Uv(0, 1));
        b.Picture(stone, wall.At(-0.42f * width, Lift, Proud), wall.Right * 0.84f * width, -wall.Out * (Proud + T));
    }

    // ---------------------------------------------------------------- doors

    public List<DoorLeaf> Doors()
    {
        const float open = 1.5f;
        var doors = new List<DoorLeaf>();
        if (IsChapel)
        {
            var arch = Arch();
            var front = new Vector3(0, 0, TowerZ(plan.Building) + plan.Building.TowerWidth / 2);
            doors.Add(new DoorLeaf("Door", Leaf(Atlas.ChapelDoor, arch, 0.08f, 1.3f, 2.4f), front + new Vector3(-0.42f * 1.3f, Lift, 0), 0, open));
            return doors;
        }
        if (Blocks)
        {
            foreach (var (_, h, to) in BlockMesher.Boxes(_hall))
                foreach (var o in h.Openings.Where(o => o.Kind == OpeningKind.Door))
                {
                    var wall = WallOf(o.Face, h.Width, h.Depth, 0);
                    var way = to * ToBuilding;
                    var out_ = Vector3.TransformNormal(wall.Out, way);
                    doors.Add(new DoorLeaf("Door", Leaf(Atlas.Door, Box(0.1f, 0.9f, 0.95f), 0.1f, o.Width / 0.8f, (o.Height - Lift) / 0.95f), Vector3.Transform(wall.At(o.Along - o.Width / 2, Lift), way), MathF.Atan2(out_.X, out_.Z), open));
                }
            return doors;
        }
        foreach (var o in _hall.Openings)
        {
            if (o.Kind is not (OpeningKind.Door or OpeningKind.BarnDoor)) continue;
            var wall = WallOf(o.Face, _hall.Width, _hall.Depth, 0);
            wall = wall with { Origin = wall.Origin + new Vector3(plan.Building.Shift.X, 0, plan.Building.Shift.Y) };
            float yaw = o.Face switch { Face.Front => 0, Face.Right => MathF.PI / 2, Face.Back => MathF.PI, _ => -MathF.PI / 2 }, tall = o.Height - Lift;
            string name = doors.Count == 0 ? "Door" : "Door" + (doors.Count + 1);
            if (o.Kind == OpeningKind.Door)
                doors.Add(new DoorLeaf(name, Leaf(Atlas.Door, Box(0.1f, 0.9f, 0.95f), 0.1f, o.Width / 0.8f, tall / 0.95f), wall.At(o.Along - o.Width / 2, Lift), yaw, open));
            else
            {
                doors.Add(new DoorLeaf(name + "Left", Leaf(Atlas.BarnDoor, Box(0, 0.5f, 1), 0, o.Width, tall), wall.At(o.Along - o.Width / 2, Lift), yaw, open));
                doors.Add(new DoorLeaf(name + "Right", Leaf(Atlas.BarnDoor, Box(0.5f, 1, 1), 1, o.Width, tall), wall.At(o.Along + o.Width / 2, Lift), yaw, -open));
            }
        }
        return doors;

        static List<Vector2> Box(float x0, float x1, float y1) => [new(x1, 0), new(x1, y1), new(x0, y1), new(x0, 0)];
    }

    /// <summary>A door cut out of a picture, 5 cm thick, with the hinge at the origin and its outside towards +Z.</summary>
    /// <param name="outline">Counter-clockwise from the lower right, in the picture's coordinates.</param>
    private static MeshData Leaf(Tile tile, List<Vector2> outline, float hinge, float width, float height)
    {
        const float thick = 0.05f;
        var b = new MeshBuilder();
        Vector3 At(Vector2 p, float z) => new((p.X - hinge) * width, p.Y * height, z);
        b.Polygon([.. outline.Select(p => At(p, 0))], [.. outline.Select(p => tile.Uv(p.X, p.Y))]);
        var back = outline.AsEnumerable().Reverse().ToList();
        b.Polygon([.. back.Select(p => At(p, -thick))], [.. back.Select(p => tile.Uv(p.X, p.Y))]);
        for (int i = 0; i < outline.Count; i++)
        {
            Vector2 p = outline[i], q = outline[(i + 1) % outline.Count];
            b.Quad(At(p, 0), At(p, -thick), At(q, -thick), At(q, 0), Atlas.PlainWood.Uv(0, 0), Atlas.PlainWood.Uv(1, 0), Atlas.PlainWood.Uv(1, 1), Atlas.PlainWood.Uv(0, 1));
        }
        return b.Build();
    }
}
