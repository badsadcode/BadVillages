using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>
/// Pieces of a city wall. X runs along the wall, +Z points out of town, y = 0 is the ground. Panels are
/// <see cref="Rampart.PanelLength"/> long; everything reaches far enough into the ground for the next one to stand lower.
/// </summary>
/// <param name="machicolated">Parapets stand out from the wall on corbels, so that the foot of the wall can be reached from above. Only on walls with a walk of stone.</param>
internal sealed partial class RampartMesher(CityWall kind, float height, BuildingStyle style, bool machicolated = false)
{
    private const float Deep = 2.2f, Parapet = 0.45f;
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;

    private readonly float _half = Rampart.Thickness(kind) / 2;
    /// <summary>Where people walk, or the top if nobody does.</summary>
    private readonly float _walk = kind switch { CityWall.Ashlar => height - 1.65f, CityWall.Brick => height - 2.6f, CityWall.Timber => height - 1.5f, _ => height - 0.2f };
    /// <summary>Top of the outer face, below battlements, roof or coping.</summary>
    private readonly float _sill = kind switch { CityWall.Ashlar => height - 0.75f, CityWall.Brick => height - 1.15f, CityWall.Timber => height - 0.6f, _ => height - 0.2f };
    /// <summary>How far the parapet stands out.</summary>
    private readonly float _jut = machicolated && HasCorbels(kind) ? 0.8f : 0;
    private float Out => _half + _jut;
    /// <summary>Bottom of the parapet.</summary>
    private float Hem => _jut > 0 ? _walk - 0.3f : _walk;
    private readonly Strip _roof = Atlas.Roof(!Rampart.OfStone(kind) ? 0 : Math.Max(0, Array.FindIndex(style.Roofs, r => r is RoofKind.Tiles or RoofKind.Slate or RoofKind.Shingles)));

    public static bool HasCorbels(CityWall kind) => kind is CityWall.Ashlar or CityWall.Brick;

    // ---------------------------------------------------------------- pieces

    public void Panel(MeshBuilder b, int variant, int lod)
    {
        const float x = Rampart.PanelLength / 2;
        if (kind == CityWall.Palisade) { Logs(b, -x, x, 0, variant, lod); Walk(b, lod); return; }
        if (kind == CityWall.Timber) { Boxes(b, -x, x, variant, lod); return; }
        Body(b, -x, x, -Deep, lod);
        Crown(b, -x, x, variant, lod);
        if (lod == 2) return;
        // Seen where the next panel stands lower.
        foreach (int s in (int[])[1, -1])
        {
            var side = s > 0 ? Sides.Right : Sides.Left;
            Block(b, new(-x, _walk - 1.6f, -_half), new(x, _walk, _half), side, 1);
            if (_sill > _walk) Block(b, new(-x, Hem, Out - Parapet), new(x, _sill, Out), side, 1);
        }
        if (kind == CityWall.Ashlar) Foot(b, -x, x, 0.55f, 0.2f, lod);
        if (kind == CityWall.Brick)
        {
            Foot(b, -x, x, 0.4f, 0.14f, lod);
            if (variant == 1)
            {
                // A buttress, sloped at the top.
                float top = _walk - (_jut > 0 ? 1.1f : 0.3f), z = _half, reach = _half + 0.55f;
                Block(b, new(-0.45f, -Deep, z), new(0.45f, top - 0.6f, reach), Sides.Front | Sides.Left | Sides.Right, lod);
                using (b.Shade(0.8f)) b.Quad(new(-0.45f, top - 0.6f, reach), new(0.45f, top - 0.6f, reach), new(0.45f, top, z), new(-0.45f, top, z), Uv(0, 0), Uv(0.9f, 0), Uv(0.9f, 0.8f), Uv(0, 0.8f));
                b.Triangle(new(0.45f, top - 0.6f, reach), new(0.45f, top - 0.6f, z), new(0.45f, top, z), Uv(0, 0), Uv(0.55f, 0), Uv(0.55f, 0.6f));
                b.Triangle(new(-0.45f, top - 0.6f, z), new(-0.45f, top - 0.6f, reach), new(-0.45f, top, z), Uv(0, 0), Uv(0.55f, 0), Uv(0, 0.6f));
            }
        }
    }

    /// <summary>Leans against the outside of a wall, whose middle is at z = 0: masonry in two steps, or a pair of slanted logs.</summary>
    public void Buttress(MeshBuilder b, int lod)
    {
        const float w = Rampart.ButtressHalf, reach = Rampart.ButtressReach;
        if (!Rampart.OfStone(kind))
        {
            float high = height * 0.62f, foot = _half + reach - 0.2f;
            // Sawn wood, which is lighter than the wall's logs, or nobody would see it there.
            Vector3 low = new(0, -0.7f, foot + 0.25f), lean = new Vector3(0, high, _half - 0.05f) - low;
            using (b.Push(Matrix4x4.CreateRotationX(MathF.Atan2(lean.Z, lean.Y)) * Matrix4x4.CreateTranslation(low)))
                foreach (int s in (int[])[1, -1]) b.Box(Atlas.Boards, new(s * 0.36f - 0.13f, 0, -0.13f), new(s * 0.36f + 0.13f, lean.Length(), 0.13f), lod == 2 ? Sides.Around : Sides.Around | Sides.Top);
            if (lod < 2) b.Beam(new(-w, high * 0.45f, _half + reach * 0.42f), new(w, high * 0.45f, _half + reach * 0.42f), Y, 0.15f, 0.15f);
            if (lod == 0) b.Beam(new(-w, high - 0.12f, _half + 0.1f), new(w, high - 0.12f, _half + 0.1f), Y, 0.18f, 0.18f);
            return;
        }
        // How far each step stands out, where its front ends, and where its slope meets the next one.
        float top = _walk - (_jut > 0 ? 1.2f : 0.5f), near = reach * 0.56f, middle = top * 0.42f;
        if (lod == 2) { Step(-Deep, reach, top * 0.6f, 0, top); return; }
        Step(-Deep, reach, middle, near, middle + 0.65f);
        Step(middle + 0.65f, near, top - 0.75f, 0, top);

        void Step(float low, float out_, float front, float next, float high)
        {
            Stones(b, new(0, 0, _half + out_), X, Y, [new(-w, low), new(w, low), new(w, front), new(-w, front)], lod);
            var up = new Vector3(0, high - front, next - out_);
            // A slab that sheds the rain, and sticks out a little.
            const float over = 0.09f, thick = 0.13f;
            float steep = MathF.Atan2(up.Y, -up.Z);
            using (b.Push(Matrix4x4.CreateRotationX(steep) * Matrix4x4.CreateTranslation(0, front, _half + out_)))
                b.Box(Atlas.Stone, new(-w - over, -0.05f, -up.Length()), new(w + over, thick, over), lod == 2 ? Sides.Top | Sides.Front : Sides.Around | Sides.Top | Sides.Bottom);
            foreach (int s in (int[])[1, -1])
            {
                Vector2[] side = [new(0, low), new(out_, low), new(out_, front), new(next, high), new(0, high)];
                if (next == 0) side = side[..4];
                // Darker, so that it stands out from a wall of the same stones. The one to the right is seen with the wall on its right.
                if (s > 0) side = [.. side.Select(p => p with { X = -p.X }).Reverse()];
                using (b.Shade(0.72f)) Stones(b, new(s * w, 0, _half), Z * -s, Y, [.. side], lod);
            }
        }
    }

    /// <summary>Hides the seam where two walls meet at an angle.</summary>
    public void Joint(MeshBuilder b, int lod)
    {
        if (kind == CityWall.Palisade) { Log(b, 0, 0, -1, height + 0.25f, 0.24f, lod); return; }
        if (kind == CityWall.Timber) { Bastion(b, lod); return; }
        if (_jut > 0)
        {
            // The walk goes on over the corner, and a turret outside closes the gap between the parapets.
            Drum(b, _half + 0.05f, -Deep, _walk - 0.02f, lod);
            b.Lathe([new(_half + 0.05f, _walk - 0.02f), new(0, _walk - 0.015f)], HutMesher.Sides, Atlas.Stone);
            Bartizan(b, lod);
            return;
        }
        float r = _half + 0.12f, top = _sill + 0.3f;
        Drum(b, r, -Deep, top, lod);
        if (kind == CityWall.Brick) Cone(b, _roof, r + 0.35f, top - 0.05f, height + 0.45f - top, lod);
        else using (b.Shade(1.1f)) Cone(b, Atlas.Stone, r + 0.06f, top, kind == CityWall.Ashlar ? 0.55f : 0.3f, lod);
    }

