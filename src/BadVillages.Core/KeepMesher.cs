using System.Numerics;
using static BadVillages.Core.BuildingMesher;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>
/// What makes a keep different from a house: masonry or logs without a frame, corners that stand out, and a deck with a
/// parapet where others have a roof. The closed model and the one to walk into share all of it.
/// </summary>
internal sealed class KeepMesher(BuildingPlan plan, BuildingStyle style)
{
    /// <summary>How far the foundation stands out from the walls, and the corners from the walls between them.</summary>
    public const float Foot = 0.35f, Proud = 0.3f;
    private const float Wide = 1.5f, Parapet = 0.45f, Turret = 0.95f;

    private readonly HallPlan _h = plan.Hall;
    private readonly bool _stone = Rampart.OfStone(plan.Castle);
    private readonly RampartMesher _mason = new(plan.Castle, 6, style);

    /// <summary>The stair up from a storey. The first and the third climb along the back wall, the second along the front, so that none starts under another.</summary>
    public static Stair Flight(HallPlan hall, int from)
    {
        var inside = InteriorPlan.Inside(hall, from);
        const float step = 0.95f, wide = 0.95f;
        float run = MathF.Min(3.4f, inside.Width - 2 * step);
        return from % 2 == 0 ? new Stair(new Rect(inside.MinX + step, inside.MinZ, inside.MinX + step + run, inside.MinZ + wide), 1) { From = from }
            : new Stair(new Rect(inside.MaxX - step - run, inside.MaxZ - wide, inside.MaxX - step, inside.MaxZ), -1) { From = from };
    }

    public static IEnumerable<Stair> Flights(HallPlan hall) => Enumerable.Range(0, hall.Storeys).Select(s => Flight(hall, s));

    public void Exterior(MeshBuilder b, int lod)
    {
        Foundation(b, lod);
        for (int storey = 0; storey < _h.Storeys; storey++)
        {
            foreach (var face in Enum.GetValues<Face>()) Wall(b, WallOf(face, _h.Width, _h.Depth, storey * _h.WallHeight), storey, [], lod);
            Dress(b, storey, lod);
        }
        foreach (var o in _h.Openings) Opening(b, o, WallOf(o.Face, _h.Width, _h.Depth, o.Storey * _h.WallHeight), lod, _h.Facade);
        Crown(b, lod, null);
    }

    public void Foundation(MeshBuilder b, int lod) =>
        Block(b, new(-plan.Half.X, -BuildingPlan.FoundationDepth, -plan.Half.Y), new(plan.Half.X, 0, plan.Half.Y), lod == 2 ? Sides.Around : Sides.NoBottom, lod, true);

    /// <summary>The outer face of one wall of one storey.</summary>
    /// <param name="holes">From x0 to x1 and y0 to y1, in metres from the wall's middle and the storey's floor.</param>
    public void Wall(MeshBuilder b, BuildingMesher.Wall wall, int storey, IReadOnlyList<Vector4> holes, int lod)
    {
        var xs = new SortedSet<float> { -wall.Width / 2, wall.Width / 2 };
        foreach (var h in holes) { xs.Add(h.X); xs.Add(h.Y); }
        foreach (var (x0, x1) in xs.Zip(xs.Skip(1)))
        {
            float from = 0;
            foreach (var h in holes.Where(h => (x0 + x1) / 2 > h.X && (x0 + x1) / 2 < h.Y).OrderBy(h => h.Z)) { Part(x0, x1, from, h.Z); from = h.W; }
            Part(x0, x1, from, _h.WallHeight);
        }

        void Part(float x0, float x1, float low, float high)
        {
            if (high - low < 0.003f || x1 - x0 < 0.003f) return;
            float floor = storey * _h.WallHeight;
            // Measured from the ground, so that courses run on from storey to storey.
            if (_stone) _mason.Stones(b, wall.Origin with { Y = 0 }, wall.Right, Vector3.UnitY, [new(x0, floor + low), new(x1, floor + low), new(x1, floor + high), new(x0, floor + high)], lod);
            else
            {
                var logs = Atlas.For(_h.Style.Walls);
                int rows = Math.Max(1, (int)MathF.Round(_h.WallHeight / logs.Height));
                float row = _h.WallHeight / rows;
                for (int r = 0; r < rows; r++)
                {
                    float p = MathF.Max(low, r * row), q = MathF.Min(high, (r + 1) * row);
                    if (q - p < 0.003f) continue;
                    float offset = storey * 1.3f + r * 2.1f + wall.Width / 2;
                    b.Quad(wall.At(x0, p), wall.At(x1, p), wall.At(x1, q), wall.At(x0, q), logs.Uv(offset + x0, p / row - r), logs.Uv(offset + x1, p / row - r), logs.Uv(offset + x1, q / row - r), logs.Uv(offset + x0, q / row - r));
                }
            }
        }
    }

