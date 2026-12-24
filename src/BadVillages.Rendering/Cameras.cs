using System.Numerics;
using BadVillages.Core;

namespace BadVillages.Rendering;

/// <summary>Ready-made viewpoints, used by the app's view buttons and by the command line's pictures.</summary>
public static class Cameras
{
    public static readonly string[] Names = ["overview", "corner", "top", "street", "lane", "yard"];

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
            case "street": return Along(plan.Street, 0.33f, 2.2f, 30);
            case "lane": return plan.Lane is { } lane ? Along(lane, 0.1f, 3, 30) : Along(plan.Street, 0.6f, 2.2f, 30);
            case "yard":
                var b = plan.Buildings.Where(x => x.Plan.Kind == BuildingKind.House).OrderBy(x => x.Footprint.Center.Length()).FirstOrDefault();
                if (b is null) goto case "overview";
                var middle = new Vector3(b.Footprint.Center.X, b.Floor + 1.5f, b.Footprint.Center.Y);
                var side = b.Footprint.ToWorld(7, 15);
                return (new Vector3(side.X, MathF.Max(b.Floor, t.HeightAt(side)) + 4.5f, side.Y), middle);
            default: throw new ArgumentException($"Unknown view '{name}'. Available: {string.Join(", ", Names)}.");
        }

        (Vector3, Vector3) Along(Polyline line, float share, float height, float ahead)
        {
            float s = line.Length * share;
            return (t.On(line.At(s).Position) + Vector3.UnitY * height, t.On(line.At(s + ahead).Position) + Vector3.UnitY * (height * 0.8f));
        }
    }

    public static (Vector3 Eye, Vector3 Target) Around(ViewScene scene, float yaw, float pitch, float zoom = 1)
    {
        var back = new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        return (scene.Center + back * scene.Radius / MathF.Sin(View.FieldOfView / 2) / zoom, scene.Center);
    }
}
