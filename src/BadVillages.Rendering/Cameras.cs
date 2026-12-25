using System.Numerics;
using BadVillages.Core;

namespace BadVillages.Rendering;

/// <summary>Ready-made viewpoints, used by the app's view buttons and by the command line's pictures.</summary>
public static class Cameras
{
    public static readonly string[] Names = ["overview", "corner", "top", "street", "lane", "green", "stream", "bridge", "yard", "wall", "harbour", "quay", "walkway", "castle", "garrison", "entrance", "ruin", "ancient"];

    public static (Vector3 Eye, Vector3 Target) Get(Village village, string name)
    {
        var plan = village.Plan;
        var t = plan.Terrain;
        float size = t.Size;
        var center = new Vector3(0, t.HeightAt(Vector2.Zero), 0);
        switch (name)
        {
            case "overview": return (center + new Vector3(0.46f, 0.50f, 0.74f) * size, center);
            case "corner": return (center + new Vector3(-0.62f, 0.34f, 0.42f) * size, center);
            case "top": return (center + new Vector3(0, 1.5f, 0.02f) * size, center);
            case "street" when plan.Quarters.Count > 0: return Along(plan.Quarters[0].Lanes[plan.Quarters[0].Lanes.Count / 2], 0.08f, 2.4f, 24);
            case "street" when plan.Streets.Count > 0: return Along(plan.Streets[0], 0.33f, 2.2f, 30);
            case "lane" when plan.Tracks.Count > 0: return Along(plan.Lane ?? plan.Tracks[0], 0.1f, 3, 30);
            case "lane" when plan.Streets.Count > 0: return Along(plan.Streets[^1], 0.6f, 2.2f, 30);
            case "street" or "lane": goto case "overview";
            case "green":
                // Over the pond if there is one, else over the grass.
                var area = plan.Ponds.Select(w => w.Shore).Concat(plan.Commons).FirstOrDefault();
                if (area is null && plan.Plots.All(p => p.Kind != PlotKind.Green)) goto case "overview";
                var heart = area?.Centre ?? plan.Plots.First(p => p.Kind == PlotKind.Green).Area.Center;
                var stand = heart + Vector2.Normalize(plan.Greens.Count > 0 && Vector2.Distance(plan.Greens[0].Centre, heart) > 3 ? heart - plan.Greens[0].Centre : new Vector2(0.6f, 1)) * (area is null ? 22 : MathF.Sqrt(area.Area) * 0.5f + 20);
                stand = Vector2.Clamp(stand, new Vector2(-size / 2), new Vector2(size / 2));
                // Around a market the houses stand close, so look for a gap, or step onto the square.
                if (plan.Squares.Count > 0 && plan.Ponds.Count == 0)
                    stand = (from reach in new[] { 1f, 0.85f, 0.7f, 0.55f } from turn in Enumerable.Range(0, 12) select heart + Vector2.Transform((stand - heart) * reach, Matrix3x2.CreateRotation(turn * MathF.Tau / 12)))
                        .FirstOrDefault(p => plan.Buildings.All(b => Enumerable.Range(0, 12).All(i => b.Footprint.Distance(Vector2.Lerp(p, heart, i / 12f)) > 2.5f)), stand);
                return (t.On(stand) + Vector3.UnitY * 7.5f, t.On(heart) + Vector3.UnitY);
            case "stream":
                // Across the water at the mill's wheel, or along it at a bridge.
                if (plan.Buildings.FirstOrDefault(x => x.Plan.Kind == BuildingKind.WaterMill) is { } mill)
                {
                    float back = -mill.Footprint.Half.Y;
                    return Clear(mill.Footprint.ToWorld(0, back - 1.5f), mill.Floor + 1.4f, from x in new[] { 9f, -9, 5, -5, 12, -12 } select mill.Footprint.ToWorld(x, back - 14 + MathF.Abs(x) * 0.2f));
                }
                if (plan.Bridges.Count > 0) return Bridge(plan.Bridges[0]);
                if (plan.Watercourses.Count > 0) return Along(plan.Watercourses[0].Line, 0.35f, 6, 25);
                goto case "overview";
            case "bridge" when plan.Bridges.Count > 0: return Bridge(plan.Bridges[0]);
            case "bridge": goto case "stream";
            case "wall" when (plan.Rampart ?? plan.Castle?.Wall) is { } wall && wall.Gates.OrderBy(g => g.Kind).FirstOrDefault() is { } gate:
                return Clear(gate.Area.Center, t.HeightAt(gate.Area.Center) + 3, from z in new[] { 21f, 17, 25 } from x in new[] { 9f, -9, 4, -4, 14, -14 } where t.Inside(gate.Area.ToWorld(x, z), 0) || z < 20 select gate.Area.ToWorld(x, z));
            case "wall": goto case "overview";
            case "harbour" when plan.Sea is { } sea:
                // From above the water, past the end of the main pier, towards the village.
                var land = plan.Piers.Count > 0 ? plan.Piers[0].Root : sea.Coast.At(sea.Coast.Length / 2).Position;
                Vector2 inland = sea.Inland(land), beside = new(-inland.Y, inland.X);
                var over = Vector2.Clamp(land - inland * 44 + beside * 26, new Vector2(-size / 2), new Vector2(size / 2));
                return (new Vector3(over.X, sea.Level + 13, over.Y), new Vector3(land.X + inland.X * 6, sea.Level + 1, land.Y + inland.Y * 6));
            case "harbour": goto case "overview";
            case "quay" when plan.Quay is { } quay:
                // Along the edge, from where most of it can be seen.
                Vector2 here = quay.Edge.At(quay.Length * 0.16f).Position, toward = quay.Edge.At(quay.Length * 0.62f).Position, land0 = plan.Sea!.Inland(quay.Edge.At(quay.Length / 2).Position);
                here += land0 * 7.5f;
                return (new Vector3(here.X, quay.Top + 3.2f, here.Y), new Vector3(toward.X, quay.Top + 1.8f, toward.Y));
            case "quay": goto case "harbour";
            case "walkway" when plan.Catalog.Find("WallLanding") is { } landing && plan.Instances.Where(i => i.Model == landing).ToList() is { Count: > 0 } bends:
                // A bend of the walk behind a palisade, from inside the town.
                var bend = bends.OrderBy(i => i.Position.LengthSquared()).First();
                var from = bend.Position + Vector3.Transform(new Vector3(3.5f, 0, -5.5f), bend.Rotation) + Vector3.UnitY * 3.6f;
                return (from, bend.Position);
            case "walkway": goto case "wall";
            case "entrance" when plan.Catalog.Find("StreetGate") is { } arch && plan.Instances.FindIndex(i => i.Model == arch) is >= 0 and var gateAt:
                // From outside, through the gate over the street.
                Vector3 outward = Vector3.Transform(Vector3.UnitZ, plan.Instances[gateAt].Rotation), under = plan.Instances[gateAt].Position;
                if (Vector3.Dot(outward, under) < 0) outward = -outward;
                return (under + outward * 9 + new Vector3(outward.Z, 0, -outward.X) * 1.6f + Vector3.UnitY * 2.1f, under + Vector3.UnitY * 2.5f);
            case "entrance" when plan.Streets.Count > 0: return Along(plan.Streets[0], 0.04f, 2.2f, 30);
            case "entrance": goto case "overview";
            case "castle" when plan.Castle is { } castle:
                // From the side of the gate, high enough to look into the courtyard.
                var centre = castle.Area.Centre;
                var gateway = castle.Wall?.Gates.FirstOrDefault()?.Area;
                Vector2 front = gateway is { } g ? g.AxisZ : -Vector2.Normalize(centre + new Vector2(0.01f)), aside = new(-front.Y, front.X);
                float span = MathF.Sqrt(castle.Area.Area);
                var seen = Vector2.Clamp((gateway?.Center ?? centre) + front * (span * 0.75f) + aside * span * 0.55f, new Vector2(-size / 2), new Vector2(size / 2));
                return (new Vector3(seen.X, castle.Level + span * 0.42f, seen.Y), new Vector3(centre.X, castle.Level + 3.5f, centre.Y));
            case "castle": goto case "overview";
            case "garrison" when plan.Garrisons.Count > 0:
                // From the walk above the gate, or from where that would be, over the yard.
                var garrison = plan.Garrisons[0];
                var way = plan.Rampart?.Gates.Where(x => MathF.Abs(garrison.Distance(x.Area.Center)) < 12).Select(x => (Obb?)x.Area).FirstOrDefault();
                Vector2 inside = garrison.Centre, above = way is { } w ? w.Center - w.AxisZ * 4 : garrison.Points[0];
                // Beside the drill ground, if there is one.
                if (plan.Catalog.Find("TrainingDummy") is { } dummy && plan.Instances.Where(i => i.Model == dummy).Select(i => new Vector2(i.Position.X, i.Position.Z)).ToList() is { Count: > 0 } drill) {
                    inside = drill.Aggregate(Vector2.Zero, (sum, p) => sum + p) / drill.Count;
                    var turned = plan.Instances.First(i => i.Model == dummy).Rotation;
                    Vector2 Spot(float x, float z) => Vector3.Transform(new Vector3(x, 0, z), turned) is var v ? inside + new Vector2(v.X, v.Z) : inside;
                    // The first corner where no house is in the way.
                    var spots = new[] { Spot(9, 14), Spot(-9, 14), Spot(12, 6), Spot(-12, 6), Spot(9, -14), Spot(-9, -14) };
                    var archer = spots.Where(p => garrison.Contains(p) && plan.Castle?.Area.Touches(new Obb(p, Vector2.One, 0), 5) != true && !plan.Buildings.Any(x => x.Footprint.Grow(2.5f).Contains(p))).DefaultIfEmpty(spots[0]).First();
                    return (new Vector3(archer.X, t.HeightAt(archer) + 5.5f, archer.Y), new Vector3(inside.X, t.HeightAt(inside) + 1.5f, inside.Y));
                }
                return (new Vector3(above.X, t.HeightAt(above) + 9.5f, above.Y), new Vector3(inside.X, t.HeightAt(inside) + 1, inside.Y));
            case "garrison": goto case "castle";
            case "yard":
                var b = plan.Buildings.Where(x => x.Plan.Kind == BuildingKind.House).OrderBy(x => x.Footprint.Center.Length()).FirstOrDefault();
                if (b is null) goto case "overview";
                var middle = new Vector3(b.Footprint.Center.X, b.Floor + 1.5f, b.Footprint.Center.Y);
                var side = b.Footprint.ToWorld(7, 15);
                return (new Vector3(side.X, MathF.Max(b.Floor, t.HeightAt(side)) + 4.5f, side.Y), middle);
            case "ruin":
                // The one furthest gone.
                var ruin = plan.Buildings.Where(x => x.Plan.Decay != Decay.None).MaxBy(x => (int)x.Plan.Decay * 100 + x.Footprint.Half.Length());
                if (ruin is null) goto case "overview";
                return Clear(ruin.Footprint.Center, ruin.Floor + 1.2f, from x in new[] { 9f, -9, 5, -5 } select ruin.Footprint.ToWorld(x, ruin.Footprint.Half.Y + 9));
            case "ancient":
                if (plan.Ancients.Count == 0) goto case "overview";
                var site = plan.Ancients[0].Area;
                return Clear(site.Center, t.RangeIn(site).Max + 2.4f, from x in new[] { 8f, -8 } from far in new[] { 13f, 10 } select site.ToWorld(x, site.Half.Y + far));
            default: throw new ArgumentException($"Unknown view '{name}'. Available: {string.Join(", ", Names)}.");
        }

        (Vector3, Vector3) Bridge(Bridge b) => Clear(b.Area.Center, b.Deck, from x in new[] { 10f, -10 } from z in new[] { 4f, -4, 8, -8 } select b.Area.ToWorld(x + MathF.Sign(x) * b.Area.Half.X, z + MathF.Sign(z) * b.Area.Half.Y));

        // The first spot with no tree or house in the way, else the best of them.
        (Vector3, Vector3) Clear(Vector2 at, float height, IEnumerable<Vector2> spots)
        {
            float Room(Vector2 eye) => plan.Instances.Where(i => plan.Catalog.Models[i.Model].Kind == ModelKind.Nature).Select(i => new Polyline([eye, at]).Closest(new Vector2(i.Position.X, i.Position.Z)).Distance)
                .Concat(plan.Buildings.Where(b => b.Footprint.Distance(at) > 3).Select(b => Enumerable.Range(0, 6).Min(k => b.Footprint.Distance(Vector2.Lerp(eye, at, k / 6f))))).DefaultIfEmpty(9).Min();
            var best = spots.Where(p => t.Inside(p, 0)).DefaultIfEmpty(Vector2.Zero).MaxBy(p => MathF.Min(Room(p), 3.5f));
            return (new Vector3(best.X, MathF.Max(t.HeightAt(best), height - 1.5f) + 3.4f, best.Y), new Vector3(at.X, height, at.Y));
        }

        (Vector3, Vector3) Along(Polyline line, float share, float height, float ahead)
        {
            float s = line.Length * share;
            return (t.On(line.At(s).Position) + Vector3.UnitY * height, t.On(line.At(s + ahead).Position) + Vector3.UnitY * (height * 0.8f));
        }
    }