    /// <summary>A small round turret that hangs on the outside of a wall, whose middle is at z = 0. Half of the walk stays free behind it.</summary>
    public void Bartizan(MeshBuilder b, int lod)
    {
        const float r = 1.25f;
        float low = _walk - 0.55f, top = height + 0.95f;
        using var _ = b.Push(Matrix4x4.CreateTranslation(0, 0, _half + 0.3f));
        // Rings of stone, each a little wider than the one below.
        int rings = lod == 0 ? 4 : lod == 1 ? 2 : 1;
        for (int i = 0; i < rings; i++)
        {
            float y0 = low - 1.5f + 1.5f * i / rings, y1 = low - 1.5f + 1.5f * (i + 1) / rings, inner = 0.3f + (r - 0.3f) * i / rings, outer = 0.3f + (r - 0.3f) * (i + 1) / rings;
            using (b.Shade(0.86f)) b.Lathe(lod == 2 ? [new(inner, y0), new(outer, y1)] : [new(inner, y0), new(outer - 0.05f, y0 + (y1 - y0) * 0.55f), new(outer, y1)], HutMesher.Sides, Atlas.Stone);
        }
        Drum(b, r, low, top, lod);
        Cone(b, _roof, r + 0.28f, top - 0.08f, 2, lod);
        if (lod == 2) return;
        b.Picture(Atlas.Dark, new(0.36f, _walk + 0.02f, -r - 0.01f), -X * 0.72f, Y * 1.75f);
        foreach (int side in (int[])[0, 2, HutMesher.Sides - 2]) using (b.Push(Matrix4x4.CreateRotationY(MathF.Tau * side / HutMesher.Sides))) Slit(b, 0, _walk + 0.95f, r);
        if (lod == 0) Pennant(b, top + 1.85f);
    }

    /// <summary>Brackets under something that stands out from a face at <paramref name="z"/>, whose lower edge is at <paramref name="top"/>.</summary>
    private void Corbels(MeshBuilder b, float x0, float x1, float z, float top, float reach, int lod)
    {
        if (lod == 2) return;
        int count = Math.Max(2, (int)MathF.Round((x1 - x0) / 0.8f)), steps = lod == 0 ? 3 : 1;
        const float half = 0.16f, high = 0.84f;
        using var _ = b.Shade(0.9f);
        for (int i = 0; i < count; i++)
        {
            float x = x0 + (x1 - x0) * (i + 0.5f) / count;
            for (int s = 0; s < steps; s++) Block(b, new(x - half, top - high * (1 - s / (float)steps), z), new(x + half, top - high * (1 - (s + 1f) / steps), z + reach * (steps == 1 ? 0.7f : (s + 1f) / steps)), Sides.Front | Sides.Left | Sides.Right | Sides.Bottom, 1);
        }
    }

