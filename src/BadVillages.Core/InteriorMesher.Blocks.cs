using System.Numerics;
using static BadVillages.Core.BuildingMesher;

namespace BadVillages.Core;

/// <summary>Own houses that somebody can walk into. Each block has walls of its own, and doorways go through both where two of them meet.</summary>
internal sealed partial class InteriorMesher
{
    private bool Blocks => plan.Building.Own is not null;

    /// <summary>The walls of a block on the ground floor, in its own coordinates.</summary>
    private void BlockWalls(MeshBuilder b, int box)
    {
        var (_, h, to) = BlockMesher.Boxes(_hall)[box];
        Matrix4x4.Invert(to, out var back);
        float high = MathF.Min(InteriorPlan.DoorwayHeight, h.WallHeight - 0.12f);
        foreach (var face in Enum.GetValues<Face>())
        {
            var wall = WallOf(face, h.Width, h.Depth, 0);
            var ways = new List<Hole>();
            foreach (var way in plan.Building.Own!.Ways)
            {
                var c = Vector3.Transform(new Vector3(way.Center.X, 0, way.Center.Y), back) - wall.Origin;
                float along = Vector3.Dot(c, wall.Right);
                if (MathF.Abs(Vector3.Dot(c, wall.Out)) < 0.05f && MathF.Abs(along) < wall.Width / 2) ways.Add(new Hole(along - InteriorPlan.DoorwayWidth / 2, along + InteriorPlan.DoorwayWidth / 2, 0, high));
            }
            foreach (var (from, end, corners) in BlockMesher.Free(_hall, box, face))
            {
                var (part, own, bays) = BlockMesher.Part(h, face, from, end);
                using (b.Shade(OuterTint(h, 0))) Sheet(b, Atlas.For(h.WallsOf(0)), part, 0, h.WallHeight, h.WallHeight, [.. own.Openings.Select(HoleOf).OfType<Hole>()], (int)face * 1.7f + from + box);
                if (h.WallsOf(0) is WallKind.Timber or WallKind.Boards) Frame(b, own, part, face, 0, bays, 0, true);
                if (h.Style.Walls == WallKind.Logs) LogCorners(b, part, h.WallHeight, corners);
                WallDetail.Dress(b, own, part, face, 0, only: corners);
                foreach (var o in own.Openings) OpenUp(b, o, part, h.Facade);
            }
            float top = h.WallHeight + (box == 0 && face is Face.Front or Face.Back ? InnerTop : 0);
            using (b.Shade(0.94f)) Sheet(b, Walls, InnerOf(wall), 0, top, top, [.. h.Openings.Where(o => o.Face == face && o.Storey == 0).Select(HoleOf).OfType<Hole>().Concat(ways).Select(Mirror)], (int)face * 2.3f + box);
            foreach (var way in ways) Reveal(b, wall, way, 0, false);
        }
        if (box > 0) Ring(b, Rect.Around(Vector2.Zero, new Vector2(h.Width, h.Depth) / 2), Rect.Around(Vector2.Zero, new Vector2(h.Width, h.Depth) / 2).Grow(-T), h.WallHeight, true, Atlas.PlainWood);
    }
}