    /// <summary>Corners, a course of stones above each storey, and the back of the fireplaces.</summary>
    public void Dress(MeshBuilder b, int storey, int lod)
    {
        float x = _h.Width / 2, z = _h.Depth / 2, low = storey * _h.WallHeight, high = low + _h.WallHeight;
        if (!_stone)
        {
            // A frame of heavy posts and beams outside the planks.
            foreach (int sx in (int[])[1, -1])
                foreach (int sz in (int[])[1, -1]) b.Box(Atlas.Wood, new(sx * x - 0.22f, low, sz * z - 0.22f), new(sx * x + 0.22f, high, sz * z + 0.22f), Sides.Around);
            if (lod < 2)
                for (int turn = 0; turn < 4; turn++)
                    using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2)))
                    {
                        var (along, out_) = turn % 2 == 0 ? (x, z) : (z, x);
                        b.Box(Atlas.Wood, new(-along + 0.22f, high - 0.16f, out_), new(along - 0.22f, high + 0.1f, out_ + 0.12f), Sides.Front | Sides.Top | Sides.Bottom);
                    }
        }
        else
        {
            for (int turn = 0; turn < 4; turn++)
                using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2)))
                {
                    var (along, out_) = turn % 2 == 0 ? (x, z) : (z, x);
                    // The right end of each wall covers the corner; the left end only reaches up to its neighbour.
                    Block(b, new(along - Wide, low, out_), new(along + Proud, high, out_ + Proud), Sides.Front | Sides.Left | Sides.Right, lod);
                    Block(b, new(-along, low, out_), new(-along + Wide, high, out_ + Proud), Sides.Front | Sides.Right, lod);
                    if (lod < 2 && storey < _h.Storeys - 1) using (b.Shade(1.2f)) Block(b, new(-along + Wide, high - 0.12f, out_), new(along - Wide, high + 0.06f, out_ + 0.09f), Sides.Front | Sides.Top | Sides.Bottom, 1);
                }
        }
        if (storey > 0) Flue(b, storey == 1 ? low + 0.4f : low, high, storey == 1 && lod < 2);
        if (storey == 1 && lod < 2) RampartMesher.Banner(b, 0, high - 0.55f, z);
    }

    /// <summary>Fireplaces stand against the left wall, above each other.</summary>
    private void Flue(MeshBuilder b, float low, float high, bool foot)
    {
        float x = _h.Width / 2;
        Stone(b, new(-x - 0.28f, low, -0.75f), new(-x, high, 0.75f), Sides.Front | Sides.Back | Sides.Left | (foot ? Sides.Bottom : 0));
    }

    /// <summary>The deck and what stands around it.</summary>
    /// <param name="hole">Where the stair comes up. Without one there is a hatch.</param>
    public void Crown(MeshBuilder b, int lod, Rect? hole)
    {
        float x = _h.Width / 2, z = _h.Depth / 2, top = _h.TopHeight, deck = top + InteriorPlan.FloorLift, sill = top + 0.95f, crest = top + 1.65f;
        var floor = Rect.Around(Vector2.Zero, new(x - Parapet, z - Parapet));
        foreach (var r in InteriorMesher.Without(floor, hole)) b.Panel(Atlas.Boards, new(r.MinX, deck, r.MaxZ), Vector3.UnitX, -Vector3.UnitZ, r.Width, r.Depth, r.MinX);
        for (int turn = 0; turn < 4; turn++)
            using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2)))
            {
                var (along, out_) = turn % 2 == 0 ? (x, z) : (z, x);
                Block(b, new(-along, top, out_ - Parapet), new(along, sill, out_), Sides.Front, lod);
                if (_stone) _mason.Battlement(b, -along, along, out_, top, sill, crest, lod);
                else
                {
                    Block(b, new(-along, top, out_ - 0.25f), new(along, sill, out_), Sides.Back | Sides.Top, lod);
                    int count = Math.Max(2, (int)MathF.Round(along * 2 / 1.7f));
                    for (int i = 0; i < count; i++)
                        if (((i + 0.5f) / count - 0.5f) * along * 2 is var at) Block(b, new(at - 0.45f, sill, out_ - 0.2f), new(at + 0.45f, crest, out_), Sides.NoBottom, lod);
                }
                if (lod < 2 && _stone) using (b.Shade(1.2f)) Block(b, new(-along - 0.09f, top - 0.16f, out_), new(along + 0.09f, top + 0.06f, out_ + 0.12f), Sides.Front | Sides.Top | Sides.Bottom, 1);
            }
        if (_stone)
            foreach (int sx in (int[])[1, -1])
                foreach (int sz in (int[])[1, -1])
                    using (b.Push(Matrix4x4.CreateTranslation(sx * (x + Proud + 0.1f - Turret), 0, sz * (z + Proud + 0.1f - Turret))))
                    {
                        float cap = crest + 0.75f;
                        Block(b, new(-Turret, top - 0.5f, -Turret), new(Turret, cap, Turret), Sides.Around | Sides.Top | (lod < 2 ? Sides.Bottom : 0), lod);
                        if (lod == 2) continue;
                        foreach (int cx in (int[])[1, -1])
                            foreach (int cz in (int[])[1, -1])
                                Block(b, new(cx > 0 ? Turret - 0.62f : -Turret, cap, cz > 0 ? Turret - 0.62f : -Turret), new(cx > 0 ? Turret : -Turret + 0.62f, cap + 0.55f, cz > 0 ? Turret : -Turret + 0.62f), Sides.NoBottom, 1);
                        if (lod == 0 && sx > 0 && sz > 0) RampartMesher.Pennant(b, cap);
                    }
        else if (lod == 0) using (b.Push(Matrix4x4.CreateTranslation(x - 0.4f, 0, z - 0.4f))) RampartMesher.Pennant(b, top);
        // The chimney of the fireplaces.
        Stone(b, new(-x - 0.28f, top, -0.75f), new(-x + 0.62f, crest + 1.1f, 0.75f), Sides.Around);
        b.Picture(Atlas.Dark, new(-x - 0.28f, crest + 1.1f, 0.75f), Vector3.UnitX * 0.9f, -Vector3.UnitZ * 1.5f);
        if (hole is null && lod < 2 && Flight(_h, _h.Storeys - 1).Hole is var h) b.Box(Atlas.Wood, new(h.MinX, deck, h.MinZ), new(h.MaxX, deck + 0.1f, h.MaxZ));
    }

    private void Stone(MeshBuilder b, Vector3 min, Vector3 max, Sides sides) { if (_stone) _mason.Block(b, min, max, sides, 1); else b.Box(Atlas.Stone, min, max, sides); }

    private void Block(MeshBuilder b, Vector3 min, Vector3 max, Sides sides, int lod, bool stone = false)
    {
        if (_stone) _mason.Block(b, min, max, sides, lod);
        else if (stone) b.Box(Atlas.Stone, min, max, sides);
        else b.Box(Atlas.Boards, min, max, sides);
    }
}
