using System.Numerics;

namespace BadVillages.Core;

/// <summary>What one level of detail of the whole village costs.</summary>
/// <param name="GroundTriangles">Ground and water.</param>
/// <param name="Batches">Draw calls when the engine draws copies of a mesh together: one per different mesh, plus the ground and the water.</param>
/// <param name="Objects">Draw calls when it does not.</param>
public readonly record struct LevelCost(int Triangles, int GroundTriangles, int Batches, int Objects);

/// <summary>A finished village: the plan, its models, the ground and the textures.</summary>
public sealed class Village
{
    /// <summary>Largest error of the ground mesh per level, in metres.</summary>
    private static readonly float[] GroundErrors = [0.05f, 0.18f, 0.5f];

    public required VillagePlan Plan { get; init; }
    public required IReadOnlyList<MeshData> Ground { get; init; }
    /// <summary>The surface of all ponds and streams; empty if there are none.</summary>
    public required MeshData Water { get; init; }
    /// <summary>With the rich look, alpha says how much of the grass has given way to earth.</summary>
    public required Image GroundTexture { get; init; }
    public required Image Atlas { get; init; }
    /// <summary>Only with the rich look.</summary>
    public Image? AtlasNormal { get; init; }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, Interior> _interiors = new();

    /// <summary>What it was made from. Where only rooms have changed since, it is newer than the plan's.</summary>
    public required VillageRecipe Recipe { get; init; }
    /// <summary>Anything the recipe asked for that did not fit, outside and inside.</summary>
    public IReadOnlyList<string> Notes => _notes ??= [.. Plan.Notes, .. InteriorNotes()];
    private IReadOnlyList<string>? _notes;
    public IReadOnlyList<Model> Models => Plan.Catalog.Models;
    public IReadOnlyList<Instance> Instances => Plan.Instances;

    /// <param name="textureSize">Side of the atlas in pixels; 0 is what the look is made for: 1024 simple, 2048 rich.</param>
    public static Village Generate(VillageRecipe recipe, int textureSize = 0, Land? land = null)
    {
        var plan = Planner.Plan(recipe, land);
        bool rich = recipe.Look == Look.Rich;
        if (textureSize == 0) textureSize = rich ? 2048 : 1024;
        Image? atlas = null, normal = null, painted = null;
        var ground = new MeshData[GroundErrors.Length];
        Parallel.Invoke(
            () => { if (rich) (atlas, normal) = RichAtlas.Get(BuildingStyle.Find(recipe.Style), textureSize, recipe.Materials, recipe.Masonry()); else atlas = Core.Atlas.Get(BuildingStyle.Find(recipe.Style), textureSize, recipe.Materials, recipe.Masonry()); },
            () => painted = GroundPainter.Paint(plan, rich ? textureSize : textureSize * 2),
            () => Parallel.For(0, ground.Length, i => ground[i] = plan.Terrain.BuildMesh(GroundErrors[i])));
        if (recipe.Materials is { } materials) plan.Notes.AddRange(materials.Problems());
        return new Village { Recipe = recipe, Plan = plan, Ground = ground, Water = WaterMesher.Build(plan), GroundTexture = painted!, Atlas = atlas!, AtlasNormal = normal };
    }

    /// <summary>The enterable version of a building, made when first asked for, or null if the model has no rooms. All copies of a model share it.</summary>
    public Interior? InteriorOf(int model)
    {
        if (Models[model].Plan is not { } plan || !InteriorPlan.Fits(plan)) return null;
        return _interiors.GetOrAdd(model, _ => Interior.Build(plan, Plan.Style, SeedOf(plan), Recipe.Interiors.Of(plan.Name), Recipe.StyleFurniture));
    }

    // By name, so adding models to the catalog does not move anybody's furniture.
    internal ulong SeedOf(BuildingPlan plan) => plan.Name.Aggregate(Recipe.SeedFor(plan.Name), (s, c) => Rng.Key(s, c));

    internal FurnitureSet? Set => Recipe.StyleFurniture ? Plan.Style.Indoors : null;

    /// <summary>The rooms of a building as a design to change by hand: the one in the recipe, or what the building planned by itself.</summary>
    public InteriorReading? RoomsOf(int model)
    {
        if (Models[model].Plan is not { } plan || !InteriorPlan.Fits(plan)) return null;
        ulong seed = SeedOf(plan);
        return InteriorReading.Of(plan, Recipe.Interiors.Of(plan.Name) ?? (plan.Own is not null ? OwnBuilder.Rooms(plan, seed, Set) : InteriorDesign.Of(InteriorPlanner.Plan(plan, seed, Set))) with { Seed = Recipe.Seed }, seed, Set);
    }

    /// <summary>Whether a recipe gives this same village except for rooms and its name.</summary>
    public bool SameOutside(VillageRecipe recipe) => recipe with { Name = Recipe.Name, Interiors = Recipe.Interiors, StyleFurniture = Recipe.StyleFurniture } == Recipe
        && Recipe.Interiors.All.Concat(recipe.Interiors.All).All(d => Recipe.SeedFor(d.Building) == recipe.SeedFor(d.Building));

    /// <summary>This village with other rooms. Everything outside is shared, so it takes no time.</summary>
    public Village WithRooms(VillageRecipe recipe)
    {
        if (!SameOutside(recipe)) throw new ArgumentException("More than the rooms has changed.");
        var village = new Village { Recipe = recipe, Plan = Plan, Ground = Ground, Water = Water, GroundTexture = GroundTexture, Atlas = Atlas, AtlasNormal = AtlasNormal };
        if (recipe.StyleFurniture != Recipe.StyleFurniture) return village;
        foreach (var (model, interior) in _interiors)
            if (Equals(Recipe.Interiors.Of(Models[model].Name), recipe.Interiors.Of(Models[model].Name))) village._interiors[model] = interior;
        return village;
    }

    private IEnumerable<string> InteriorNotes()
    {
        foreach (var design in Recipe.Interiors.All)
            if (Models.FirstOrDefault(m => m.Name == design.Building)?.Plan is { } plan && InteriorPlan.Fits(plan))
            {
                var problems = InteriorReading.Of(plan, design, SeedOf(plan), Set).Problems;
                if (problems.Count > 0) yield return $"Inside {design.Building}: {char.ToLowerInvariant(problems[0].Text[0])}{problems[0].Text[1..]}{(problems.Count > 1 ? $", and {problems.Count - 1} more" : "")}.";
            }
            else yield return $"The rooms made for {design.Building} are kept, but there is no {design.Building} now.";
    }

    /// <summary>The mesh of a model at a level, or null when it is left out that far away.</summary>
    public static MeshData? MeshAt(Model model, int level) => level < model.Lods.Count ? model.Lods[level].Mesh : null;

    public LevelCost Cost(int level)
    {
        int ground = Ground[level].TriangleCount + Water.TriangleCount, triangles = ground, surfaces = Water.TriangleCount > 0 ? 2 : 1, objects = surfaces;
        var used = new HashSet<int>();
        foreach (var i in Instances)
            if (MeshAt(Models[i.Model], level) is { } mesh) { triangles += mesh.TriangleCount; objects++; used.Add(i.Model); }
        return new LevelCost(triangles, ground, used.Count + surfaces, objects);
    }
}
