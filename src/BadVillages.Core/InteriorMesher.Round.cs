using System.Numerics;
using static BadVillages.Core.BuildingMesher;
using static BadVillages.Core.HutMesher;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>The inside of a round hut: one room under an open roof, with a fire in the middle.</summary>
internal sealed partial class InteriorMesher
{
    private void RoundRoom(MeshBuilder b, bool hearth)
    {
        var h = _hall;
        float outer = h.Width / 2, inner = outer - T, top = Under(h, inner);
        for (int i = 0; i < HutMesher.Sides; i++)
        {
            Wall wall = Side(i, outer), within = Side(i, inner);
            within = new Wall(within.Origin, -within.Right, -within.Out, within.Width);
            var here = h.Openings.Where(o => Side(o.Face) == i).ToList();
            var holes = here.Select(HoleOf).OfType<Hole>().ToList();
            using (b.Shade(OuterTint(h, 0))) using (b.Round()) Sheet(b, Atlas.For(h.Style.Walls), wall, 0, h.WallHeight, h.WallHeight, holes, i * wall.Width);
            using (b.Shade(0.94f)) using (b.Round()) Sheet(b, Walls, within, 0, top, top, [.. holes.Select(Mirror)], (HutMesher.Sides - i) * within.Width);
            foreach (var o in here) OpenUp(b, o, wall, h.Facade);
            // The top of the wall, while the roof is off, and a floor of trodden earth.
            Band(b, Atlas.Wood, i, new(outer, h.WallHeight), new(inner, top), 0, 1);
            b.Triangle(within.At(within.Width / 2, Lift), within.At(-within.Width / 2, Lift), new(0, Lift, 0), Atlas.Soil.Uv(0, 0), Atlas.Soil.Uv(1, 0), Atlas.Soil.Uv(0.5f, 1));
        }
        if (hearth) RoundFire(b);
    }

    /// <summary>Stones around the ashes, and a pot on three poles.</summary>
    private static void RoundFire(MeshBuilder b)
    {
        b.Lathe([new(0.44f, Lift), new(0.40f, 0.17f), new(0.29f, 0.18f), new(0.26f, 0.05f)], 9, Atlas.Stone);
        b.Lathe([new(0.27f, 0.05f), new(0, 0.06f)], 9, Atlas.Dark);
        Furniture.Fire(b, new(0, 0.05f, 0), 0.85f);
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.Tau * (i + 0.5f) / 3;
            Vector3 d = new(MathF.Sin(a), 0, MathF.Cos(a));
            b.Beam(d * 0.42f + Vector3.UnitY * Lift, d * -0.03f + Vector3.UnitY * 1.35f, Vector3.Cross(d, Vector3.UnitY), 0.04f, 0.04f);
        }
        b.Beam(new(0, 0.82f, 0), new(0, 1.26f, 0), Vector3.UnitX, 0.015f, 0.015f, false);
        b.Lathe([new(0.08f, 0.56f), new(0.16f, 0.64f), new(0.15f, 0.76f), new(0.17f, 0.82f)], 9, Atlas.Iron);
        b.Lathe([new(0.17f, 0.82f), new(0, 0.8f)], 9, Atlas.Dark);
    }

    /// <summary>What somebody by the fire sees overhead: boards black with smoke, on poles that meet at the tip.</summary>
    private void RoundRoof(MeshBuilder b)
    {
        var h = _hall;
        HutMesher.Roof(b, h, 0);
        float inner = h.Width / 2 - T, high = 0.2f;
        for (int i = 0; i < HutMesher.Sides; i++)
        {
            using (b.Shade(0.55f)) using (b.Round())
            {
                float middle = inner * 0.5f;
                Band(b, Atlas.Boards, i, new(middle, Under(h, middle)), new(inner, Under(h, inner)), 0.5f, 0);
                Band(b, Atlas.Boards, i, new(0.001f, Under(h, 0.001f)), new(middle, Under(h, middle)), 1, 0.5f);
            }
            var pole = Side(i, 1);
            Vector3 On(float r) => pole.Out * r + Vector3.UnitY * (Under(h, r) - 0.05f);
            using (b.Shade(0.75f)) b.Beam(On(inner), On(i % 2 == 0 ? high : inner * 0.4f), pole.Right, 0.1f, 0.1f);
        }
        // The ring the shorter poles rest against.
        for (int i = 0; i < HutMesher.Sides; i++)
        {
            var side = Side(i, inner * 0.42f, Under(h, inner * 0.42f) - 0.13f);
            using (b.Shade(0.7f)) b.Beam(side.At(-side.Width / 2, 0), side.At(side.Width / 2, 0), Vector3.UnitY, 0.08f, 0.08f, false);
        }
    }
}