    public void Tower(MeshBuilder b, int lod)
    {
        float half = Rampart.TowerHalf(kind);
        using (b.Push(Matrix4x4.CreateTranslation(0, 0, Rampart.TowerOut(kind))))
            switch (kind)
            {
                case CityWall.Palisade: Watchtower(b, lod); break;
                case CityWall.Timber: Blockhouse(b, lod); break;
                case CityWall.Fieldstone:
                {
                    float top = height + 2.4f;
                    Drum(b, half, -Deep, top, lod);
                    Cone(b, _roof, half + 0.4f, top - 0.1f, 2.9f, lod);
                    if (lod == 2) break;
                    Door(b, -half);
                    foreach (int side in (int[])[0, 3, 9])
                        using (b.Push(Matrix4x4.CreateRotationY(MathF.Tau * side / HutMesher.Sides))) { Slit(b, 0, top - 1.5f, half); if (side == 0) Slit(b, 0, 2, half); }
                    if (lod == 0) Pennant(b, top + 2.7f);
                    break;
                }
                case CityWall.Ashlar:
                    Turret(b, half, half, height + 2.8f, lod);
                    if (lod == 2) break;
                    Door(b, -half);
                    foreach (int turn in (int[])[0, 1, 3]) using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2))) { Slit(b, 0, height - 0.5f, half); if (turn == 0) Slit(b, 0, 2.4f, half); }
                    break;
                default:
                {
                    float top = height + 2.6f;
                    Block(b, new(-half, -Deep, -half), new(half, top, half), Sides.Around, lod);
                    float wide = half + MathF.Min(_jut, 0.5f), hem = top - 2.15f;
                    Hip(b, wide + 0.4f, wide + 0.4f, top - 0.1f, 3.6f, lod);
                    if (_jut > 0) Overhang(b, half, half, wide - half, hem, top, lod);
                    if (lod == 2) break;
                    if (_jut == 0) Course(b, half, half, height + 0.35f);
                    Door(b, -half);
                    for (int turn = 0; turn < 4; turn++)
                        using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2)))
                        {
                            foreach (int s in (int[])[1, -1]) Loophole(b, s * 0.85f, top - 1.5f, wide);
                            if (turn == 0) { Slit(b, 0, 2, half); Slit(b, 0, 4, half); }
                        }
                    if (lod == 0) Pennant(b, top + 3.3f);
                    break;
                }
            }
    }

    /// <summary>A gatehouse with its doors standing open.</summary>
    public void Gate(MeshBuilder b, float passage, int lod)
    {
        float h = passage / 2, jamb = Rampart.Jamb(kind, GateKind.Street), z = Rampart.GateDepth(kind, GateKind.Street), rise = MathF.Min(h, 1.5f);
        const float spring = 2.5f;
        if (kind == CityWall.Palisade) { TimberGate(b, h, jamb, z, lod); return; }
        if (kind == CityWall.Timber) { LogGate(b, h, jamb, z, lod); return; }
        if (kind == CityWall.Brick)
        {
            // One tower over the road.
            float top = height + 2.6f, x = h + jamb;
            foreach (int s in (int[])[1, -1]) Block(b, new(s > 0 ? h : -x, -Deep, -z), new(s > 0 ? x : -h, top, z), Sides.Around, lod);
            Arch(b, 0, h, spring, rise, top, -z, z, lod);
            float out_ = MathF.Min(_jut, 0.5f);
            Hip(b, x + out_ + 0.4f, z + out_ + 0.4f, top - 0.1f, 3.4f, lod);
            if (_jut > 0) Overhang(b, x, z, out_, top - 2.1f, top, lod);
            if (lod < 2)
            {
                Course(b, x, z, spring + rise + 0.75f);
                if (_jut == 0) Course(b, x, z, top - 2.1f);
                foreach (int turn in (int[])[0, 2])
                    using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2)))
                        foreach (int i in (int[])[-1, 0, 1]) Loophole(b, i * x * 0.55f, top - 1.5f, z + out_);
                foreach (int s in (int[])[1, -1]) Banner(b, s * (h + jamb / 2), spring + rise + 0.6f, z);
            }
        }
        else if (kind == CityWall.Fieldstone)
        {
            float r = jamb / 2, top = height + 1.7f;
            foreach (int s in (int[])[1, -1])
                using (b.Push(Matrix4x4.CreateTranslation(s * (h + r), 0, 0)))
                {
                    Drum(b, r, -Deep, top, lod);
                    Cone(b, _roof, r + 0.35f, top - 0.1f, 2.3f, lod);
                    if (lod < 2) { Slit(b, 0, 2, r); Slit(b, 0, top - 1.4f, r); }
                }
            // The wall runs on into the towers, which are too round to meet it at their edge.
            foreach (int s in (int[])[1, -1])
            {
                float x0 = s > 0 ? h + r : -h - jamb, x1 = s > 0 ? h + jamb : -h - r;
                Body(b, x0, x1, -Deep, lod);
                Coping(b, x0, x1, _walk, lod);
            }
            float over = MathF.Max(height, spring + rise + 0.7f);
            Arch(b, 0, h, spring, rise, over, -_half, _half, lod, 0.35f); // into the round towers
            Coping(b, -h - 0.3f, h + 0.3f, over, lod);
        }
        else
        {
            float top = height + 1.8f, over = MathF.Max(height - 0.2f, spring + rise + 1.4f), deep = 1.2f;
            foreach (int s in (int[])[1, -1])
                using (b.Push(Matrix4x4.CreateTranslation(s * (h + jamb / 2), 0, 0)))
                {
                    Turret(b, jamb / 2, z, top, lod);
                    if (lod < 2) { Slit(b, 0, 2, z); Slit(b, 0, top - 3.4f, z); Banner(b, 0, top - 3.7f, z); }
                }
            Arch(b, 0, h, spring, rise, over, -deep, deep, lod);
            if (_jut == 0) Battlement(b, -h, h, deep, over - 0.9f, over, over + 0.75f, lod);
            else
            {
                // Right above the doors is where it matters most.
                Block(b, new(-h, over - 1.2f, deep), new(h, over, deep + _jut), Sides.Front | Sides.Bottom, lod);
                Block(b, new(-h, over - 0.9f, deep - Parapet), new(h, over - 0.9f + 0.001f, deep + _jut - Parapet), Sides.Top, 1);
                Battlement(b, -h, h, deep + _jut, over - 0.9f, over, over + 0.75f, lod);
                Corbels(b, -h, h, deep, over - 1.2f, _jut, lod);
            }
            Block(b, new(-h, over - 1, -deep), new(h, over - 0.9f, deep - Parapet), Sides.Top, lod);
        }
        if (lod == 2) return;
        foreach (int s in (int[])[1, -1])
            using (b.Push(Place(s * (h - 0.08f), 0.05f, -0.25f, s * 0.16f))) Leaf(b, h * 0.94f, spring + 0.5f, lod);
        if (lod > 0) return;
        // The portcullis, pulled up.
        int bars = Math.Max(3, (int)(passage / 0.42f));
        for (int i = 1; i < bars; i++)
        {
            float x = -h + passage * i / bars, y = spring + rise * MathF.Sqrt(1 - x * x / (h * h));
            b.Box(Atlas.Iron, new(x - 0.035f, y - 0.6f, 0.45f), new(x + 0.035f, y + 0.02f, 0.52f), Sides.Around | Sides.Bottom);
        }
    }

    /// <summary>A small gate for a track.</summary>
    public void Postern(MeshBuilder b, float passage, int lod)
    {
        float h = passage / 2, jamb = Rampart.Jamb(kind, GateKind.Track), x = h + jamb;
        if (kind == CityWall.Palisade)
        {
            foreach (int s in (int[])[1, -1])
            {
                Log(b, s * (h + 0.25f), 0, -1, height + 0.7f, 0.25f, lod);
                if (lod < 2) using (b.Push(Place(s * (h - 0.05f), 0.08f, -0.1f, s * 0.2f))) Leaf(b, h * 0.92f, 2.5f, lod);
            }
            foreach (float y in lod == 2 ? (float[])[3] : [2.85f, 3.2f]) b.Beam(new(-h - 0.4f, y, 0), new(h + 0.4f, y, 0), Y, 0.26f, 0.3f, lod == 0);
            return;
        }
        if (kind == CityWall.Timber) { LogPostern(b, h, x, lod); return; }
        float crown = MathF.Min(_walk - 0.35f, 3.2f), rise = MathF.Min(h * 0.8f, 0.95f);
        foreach (int s in (int[])[1, -1])
        {
            Block(b, new(s > 0 ? h : -x, -Deep, -_half), new(s > 0 ? x : -h, _walk, _half), Sides.Around, lod);
            if (_sill > _walk) Block(b, new(s > 0 ? h : -x, Hem, Out - Parapet), new(s > 0 ? x : -h, _sill, Out), Sides.Around, lod);
            if (lod < 2) Block(b, new(s > 0 ? h + 0.25f : -x, -Deep, _half), new(s > 0 ? x : -h - 0.25f, crown, _half + 0.2f), Sides.Around | Sides.Top, lod);
            if (lod < 2) using (b.Push(Place(s * (h - 0.06f), 0.05f, -0.1f, s * 0.16f))) Leaf(b, h * 0.94f, crown - rise + 0.2f, lod);
        }
        Arch(b, 0, h, crown - rise, rise, _walk, -_half, _half, lod);
        if (_sill > _walk) Block(b, new(-h, Hem, Out - Parapet), new(h, _sill, Out), Sides.Front, lod);
        Crown(b, -x, x, 0, lod);
    }

    /// <summary>Where a stream passes. <paramref name="water"/> is how far it lies below the banks.</summary>
    public void WaterGate(MeshBuilder b, float passage, float water, int lod)
    {
        float h = passage / 2, x = h + Rampart.Jamb(kind, GateKind.Water), bed = -water - 1.6f;
        if (!Rampart.OfStone(kind))
        {
            if (kind == CityWall.Timber) foreach (int s in (int[])[1, -1]) Crib(b, new(s > 0 ? h : -x, bed, -_half), new(s > 0 ? x : -h, _walk, _half), Sides.Around | Sides.Top, lod);
            foreach (int s in (int[])[1, -1]) { Log(b, s * (h + 0.3f), 0, bed, height + 0.5f, 0.26f, lod); Log(b, s * (x - 0.25f), 0, -Deep, height, 0.2f, lod); }
            int count = lod == 2 ? (int)(passage / 0.9f) : (int)(passage / 0.44f);
            for (int i = 0; i <= count; i++) Log(b, -h + passage * i / count, 0, -water - 0.5f, height - 0.35f + 0.2f * Noise.Hash(i, 0, 11), lod == 2 ? 0.17f : 0.11f, Math.Max(lod, 1));
            foreach (float y in lod == 2 ? (float[])[1.5f] : [0.35f, height - 1]) b.Beam(new(-x, y, -0.2f), new(x, y, -0.2f), Y, 0.26f, 0.2f, lod == 0);
            return;
        }
        int arches = Math.Max(1, (int)MathF.Ceiling(passage / 5.2f));
        float pier = arches > 1 ? 0.8f : 0, wide = (passage - pier * (arches - 1)) / arches, spring = -water + 0.4f, rise = MathF.Min(MathF.Min(wide / 2, _walk - 0.6f - spring), 2.2f);
        foreach (int s in (int[])[1, -1])
        {
            Block(b, new(s > 0 ? h : -x, MathF.Min(bed, -Deep), -_half), new(s > 0 ? x : -h, _walk, _half), Sides.Around, lod);
            if (_sill > _walk) Block(b, new(s > 0 ? h : -x, Hem, Out - Parapet), new(s > 0 ? x : -h, _sill, Out), Sides.Around, lod);
        }
        for (int i = 0; i < arches; i++)
        {
            float middle = -h + wide / 2 + i * (wide + pier);
            Arch(b, middle, wide / 2, spring, rise, _walk, -_half, _half, lod);
            if (i > 0) Block(b, new(middle - wide / 2 - pier, bed, -_half - 0.3f), new(middle - wide / 2, spring, _half + 0.3f), Sides.NoBottom, lod);
            if (i > 0) Block(b, new(middle - wide / 2 - pier, spring, -_half), new(middle - wide / 2, _walk, _half), Sides.Front | Sides.Back, lod);
            if (lod == 2) continue;
            int bars = (int)(wide / (lod == 0 ? 0.4f : 0.8f));
            for (int k = 1; k < bars; k++)
            {
                float at = -wide / 2 + wide * k / bars, top = spring + rise * MathF.Sqrt(1 - 4 * at * at / (wide * wide));
                b.Box(Atlas.Iron, new(middle + at - 0.04f, bed + 0.6f, 0.1f), new(middle + at + 0.04f, top + 0.02f, 0.18f), lod == 0 ? Sides.Around : Sides.Front | Sides.Back);
            }
        }
        if (_sill > _walk) Block(b, new(-h, Hem, Out - Parapet), new(h, _sill, Out), Sides.Front, lod);
        Crown(b, -x, x, 0, lod);
    }

    // ---------------------------------------------------------------- walls of stone and brick

    private void Body(MeshBuilder b, float x0, float x1, float low, int lod)
    {
        Block(b, new(x0, low, -_half), new(x1, _jut > 0 ? _walk : _sill, _half), Sides.Front, lod);
        if (_jut > 0) Block(b, new(x0, Hem, _half), new(x1, _sill, Out), Sides.Front, lod);
        Block(b, new(x0, low, -_half), new(x1, _walk, _half), Sides.Back, lod);
    }

    /// <summary>Everything above the masonry of a wall between two points along it.</summary>
    private void Crown(MeshBuilder b, float x0, float x1, int variant, int lod)
    {
        if (kind == CityWall.Fieldstone) { Coping(b, x0, x1, _walk, lod); return; }
        Block(b, new(x0, _walk - 0.1f, -_half), new(x1, _walk, _jut > 0 ? _half : _half - Parapet), Sides.Top, lod);
        if (_jut > 0)
        {
            // Between the brackets the walk is open to the ground.
            Corbels(b, x0, x1, _half, Hem, _jut, lod);
            Block(b, new(x0, Hem, Out - Parapet), new(x1, _walk, Out), Sides.Back | Sides.Bottom, 1);
            if (lod == 2) Block(b, new(x0, _walk - 0.01f, _half), new(x1, _walk, Out - Parapet), Sides.Top | Sides.Bottom, 1);
            else
            {
                int count = Math.Max(2, (int)MathF.Round((x1 - x0) / 0.8f));
                for (int i = 0; i < count; i++) if (x0 + (x1 - x0) * (i + 0.5f) / count is var x) Block(b, new(x - 0.16f, Hem, _half), new(x + 0.16f, _walk, Out - Parapet), Sides.Top | Sides.Left | Sides.Right, 1);
            }
        }
        if (kind == CityWall.Ashlar)
        {
            Battlement(b, x0, x1, Out, _walk, _sill, height, lod, variant == 1);
            if (lod == 0) using (b.Shade(1.15f)) Block(b, new(x0, _walk - 0.12f, Out), new(x1, _walk + 0.06f, Out + 0.1f), Sides.Front | Sides.Top | Sides.Bottom, 1);
            return;
        }
        // A roof keeps the walk dry.
        float eave = _sill - 0.12f;
        Block(b, new(x0, _walk, Out - Parapet), new(x1, _sill, Out - Parapet), Sides.Back, lod);
        int posts = Math.Max(1, (int)MathF.Round((x1 - x0) / 1.5f));
        foreach (int s in (int[])[1, -1])
        {
            float reach = s > 0 ? Out + 0.4f : _half + 0.4f, v = MathF.Min(1, new Vector2(reach, height - eave).Length() / _roof.Height);
            Vector3 l = new(s > 0 ? x0 : x1, eave, s * reach), r = new(s > 0 ? x1 : x0, eave, s * reach), tr = r with { Y = height, Z = 0 }, tl = l with { Y = height, Z = 0 };
            b.Quad(l, r, tr, tl, _roof.Uv(l.X * s, 0), _roof.Uv(r.X * s, 0), _roof.Uv(r.X * s, v), _roof.Uv(l.X * s, v));
            if (lod < 2) using (b.Shade(0.45f)) b.Quad(r, l, tl, tr, Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(x1 - x0, 0), Atlas.Boards.Uv(x1 - x0, 0.5f), Atlas.Boards.Uv(0, 0.5f));
        }
        if (lod == 2) return;
        foreach (int s in (int[])[1, -1])
        {
            float x = s > 0 ? x1 : x0;
            float reach = _half + 0.4f + _jut / 2, off = _jut / 2;
            using (b.Shade(0.8f)) b.Triangle(new(x, eave, off + s * reach), new(x, eave, off - s * reach), new(x, height, 0), Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(reach * 2, 0), Atlas.Boards.Uv(reach, 0.4f));
        }
        for (int i = 0; i < posts; i++)
        {
            float x = x0 + (x1 - x0) * (i + 0.5f) / posts;
            b.Beam(new(x, _walk, -_half + 0.12f), new(x, _sill + 0.05f, -_half + 0.12f), X, 0.15f, 0.15f, false);
            Loophole(b, x, _walk + 0.72f, Out);
        }
        if (lod == 0) b.Beam(new(x0, _walk + 0.85f, -_half + 0.12f), new(x1, _walk + 0.85f, -_half + 0.12f), Y, 0.1f, 0.08f, false);
    }

    /// <summary>Rough slabs of different heights.</summary>
    private void Coping(MeshBuilder b, float x0, float x1, float y, int lod)
    {
        float out_ = _half + 0.1f;
        using var _ = b.Shade(1.1f);
        int count = lod == 0 ? Math.Max(1, (int)MathF.Round((x1 - x0) / 0.75f)) : 1;
        for (int i = 0; i < count; i++)
        {
            float a = x0 + (x1 - x0) * i / count, c = x0 + (x1 - x0) * (i + 1) / count, top = y + (lod == 0 ? 0.13f + 0.14f * Noise.Hash(i, 4, 7) : 0.2f);
            b.Box(Atlas.Stone, new(a, y - 0.02f, -out_), new(c, top, out_), lod == 0 ? Sides.NoBottom : Sides.Front | Sides.Back | Sides.Top);
        }
    }

    /// <summary>A parapet with merlons, its outer face at <paramref name="z"/>. The face below the sill belongs to the wall.</summary>
    internal void Battlement(MeshBuilder b, float x0, float x1, float z, float walk, float sill, float top, int lod, bool slits = false)
    {
        Block(b, new(x0, walk, z - Parapet), new(x1, sill, z), Sides.Back | Sides.Top, lod);
        int count = Math.Max(1, (int)MathF.Round((x1 - x0) / 1.5f));
        float step = (x1 - x0) / count, half = step * 0.29f;
        for (int i = 0; i < count; i++)
        {
            float x = x0 + step * (i + 0.5f);
            Block(b, new(x - half, sill, z - Parapet), new(x + half, top, z), lod == 2 ? Sides.Front | Sides.Back | Sides.Top : Sides.NoBottom, lod);
            if (slits && lod == 0) Slit(b, x, sill - 0.35f, z);
        }
    }

    /// <summary>A square tower with battlements that jut out a little.</summary>
    private void Turret(MeshBuilder b, float x, float z, float top, int lod)
    {
        float sill = top - 0.75f, floor = sill - 0.95f, neck = floor - 0.45f, out_ = _jut > 0 ? 0.6f : lod == 2 ? 0 : 0.2f;
        Block(b, new(-x, -Deep, -z), new(x, out_ == 0 ? sill : neck, z), Sides.Around, lod);
        float wx = x + out_, wz = z + out_;
        if (out_ > 0)
        {
            Block(b, new(-wx, neck, -wz), new(wx, sill, wz), Sides.Around, lod);
            using (b.Shade(0.6f)) Block(b, new(-wx, neck, -wz), new(wx, neck + 0.1f, wz), Sides.Bottom, 1);
        }
        b.Panel(Atlas.Boards, new(-wx, floor, wz), X, -Z, wx * 2, wz * 2);
        for (int turn = 0; turn < 4; turn++)
            using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2)))
            {
                float along = turn % 2 == 0 ? wx : wz;
                Battlement(b, -along, along, turn % 2 == 0 ? wz : wx, floor, sill, top, lod);
                if (_jut > 0) Corbels(b, -along + out_, along - out_, turn % 2 == 0 ? z : x, neck, out_, lod);
            }
    }

    /// <summary>The top storey of a tower, wider than what is below it.</summary>
    private void Overhang(MeshBuilder b, float x, float z, float out_, float low, float top, int lod)
    {
        Block(b, new(-x - out_, low, -z - out_), new(x + out_, top, z + out_), Sides.Around, lod);
        using (b.Shade(0.6f)) Block(b, new(-x - out_, low, -z - out_), new(x + out_, low + 0.1f, z + out_), Sides.Bottom, 1);
        for (int turn = 0; turn < 4; turn++)
            using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2))) Corbels(b, turn % 2 == 0 ? -x : -z, turn % 2 == 0 ? x : z, turn % 2 == 0 ? z : x, low, out_, lod);
    }

    /// <summary>A wall over an opening with a round top, from the curve up to <paramref name="top"/>.</summary>
    /// <param name="into">How far the wall goes on beside the opening.</param>
    private void Arch(MeshBuilder b, float middle, float half, float spring, float rise, float top, float back, float front, int lod, float into = 0)
    {
        int n = lod == 0 ? 8 : lod == 1 ? 4 : 2;
        Vector2 At(int i) { float a = MathF.PI * (1 - i / (float)n); return new(middle + half * MathF.Cos(a), spring + rise * MathF.Sin(a)); }
        for (int i = 0; i < n; i++)
        {
            Vector2 l = At(i), r = At(i + 1);
            Stones(b, Z * front, X, Y, [l, r, r with { Y = top }, l with { Y = top }], lod);
            Stones(b, Z * back, -X, Y, [r with { X = -r.X }, l with { X = -l.X }, new(-l.X, top), new(-r.X, top)], lod);
            float length = Vector2.Distance(l, r), v = MathF.Min(1, (front - back) / Atlas.Stone.Height / 2);
            using (b.Shade(0.72f))
                b.Quad(new(l.X, l.Y, front), new(l.X, l.Y, back), new(r.X, r.Y, back), new(r.X, r.Y, front), Atlas.Stone.Uv(i * length, 0), Atlas.Stone.Uv(i * length, v), Atlas.Stone.Uv((i + 1) * length, v), Atlas.Stone.Uv((i + 1) * length, 0));
            if (lod > 0) continue;
            // Wedge-shaped stones around the opening, or bricks on end.
            bool bricks = kind == CityWall.Brick;
            Vector2 Trim(float x, float y) => bricks ? Uv(0.3f + y * 1.6f, 0.2f + x) : Atlas.Stone.Uv(i * 0.7f + x, 0.05f + y);
            var centre = new Vector2(middle, spring);
            Vector2 lo = l + Vector2.Normalize(l - centre) * 0.34f, ro = r + Vector2.Normalize(r - centre) * 0.34f;
            foreach (int s in (int[])[1, -1])
            {
                float z = s > 0 ? front + 0.05f : back - 0.05f, light = 1.05f + 0.14f * Noise.Hash(i, s + 2, 9);
                Vector3 a = new(l.X, l.Y, z), c = new(r.X, r.Y, z), d = new(ro.X, ro.Y, z), e = new(lo.X, lo.Y, z);
                Vector2 ua = Trim(0, 0), uc = Trim(length, 0), ud = Trim(length, 0.21f), ue = Trim(0, 0.21f);
                using (b.Shade(light)) if (s > 0) b.Quad(a, c, d, e, ua, uc, ud, ue); else b.Quad(c, a, e, d, uc, ua, ue, ud);
            }
        }
        if (into <= 0) return;
        foreach (int s in (int[])[1, -1])
        {
            float x0 = middle + (s > 0 ? half : -half - into);
            Block(b, new(x0, spring, back), new(x0 + into, top, front), Sides.Front | Sides.Back, lod);
        }
    }

    /// <summary>The foot of a wall, leaning out.</summary>
    private void Foot(MeshBuilder b, float x0, float x1, float up, float out_, int lod)
    {
        float z = _half + out_;
        Block(b, new(x0, -Deep, _half), new(x1, up, z), Sides.Front, lod);
        using (b.Shade(1.18f)) b.Quad(new(x0, up, z), new(x1, up, z), new(x1, up + out_, _half), new(x0, up + out_, _half), Uv(0, 0.45f), Uv(x1 - x0, 0.45f), Uv(x1 - x0, 0.6f), Uv(0, 0.6f));
    }

    /// <summary>A round tower's wall.</summary>
    private void Drum(MeshBuilder b, float r, float low, float top, int lod)
    {
        for (int i = 0; i < HutMesher.Sides; i++)
        {
            var side = HutMesher.Side(i, r);
            // Sides are squeezed a little, so that a whole number of them fills the pattern.
            float share = side.Width > 1 ? 1.5f : 0.75f, squeeze = side.Width / share;
            using (b.Round()) Stones(b, side.At(-side.Width / 2, 0) - side.Right * (i * share * squeeze), side.Right * squeeze, Y, [new(i * share, low), new((i + 1) * share, low), new((i + 1) * share, top), new(i * share, top)], lod);
        }
    }

    private static void Cone(MeshBuilder b, Strip s, float r, float y, float rise, int lod)
    {
        float v = MathF.Min(1, new Vector2(r, rise).Length() / s.Height);
        for (int i = 0; i < HutMesher.Sides; i++)
        {
            using (b.Round()) HutMesher.Band(b, s, i, new(r, y), new(0, y + rise), 0, v);
            if (lod < 2) using (b.Shade(0.4f)) HutMesher.Band(b, Atlas.Boards, i, new(r - 0.6f, y + 0.02f), new(r, y), 0, 0.3f);
        }
    }

    /// <summary>Four slopes meeting in a point, or in a ridge along the longer side.</summary>
    private void Hip(MeshBuilder b, float x, float z, float y, float rise, int lod)
    {
        float ridge = MathF.Max(0, x - z), side = MathF.Max(0, z - x);
        for (int turn = 0; turn < 4; turn++)
        {
            bool front = turn % 2 == 0;
            float half = front ? x : z, out_ = front ? z : x, top = front ? ridge : side, end = front ? side : ridge, v = MathF.Min(1, new Vector2(out_ - end, rise).Length() / _roof.Height);
            using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2)))
                b.Quad(new(-half, y, out_), new(half, y, out_), new(top, y + rise, end), new(-top, y + rise, end), _roof.Uv(-half, 0), _roof.Uv(half, 0), _roof.Uv(top, v), _roof.Uv(-top, v));
        }
        if (lod < 2) using (b.Shade(0.4f)) b.Picture(Atlas.PlainWood, new(-x, y, -z), new(x * 2, 0, 0), new(0, 0, z * 2));
    }

    private void Course(MeshBuilder b, float x, float z, float y)
    {
        using (b.Shade(1.2f)) Block(b, new(-x - 0.09f, y, -z - 0.09f), new(x + 0.09f, y + 0.18f, z + 0.09f), Sides.All, 1);
    }

    private static void Slit(MeshBuilder b, float x, float y, float z) => b.Picture(Atlas.Dark, new(x - 0.06f, y, z + 0.015f), X * 0.12f, Y * 0.75f);
    private static void Loophole(MeshBuilder b, float x, float y, float z) => b.Picture(Atlas.Dark, new(x - 0.2f, y, z + 0.015f), X * 0.4f, Y * 0.5f);
    private static void Door(MeshBuilder b, float z) => b.Picture(Atlas.Door, new(0.55f, 0, z - 0.03f), -X * 1.1f, Y * 2.1f);

    internal static void Banner(MeshBuilder b, float x, float top, float z)
    {
        const float half = 0.36f, length = 1.7f;
        z += 0.12f;
        b.Polygon([new(x, top - length - 0.35f, z), new(x + half, top - length, z), new(x + half, top, z), new(x - half, top, z), new(x - half, top - length, z)],
            [Atlas.Accent.Uv(0.5f, 0), Atlas.Accent.Uv(1, 0.2f), Atlas.Accent.Uv(1, 1), Atlas.Accent.Uv(0, 1), Atlas.Accent.Uv(0, 0.2f)]);
        b.Beam(new(x - half - 0.08f, top, z), new(x + half + 0.08f, top, z), Y, 0.06f, 0.06f, false);
    }

    internal static void Pennant(MeshBuilder b, float y)
    {
        b.Beam(new(0, y, 0), new(0, y + 1.7f, 0), X, 0.06f, 0.06f, false);
        Vector3 low = new(0, y + 1.05f, 0), high = new(0, y + 1.65f, 0), tip = new(1.2f, y + 1.3f, 0.12f);
        b.Triangle(low, tip, high, Atlas.Accent.Uv(0, 0), Atlas.Accent.Uv(1, 0.5f), Atlas.Accent.Uv(0, 1));
        b.Triangle(high, tip, low, Atlas.Accent.Uv(0, 1), Atlas.Accent.Uv(1, 0.5f), Atlas.Accent.Uv(0, 0));
    }

    /// <summary>One wing of a door, from its hinge at the origin towards -Z.</summary>
    private static void Leaf(MeshBuilder b, float width, float high, int lod)
    {
        b.Box(Atlas.Boards, new(-0.06f, 0, -width), new(0.06f, high, 0), Sides.Around | Sides.Top);
        if (lod > 0) return;
        foreach (float y in (float[])[0.4f, high - 0.6f]) b.Box(Atlas.Iron, new(-0.075f, y, -width * 0.9f), new(0.075f, y + 0.11f, -0.02f), Sides.Left | Sides.Right);
    }

    // ---------------------------------------------------------------- masonry

    internal void Block(MeshBuilder b, Vector3 min, Vector3 max, Sides sides, int lod) => Box(min, max, sides, (o, r, u) =>
    {
        // Measured from the origin, so that courses run on from one block to the next.
        Vector3 right = Vector3.Normalize(r), up = Vector3.Normalize(u);
        float x = Vector3.Dot(o, right), y = Vector3.Dot(o, up), w = r.Length(), h = u.Length();
        Stones(b, o - right * x - up * y, right, up, [new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h)], lod);
    });

    /// <summary>A flat convex shape, cut along the edges of the picture it is papered with. Up close every other row is shifted, so that the eye does not find the repeat.</summary>
    internal void Stones(MeshBuilder b, Vector3 origin, Vector3 right, Vector3 up, ReadOnlySpan<Vector2> shape, int lod)
    {
        // Rough stones have no straight courses to hide a shift between.
        bool shift = lod == 0 && kind != CityWall.Fieldstone;
        float wide = shift ? Atlas.MasonryWidth / 2 : Atlas.MasonryWidth, high = Atlas.MasonryHeight * (lod == 2 ? 2 : 1);
        Vector2 min = shape[0], max = shape[0];
        foreach (var p in shape) (min, max) = (Vector2.Min(min, p), Vector2.Max(max, p));
        const float hair = 1e-3f;
        for (int row = (int)MathF.Floor((min.Y + hair) / high); row * high < max.Y - hair; row++)
            for (int column = (int)MathF.Floor((min.X + hair) / wide); column * wide < max.X - hair; column++)
            {
                float x = column * wide, y = row * high, from = shift ? ((column + row) & 1) * wide : 0;
                var part = Clip(Clip(Clip(Clip([.. shape], 0, x, 1), 0, x + wide, -1), 1, y, 1), 1, y + high, -1);
                if (part.Count < 3) continue;
                b.Polygon([.. part.Select(p => origin + right * p.X + up * p.Y)], [.. part.Select(p => Uv(p.X - x + from, (p.Y - y) / high * Atlas.MasonryHeight))]);
            }
    }

    /// <summary>The part of a shape on one side of a line; <paramref name="axis"/> 0 is an upright line.</summary>
    internal static List<Vector2> Clip(List<Vector2> shape, int axis, float at, int side)
    {
        var kept = new List<Vector2>();
        for (int i = 0; i < shape.Count; i++)
        {
            Vector2 a = shape[i], b = shape[(i + 1) % shape.Count];
            float da = (a[axis] - at) * side, db = (b[axis] - at) * side;
            if (da >= 0) kept.Add(a);
            if (da * db < 0) kept.Add(Vector2.Lerp(a, b, da / (da - db)));
        }
        return kept;
    }

    /// <summary>Metres from the bottom left corner of the pattern.</summary>
    private static Vector2 Uv(float x, float y)
    {
        var t = Atlas.Masonry;
        const float guard = Atlas.MasonryGuard;
        return new((t.X + guard + x / Atlas.MasonryWidth * (t.W - 2 * guard)) / 1024f, (t.Y + guard + (1 - y / Atlas.MasonryHeight) * (t.H - 2 * guard)) / 1024f);
    }

    // ---------------------------------------------------------------- logs

    /// <summary>An upright log with a sharpened end.</summary>
    internal static void Log(MeshBuilder b, float x, float z, float low, float top, float r, int lod)
    {
        int sides = lod == 0 ? 6 : 4;
        float neck = top - r * 2.4f, turn = MathF.PI / (lod == 0 ? 6 : 2), tone = 0.84f + 0.34f * Noise.Hash((int)MathF.Round(x * 20), 1, 5), off = Noise.Hash((int)MathF.Round(x * 20), 2, 5) * 4;
        using (b.Push(Matrix4x4.CreateTranslation(x, 0, z)))
        using (b.Shade(tone))
            for (int i = 0; i < sides; i++)
            {
                float a = turn + MathF.Tau * i / sides, c = turn + MathF.Tau * (i + 1) / sides, v0 = i % 2 * 0.5f, v1 = v0 + 0.5f;
                Vector3 p = new(MathF.Sin(a) * r, 0, MathF.Cos(a) * r), q = new(MathF.Sin(c) * r, 0, MathF.Cos(c) * r);
                using (b.Round()) b.Quad(p + Y * low, q + Y * low, q + Y * neck, p + Y * neck, Atlas.Wood.Uv(off + low, v0), Atlas.Wood.Uv(off + low, v1), Atlas.Wood.Uv(off + neck, v1), Atlas.Wood.Uv(off + neck, v0));
                // Freshly cut, so paler.
                using (b.Shade(1.3f)) b.Triangle(p + Y * neck, q + Y * neck, Y * top, Atlas.Wood.Uv(off + neck, v0), Atlas.Wood.Uv(off + neck, v1), Atlas.Wood.Uv(off + top, (v0 + v1) / 2));
            }
    }

    private void Logs(MeshBuilder b, float x0, float x1, float z, int variant, int lod)
    {
        int count = Math.Max(1, (int)MathF.Round((x1 - x0) / (lod == 2 ? 0.75f : 0.3f)));
        float step = (x1 - x0) / count;
        for (int i = 0; i < count; i++)
        {
            float x = x0 + step * (i + 0.5f), top = height - 0.2f + 0.34f * Noise.Hash(i + variant * 40, 3, 5);
            Log(b, x, z + 0.05f * (Noise.Hash(i + variant * 40, 4, 5) - 0.5f), -1.2f, top, step * (lod == 0 ? 0.56f : 0.62f), lod);
        }
    }

    // ---------------------------------------------------------------- timber and earth

    private const float LogHeight = 0.4f;

    /// <summary>Logs lying one on the other, seen from the side that <paramref name="right"/> × up looks at. Below the ground they are only a face.</summary>
    private static void Stack(MeshBuilder b, Vector3 left, Vector3 right, float width, float low, float top, int lod)
    {
        Vector3 out_ = Vector3.Cross(right, Y), end = left + right * width;
        float along = Vector3.Dot(left, right) + 40, ground = MathF.Max(low, -LogHeight * 2), tall = lod == 2 ? LogHeight * 4 : LogHeight;
        if (low < ground) using (b.Shade(0.6f)) Face(low, ground, 0, 0, 0, 1, 0);
        for (int row = (int)MathF.Round(ground / LogHeight); row * LogHeight < top - 0.02f; row += lod == 2 ? 4 : 1)
        {
            float y0 = MathF.Max(row * LogHeight, ground), y1 = MathF.Min(row * LogHeight + tall, top), u = Noise.Hash(row, 8, 5) * 4;
            using (b.Shade(0.80f + 0.32f * Noise.Hash(row, 7, 5)))
            {
                if (lod == 2) { Face(y0, y1, 0, 0, 0, 1, u); continue; }
                float round = lod == 0 ? 0.09f : 0;
                using (b.Shade(0.80f)) Face(y0, (y0 + y1) / 2, 0, round, 0, 0.5f, u);
                using (b.Shade(1.08f)) Face((y0 + y1) / 2, y1, round, 0, 0.5f, 1, u);
            }
        }
        void Face(float a, float c, float outA, float outC, float v0, float v1, float u) => b.Quad(left + Y * a + out_ * outA, end + Y * a + out_ * outA, end + Y * c + out_ * outC, left + Y * c + out_ * outC,
            Atlas.Wood.Uv(along + u, v0), Atlas.Wood.Uv(along + u + width, v0), Atlas.Wood.Uv(along + u + width, v1), Atlas.Wood.Uv(along + u, v1));
    }

    /// <summary>A box of logs. Its top is trodden earth.</summary>
    private static void Crib(MeshBuilder b, Vector3 min, Vector3 max, Sides sides, int lod)
    {
        var d = max - min;
        if (sides.HasFlag(Sides.Front)) Stack(b, new(min.X, 0, max.Z), X, d.X, min.Y, max.Y, lod);
        if (sides.HasFlag(Sides.Back)) Stack(b, new(max.X, 0, min.Z), -X, d.X, min.Y, max.Y, lod);
        if (sides.HasFlag(Sides.Right)) Stack(b, new(max.X, 0, max.Z), -Z, d.Z, min.Y, max.Y, lod);
        if (sides.HasFlag(Sides.Left)) Stack(b, new(min.X, 0, min.Z), Z, d.Z, min.Y, max.Y, lod);
        if (sides.HasFlag(Sides.Top)) b.Box(Atlas.Soil, new(min.X, max.Y - 0.1f, min.Z), max, Sides.Top);
        if (sides.HasFlag(Sides.Bottom)) using (b.Shade(0.5f)) b.Box(Atlas.PlainWood, min, new(max.X, min.Y + 0.1f, max.Z), Sides.Bottom);
    }

    /// <summary>The front of the walk: more logs, and pointed stakes that stand up over them.</summary>
    private void Breastwork(MeshBuilder b, float x0, float x1, float z, int variant, int lod)
    {
        const float thick = 0.3f;
        Stack(b, new(x0, 0, z), X, x1 - x0, _walk, _sill, lod);
        Stack(b, new(x1, 0, z - thick), -X, x1 - x0, _walk, _sill, Math.Max(lod, 1));
        b.Box(Atlas.PlainWood, new(x0, _sill - 0.1f, z - thick), new(x1, _sill, z), Sides.Top);
        int count = Math.Max(1, (int)MathF.Round((x1 - x0) / (lod == 0 ? 0.46f : 1)));
        if (lod < 2) for (int i = 0; i < count; i++)
            Log(b, x0 + (x1 - x0) * (i + 0.5f) / count, z - thick / 2, _sill - 0.1f, height - 0.1f + 0.25f * Noise.Hash(i + variant * 40, 5, 5), lod == 0 ? 0.13f : 0.2f, 1);
    }

    /// <summary>Three metres of wall: logs in front and behind, earth in between, and the ends of the logs that tie them together.</summary>
    private void Boxes(MeshBuilder b, float x0, float x1, int variant, int lod)
    {
        Crib(b, new(x0, -Deep, -_half), new(x1, _walk, _half), Sides.Front | Sides.Back, lod);
        b.Box(Atlas.Boards, new(x0, _walk - 0.08f, -_half - 0.1f), new(x1, _walk + 0.02f, _half - 0.3f), Sides.Top | Sides.Back);
        Breastwork(b, x0, x1, _half, variant, lod);
        if (lod == 2) return;
        // Seen where the next panel stands lower.
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.Soil, new(x0, _walk - 1.6f, -_half), new(x1, _walk, _half), s > 0 ? Sides.Right : Sides.Left);
        if (lod == 1) return;
        float at = variant == 0 ? -0.75f : 0.6f;
        for (int row = variant; row * LogHeight < _walk - 0.2f; row += 3) End(b, at, row * LogHeight, _half);
        End(b, at, LogHeight * (1 + variant), -_half);
        if (variant == 0) return;
        foreach (int s in (int[])[1, -1]) b.Beam(new(-0.5f + s * 0.25f, -0.2f, -_half - 0.75f), new(-0.5f + s * 0.25f, _walk + 0.6f, -_half - 0.12f), X, 0.07f, 0.09f, false);
        for (int i = 1; i * 0.4f < _walk; i++) b.Box(Atlas.PlainWood, new(-0.75f, i * 0.4f, -_half - 0.71f + 0.63f * i * 0.4f / (_walk + 0.6f)), new(-0.25f, i * 0.4f + 0.05f, -_half - 0.66f + 0.63f * i * 0.4f / (_walk + 0.6f)), Sides.Back | Sides.Top);
    }

    /// <summary>The end of a log that sticks out of a wall at <paramref name="z"/>.</summary>
    private static void End(MeshBuilder b, float x, float y, float z)
    {
        float r = 0.17f, out_ = z + MathF.Sign(z) * 0.3f, low = y + 0.03f;
        b.Box(Atlas.PlainWood, new(x - r, low, MathF.Min(z, out_)), new(x + r, low + r * 2, MathF.Max(z, out_)), Sides.Left | Sides.Right | Sides.Top | Sides.Bottom);
        b.Box(Atlas.LogEnd, new(x - r, low, MathF.Min(z, out_)), new(x + r, low + r * 2, MathF.Max(z, out_)), z > 0 ? Sides.Front : Sides.Back);
    }

    /// <summary>Rounds off a corner. The breastwork goes on around its outside, the walk passes behind.</summary>
    private void Bastion(MeshBuilder b, int lod)
    {
        const int sides = 12;
        float r = _half + 0.1f;
        for (int i = 0; i < sides; i++)
        {
            float from = MathF.Tau * (i - 0.5f) / sides, to = MathF.Tau * (i + 0.5f) / sides;
            Vector3 l = new(MathF.Sin(from) * r, 0, MathF.Cos(from) * r), e = new(MathF.Sin(to) * r, 0, MathF.Cos(to) * r), right = Vector3.Normalize(e - l);
            float wide = Vector3.Distance(l, e);
            bool front = i is 0 or 1 or sides - 1;
            Stack(b, l, right, wide, -Deep, front ? _sill : _walk, lod);
            b.Triangle(l + Y * (_walk + 0.03f), e + Y * (_walk + 0.03f), Y * (_walk + 0.03f), Atlas.Boards.Uv(0, 0), Atlas.Boards.Uv(wide, 0), Atlas.Boards.Uv(wide / 2, 0.6f));
            if (!front) continue;
            var back = Vector3.Cross(right, Y) * -0.3f;
            Stack(b, e + back, -right, wide, _walk, _sill, Math.Max(lod, 1));
            b.Quad(l + Y * _sill, e + Y * _sill, e + back + Y * _sill, l + back + Y * _sill, Atlas.PlainWood.Uv(0, 0), Atlas.PlainWood.Uv(1, 0), Atlas.PlainWood.Uv(1, 0.4f), Atlas.PlainWood.Uv(0, 0.4f));
            if (lod < 2) foreach (float t in (float[])[0.25f, 0.75f]) { var p = Vector3.Lerp(l, e, t) + back / 2; Log(b, p.X, p.Z, _sill - 0.1f, height + 0.05f, lod == 0 ? 0.13f : 0.2f, 1); }
        }
    }

    /// <summary>A house of logs across the wall, with a lookout on top.</summary>
    private void Blockhouse(MeshBuilder b, int lod)
    {
        float half = Rampart.TowerHalf(kind), floor = height + 1.1f;
        Crib(b, new(-half, -Deep, -half), new(half, floor, half), Sides.Around, lod);
        Lookout(b, half + 0.2f, half + 0.2f, floor, lod);
        if (lod == 2) return;
        foreach (int turn in (int[])[1, 3])
            using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2))) b.Picture(Atlas.Door, new(-0.5f + (turn == 1 ? 0.35f : -0.35f), _walk, half + 0.11f), X, Y * 1.95f);
        Loophole(b, 0, _walk + 0.7f, half + 0.09f);
        if (lod > 0) return;
        foreach (int s in (int[])[1, -1])
            foreach (int t in (int[])[1, -1]) Log(b, s * half, t * half, -0.6f, floor - 0.05f, 0.17f, 1);
        Pennant(b, floor + 2.1f + (half + 0.2f) * 1.05f - 0.15f);
    }

    private void LogGate(MeshBuilder b, float h, float jamb, float z, int lod)
    {
        const float clear = 3.6f;
        float x = h + jamb, floor = MathF.Max(clear + 0.3f, _walk);
        foreach (int s in (int[])[1, -1])
        {
            Crib(b, new(s > 0 ? h : -x, -Deep, -z), new(s > 0 ? x : -h, floor - 0.1f, z), Sides.Around, lod);
            if (lod < 2) using (b.Push(Place(s * (h - 0.1f), 0.08f, 0.6f, s * 0.12f))) Leaf(b, h * 0.92f, 3.1f, lod);
            if (lod > 0) continue;
            foreach (int t in (int[])[1, -1])
            {
                foreach (float at in (float[])[h + 0.05f, x - 0.05f]) Log(b, s * at, t * z, -0.6f, floor - 0.02f, 0.19f, 1);
                b.Beam(new(s * h, clear - 0.95f, t * (z - 0.1f)), new(s * (h - 0.8f), clear - 0.1f, t * (z - 0.1f)), Y, 0.16f, 0.16f, false);
            }
        }
        foreach (int t in lod == 2 ? (int[])[1] : [1, -1]) b.Beam(new(-x, clear, t * z), new(x, clear, t * z), Y, 0.3f, 0.3f, lod == 0);
        Lookout(b, x + 0.15f, z + 0.15f, floor + 0.1f, lod);
        if (lod < 2) Banner(b, 0, floor + 0.95f, z + 0.15f);
    }

    /// <summary>A passage through the logs, and the walk goes on above it.</summary>
    private void LogPostern(MeshBuilder b, float h, float x, int lod)
    {
        float lintel = MathF.Min(_walk - 0.3f, 2.8f);
        foreach (int s in (int[])[1, -1])
        {
            Crib(b, new(s > 0 ? h : -x, -Deep, -_half), new(s > 0 ? x : -h, _walk, _half), Sides.Around, lod);
            if (lod < 2) using (b.Push(Place(s * (h - 0.1f), 0.05f, 0.4f, s * 0.14f))) Leaf(b, h * 0.92f, lintel - 0.25f, lod);
        }
        Crib(b, new(-h, lintel, -_half), new(h, _walk, _half), Sides.Front | Sides.Back | Sides.Bottom, lod);
        b.Box(Atlas.Boards, new(-x, _walk - 0.08f, -_half - 0.1f), new(x, _walk + 0.02f, _half - 0.3f), Sides.Top | Sides.Back);
        Breastwork(b, -x, x, _half, 0, lod);
        // Posts cover the seams, where the next wall may stand at an angle.
        if (lod < 2) foreach (int t in (int[])[1, -1]) foreach (int s in (int[])[1, -1]) Log(b, s * x, t * _half, -0.8f, t > 0 ? _sill + 0.2f : _walk + 0.2f, 0.22f, 1);
        if (lod == 0) foreach (int t in (int[])[1, -1]) b.Beam(new(-h - 0.4f, lintel - 0.05f, t * (_half + 0.05f)), new(h + 0.4f, lintel - 0.05f, t * (_half + 0.05f)), Y, 0.28f, 0.24f);
    }

    /// <summary>Rails that hold the logs together, and a walk to look over them.</summary>
    private void Walk(MeshBuilder b, int lod)
    {
        const float x = Rampart.PanelLength / 2, deep = WalkDepth;
        if (lod == 2) return;
        float y = height - 1.45f;
        b.Beam(new(-x, 0.8f, -0.24f), new(x, 0.8f, -0.24f), Y, 0.18f, 0.14f, false);
        b.Box(Atlas.Boards, new(-x, y - 0.09f, -deep), new(x, y, -0.16f), Sides.Back | Sides.Top | (lod == 0 ? Sides.Bottom | Sides.Left | Sides.Right : 0));
        b.Beam(new(0, -0.6f, -deep + 0.12f), new(0, y - 0.08f, -deep + 0.12f), X, 0.17f, 0.17f, false);
        if (lod == 0) b.Beam(new(0, y - 0.8f, -0.2f), new(0, y - 0.12f, -deep + 0.2f), X, 0.12f, 0.12f, false);
    }

    /// <summary>Half a disc of boards behind a bend, where the walks of two straight walls leave a wedge open between them. y = 0 is the walk, -Z points into town.</summary>
    public void Landing(MeshBuilder b, int lod)
    {
        const float r = WalkDepth + 0.04f, thick = 0.16f;
        float ground = -(height - 1.45f);
        b.Beam(new(0, ground - 0.6f, -r + 0.14f), new(0, -thick, -r + 0.14f), X, 0.17f, 0.17f, false);
        if (lod == 2) return;
        int n = lod == 0 ? 8 : 4;
        Vector3 At(int i, float y) { float a = MathF.PI * i / n; return new(MathF.Cos(a) * r, y, -MathF.Sin(a) * r); }
        for (int i = 0; i < n; i++)
        {
            Vector3 p = At(i, 0), q = At(i + 1, 0);
            Vector2 Uv(Vector3 v) => Atlas.Boards.Uv(v.X, -v.Z / Atlas.Boards.Height);
            b.Triangle(Vector3.Zero, p, q, Uv(Vector3.Zero), Uv(p), Uv(q));
            float length = Vector3.Distance(p, q);
            b.Quad(q - Y * thick, p - Y * thick, p, q, Atlas.PlainWood.Uv(0, 0), Atlas.PlainWood.Uv(length, 0), Atlas.PlainWood.Uv(length, 1), Atlas.PlainWood.Uv(0, 1));
            if (lod == 0) using (b.Shade(0.6f)) b.Triangle(Vector3.UnitY * -thick, q - Y * thick, p - Y * thick, Uv(Vector3.Zero), Uv(q), Uv(p));
        }
        if (lod == 0) b.Beam(new(0, -0.8f, -0.2f), new(0, -thick, -r + 0.22f), X, 0.12f, 0.12f, false);
    }

    /// <summary>A block to be stretched: a metre long from x = 0, and a metre high up to y = 0.</summary>
    public static void WalkStep(MeshBuilder b, int lod) => b.Box(Atlas.PlainWood, new(0, -1, -WalkDepth), new(1, 0, -0.16f), lod == 0 ? Sides.All : Sides.NoBottom);

    /// <summary>How far the walk reaches into town, and how high it lies.</summary>
    public const float WalkDepth = 1.15f;
    public static float WalkHeight(float height) => height - 1.45f;

    /// <summary>A platform on four posts under a small roof, with a ladder up.</summary>
    private void Watchtower(MeshBuilder b, int lod)
    {
        float half = Rampart.TowerHalf(kind), floor = height + 0.35f, foot = half - 0.05f, top = half - 0.18f;
        foreach (int s in (int[])[1, -1])
            foreach (int t in (int[])[1, -1])
                b.Beam(new(s * foot, -0.9f, t * foot), new(s * top, floor, t * top), X, 0.26f, 0.26f, false);
        if (lod == 0)
            for (int turn = 1; turn < 4; turn++)
                using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2)))
                {
                    if (turn == 2) continue; // the ladder is there
                    b.Beam(new(-foot, 0.5f, foot), new(top, floor - 0.4f, top), Y, 0.14f, 0.08f, false);
                    b.Beam(new(foot, 0.5f, foot + 0.05f), new(-top, floor - 0.4f, top + 0.05f), Y, 0.14f, 0.08f, false);
                }
        Lookout(b, half, half, floor, lod);
        if (lod > 0) return;
        foreach (int s in (int[])[1, -1]) b.Beam(new(s * 0.28f, -0.2f, -half - 0.75f), new(s * 0.28f, floor + 0.7f, -half - 0.02f), X, 0.07f, 0.09f, false);
        for (int i = 1; i * 0.34f < floor; i++) b.Beam(new(-0.28f, i * 0.34f, -half - 0.72f + 0.72f * i * 0.34f / (floor + 0.7f)), new(0.28f, i * 0.34f, -half - 0.72f + 0.72f * i * 0.34f / (floor + 0.7f)), Y, 0.05f, 0.05f, false);
    }

    /// <summary>A floor with boards around it and a roof on posts.</summary>
    private void Lookout(MeshBuilder b, float x, float z, float floor, int lod)
    {
        float eave = floor + 2.1f, rail = floor + 1;
        b.Box(Atlas.Boards, new(-x - 0.1f, floor - 0.14f, -z - 0.1f), new(x + 0.1f, floor, z + 0.1f), Sides.All);
        b.Box(Atlas.Boards, new(-x, floor, -z), new(x, rail, z), Sides.Around);
        if (lod < 2) // the inside of the boards
            for (int turn = 0; turn < 4; turn++)
                using (b.Push(Matrix4x4.CreateRotationY(turn * MathF.PI / 2)))
                {
                    float along = turn % 2 == 0 ? x : z, out_ = turn % 2 == 0 ? z : x;
                    b.Panel(Atlas.Boards, new(along, floor, out_ - 0.05f), -X, Y, along * 2, rail - floor);
                    b.Beam(new(-along - 0.05f, rail, out_), new(along + 0.05f, rail, out_), Y, 0.1f, 0.12f, false);
                }
        foreach (int s in (int[])[1, -1])
            foreach (int t in (int[])[1, -1])
                b.Beam(new(s * (x - 0.08f), floor, t * (z - 0.08f)), new(s * (x - 0.08f), eave + 0.1f, t * (z - 0.08f)), X, 0.15f, 0.15f, false);
        Hip(b, x + 0.45f, z + 0.45f, eave, MathF.Min(x, z) * 1.05f, lod);
    }

    private void TimberGate(MeshBuilder b, float h, float jamb, float z, int lod)
    {
        const float clear = 3.5f;
        float x = h + jamb;
        foreach (int s in (int[])[1, -1])
        {
            using (b.Push(Matrix4x4.CreateTranslation(s * (h + jamb / 2), 0, 0))) Logs(b, -jamb / 2, jamb / 2, 0, 2, lod);
            foreach (int t in (int[])[1, -1])
                foreach (float at in lod == 2 ? (float[])[h + 0.16f] : [h + 0.16f, x - 0.16f])
                    b.Beam(new(s * at, -0.9f, t * (z - 0.2f)), new(s * at, clear, t * (z - 0.2f)), X, 0.3f, 0.3f, false);
            if (lod < 2) using (b.Push(Place(s * (h - 0.05f), 0.08f, -0.2f, s * 0.16f))) Leaf(b, h * 0.94f, 3, lod);
            if (lod == 0) foreach (int t in (int[])[1, -1]) b.Beam(new(s * (h + 0.1f), clear - 0.95f, t * (z - 0.2f)), new(s * (h - 0.8f), clear - 0.12f, t * (z - 0.2f)), Y, 0.16f, 0.16f, false);
        }
        if (lod < 2) foreach (int t in (int[])[1, -1]) b.Beam(new(-x, clear - 0.02f, t * (z - 0.2f)), new(x, clear - 0.02f, t * (z - 0.2f)), Y, 0.26f, 0.26f);
        Lookout(b, x, z, clear + 0.25f, lod);
        if (lod < 2) Banner(b, 0, clear + 1.15f, z);
    }
}
