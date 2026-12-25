using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>What dresses a building up: shutters, carved boards, flowers, dormers, finials and trade signs. Shared by closed and enterable models.</summary>
internal static class FacadeMesher
{
    private static readonly Vector3 Leaves = new(0.16f, 0.30f, 0.10f), White = new(0.92f, 0.90f, 0.84f);
    private static readonly Vector3[] Blossoms = [new(0.75f, 0.10f, 0.08f), new(0.85f, 0.50f, 0.08f), new(0.80f, 0.32f, 0.42f)];

    /// <summary>Everything around a window but its frame. Only for the finest level.</summary>
    public static void Trim(MeshBuilder b, Opening o, BuildingMesher.Wall wall, Facade facade)
    {
        float left = o.Along - o.Width / 2, right = left + o.Width;
        if (o.Kind == OpeningKind.ShutteredWindow)
        {
            if (b.Detail is null) { Shutter(left - 0.42f, 0.06f); Shutter(right + 0.02f, 0.06f); }
            else foreach (float x in (float[])[left - 0.44f, right + 0.04f])
            {
                Shutter(x, WallDetail.Proud + 0.05f);
                WallDetail.Edges(b, wall, x, x + 0.4f, o.Sill, o.Sill + o.Height, 0, WallDetail.Proud + 0.05f, facade.Paint);
            }
            b.Picture(Atlas.PlainWood, wall.At(left - 0.05f, o.Sill - 0.07f, 0.17f), wall.Right * (o.Width + 0.1f), Vector3.UnitY * 0.07f);
            b.Picture(Atlas.PlainWood, wall.At(left - 0.05f, o.Sill, 0.17f), wall.Right * (o.Width + 0.1f), -wall.Out * 0.17f);
        }
        if (facade.Crowns) Crown();
        if (facade.FlowerBoxes && o is { Face: Face.Front, Kind: OpeningKind.ShutteredWindow }) Flowers();

        void Shutter(float x, float away)
        {
            var up = Vector3.UnitY * o.Height;
            if (facade.Paint is not { } paint) { b.Picture(Atlas.Shutter, wall.At(x, o.Sill, away), wall.Right * 0.4f, up); return; }
            if (facade.BoardedShutters) { using (b.Shade(paint)) b.Picture(Atlas.PaintedShutter, wall.At(x, o.Sill, away), wall.Right * 0.4f, up); return; }
            using (b.Shade(paint)) b.Picture(Atlas.Lime, wall.At(x, o.Sill, away), wall.Right * 0.4f, up);
            using (b.Shade(paint * 0.6f))
                foreach (float y in (float[])[0.14f, 0.74f]) b.Picture(Atlas.Lime, wall.At(x + 0.03f, o.Sill + o.Height * y, away + 0.012f), wall.Right * 0.34f, up * 0.12f);
        }

        // A little pediment over the window, and a scalloped board under it.
        void Crown()
        {
            float top = o.Sill + o.Height, middle = o.Along, away = b.Detail is null ? 0.1f : WallDetail.Proud + 0.07f;
            // Starts in the middle of its foot, the one corner that sees all the others.
            Vector2[] over = [new(middle, top), new(right + 0.1f, top), new(right + 0.1f, top + 0.08f), new(middle + 0.2f, top + 0.14f), new(middle, top + 0.28f), new(middle - 0.2f, top + 0.14f), new(left - 0.1f, top + 0.08f), new(left - 0.1f, top)];
            using var _ = b.Shade(facade.Paint is { } paint && paint.X + paint.Y + paint.Z > 1.5f ? paint : White);
            b.Polygon([.. over.Select(p => wall.At(p.X, p.Y, away))], [.. over.Select(p => Atlas.Lime.Uv((p.X - left + 0.1f) / (o.Width + 0.2f), (p.Y - top) / 0.28f))]);
        }

        void Flowers()
        {
            const float deep = 0.2f, high = 0.17f;
            float y = o.Sill - 0.05f;
            using var _ = b.Push(new Matrix4x4(wall.Right.X, wall.Right.Y, wall.Right.Z, 0, 0, 1, 0, 0, wall.Out.X, wall.Out.Y, wall.Out.Z, 0, 0, 0, 0, 1) * Matrix4x4.CreateTranslation(wall.At(o.Along, y, b.Detail is null ? 0.1f : 0.16f)));
            float half = o.Width / 2;
            b.Box(Atlas.PlainWood, new(-half, -high, 0), new(half, 0.02f, deep), Sides.Front | Sides.Left | Sides.Right | Sides.Bottom);
            using (b.Shade(Leaves)) b.Box(Atlas.Lime, new(-half + 0.03f, -0.02f, 0.01f), new(half - 0.03f, 0.1f, deep + 0.03f), Sides.Front | Sides.Left | Sides.Right | Sides.Top);
            // Blossoms are little pyramids, four triangles each.
            for (int i = 0; i < 3; i++)
            {
                using var __ = b.Shade(Blossoms[i]);
                float x = (i - 1) * (o.Width - 0.3f) / 2, z = 0.1f + i % 2 * 0.06f;
                Vector3 top = new(x, 0.2f, z);
                Vector3[] foot = [new(x - 0.08f, 0.09f, z + 0.08f), new(x + 0.08f, 0.09f, z + 0.08f), new(x + 0.08f, 0.09f, z - 0.08f), new(x - 0.08f, 0.09f, z - 0.08f)];
                for (int k = 0; k < 4; k++) b.Triangle(foot[k], foot[(k + 1) % 4], top, Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(0.5f, 1));
            }
        }
    }

