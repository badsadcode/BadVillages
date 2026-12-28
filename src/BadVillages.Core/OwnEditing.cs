using System.Numerics;

namespace BadVillages.Core;

/// <summary>What happens to a village when somebody designs one of its houses.</summary>
public static class OwnEditing
{
    /// <summary>What a home on the screen looks like as a drawing, or null for buildings that cannot be drawn.</summary>
    /// <param name="recipe">The current one, which may be newer than the village.</param>
    public static OwnHouse? Drawing(this Village village, VillageRecipe recipe, string model)
    {
        if (recipe.OwnHouses.Of(model) is { } own) return own;
        if (!CanDraw(model) || OwnHouses.IsName(model)) return null;
        var plan = village.Plan.Catalog.Blueprint(model);
        ulong seed = village.SeedOf(plan);
        var inside = recipe.Interiors.Of(model) is { } design ? InteriorReading.Of(plan, design, seed, village.Set).Plan : InteriorPlanner.Plan(plan, seed, village.Set);
        return OwnHouse.Of(inside, recipe.OwnHouses.NextName(), model);
    }

    /// <summary>Whether this is a home. Only those can have rooms of their own so far.</summary>
    public static bool CanDraw(string model) => OwnHouses.IsName(model) || model.StartsWith("House") || model.StartsWith("Townhouse");

    /// <summary>
    /// The village with a new plan for one house, and for no other. Whatever was drawn at some place stays there on the land,
    /// unless the house has grown into something: then it moves with its yard to the closest place that is free.
    /// </summary>
    /// <returns>Null and the reason if it cannot be built.</returns>
    public static (VillageRecipe? Recipe, string? Problem) WithOwn(this Village village, VillageRecipe recipe, int yard, int building, OwnHouse house)
    {
        var layout = OwnLayout.Read(house);
        if (layout.Problems.Count > 0) return (null, Sentence(layout.Problems[0].Text));
        var mine = recipe.TakenOver(village.Plan);
        var catalog = village.Plan.Catalog;
        if (mine.Placed!.Of(yard) is not { } place || building >= place.Buildings.Count) return (null, "That house is gone.");
        var there = place.Buildings[building];
        var old = mine.OwnHouses.Of(there.Model);
        // Copies share a plan until somebody changes one of them.
        bool alone = old is not null && mine.Placed.All.Sum(p => p.Buildings.Count(b => b.Model == old.Name)) == 1;
        house = house with { Name = alone ? old!.Name : mine.OwnHouses.NextName(), Doorways = [.. layout.Doorways.Where(d => d.Chosen).Select(d => OwnSpot.Of(d.At))] };
        var plan = catalog.Own(house);

        Vector2 HalfOf(string model) => model == house.Name ? plan.Half : mine.OwnHouses.Of(model) is { } other ? catalog.Own(other).Half : catalog.Blueprint(model).Half;
        var changed = place with { Buildings = [.. place.Buildings.Select((b, i) => i != building ? b : OwnLayout.Moved(b, old is null ? new Pose(0, Vector2.Zero) : OwnLayout.Read(old).ToBuilding, layout, house.Name))] };
        var others = mine.Placed.All.Where(p => p.Id != yard).SelectMany(p => p.Buildings.Select((b, i) => p.Footprint(i, HalfOf(b.Model)))).ToList();
        string? Trouble(Placement p)
        {
            for (int i = 0; i < p.Buildings.Count; i++)
            {
                var area = p.Footprint(i, HalfOf(p.Buildings[i].Model));
                if (village.Plan.Hindrance(area) is { } why) return why;
                if (others.Any(o => o.Overlaps(area.Grow(-0.2f)))) return "Another building is in the way there.";
            }
            return null;
        }
        for (int i = 0; i < changed.Buildings.Count; i++)
            if (i != building && changed.Footprint(i, HalfOf(changed.Buildings[i].Model)).Overlaps(changed.Footprint(building, plan.Half).Grow(-0.2f)))
                return (null, $"The {Planner.NameOf(changed.Buildings[i].Model)} beside it is in the way. Move that first.");
        // What stood in a tight place before may stay there.
        if (Trouble(changed) is { } problem && Trouble(place) is null)
        {
            var free = Around().FirstOrDefault(p => Trouble(p) is null);
            if (free is null) return (null, problem + " The house needs more room: move it first, or make it smaller.");
            changed = free;
        }
        changed = Grown(changed, building, plan);

        var houses = mine.OwnHouses.With(house);
        var placed = mine.Placed.With(changed);
        var used = placed.All.SelectMany(p => p.Buildings).Select(b => b.Model).ToHashSet();
        var interiors = mine.Interiors;
        if (old is not null && interiors.Of(old.Name) is { } rooms) interiors = interiors.With(OwnBuilder.Refit(rooms, catalog.Own(old), plan, village.SeedOf(plan), village.Set));
        foreach (var gone in houses.All.Where(h => !used.Contains(h.Name))) interiors = interiors.Without(gone.Name);
        return (mine with { OwnHouses = new([.. houses.All.Where(h => used.Contains(h.Name))]), Placed = placed, Interiors = interiors }, null);

        // Backwards first, because the road is in front.
        IEnumerable<Placement> Around() =>
            from x in Enumerable.Range(-12, 25) from z in Enumerable.Range(-20, 29)
            let step = new Vector2(x, z) / 2 orderby step.Length() + (z > 0 ? 1 : 0) + MathF.Abs(x) * 0.1f
            let to = changed.Area.ToWorld(step.X, step.Y) select changed with { X = to.X, Z = to.Y };
    }

    /// <summary>The yard, large enough for a house that has grown.</summary>
    private static Placement Grown(Placement yard, int building, BuildingPlan plan)
    {
        var area = yard.Area;
        var ground = OwnLayout.Union(yard.Footprint(building, plan.Half + new Vector2(plan.Clearance + 0.5f)).Corners().Select(area.ToLocal).Select(p => Rect.Around(p, Vector2.Zero)).Append(Rect.Around(Vector2.Zero, area.Half)));
        if (ground.Width < yard.Width + 0.01f && ground.Depth < yard.Depth + 0.01f) return yard;
        var middle = area.ToWorld(ground.Center.X, ground.Center.Y);
        return yard with
        {
            X = Placement.Round(middle.X, 3), Z = Placement.Round(middle.Y, 3), Width = Placement.Round(ground.Width, 2), Depth = Placement.Round(ground.Depth, 2),
            Buildings = [.. yard.Buildings.Select(b => b with { X = Placement.Round(b.X - ground.Center.X, 3), Z = Placement.Round(b.Z - ground.Center.Y, 3) })],
        };
    }

    /// <summary>The next look for a house that keeps its rooms.</summary>
    public static OwnHouse NextLook(OwnHouse house) => house with { From = house.From[..^1] + (char)('A' + (house.From[^1] - 'A' + 1) % 8) };

    internal static string Sentence(string problem) => char.ToUpperInvariant(problem[0]) + problem[1..] + ".";
}
