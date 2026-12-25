using Xunit;

namespace BadVillages.Core.Tests;

/// <summary>Every style has furniture of its own.</summary>
public class FurnitureTests
{
    public static IEnumerable<object[]> Styles() => BuildingStyle.All.Select(s => new object[] { s.Id });

    private static List<string> In(BuildingStyle style, bool own, ulong seeds = 5)
    {
        var names = new List<string>();
        for (ulong seed = 1; seed <= seeds; seed++)
            foreach (var model in new Catalog(new VillageRecipe { Style = style.Id, Seed = seed, HomeModels = 6 }.Checked(), style).Models.Where(m => m.Plan is { } p && InteriorPlan.Fits(p)))
                names.AddRange(InteriorPlanner.Plan(model.Plan!, seed, own ? style.Indoors : null).Furnishings.Select(f => f.Model));
        return names;
    }

    [Theory, MemberData(nameof(Styles))]
    public void AStyleUsesWhatItNames(string id)
    {
        var style = BuildingStyle.Find(id);
        Assert.NotEmpty(style.Indoors.Instead);
        foreach (var (common, own) in style.Indoors.Instead) { Assert.True(Furniture.Knows(common) && Furniture.Get(common).For is null, common); Assert.NotEmpty(own); Assert.All(own, n => Assert.True(Furniture.Knows(n), n)); }
        Assert.All(style.Indoors.Also.Values.SelectMany(v => v), n => Assert.True(Furniture.Knows(n), n));
        var seen = In(style, true);
        // Its own beds outnumber the common ones, which only stand where nothing else fits. A box bed is as tall as a cupboard, so windows are in its way.
        if (style.Indoors.Instead.TryGetValue("Bed", out var beds) && !beds.Contains("Bed"))
            Assert.True(seen.Count(beds.Contains) > 2 * seen.Count(n => n == "Bed"), $"{id}: {seen.Count(beds.Contains)} own beds and {seen.Count(n => n == "Bed")} common ones");
        foreach (var name in style.Indoors.Instead.Where(p => p.Key is "Bed" or "TableSet" or "Chest" or "Stool" or "Barrel").SelectMany(p => p.Value)) Assert.Contains(name, seen);
    }

    [Theory, MemberData(nameof(Styles))]
    public void WithoutItEverybodyHasTheSame(string id) => Assert.All(In(BuildingStyle.Find(id), false, 2), n => Assert.Null(Furniture.Get(n).For));

    [Fact]
    public void NoPieceIsLeftOver()
    {
        var used = BuildingStyle.All.SelectMany(s => s.Indoors.Instead.Values.Concat(s.Indoors.Also.Values)).SelectMany(v => v).ToHashSet();
        foreach (var kind in Furniture.All.Where(k => k.For is not null)) { Assert.Contains(kind.Name, used); Assert.True(Furniture.Get(kind.For!).For is null); }
    }

    [Fact]
    public void OlderRecipesKeepTheirRooms()
    {
        var old = VillageRecipe.FromJson("""{"version":19,"style":"japanese","seed":3}""");
        Assert.False(old.StyleFurniture);
        Assert.False(VillageRecipe.FromJson(old.ToJson()).StyleFurniture);
        Assert.True(VillageRecipe.FromJson(new VillageRecipe().ToJson()).StyleFurniture);
        var village = Village.Generate(old, 256);
        int house = village.Plan.Catalog["HouseA"];
        Assert.All(village.InteriorOf(house)!.Plan.Furnishings, f => Assert.Null(Furniture.Get(f.Model).For));
        // Switching it on changes the rooms, and nothing outside.
        var now = old with { StyleFurniture = true };
        Assert.True(village.SameOutside(now));
        var other = village.WithRooms(now);
        Assert.Contains(other.InteriorOf(house)!.Plan.Furnishings, f => f.Model == "Futon");
        Assert.Contains(other.RoomsOf(house)!.Plan.Furnishings, f => f.Model == "Futon");
        Assert.Equal("fireplace", village.InteriorOf(house)!.Loose.Fire!.Prop.Type);
        Assert.Equal("stove", other.InteriorOf(house)!.Loose.Fire!.Prop.Type);
    }
}