    /// <summary>Dormers and finials.</summary>
    public static void Roof(MeshBuilder b, HallPlan h, RoofShape roof, int lod)
    {
        var f = h.Facade;
        FrontMesher.Dress(b, h, roof, lod);
        if (h.Style.Flat) return;
        foreach (float x in f.Dormers) Dormer(b, h, x, lod);
        if (h.FrontGable > 0) FrontGable(b, h, lod);
        LonghouseMesher.SmokeHole(b, h, roof, lod);
        if (!f.Finials || lod == 2) return;
        if (f.Dragons) { foreach (int end in (int[])[1, -1]) LonghouseMesher.Dragon(b, roof, end, lod); return; }
        float top = roof.RidgeY + roof.Thickness;
        foreach (int end in (int[])[1, -1])
            foreach (int side in (int[])[1, -1])
            {
                float x = end * (roof.HalfLength + 0.03f + side * 0.02f + (h.Hip > 0 ? 0 : roof.Prow));
                b.Beam(new(x, top - 0.6f * h.Pitch, side * 0.6f), new(x, top + 0.42f * h.Pitch, side * -0.42f), Vector3.UnitX, 0.05f, 0.13f, lod == 0);
            }
    }

    /// <summary>The front wall carried up into a gable, with a roof of its own that runs back into the main one.</summary>
    private static void FrontGable(MeshBuilder b, HallPlan h, int lod)
    {
        float half = h.FrontGable / 2, peak = half * h.Pitch, front = h.RoofDepth / 2 + 0.01f + h.Lean, length = half + 0.25f;
        var wall = new BuildingMesher.Wall(new(0, h.TopHeight, front), Vector3.UnitX, Vector3.UnitZ, h.FrontGable);
        var strip = Atlas.For(h.Style.Gable);
        using (b.Shade(BuildingMesher.GableTint(h)))
            b.Triangle(wall.At(-half, 0), wall.At(half, 0), wall.At(0, peak), strip.Uv(0, 0), strip.Uv(half * 2, 0), strip.Uv(half, MathF.Min(1, peak / strip.Height)));
        if (h.Style.Gable == WallKind.Timber && lod < 2)
        {
            float rail = peak * 0.52f, reach = half * (1 - rail / peak);
            BuildingMesher.FlatBeam(b, wall, new(-reach, rail), new(reach, rail), 0.16f, lod);
            BuildingMesher.FlatBeam(b, wall, new(0, rail), new(0, peak - 0.05f), 0.16f, lod);
            foreach (int s in (int[])[1, -1]) BuildingMesher.FlatBeam(b, wall, new(s * half * 0.72f, 0.1f), new(s * half * 0.3f, rail), 0.15f, lod);
        }
        using (b.Push(Matrix4x4.CreateRotationY(-MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 0, front - length / 2)))
        using (b.Shade(h.Facade.Roof))
            new RoofShape(length, h.FrontGable, h.TopHeight, h.Pitch, 0.12f, 0.24f, h.Style.RoofThickness * 0.9f, 0, 0).Build(b, Atlas.Roof(h.Style.Roof), Math.Max(lod, 1), false);
    }