    /// <summary>Standing in the main room, looking at the hearth or down the length of the room.</summary>
    public static (Vector3 Eye, Vector3 Target) Indoors(Interior interior)
    {
        var plan = interior.Plan;
        Vector3 At(Vector2 p, float y) => interior.At(p, y);
        if (plan.Building.Kind == BuildingKind.Chapel) return (At(plan.Door - Vector2.UnitX * 0.8f, 1.65f), At(new Vector2(-plan.Hall.Width / 2, 0), 1.2f));
        var room = (plan.Rooms.FirstOrDefault(r => r.Storey == 0 && r.Area.Grow(0.1f).Contains(plan.Door)) ?? plan.Rooms[0]).Area;
        // Not from behind the open door, nor past it.
        var target = plan.Hearth is { } fire ? new Vector2(fire.Mouth > 0 ? fire.Area.MaxX : fire.Area.MinX, 0) : new Vector2(plan.Door.X, room.Center.Y);
        var walk = new RoomWalk(plan, 0, plan.Door);
        var leaf = Rect.Around(plan.Door - new Vector2(0, 0.4f), new Vector2(0.75f, 0.9f));
        bool Clear(Vector2 p) => walk.Near(p, 0.05f) && Enumerable.Range(0, 9).All(i => !leaf.Contains(Vector2.Lerp(p, target, i / 8f)));
        // Nor through the stair or tall furniture.
        var tall = plan.Furnishings.Where(f => f.Storey == 0 && Furniture.Get(f.Model).Height > 1.1f).Select(f => f.Area).Concat(plan.Stair is { } s ? [s.Area] : []).ToList();
        bool Hidden(Vector2 p) => Enumerable.Range(0, 24).Any(i => tall.Any(a => a.Grow(0.25f).Contains(Vector2.Lerp(p, target, i / 24f))));
        float Rate(Vector2 p) => Vector2.Distance(p, target) - (Hidden(p) ? 4 : 0) - (plan.Hearth is { } f && (p.X - target.X) * f.Mouth < 0.8f ? 5 : 0);
        var eye = (from x in Enumerable.Range(1, 19) from z in Enumerable.Range(1, 19) select new Vector2(room.MinX + room.Width * x / 20, room.MinZ + room.Depth * z / 20)).Where(Clear).DefaultIfEmpty(plan.Door).MaxBy(Rate);
        return (At(eye, 1.65f), At(target, 0.95f));
    }

    public static (Vector3 Eye, Vector3 Target) Around(ViewScene scene, float yaw, float pitch, float zoom = 1)
    {
        var back = new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        return (scene.Center + back * scene.Radius / MathF.Sin(View.FieldOfView / 2) / zoom, scene.Center);
    }
}
