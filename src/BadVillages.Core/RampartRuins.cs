using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>
/// What is left of a city wall. A panel's two ends each stand at one of three heights, and neighbours share the height between them,
/// so nine panels make a wall that rises and falls without a seam.
/// </summary>
internal sealed partial class RampartMesher
{
    /// <summary>How much of the wall stands at each step: all of it, most, and hardly any.</summary>
    private static readonly float[] Steps = [1.3f, 0.62f, 0.2f];

    /// <param name="bank">Of timber and earth, not of timber alone: grass grows on what is left.</param>
    private (Skin Outside, Skin Core, Crumble Crumble) Rubbled(int lod, bool bank = true)
    {
        if (kind == CityWall.Timber) { var planks = Skins.Of(Atlas.Boards).Tinted(new(0.85f)); return bank ? (planks, Skins.Of(Atlas.Grass), Crumble.Smooth) : (planks, planks.Tinted(new(0.8f)), Crumble.Splinters); }
        Skin stones = (b, o, r, u, s) => Stones(b, o, r, u, s, lod);
        return (stones.Tinted(new(0.93f, 0.95f, 0.88f)), stones.Tinted(new(0.8f)), Crumble.Steps);
    }

    /// <summary>For heaps, which are painted in the style's own stone.</summary>
    private Vector3 Fallen
    {
        get
        {
            Vector3 wall = Atlas.MasonryColor(kind, style), stone = Image.Color(style.Colors["stone"]);
            return kind == CityWall.Brick ? new(MathF.Pow(wall.X / stone.X, 2.2f), MathF.Pow(wall.Y / stone.Y, 2.2f), MathF.Pow(wall.Z / stone.Z, 2.2f)) : Vector3.One;
        }
    }

    /// <summary>What masons made of a wall, in its own stone. Banks of earth only get the ivy.</summary>
    private void Dress(MeshBuilder b, RuinWall wall, Vector3 leaf, Crumble crumble, int lod)
    {
        if (crumble == Crumble.Splinters) return;
        wall.Dress(b, new Stonework(b, leaf, lod, Stonework.Match(Atlas.MasonryColor(kind, style)) * (kind == CityWall.Brick ? 0.8f : 1)), crumble == Crumble.Steps, 0.5f);
    }

    /// <param name="left">Step at the -X end, from 0 for whole to 2.</param>
    public void RuinedPanel(MeshBuilder b, int left, int right, Vector3 leaf, int lod)
    {
        const float x = Rampart.PanelLength / 2;
        ulong seed = (ulong)(900 + left * 3 + right);
        float Share(float at) { float s = Curve.Smooth(-x, x, at); return Steps[left] * (1 - s) + Steps[right] * s; }
        float Rough(float at) => (1 - MathF.Abs(at) / x) * Noise.Value(at * 0.9f + left * 5, right * 3.3f, seed);
        if (kind == CityWall.Palisade)
        {
            int count = lod == 2 ? 4 : 10;
            float step = x * 2 / count;
            for (int i = 0; i < count; i++)
            {
                float at = -x + step * (i + 0.5f), share = Share(at), dice = Noise.Hash(i, left * 3 + right, 71);
                // Some have been taken for firewood, and others have rotted through.
                if (share < 1 && dice < 0.45f - share * 0.4f) continue;
                Log(b, at, 0.05f * (dice - 0.5f), -1.2f, MathF.Max(0.35f, height * MathF.Min(1, share * (0.75f + 0.5f * dice)) - 0.2f + 0.3f * dice), step * (lod == 0 ? 0.56f : 0.62f), lod);
            }
            if (left > 0 && right > 0 && lod < 2) using (b.Shade(0.8f)) b.Beam(new(-1.1f, 0.12f, 0.75f), new(1.2f, 0.2f, 1.15f), Y, 0.24f, 0.24f);
            return;
        }
        var (outside, core, crumble) = Rubbled(lod);
        var wall = new BuildingMesher.Wall(new(0, 0, _half), X, Z, Rampart.PanelLength);
        float Top(float at) => _walk * Share(at) + _walk * 0.22f * Rough(at);
        var standing = new RuinWall(wall, _half * 2, [], Top, _ => _walk, crumble, seed, lod, -Deep);
        standing.Build(b, outside, outside, core);
        Dress(b, standing, leaf, crumble, lod);
        standing.Ivy(b, leaf, seed + 40, 0.52f, lod);
        // The parapet goes first.
        if (_jut == 0 && kind != CityWall.Fieldstone && left != right && lod < 2)
        {
            float from = left == 0 ? -x : x - 0.8f;
            if (Top(from + 0.4f) > _walk + 0.2f) Block(b, new(from, _walk - 0.05f, _half - Parapet), new(from + 0.8f, _walk + 0.55f, _half), Sides.NoBottom, lod);
        }
        if (left + right < 2 || lod == 2) return;
        var strip = kind == CityWall.Timber ? Atlas.Boards : Atlas.Stone;
        foreach (int s in (int[])[1, -1]) RuinMesher.Heap(b, strip, new(s * 0.7f, 0, s * (_half + 0.5f)), 1.05f, 0.6f, seed + (ulong)(s + 3), lod, Fallen);
    }

