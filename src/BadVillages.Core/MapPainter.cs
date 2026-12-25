using System.Numerics;

namespace BadVillages.Core;

/// <summary>A small map of a plan seen from above, for picking between villages without building any meshes.</summary>
public static class MapPainter
{
    public static Image Paint(VillagePlan plan, int size)
    {
        const int samples = 2; // per pixel and direction
        var big = GroundPainter.Paint(plan, size * samples);
        var t = plan.Terrain;
        Vector3 roof = Image.Color(plan.Style.Colors["roof0"]) * 1.1f, chapel = Image.Color(plan.Style.Colors["accent"]), leaf = Image.Color(plan.Style.Colors["leaf"]) * 0.7f;
        float pixel = t.Size / (size * samples);
        for (int y = 0; y < big.Height; y++)
            for (int x = 0; x < big.Width; x++)
            {
                var p = t.PointAt(0, 0) + new Vector2(x + 0.5f, y + 0.5f) * pixel;
                if (plan.IsWet(p)) { big.Set(x, y, new Vector3(0.10f, 0.19f, 0.24f)); continue; }
                var slope = new Vector2(t.HeightAt(p + new Vector2(1.5f, 0)) - t.HeightAt(p - new Vector2(1.5f, 0)), t.HeightAt(p + new Vector2(0, 1.5f)) - t.HeightAt(p - new Vector2(0, 1.5f))) / 3;
                big.Set(x, y, big.Get(x, y) * Math.Clamp(1.05f - (slope.X + slope.Y) * 0.9f, 0.5f, 1.4f));
            }
        foreach (var i in plan.Instances)
            if (plan.Catalog.Models[i.Model].Kind == ModelKind.Nature) Fill(new Obb(new Vector2(i.Position.X, i.Position.Z), new Vector2(1.6f * i.Scale.X), 0.6f), _ => leaf);
        if (plan.Quay is { } quay)
        {
            Vector3 stone = new(0.66f, 0.64f, 0.58f);
            foreach (var piece in quay.Pieces) Fill(piece.Grow(0.2f), _ => stone);
            if (quay.Mole is { } mole)
            {
                Fill(mole.Area.Grow(0.3f), _ => stone);
                for (int i = 0; i < 4; i++) Fill(new Obb(mole.Head, new Vector2(Mole.HeadRadius * 0.94f, Mole.HeadRadius * 0.4f), i * MathF.PI / 4), _ => stone);
                Fill(new Obb(mole.Head, new Vector2(1.7f), 0.4f), _ => new Vector3(0.93f, 0.90f, 0.82f));
            }
        }
        foreach (var pier in plan.Piers)
            foreach (var part in pier.Head is { } head ? new[] { pier.Area, head } : [pier.Area]) Fill(part.Grow(0.4f), _ => new Vector3(0.62f, 0.54f, 0.42f));
        foreach (var b in plan.Bridges) Fill(b.Area.Grow(0.5f), q => MathF.Abs(q.X) > b.Area.Half.X - 0.4f ? new Vector3(0.2f, 0.16f, 0.12f) : new Vector3(0.62f, 0.54f, 0.42f));
        foreach (var wall in plan.Ramparts)
        {
            var stone = !Rampart.OfStone(wall.Kind) ? new Vector3(0.36f, 0.27f, 0.18f) : Image.Color(Atlas.MasonryOf(wall.Kind, plan.Style).Color ?? "#9c5540");
            foreach (var solid in wall.Solids()) Fill(solid.Grow(0.7f) with { Center = solid.Center - new Vector2(0.8f) }, _ => new Vector3(0.12f, 0.14f, 0.10f));
            foreach (var solid in wall.Solids()) Fill(solid.Grow(0.4f), _ => stone);
        }
        foreach (var b in plan.Buildings)
        {
            var color = b.Plan.Kind is BuildingKind.House or BuildingKind.Barn or BuildingKind.Barracks ? roof : chapel;
            foreach (var part in b.Blocks()) Fill(part.Grow(1.1f) with { Center = part.Center - new Vector2(0.9f) }, _ => new Vector3(0.12f, 0.14f, 0.10f));
            foreach (var part in b.Blocks()) Fill(part.Grow(0.7f), q => color * (q.Y > 0 ? 1.1f : 0.8f));
        }

        var image = new Image(size, size);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var sum = Vector3.Zero;
                for (int k = 0; k < samples * samples; k++) sum += big.Get(x * samples + k % samples, y * samples + k / samples);
                image.Set(x, y, sum / (samples * samples));
            }
        return image;

        void Fill(Obb area, Func<Vector2, Vector3> color)
        {
            float r = area.Radius;
            int X(float v) => Math.Clamp((int)((v + t.Size / 2) / pixel), 0, big.Width - 1);
            for (int y = X(area.Center.Y - r); y <= X(area.Center.Y + r); y++)
                for (int x = X(area.Center.X - r); x <= X(area.Center.X + r); x++)
                {
                    var p = t.PointAt(0, 0) + new Vector2(x + 0.5f, y + 0.5f) * pixel;
                    if (area.Contains(p)) big.Set(x, y, color(area.ToLocal(p)));
                }
        }
    }
}
