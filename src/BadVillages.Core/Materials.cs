using System.Numerics;
using System.Text.Json.Serialization;

namespace BadVillages.Core;

/// <summary>Surfaces somebody can give another look. Names are recipe members and command line options.</summary>
public enum Surface
{
    /// <summary>House walls, whatever the style builds them from.</summary>
    Wall,
    /// <summary>Barns, gables and towers of wood.</summary>
    Boards,
    /// <summary>Foundations, chimneys, stone walls.</summary>
    Stone,
    Roof, Roof2,
    /// <summary>Beams, posts and fences.</summary>
    Timber,
    Grass, Earth, Paving,
    /// <summary>City walls of stone or brick.</summary>
    Masonry,
}

/// <summary>What covers a surface: a picture from the disk or a generated pattern.</summary>
public sealed record Material
{
    public const float MinSize = 0.25f, MaxSize = 4, MinMetres = 0.25f, MaxMetres = 20;

    public Pattern Pattern { get; init; } = Pattern.Bricks;
    /// <summary>For <see cref="Pattern.Picture"/>. Absolute in memory; files hold it relative to themselves.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? File { get; init; }
    /// <summary>Metres the picture covers from left to right.</summary>
    public float Metres { get; init; } = 2;
    /// <summary>Of a pattern's bricks, stones or boards; 1 is their usual size.</summary>
    public float Size { get; init; } = 1;
    /// <summary>The pattern's colour, or a tint for a picture. Null is the pattern's own, or no tint.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Color { get; init; }
    /// <summary>Of joints, or of what shows through where a surface is worn.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Joint { get; init; }
    /// <summary>How deep it looks: 0 flat, 1 usual.</summary>
    public float Relief { get; init; } = 1;
    /// <summary>0 new, 1 old. Not for pictures.</summary>
    public float Wear { get; init; } = 0.4f;
    /// <summary>Turned by a quarter.</summary>
    public bool Turned { get; init; }
    public ulong Seed { get; init; } = 1;

    internal Material Checked()
    {
        if (!Enum.IsDefined(Pattern)) throw new FormatException($"Unknown pattern '{Pattern}'.");
        if (Pattern == Pattern.Picture && string.IsNullOrWhiteSpace(File)) throw new FormatException("A picture material needs a file.");
        if (Color is not null) _ = Image.Color(Color);
        if (Joint is not null) _ = Image.Color(Joint);
        static float In(float v, float min, float max) => float.IsFinite(v) ? Math.Clamp(v, min, max) : min;
        return this with { Metres = In(Metres, MinMetres, MaxMetres), Size = In(Size, MinSize, MaxSize), Relief = In(Relief, 0, 2), Wear = In(Wear, 0, 1), File = Pattern == Pattern.Picture ? File : null };
    }

    /// <summary>
    /// Reads what the command line and people write: "bricks", "bricks,color=#a05040,size=1.2,wear=0.8" or "C:\pictures\wall.jpg,metres=3".
    /// Everything before the first known setting is the pattern or the file, so file names may have commas.
    /// </summary>
    public static Material Parse(string text)
    {
        var parts = text.Split(',').ToList();
        var settings = new List<(string Key, string Value)>();
        while (parts.Count > 1 && parts[^1].Split('=', 2) is [var key, var value] && key.Trim().ToLowerInvariant() is "color" or "joint" or "size" or "metres" or "relief" or "wear" or "turned" or "seed")
        {
            settings.Add((parts[^1].Split('=', 2)[0].Trim().ToLowerInvariant(), parts[^1].Split('=', 2)[1].Trim()));
            parts.RemoveAt(parts.Count - 1);
        }
        string what = string.Join(',', parts).Trim();
        bool known = Enum.TryParse<Pattern>(what, true, out var pattern) && Enum.IsDefined(pattern) && pattern != Pattern.Picture && !int.TryParse(what, out _);
        if (!known && !Path.HasExtension(what)) throw new FormatException($"'{what}' is neither a picture file nor one of: {string.Join(", ", Patterns.All.Select(p => p.Kind.ToString().ToLowerInvariant()))}.");
        var result = known ? new Material { Pattern = pattern } : new Material { Pattern = Pattern.Picture, File = Path.GetFullPath(what) };
        foreach (var (name, v) in settings)
        {
            float Number() => float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float n) ? n : throw new FormatException($"{name} needs a number like 1.5, not '{v}'.");
            result = name switch
            {
                "color" => result with { Color = v }, "joint" => result with { Joint = v }, "size" => result with { Size = Number() }, "metres" => result with { Metres = Number() },
                "relief" => result with { Relief = Number() }, "wear" => result with { Wear = Number() }, "turned" => result with { Turned = v is "yes" or "true" },
                _ => result with { Seed = ulong.TryParse(v, out ulong s) ? s : throw new FormatException($"seed needs a whole number, not '{v}'.") },
            };
        }
        return result.Checked();
    }
}