    /// <summary>A corner where the wall has come down.</summary>
    public void RuinedJoint(MeshBuilder b, int step, int lod)
    {
        if (kind == CityWall.Palisade) { Log(b, 0, 0, -1, height * Steps[step], 0.24f, lod); return; }
        float r = _half + 0.1f, top = _walk * Steps[step];
        if (kind == CityWall.Timber) { b.Box(Atlas.Boards, new(-r, -Deep, -r), new(r, top, r), Sides.Around); b.Box(Atlas.Grass, new(-r, top - 0.1f, -r), new(r, top, r), Sides.Top); return; }
        Drum(b, r, -Deep, top, lod);
        using (b.Shade(0.82f)) b.Lathe([new(r, top), new(r * 0.5f, top + 0.18f), new(0, top + 0.1f)], HutMesher.Sides, Atlas.Stone);
    }

    /// <summary>A hollow tower that has lost its roof, or all but its foot.</summary>
    public void RuinedTower(MeshBuilder b, Decay stage, Vector3 leaf, int lod)
    {
        float half = Rampart.TowerHalf(kind), full = height + (kind == CityWall.Fieldstone ? 2.2f : 2.4f);
        using var _ = b.Push(Matrix4x4.CreateTranslation(0, 0, Rampart.TowerOut(kind)));
        if (kind == CityWall.Palisade)
        {
            for (int i = 0; i < 4; i++) Log(b, (i & 1) == 0 ? half : -half, i < 2 ? half : -half, -1.2f, (stage == Decay.Broken ? height + 1.2f : height * 0.5f) * (0.45f + 0.6f * Noise.Hash(i, 1, 73)), 0.2f, lod);
            if (lod < 2) { b.Beam(new(-half, 1.4f, half), new(half, 1.5f, half), Y, 0.16f, 0.16f); b.Beam(new(-half - 0.4f, 0.1f, 0.2f), new(half, 0.9f, -half), Y, 0.18f, 0.18f); }
            return;
        }
        var (outside, core, crumble) = Rubbled(lod, false);
        var fall = new Collapse(stage, (ulong)(511 + (int)kind), new(half), stage == Decay.Broken ? full * 0.95f : full * 0.7f);
        bool round = kind == CityWall.Fieldstone;
        float t = round ? 0.6f : 0.75f;
        for (int i = 0; i < (round ? HutMesher.Sides : 4); i++)
        {
            var wall = round ? HutMesher.Side(i, half) : BuildingMesher.WallOf((Face)i, half * 2, half * 2, 0);
            bool front = i == 0, back = round ? i == HutMesher.Sides / 2 : (Face)i == Face.Back;
            var part = !round && (Face)i is Face.Right or Face.Left && !round ? wall with { Width = wall.Width - 2 * t } : wall;
            Hole[] holes = back ? [new(-0.45f, 0.45f, 0, 2)] : front || (Face)i == Face.Right && !round ? [new(-0.16f, 0.16f, 2.2f, 3.3f)] : [];
            var standing = new RuinWall(part, t, holes, x => wall.At(x, 0, -t / 2) is var p ? fall.At(new(p.X, p.Z)) : 0, _ => full, crumble, (ulong)(520 + i), lod, -Deep);
            standing.Build(b, outside, outside, core, !round || !standing.Whole);
            Dress(b, standing, leaf, crumble, lod);
            standing.Ivy(b, leaf, (ulong)(540 + i), 0.5f, lod);
        }
        float inner = half - t * 0.5f;
        if (round) b.Lathe([new(inner, 0.02f), new(0, 0.35f)], HutMesher.Sides, Atlas.Soil); else b.Box(Atlas.Soil, new(-inner, -0.3f, -inner), new(inner, 0.1f, inner), Sides.Top);
        if (lod < 2) { RuinMesher.Heap(b, Atlas.Stone, new(0.5f, 0.08f, 0.6f), 0.85f, 0.6f, 77, lod, Fallen); RuinMesher.Heap(b, Atlas.Stone, new(-0.7f, 0.08f, 0.1f), 0.6f, 0.4f, 78, lod, Fallen); }
    }