    private static void Dormer(MeshBuilder b, HallPlan h, float x, int lod)
    {
        const float half = Facade.DormerWidth / 2, pitch = Facade.DormerPitch;
        float z = h.RoofDepth / 2 - Facade.DormerSetback, foot = h.TopHeight + Facade.DormerSetback * h.Pitch, top = foot + h.Style.RoofThickness + Facade.DormerHeight;
        float ridge = top + half * pitch, cheek = (top - foot) / h.Pitch, length = (ridge - foot) / h.Pitch + 0.1f;
        var strip = Atlas.For(h.Style.Gable == WallKind.Boards ? WallKind.Boards : WallKind.Plaster);
        using (b.Shade(h.Style.Gable == WallKind.Boards ? Vector3.One : h.Facade.Walls))
        {
            foot -= h.Sag;
            b.Quad(new(x - half, foot, z), new(x + half, foot, z), new(x + half, top, z), new(x - half, top, z), strip.Uv(0, 0), strip.Uv(half * 2, 0), strip.Uv(half * 2, 0.5f), strip.Uv(0, 0.5f));
            b.Triangle(new(x - half, top, z), new(x + half, top, z), new(x, ridge, z), strip.Uv(0, 0.5f), strip.Uv(half * 2, 0.5f), strip.Uv(half, 0.8f));
            b.Triangle(new(x + half, foot, z), new(x + half, top, z - cheek - h.Sag), new(x + half, top, z), strip.Uv(0, 0), strip.Uv(cheek, 0.5f), strip.Uv(0, 0.5f));
            b.Triangle(new(x - half, foot, z), new(x - half, top, z), new(x - half, top, z - cheek - h.Sag), strip.Uv(0, 0), strip.Uv(0, 0.5f), strip.Uv(cheek, 0.5f));
        }
        var wall = new BuildingMesher.Wall(new(x, top - Facade.DormerHeight, z), Vector3.UnitX, Vector3.UnitZ, half * 2);
        BuildingMesher.Opening(b, new Opening(Face.Front, h.Storeys, 0, 0.12f, 0.72f, 0.74f, OpeningKind.Window), wall, Math.Max(lod, 1));
        using (b.Push(Matrix4x4.CreateRotationY(-MathF.PI / 2) * Matrix4x4.CreateTranslation(x, 0, z - length / 2)))
        using (b.Shade(h.Facade.Roof))
            new RoofShape(length, half * 2, top, pitch, 0.14f, 0.16f, 0.1f, 0, 0).Build(b, Atlas.Roof(h.Style.Roof), Math.Max(lod, 1), false);
    }

    /// <summary>A board on a bracket beside the door, readable from along the street.</summary>
    public static void Sign(MeshBuilder b, BuildingPlan plan, int lod)
    {
        if (plan.Sign == Trades.None) return;
        var h = plan.Hall;
        // On the side of the door with more wall, and clear of the porch.
        float side = plan.DoorX > 0 ? -1 : 1, x = plan.DoorX + side * (plan.DoorWidth / 2 + (h.Porch ? 1.15f : 0.32f)), beam = MathF.Min(h.Veranda > 0 ? 2.25f : 2.45f, h.WallHeight - 0.35f);
        using var _ = b.Push(Matrix4x4.CreateTranslation(x, beam, h.Depth / 2 + plan.Shift.Y));
        b.Beam(new(0, 0, 0), new(0, 0, 1.15f), Vector3.UnitX, 0.09f, 0.09f);
        if (lod < 2) b.Beam(new(0, -0.45f, 0.02f), new(0, -0.03f, 0.42f), Vector3.UnitX, 0.06f, 0.06f, false);
        if (lod == 0) foreach (float z in (float[])[0.58f, 1.02f]) b.Beam(new(0, -0.16f, z), new(0, -0.03f, z), Vector3.UnitX, 0.02f, 0.02f, false);
        const float z0 = 0.5f, z1 = 1.1f, low = -0.68f, high = -0.15f;
        b.Box(Atlas.PlainWood, new(-0.03f, low, z0), new(0.03f, high, z1), Sides.All);
        using (b.Shade(plan.Sign == Trades.Smithy ? new Vector3(0.62f, 0.55f, 0.42f) : new Vector3(0.10f, 0.20f, 0.12f)))
            b.Box(Atlas.Lime, new(-0.036f, low + 0.05f, z0 + 0.05f), new(0.036f, high - 0.05f, z1 - 0.05f), Sides.Left | Sides.Right);
        if (lod == 2) return;
        float cz = (z0 + z1) / 2, cy = (low + high) / 2;
        if (plan.Sign == Trades.Smithy)
        {
            // A horseshoe, open at the bottom.
            Vector2[] shoe = [new(-0.09f, -0.15f), new(-0.12f, 0), new(-0.07f, 0.12f), new(0.07f, 0.12f), new(0.12f, 0), new(0.09f, -0.15f)];
            for (int i = 0; i < shoe.Length - 1; i++) b.Box(shoe[i], shoe[i + 1]);
        }
        else
        {
            // A mug with foam on top.
            using (b.Shade(new Vector3(0.80f, 0.52f, 0.16f))) b.Box(Atlas.Lime, new(-0.05f, cy - 0.16f, cz - 0.1f), new(0.05f, cy + 0.08f, cz + 0.08f), Sides.All);
            using (b.Shade(White)) b.Box(Atlas.Lime, new(-0.055f, cy + 0.08f, cz - 0.12f), new(0.055f, cy + 0.15f, cz + 0.1f), Sides.All);
            using (b.Shade(new Vector3(0.80f, 0.52f, 0.16f))) b.Box(Atlas.Lime, new(-0.045f, cy - 0.09f, cz + 0.08f), new(0.045f, cy + 0.03f, cz + 0.15f), Sides.All);
        }
    }

    /// <summary>One link of the horseshoe, given as (along the sign, up) from its middle.</summary>
    private static void Box(this MeshBuilder b, Vector2 from, Vector2 to)
    {
        const float cz = 0.8f, cy = -0.415f;
        b.Beam(new(0, cy + from.Y, cz + from.X), new(0, cy + to.Y, cz + to.X), Vector3.UnitX, 0.1f, 0.05f);
    }
}
