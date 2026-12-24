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

    public VillageRecipe Recipe => Plan.Recipe;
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
            () => { if (rich) (atlas, normal) = RichAtlas.Get(BuildingStyle.Find(recipe.Style), textureSize, recipe.Materials, recipe.CityWall); else atlas = Core.Atlas.Get(BuildingStyle.Find(recipe.Style), textureSize, recipe.Materials, recipe.CityWall); },
            () => painted = GroundPainter.Paint(plan, rich ? textureSize : textureSize * 2),
            () => Parallel.For(0, ground.Length, i => ground[i] = plan.Terrain.BuildMesh(GroundErrors[i])));
        if (recipe.Materials is { } materials) plan.Notes.AddRange(materials.Problems());
        return new Village { Plan = plan, Ground = ground, Water = WaterMesher.Build(plan), GroundTexture = painted!, Atlas = atlas!, AtlasNormal = normal };
    }

    /// <summary>The enterable version of a building, made when first asked for, or null if the model has no rooms. All copies of a model share it.</summary>
    public Interior? InteriorOf(int model)
    {
        if (Models[model].Plan is not { } plan || !InteriorPlan.Fits(plan)) return null;
        // By name, so adding models to the catalog does not move anybody's furniture.
        ulong seed = plan.Name.Aggregate(Recipe.Seed, (s, c) => Rng.Key(s, c));
        return _interiors.GetOrAdd(model, _ => Interior.Build(plan, Plan.Style, seed));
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
