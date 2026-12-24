using System.Numerics;

namespace BadVillages.Core;

/// <summary>What one level of detail of the whole village costs.</summary>
/// <param name="Batches">Draw calls when the engine draws copies of a mesh together: one per different mesh, plus the ground.</param>
/// <param name="Objects">Draw calls when it does not.</param>
public readonly record struct LevelCost(int Triangles, int GroundTriangles, int Batches, int Objects);

/// <summary>A finished village: the plan, its models, the ground and the textures.</summary>
public sealed class Village
{
    /// <summary>Largest error of the ground mesh per level, in metres.</summary>
    private static readonly float[] GroundErrors = [0.05f, 0.18f, 0.5f];

    public required VillagePlan Plan { get; init; }
    public required IReadOnlyList<MeshData> Ground { get; init; }
    public required Image GroundTexture { get; init; }
    public required Image Atlas { get; init; }

    public VillageRecipe Recipe => Plan.Recipe;
    public IReadOnlyList<Model> Models => Plan.Catalog.Models;
    public IReadOnlyList<Instance> Instances => Plan.Instances;

    public static Village Generate(VillageRecipe recipe, int textureSize = 1024, Land? land = null)
    {
        var plan = Planner.Plan(recipe, land);
        Image? atlas = null, painted = null;
        var ground = new MeshData[GroundErrors.Length];
        Parallel.Invoke(
            () => atlas = Core.Atlas.Get(plan.Style, textureSize),
            () => painted = GroundPainter.Paint(plan, textureSize * 2),
            () => Parallel.For(0, ground.Length, i => ground[i] = plan.Terrain.BuildMesh(GroundErrors[i])));
        return new Village { Plan = plan, Ground = ground, GroundTexture = painted!, Atlas = atlas! };
    }

    /// <summary>The mesh of a model at a level, or null when it is left out that far away.</summary>
    public static MeshData? MeshAt(Model model, int level) => level < model.Lods.Count ? model.Lods[level].Mesh : null;

    public LevelCost Cost(int level)
    {
        int triangles = Ground[level].TriangleCount, objects = 1;
        var used = new HashSet<int>();
        foreach (var i in Instances)
            if (MeshAt(Models[i.Model], level) is { } mesh) { triangles += mesh.TriangleCount; objects++; used.Add(i.Model); }
        return new LevelCost(triangles, Ground[level].TriangleCount, used.Count + 1, objects);
    }
}