    /// <summary>Both sides of a gate, the arch between them gone. The way through stays free.</summary>
    public void RuinedGate(MeshBuilder b, GateKind gate, float passage, Decay stage, Vector3 leaf, int lod)
    {
        float h = passage / 2, jamb = Rampart.Jamb(kind, gate), z = gate == GateKind.Street ? Rampart.GateDepth(kind, gate) : _half, full = gate == GateKind.Street ? height + 1.5f : _walk;
        if (kind == CityWall.Palisade)
        {
            foreach (int s in (int[])[1, -1])
            {
                Log(b, s * (h + 0.25f), gate == GateKind.Street ? z - 0.3f : 0, -1, height * (s > 0 ? 1.1f : 0.45f), 0.25f, lod);
                if (gate == GateKind.Street) Log(b, s * (h + jamb - 0.3f), 0, -1, height * (s > 0 ? 0.7f : 0.85f), 0.22f, lod);
            }
            return;
        }
        var (outside, core, crumble) = Rubbled(lod, false);
        foreach (int s in (int[])[1, -1])
        {
            var wall = new BuildingMesher.Wall(new(s * (h + jamb / 2), 0, z), X, Z, jamb);
            // The one side still says how high it was.
            float stands = full * (stage == Decay.Broken ? s > 0 ? 0.95f : 0.6f : s > 0 ? 0.55f : 0.25f);
            // The beginning of the arch hangs on where the wall is high enough.
            var left = new RuinWall(wall, z * 2, [], x => stands * (1 + 0.16f * Noise.Value(x * 1.3f, s * 4, 88)) - 0.5f * MathF.Max(0, -s * x) / jamb, _ => full, crumble, (ulong)(560 + s), lod, -Deep);
            left.Build(b, outside, outside, core);
            Dress(b, left, leaf, crumble, lod);
            left.Ivy(b, leaf, (ulong)(570 + s), 0.55f, lod);
            if (lod < 2 && stands > 3.4f && kind != CityWall.Timber)
                for (int i = 0; i < 3; i++)
                {
                    float x0 = s * h, x1 = s * (h - 0.28f * (i + 1)), y = 2.3f + 0.42f * i;
                    Block(b, new(MathF.Min(x0, x1), y, -z * 0.7f), new(MathF.Max(x0, x1), y + 0.42f, z * 0.7f), Sides.All, lod);
                }
        }
    }
}
