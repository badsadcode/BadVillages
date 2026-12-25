using System.Numerics;

namespace BadVillages.Core;

/// <summary>Paints grass, roads, yards and fields into one picture for the whole terrain.</summary>
public static class GroundPainter
{
    /// <remarks>With the rich look, alpha says how much is earth instead of grass, which tells <see cref="GroundDetail"/> where to go.
    /// Where some of the ground is paved, 0 to a half is grass to earth and a half to 1 earth to paving; see <see cref="Split"/>.</remarks>
    /// <param name="overlay">Only what the village did to the ground; alpha says how much of the grass is gone. For land that has its own look.</param>
    public static Image Paint(VillagePlan plan, int size, bool overlay = false)
    {
        var t = plan.Terrain;
        var colors = plan.Style.Colors;
        Vector3 C(string name) => Image.Color(colors[name]);
        Vector3 grass = C("grass"), dry = C("grassDry"), dirt = C("dirt"), soil = C("soil"), crop = C("crop"), leaf = C("leaf");
        bool paddies = plan.Style.Paddies;
        ulong seed = plan.Recipe.Seed + 9000;
        bool rich = plan.Recipe.Look == Look.Rich && !overlay;

        // Distances are kept on the terrain's grid; they are smooth enough to read between its points.
        var street = Distances(t, plan.Streets);
        var lane = Distances(t, plan.Tracks);
        var greens = Distances(t, plan.Greens);
        var quarters = plan.Quarters.Count == 0 && plan.Castle is null && plan.Garrisons.Count == 0 ? null : Distances(t, [.. plan.Quarters.Select(q => q.Area), .. plan.Garrisons, .. plan.Castle is { } castle ? new[] { castle.Area } : []]);
        var water = ToWater(plan);
        var paths = Distances(t, plan.Paths, 5);
        var channel = Channels(plan);
        var paved = plan.Paved ? Paving(plan, street) : null;
        // What the coast is covered with; under water it darkens with depth.
        var sea = plan.Sea;
        var sand = plan.Style.Colors.ContainsKey("sand") ? C("sand") : Vector3.Lerp(dirt, new Vector3(0.93f, 0.84f, 0.66f), 0.6f);
        var cobble = plan.Style.Colors.ContainsKey("paving") ? C("paving") : Vector3.Lerp(C("stone"), dirt, 0.22f);
        var walls = new float[Terrain.Side * Terrain.Side];
        var yards = new float[walls.Length];
        Parallel.For(0, Terrain.Side, z =>
        {
            for (int x = 0; x < Terrain.Side; x++)
            {
                var p = t.PointAt(x, z);
                walls[z * Terrain.Side + x] = plan.Buildings.Count == 0 ? 99 : plan.Buildings.Min(b => b.Distance(p));
                // A drawn wall can have gaps, and nobody wears the grass down where there is none.
                if (plan.Rampart is { } wall && (plan.Sketch.Wall is null || wall.Solids().Any(s => s.Distance(p) < 3))) walls[z * Terrain.Side + x] = MathF.Min(walls[z * Terrain.Side + x], MathF.Abs(wall.Ring.Distance(p, 6)) - Rampart.Thickness(wall.Kind) / 2);
                if (plan.Castle?.Wall is { } own && own.Solids().Any(s => s.Distance(p) < 3)) walls[z * Terrain.Side + x] = MathF.Min(walls[z * Terrain.Side + x], MathF.Abs(own.Ring.Distance(p, 6)) - Rampart.Thickness(own.Kind) / 2);
                yards[z * Terrain.Side + x] = plan.Plots.Any(q => q.Kind is PlotKind.Farm or PlotKind.Smithy or PlotKind.Tavern && q.Area.Contains(p)) ? 1 : 0;
            }
        });

        var image = new Image(size, size);
        float width = plan.Recipe.StreetWidth;
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + 0.5f) / size - 0.5f, (y + 0.5f) / size - 0.5f) * t.Size;
                float broad = Noise.Fbm(p.X / 26, p.Y / 26, seed, 3), fine = Noise.Fbm(p.X * 1.1f, p.Y * 1.1f, seed + 9, 3, 0.6f);
                var color = Vector3.Lerp(grass, dry, Math.Clamp(0.32f + broad * 0.8f + fine * 0.25f, 0, 1)) * (0.94f + 0.13f * fine);
                float earth = 0;
                if (rich) color = Meadow(p, color, broad, fine);
                float steep = t.SlopeAt(p);
                color = Vector3.Lerp(color, dirt * 0.85f, Curve.Smooth(0.6f, 1.0f, steep + fine * 0.15f) * 0.7f);
                if (rich) earth = Curve.Smooth(0.6f, 1.0f, steep + fine * 0.15f) * 0.7f;
                var added = dirt * 0.01f;
                float covered = 0.01f; // never quite zero, so the colour is right where alpha fades out
                void Cover(Vector3 with, float share, float bareEarth = 1)
                {
                    earth += (bareEarth - earth) * share;
                    color = Vector3.Lerp(color, with, share);
                    added = Vector3.Lerp(added, with, share);
                    covered += (1 - covered) * share;
                }

                // Geese and goats keep a green short and even.
                float lawn = Curve.Smooth(0.5f, -0.7f, t.Sample(greens, p) + fine * 0.6f);
                if (lawn > 0) Cover(Vector3.Lerp(grass, dry, 0.18f + 0.2f * broad) * (1.06f + 0.09f * fine), lawn * (overlay ? 0.5f : 0.8f), 0);

                foreach (var f in plan.Fields)
                {
                    var q = f.Area.ToLocal(p);
                    var inside = f.Area.Half - Vector2.Abs(q);
                    float edge = MathF.Min(inside.X, inside.Y);
                    if (edge > 0) Cover(paddies ? PaddyColor(f, q, crop, grass, leaf, fine) : FieldColor(f, q, soil, crop, grass, fine), Curve.Smooth(0.1f, 0.9f, edge + fine * 0.5f) * (f.Fallow ? 0.22f : 1), 0.45f);
                }
                foreach (var g in plan.Gardens)
                    if (g.Contains(p)) Cover(soil * (0.92f + 0.12f * fine), Curve.Smooth(0, 0.35f, MathF.Min(g.Half.X - MathF.Abs(g.ToLocal(p).X), g.Half.Y - MathF.Abs(g.ToLocal(p).Y))));

                // Bare earth: worn around walls and through farmyards, solid on paths and roads.
                float wobble = Noise.Fbm(p.X * 0.55f, p.Y * 0.55f, seed + 20, 2) * 0.8f;
                if (rich) wobble += 0.35f * fine; // grass reaches into the road in tufts, not in a clean curve
                float bare = 0.75f * Curve.Smooth(1.9f, 0.4f, t.Sample(walls, p) + wobble);
                bare = MathF.Max(bare, 0.36f * t.Sample(yards, p) * Curve.Smooth(-0.5f, 0.7f, broad + fine));
                if (quarters is not null) bare = MathF.Max(bare, 0.9f * Curve.Smooth(1.2f, -0.6f, t.Sample(quarters, p) + wobble)); // so many feet, so little ground
                bare = MathF.Max(bare, 0.85f * Curve.Smooth(1.15f, 0.35f, t.Sample(paths, p) + wobble * 0.4f));
                bare = MathF.Max(bare, Track(t.Sample(lane, p), plan.LaneWidth));
                float border = t.Size / 2 - MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y));
                bare = MathF.Max(bare, Track(t.Sample(street, p), width) * (overlay ? Curve.Smooth(0, 22, border + wobble * 6) : 1)); // out there the road runs into a meadow
                if (channel is not null) bare *= Curve.Smooth(0.05f, -0.3f, t.Sample(channel, p)); // the road goes over the bridge, not through the water
                if (rich)
                {
                    // Tufts stand or are trodden down; there is little in between.
                    float tuft = Noise.Fbm(p.X * 1.9f, p.Y * 1.9f, seed + 47, 3, 0.65f);
                    bare = Curve.Smooth(0.22f, 0.72f, bare + 0.42f * tuft * Curve.Smooth(0, 0.2f, bare));
                }
                var ground = dirt * (0.95f + 0.14f * fine + 0.06f * broad);
                if (rich) ground = Trodden(p, ground, fine);
                Cover(ground, bare);
                // Mud along the water, dark silt below it.
                float shore = t.Sample(water, p);
                if (shore < 3)
                {
                    Cover(dirt * (0.72f + 0.1f * fine), 0.8f * Curve.Smooth(0.9f, 0.1f, shore + wobble * 0.6f) * (1 - bare));
                    Cover(soil * 0.45f, Curve.Smooth(0, -2.2f, shore) * (1 - bare));
                }
                if (sea is not null && sea.Distance(p) is var coast && coast < plan.Recipe.Beach + 6 && !(plan.Quay is not null && coast > 0 && plan.Quay.Near(p) is var (_, past, _) && plan.Quay.Distance(p) < plan.Recipe.Beach + 8 && past <= 0))
                {
                    float above = t.HeightAt(p) - sea.Level, wander = wobble * 2.2f + 1.2f * broad;
                    var strand = sand * (0.97f + 0.10f * fine + 0.05f * broad);
                    if (rich && Noise.Hash((int)MathF.Floor(p.X * 7), (int)MathF.Floor(p.Y * 7), seed + 60) is var pebble && pebble > 0.985f) strand *= pebble > 0.993f ? 0.72f : 1.12f;
                    // Dark where the last wave reached, and a line of foam and weed at its edge.
                    float reach = above + 0.07f * MathF.Sin(p.X * 0.5f + 2 * broad) * MathF.Cos(p.Y * 0.45f) + 0.03f * fine;
                    strand *= 1 - 0.32f * Curve.Smooth(0.2f, 0.08f, reach);
                    strand = Vector3.Lerp(strand, new Vector3(0.90f, 0.91f, 0.87f), 0.55f * Curve.Smooth(0.035f, 0.01f, MathF.Abs(reach - 0.05f)));
                    strand = Vector3.Lerp(strand, new Vector3(0.24f, 0.22f, 0.13f), 0.5f * Curve.Smooth(0.03f, 0.008f, MathF.Abs(reach - 0.24f - 0.05f * broad)) * Curve.Smooth(-0.1f, 0.25f, fine));
                    strand = Vector3.Lerp(strand, sand * new Vector3(0.36f, 0.46f, 0.46f), Curve.Smooth(-0.1f, -1.8f, above));
                    Cover(strand, Curve.Smooth(plan.Recipe.Beach + 2.2f, plan.Recipe.Beach - 1.2f, coast + wander) * (1 - 0.45f * bare * Curve.Smooth(2, 5, coast)), 0.9f);
                }
                float paving = 0;
                if (paved is not null)
                {
                    // The edge crumbles stone by stone.
                    float worn = Noise.Fbm(p.X * 0.8f, p.Y * 0.8f, seed + 50, 2) * 0.35f + 0.25f * (Noise.Hash((int)MathF.Floor(p.X * 5), (int)MathF.Floor(p.Y * 5), seed + 51) - 0.5f);
                    paving = Curve.Smooth(0.42f, 0.58f, t.Sample(paved, p) + worn * 0.6f);
                    if (channel is not null) paving *= Curve.Smooth(0.05f, -0.3f, t.Sample(channel, p));
                    if (paving > 0) Cover(Cobbles(p, fine, broad), paving);
                }
                if (overlay) color = added / covered;
                // Grain at the size of the pixels keeps the ground from looking blurred up close.
                color *= 0.955f + 0.09f * Noise.Hash(x, y, seed) + 0.05f * Noise.Value(p.X * 4.2f, p.Y * 4.2f, seed + 30);
                image.Set(x, y, color);
                if (overlay) image.Pixels[(y * size + x) * 4 + 3] = (byte)(covered * 255);
                if (rich) image.Pixels[(y * size + x) * 4 + 3] = (byte)((paved is null ? earth : MathF.Max(earth * 0.5f, 0.5f * paving + 0.5f * paving * paving)) * 255);

                float Track(float distance, float w)
                {
                    float body = Curve.Smooth(w / 2 + 0.5f, w / 2 - 0.35f, distance + wobble * 0.7f);
                    // Grass survives along the edges and between the wheels.
                    float ruts = 0.80f + 0.20f * Curve.Smooth(0.7f, 0.2f, MathF.Abs(distance - 0.75f));
                    return body * ruts;
                }
            }
        });
        return image;

        // Pale where feet polish it, darker and greener where nobody walks.
        Vector3 Cobbles(Vector2 p, float fine, float broad)
        {
            float worn = Noise.Fbm(p.X / 5, p.Y / 5, seed + 52, 3), stone = Noise.Hash((int)MathF.Floor(p.X * 5.5f), (int)MathF.Floor(p.Y * 5.5f), seed + 53);
            var color = cobble * (0.94f + 0.16f * worn + 0.08f * fine + 0.10f * (stone - 0.5f));
            return Vector3.Lerp(color, grass * 0.9f, 0.16f * Curve.Smooth(0.1f, 0.5f, broad - worn * 0.5f));
        }

        // Darker clover, bleached tips and flowers that keep together.
        Vector3 Meadow(Vector2 p, Vector3 color, float broad, float fine)
        {
            float clover = Curve.Smooth(0.10f, 0.45f, Noise.Fbm(p.X / 6.5f, p.Y / 6.5f, seed + 40, 3, 0.55f)), tuft = Noise.Value(p.X * 2.6f, p.Y * 2.6f, seed + 41);
            color = Vector3.Lerp(color, grass * new Vector3(0.74f, 0.88f, 0.72f), 0.45f * clover) * (1 + 0.09f * tuft);
            color = Vector3.Lerp(color, dry * 1.12f, 0.30f * Curve.Smooth(0.25f, 0.8f, tuft + fine) * (1 - clover));
            float bloom = Curve.Smooth(0.15f, 0.5f, Noise.Fbm(p.X / 9, p.Y / 9, seed + 42, 2) - 0.2f * broad);
            int cx = (int)MathF.Floor(p.X * 10), cy = (int)MathF.Floor(p.Y * 10);
            float pick = Noise.Hash(cx, cy, seed + 43);
            if (pick < 0.05f * bloom) color = Vector3.Lerp(color, Noise.Hash(cx >> 5, cy >> 5, seed + 44) < 0.5f ? new Vector3(0.93f, 0.92f, 0.84f) : new Vector3(0.90f, 0.76f, 0.26f), 0.5f);
            return color;
        }

        // Packed pale earth, darker where it stays damp, with stones in it.
        Vector3 Trodden(Vector2 p, Vector3 color, float fine)
        {
            float damp = Curve.Smooth(0.1f, 0.6f, Noise.Fbm(p.X / 3.2f, p.Y / 3.2f, seed + 45, 3, 0.55f));
            color *= 1.04f - 0.16f * damp;
            float stone = Noise.Hash((int)MathF.Floor(p.X * 6), (int)MathF.Floor(p.Y * 6), seed + 46);
            return stone > 0.985f ? color * 1.16f : stone < 0.012f ? color * 0.84f : color;
        }
    }

    /// <summary>How much every point of the grid is paved: squares with the road around them, and in a town the streets up to the houses.</summary>
    private static float[] Paving(VillagePlan plan, float[] street)
    {
        var t = plan.Terrain;
        var squares = Distances(t, plan.Squares);
        bool town = plan.Cobbled, chosen = plan.Recipe.Paving == StreetPaving.Cobbles;
        float half = plan.Recipe.StreetWidth / 2;
        var fronts = plan.Plots.Where(p => p.Kind is PlotKind.Townhouse or PlotKind.Tavern or PlotKind.Smithy or PlotKind.Chapel or PlotKind.Warehouse || chosen && p.Kind is PlotKind.Home or PlotKind.Farm or PlotKind.Rowhouse).Select(p => p.Area).ToList();
        var map = new float[street.Length];
        var quay = plan.Quay;
        Parallel.For(0, map.Length, i =>
        {
            var p = t.PointAt(i % Terrain.Side, i / Terrain.Side);
            float share = Curve.Smooth(half + 1.4f, half - 0.4f, squares[i]);
            if (quay is not null && plan.Sea!.Distance(p) > -1 && quay.Distance(p) < Quay.Apron + 3 && quay.Near(p) is var (away, beyond, _)) share = MathF.Max(share, Curve.Smooth(Quay.Apron + 1.2f, Quay.Apron - 0.2f, away) * Curve.Smooth(2.5f, 0.5f, beyond));
            // As far as the bridge.
            if (plan.PavedGarrison && street[i] < half + 2) foreach (var garrison in plan.Garrisons) share = MathF.Max(share, Curve.Smooth(10, 7, garrison.Distance(p, 12)) * Curve.Smooth(half + 0.7f, half - 0.3f, street[i]));
            if (town && street[i] < half + 6 && fronts.Count > 0)
            {
                // Beyond the last houses the street goes on as earth.
                float urban = Curve.Smooth(20, 9, fronts.Min(f => f.Distance(p)));
                share = MathF.Max(share, urban * Curve.Smooth(half + 1.1f, half + 0.1f, street[i]));
                foreach (var plot in plan.Plots)
                {
                    if (plot.Kind is not (PlotKind.Townhouse or PlotKind.Warehouse) || !plot.Area.Grow(1.4f).Contains(p)) continue;
                    // In front of a house up to its wall, and a little into the passage beside it.
                    float along = plot.Area.ToLocal(p).Y - plot.Area.Half.Y;
                    share = MathF.Max(share, Curve.Smooth(-3.2f, -1.6f, along));
                }
            }
            map[i] = share;
        });
        return map;
    }

    /// <summary>What the alpha of a paved village's ground says: how much is earth or paving instead of grass, and how much is paving.</summary>
    public static (Image Earth, Image Paving) Split(Image ground)
    {
        Image earth = new(ground.Width, ground.Height), paving = new(ground.Width, ground.Height);
        for (int y = 0; y < ground.Height; y++)
            for (int x = 0; x < ground.Width; x++)
            {
                float a = ground.Pixels[(y * ground.Width + x) * 4 + 3] / 255f * 2;
                earth.Set(x, y, new Vector3(MathF.Min(a, 1)));
                paving.Set(x, y, new Vector3(MathF.Max(a - 1, 0)));
            }
        return (earth, paving);
    }

    /// <summary>
    /// How much of the wild has to go, one pixel per height sample: white on plots, fields and roads, fading out over
    /// the clearing around them.
    /// </summary>
    public static Image Clearing(VillagePlan plan)
    {
        const float clearing = 26;
        var t = plan.Terrain;
        var street = Distances(t, plan.Streets);
        var lane = Distances(t, plan.Tracks);
        var greens = Distances(t, [.. plan.Commons]);
        var water = ToWater(plan);
        var image = new Image(Terrain.Side, Terrain.Side);
        Parallel.For(0, Terrain.Side, z =>
        {
            for (int x = 0; x < Terrain.Side; x++)
            {
                var p = t.PointAt(x, z);
                int i = z * Terrain.Side + x;
                float distance = MathF.Min(street[i] - plan.Recipe.StreetWidth / 2, (lane[i] - plan.LaneWidth / 2) * 2.5f);
                distance = MathF.Min(distance, MathF.Min(greens[i], water[i]));
                foreach (var plot in plan.Plots) distance = MathF.Min(distance, plot.Area.Distance(p));
                foreach (var field in plan.Fields) distance = MathF.Min(distance, field.Area.Distance(p));
                if (plan.Rampart is { } wall) distance = MathF.Min(distance, wall.Ring.Distance(p) - 4);
                if (plan.Castle is { } castle) distance = MathF.Min(distance, castle.Area.Distance(p) - castle.Clear);
                float border = t.Size / 2 - MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y));
                image.Set(x, z, new Vector3(Curve.Smooth(clearing, 2, distance) * Curve.Smooth(0, 12, border)));
            }
        });
        return image;
    }

    /// <summary>Flooded plots between grassy banks, some just planted, some nearly ripe.</summary>
    private static Vector3 PaddyColor(Field f, Vector2 q, Vector3 crop, Vector3 grass, Vector3 leaf, float fine)
    {
        float x = (q.X + f.Area.Half.X) / 7.5f, z = (q.Y + f.Area.Half.Y) / 9.5f + 0.35f * Noise.Hash((int)x, 5, f.Seed);
        float bank = MathF.Min(MathF.Min(x % 1, 1 - x % 1) * 7.5f, MathF.Min(z % 1, 1 - z % 1) * 9.5f);
        if (bank < 0.4f) return grass * (0.92f + 0.12f * fine);
        float ripe = Noise.Hash((int)x, (int)z, f.Seed);
        var water = Vector3.Lerp(new Vector3(0.36f, 0.45f, 0.44f), new Vector3(0.52f, 0.58f, 0.54f), Curve.Smooth(-0.4f, 0.4f, fine));
        var shoots = Vector3.Lerp(leaf * 1.3f, crop, Curve.Smooth(0.55f, 0.95f, ripe));
        // Rows of tufts, denser the older they are.
        float row = MathF.Sin(q.X * MathF.Tau / 0.5f) * MathF.Sin(q.Y * MathF.Tau / 0.7f), dense = 0.15f + 0.8f * ripe;
        return Vector3.Lerp(water, shoots, Curve.Smooth(-0.6f, 0.5f, row + dense * 2 - 1)) * (0.95f + 0.1f * fine);
    }

    private static Vector3 FieldColor(Field f, Vector2 q, Vector3 soil, Vector3 crop, Vector3 grass, float fine)
    {
        // Strips run away from the plot, each with its own crop.
        float strip = (q.X + f.Area.Half.X) / 5.2f; int i = (int)strip;
        float across = strip - i, furrow = MathF.Sin(q.X * MathF.Tau / 0.85f);
        int kind = (int)(Noise.Hash(i, 0, f.Seed) * 4);
        var color = kind switch
        {
            0 => soil * (1.08f + 0.16f * furrow),
            1 => crop * (0.98f + 0.07f * furrow),
            2 => Vector3.Lerp(crop, grass, 0.55f) * (1.02f + 0.08f * furrow),
            _ => grass * (0.86f + 0.10f * furrow),
        };
        if (across is < 0.05f or > 0.95f) color = grass * 0.92f;
        return color * (0.96f + 0.12f * fine);
    }

    /// <summary>How deep every point of the grid lies below the water of a stream, within a metre; null without streams.</summary>
    private static float[]? Channels(VillagePlan plan)
    {
        if (plan.Watercourses.Count == 0) return null;
        var map = new float[Terrain.Side * Terrain.Side];
        Parallel.For(0, map.Length, i =>
        {
            var p = plan.Terrain.PointAt(i % Terrain.Side, i / Terrain.Side);
            map[i] = -1;
            foreach (var w in plan.Watercourses)
                if (w.Closest(p) is var (distance, along) && distance < w.Width / 2 + 1.5f) map[i] = MathF.Max(map[i], MathF.Min(1, w.LevelAt(along) - plan.Terrain.HeightAt(p)));
        });
        return map;
    }

    private static float[] ToWater(VillagePlan plan)
    {
        var map = Distances(plan.Terrain, [.. plan.Ponds.Select(w => w.Shore)]);
        if (plan.Watercourses.Count > 0)
            Parallel.For(0, map.Length, i => map[i] = MathF.Min(map[i], plan.Watercourses.Min(w => w.Distance(plan.Terrain.PointAt(i % Terrain.Side, i / Terrain.Side)))));
        return map;
    }

    /// <summary>Metres to the nearest area, negative inside.</summary>
    private static float[] Distances(Terrain t, IReadOnlyList<Polygon> areas)
    {
        var map = new float[Terrain.Side * Terrain.Side];
        Parallel.For(0, Terrain.Side, z =>
        {
            for (int x = 0; x < Terrain.Side; x++) map[z * Terrain.Side + x] = areas.Count == 0 ? 99 : areas.Min(a => a.Distance(t.PointAt(x, z), 30));
        });
        return map;
    }

    private static float[] Distances(Terrain t, IReadOnlyList<Polyline> lines, float reach = 99)
    {
        var map = new float[Terrain.Side * Terrain.Side];
        Array.Fill(map, reach);
        foreach (var line in lines)
        {
            var min = line.Points.Aggregate(Vector2.Min) - new Vector2(reach);
            var max = line.Points.Aggregate(Vector2.Max) + new Vector2(reach);
            Parallel.For(0, Terrain.Side, z =>
            {
                for (int x = 0; x < Terrain.Side; x++)
                {
                    var p = t.PointAt(x, z);
                    if (p.X < min.X || p.Y < min.Y || p.X > max.X || p.Y > max.Y) continue;
                    ref float d = ref map[z * Terrain.Side + x];
                    d = MathF.Min(d, line.Closest(p).Distance);
                }
            });
        }
        return map;
    }
}