/// <summary>The materials somebody chose instead of the style's own. Properties are named after <see cref="Surface"/>.</summary>
public sealed record Materials
{
    public static readonly IReadOnlyList<Surface> Surfaces = Enum.GetValues<Surface>();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Wall { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Boards { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Stone { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Roof { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Roof2 { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Timber { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Grass { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Earth { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Paving { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Material? Masonry { get; init; }

    [JsonIgnore]
    public Material? this[Surface surface] => surface switch
    {
        Surface.Wall => Wall, Surface.Boards => Boards, Surface.Stone => Stone, Surface.Roof => Roof, Surface.Roof2 => Roof2, Surface.Timber => Timber, Surface.Grass => Grass, Surface.Earth => Earth, Surface.Paving => Paving, _ => Masonry,
    };

    /// <summary>With one surface changed, or null once nothing is left.</summary>
    public static Materials? With(Materials? old, Surface surface, Material? material)
    {
        old ??= new();
        var next = surface switch
        {
            Surface.Wall => old with { Wall = material }, Surface.Boards => old with { Boards = material }, Surface.Stone => old with { Stone = material },
            Surface.Roof => old with { Roof = material }, Surface.Roof2 => old with { Roof2 = material }, Surface.Timber => old with { Timber = material },
            Surface.Grass => old with { Grass = material }, Surface.Earth => old with { Earth = material },
            Surface.Paving => old with { Paving = material }, _ => old with { Masonry = material },
        };
        return next == new Materials() ? null : next;
    }

    /// <summary>Every material put through a function. Null in, null out.</summary>
    public static Materials? Map(Materials? old, Func<Surface, Material, Material> change)
    {
        var result = old;
        foreach (var surface in Surfaces) if (old?[surface] is { } material) result = With(result, surface, change(surface, material));
        return result == new Materials() ? null : result;
    }

    /// <summary>Pictures that cannot be used, in words for people. Those surfaces keep the style's look.</summary>
    internal IEnumerable<string> Problems() => from s in Surfaces where this[s] is { Pattern: Pattern.Picture, File: { } file } && Picture.Get(file).Problem is not null
        select $"The picture for {Name(s)} cannot be used ({Path.GetFileName(this[s]!.File)}): {Picture.Get(this[s]!.File!).Problem}";

    public static string Name(Surface surface) => surface switch
    {
        Surface.Wall => "the walls", Surface.Boards => "the boards", Surface.Stone => "the stonework", Surface.Roof => "the roofs", Surface.Roof2 => "the second roofs", Surface.Timber => "the timber",
        Surface.Grass => "the grass", Surface.Earth => "the earth", Surface.Paving => "the paving", _ => "the city wall",
    };

    /// <summary>The material of a surface if it can be painted.</summary>
    internal Material? Usable(Surface surface) => this[surface] is { } m && (m.Pattern != Pattern.Picture || Picture.Get(m.File!).Problem is null) ? m : null;

    /// <summary>Changes when a setting does, or a picture on the disk.</summary>
    internal string Key(params Surface[] only) => string.Join('|', (only.Length == 0 ? Surfaces : only).Select(s => Usable(s) is { } m ? $"{s}:{m}:{(m.File is { } f ? Picture.Get(f).Stamp : 0)}" : ""));

    /// <summary>The style with the average colours of the chosen materials, for everything that is painted to match: log ends, barn doors, the ground from afar, the maps.</summary>
    internal BuildingStyle Tone(BuildingStyle style)
    {
        var colors = new Dictionary<string, string>(style.Colors);
        void Set(Surface surface, params string[] names)
        {
            if (Usable(surface) is not { } m) return;
            var average = Patterns.Average(m);
            foreach (string name in names) colors[name] = Hex(average);
        }
        if (Usable(Surface.Grass) is { } grass)
        {
            // Dry patches differ from the rest as much as they do in the style.
            Vector3 average = Patterns.Average(grass), dry = Image.Color(style.Colors["grassDry"]) - Image.Color(style.Colors["grass"]);
            (colors["grass"], colors["grassDry"]) = (Hex(average), Hex(average + dry * 0.5f));
        }
        Set(Surface.Wall, "wall"); Set(Surface.Boards, "boards"); Set(Surface.Stone, "stone"); Set(Surface.Masonry, "masonry"); Set(Surface.Roof, "roof0"); Set(Surface.Roof2, "roof1");
        Set(Surface.Timber, "wood"); Set(Surface.Earth, "dirt"); Set(Surface.Paving, "paving");
        return style with { Colors = colors };

        static string Hex(Vector3 c)
        {
            static int B(float v) => (int)Math.Clamp(v * 255 + 0.5f, 0, 255);
            return $"#{B(c.X):x2}{B(c.Y):x2}{B(c.Z):x2}";
        }
    }

    /// <summary>
    /// A building whose walls take the chosen material. Everything has been planned by now, so no house moves or changes size.
    /// Logs lose their crossed ends unless the material has logs too, and houses of boards or stone get walls of their own.
    /// </summary>
    internal BuildingPlan Cover(BuildingPlan plan, BuildingStyle style)
    {
        if (Usable(Surface.Wall) is not { } wall) return plan;
        var walls = plan.Hall.Style.Walls;
        bool logs = walls == WallKind.Logs && !(wall is { Pattern: Pattern.Logs, Turned: false } && MathF.Abs(wall.Size - 1) < 0.06f);
        bool shared = walls is WallKind.Boards or WallKind.Stone && walls == style.House.Walls && plan.Kind is BuildingKind.House or BuildingKind.Tavern or BuildingKind.Barracks;
        if (!logs && !shared) return plan;
        HallPlan Plastered(HallPlan h) => h with { Style = h.Style with { Walls = WallKind.Plaster, Gable = h.Style.Gable == walls ? WallKind.Plaster : h.Style.Gable }, Wings = [.. h.Wings.Select(w => w with { Hall = Plastered(w.Hall) })] };
        return plan with { Hall = Plastered(plan.Hall) };
    }
}
