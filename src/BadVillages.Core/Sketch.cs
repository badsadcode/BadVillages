using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BadVillages.Core;

/// <summary>Which sketch a village starts from. A gród is a stronghold of timber and earth on a headland in a lake, like Biskupin. A port has a stone quay for ships. A castle town lies at the foot of a castle on a hill. A fortress has two walls, a moat and a garrison, and only a few houses outside.</summary>
public enum VillageShape { Street, Crossroads, Ring, LongGreen, Market, Shore, Grod, Port, Castle, Fortress, Drawn }

/// <summary>A road has plots along it, a track does not. Greens, ponds and squares are areas, a stream is a line that finds its own way down.
/// A wall goes straight from corner to corner and closes around the village; the recipe says what it is made of.
/// The sea lies on the smaller side of a coast, or all around one that closes. Rows are an area full of equal houses, wall to wall, with streets of its own.
/// A quay goes straight from corner to corner and takes the place of the coast between its ends.
/// A castle is an area with straight walls of its own, on ground that is raised for it.
/// A garrison is an area for soldiers, usually behind a wall: barracks along its sides, and nobody else's house.</summary>
public enum SketchKind { Road, Track, Green, Pond, Stream, Square, Wall, Coast, Rows, Quay, Castle, Garrison }

/// <summary>One line or area, as a few points in metres from the middle of the land. Curves run through every point.</summary>
public sealed class SketchShape : IEquatable<SketchShape>
{
    public const int MostPoints = 200;

    public SketchKind Kind { get; }
    public IReadOnlyList<Vector2> Points { get; }

    /// <summary>Throws if there are too few or too many points. Neighbouring points in the same spot become one.</summary>
    public SketchShape(SketchKind kind, IEnumerable<Vector2> points)
    {
        Kind = kind;
        var kept = new List<Vector2>();
        foreach (var p in points)
        {
            if (!float.IsFinite(p.X) || !float.IsFinite(p.Y)) throw new FormatException("A drawn point is not a number.");
            // Centimetres are plenty, and short numbers survive being written to a file and read again.
            var round = new Vector2((float)Math.Round((double)p.X, 2), (float)Math.Round((double)p.Y, 2));
            if (kept.Count == 0 || Vector2.Distance(kept[^1], round) > 0.5f) kept.Add(round);
        }
        if (IsArea && kept.Count > 1 && Vector2.Distance(kept[0], kept[^1]) <= 0.5f) kept.RemoveAt(kept.Count - 1);
        if (kept.Count < (IsArea ? 3 : 2)) throw new FormatException($"A {Name} needs at least {(IsArea ? "three" : "two")} points.");
        if (kept.Count > MostPoints) throw new FormatException($"A {Name} can have at most {MostPoints} points.");
        Points = kept;
    }

    /// <summary>Turns one stroke of an unsteady hand into a few points on a calm curve. A stroke that ends near its start closes.</summary>
    public static SketchShape Freehand(SketchKind kind, IReadOnlyList<Vector2> stroke)
    {
        var raw = new Polyline(stroke);
        int n = Math.Clamp((int)(raw.Length / 3), 2, 400);
        var line = Enumerable.Range(0, n + 1).Select(i => raw.At(raw.Length * i / n).Position).ToArray();
        bool area = Encloses(kind), closes = area || kind != SketchKind.Quay && raw.Length > 40 && Vector2.Distance(line[0], line[^1]) < 7;
        for (int pass = 0; pass < 3; pass++)
        {
            var before = line.ToArray();
            for (int i = 1; i < n; i++) line[i] = (before[i - 1] + 2 * before[i] + before[i + 1]) / 4;
        }
        if (closes && !area) line[^1] = line[0];
        // Keep only the points the curve needs, starting from both ends and, for a closed line, from the far side.
        var keep = new SortedSet<int> { 0, n };
        if (closes) keep.Add(Enumerable.Range(0, n + 1).MaxBy(i => Vector2.DistanceSquared(line[i], line[0])));
        foreach (var (from, to) in keep.Zip(keep.Skip(1)).ToList()) Split(from, to);
        // Long bare stretches would let the curve swing out.
        if (kind is not (SketchKind.Wall or SketchKind.Quay or SketchKind.Castle or SketchKind.Garrison)) foreach (var (from, to) in keep.Zip(keep.Skip(1)).ToList())
            for (int k = 1, parts = (to - from) / 10; k <= parts; k++) keep.Add(from + (to - from) * k / (parts + 1));
        return new SketchShape(kind, keep.Select(i => line[i]));

        void Split(int from, int to)
        {
            int far = -1;
            float most = 1.2f;
            var chord = new Polyline([line[from], line[to]]);
            for (int i = from + 1; i < to; i++)
                if (chord.Closest(line[i]).Distance is var d && d > most) (far, most) = (i, d);
            if (far < 0) return;
            keep.Add(far);
            Split(from, far);
            Split(far, to);
        }
    }

    public bool IsArea => Encloses(Kind);
    public static bool Encloses(SketchKind kind) => kind is SketchKind.Green or SketchKind.Pond or SketchKind.Square or SketchKind.Wall or SketchKind.Rows or SketchKind.Castle or SketchKind.Garrison;
    /// <summary>A line that ends where it starts: a ring road, or a moat.</summary>
    public bool IsLoop => !IsArea && Points.Count > 3 && Points[0] == Points[^1];
    public string Name => Kind.ToString().ToLowerInvariant();

    public Polyline ToLine() => Kind is SketchKind.Wall or SketchKind.Castle or SketchKind.Garrison ? new Polyline([.. Points, Points[0]]) : Kind == SketchKind.Quay ? new Polyline(Points) : Polyline.Through(IsArea ? [.. Points, Points[0]] : Points, 2);
    public Polygon ToArea() => new(ToLine().Points[..^1]);

    public bool Equals(SketchShape? other) => other is not null && Kind == other.Kind && Points.SequenceEqual(other.Points);
    public override bool Equals(object? obj) => Equals(obj as SketchShape);
    public override int GetHashCode() => HashCode.Combine(Kind, Points.Count, Points[0], Points[^1]);
}

/// <summary>
/// The general shape of a village: its roads, greens, squares, ponds and streams. The generator draws one for every
/// <see cref="VillageShape"/>, people can draw their own, and the planner cannot tell the difference.
/// </summary>
[JsonConverter(typeof(SketchJson))]
public sealed class Sketch : IEquatable<Sketch>
{
    public const int MostShapes = 60;
    public static readonly Sketch Empty = new([]);

    public IReadOnlyList<SketchShape> Shapes { get; }

    public Sketch(IEnumerable<SketchShape> shapes)
    {
        Shapes = [.. shapes];
        if (Shapes.Count > MostShapes) throw new FormatException($"A sketch can have at most {MostShapes} lines and areas.");
        if (Of(SketchKind.Wall).Count() > 1) throw new FormatException("A village can have only one city wall.");
        if (Of(SketchKind.Coast).Count() > 1) throw new FormatException("A village can have only one coast.");
        if (Of(SketchKind.Quay).Count() > 1) throw new FormatException("A village can have only one quay.");
        if (Of(SketchKind.Castle).Count() > 1) throw new FormatException("A village can have only one castle.");
    }

    public IEnumerable<SketchShape> Of(SketchKind kind) => Shapes.Where(s => s.Kind == kind);
    public SketchShape? Wall => Of(SketchKind.Wall).FirstOrDefault();
    public SketchShape? Coast => Of(SketchKind.Coast).FirstOrDefault();
    public SketchShape? Quay => Of(SketchKind.Quay).FirstOrDefault();
    public SketchShape? Castle => Of(SketchKind.Castle).FirstOrDefault();
    /// <summary>With one more line or area. A new wall, coast, quay or castle takes the place of the old one.</summary>
    public Sketch With(SketchShape added) => new([.. Shapes.Where(s => added.Kind is not (SketchKind.Wall or SketchKind.Coast or SketchKind.Quay or SketchKind.Castle) || s.Kind != added.Kind), added]);
    public Sketch With(int index, SketchShape changed) => new(Shapes.Select((s, i) => i == index ? changed : s));
    public Sketch Without(int index) => new(Shapes.Where((_, i) => i != index));

    /// <summary>The sketch with everything pulled onto land of this size. What lies wholly outside is left out.</summary>
    public Sketch Fit(float size)
    {
        var result = new List<SketchShape>();
        foreach (var s in Shapes)
        {
            var half = new Vector2(size / 2 - (s.Kind is SketchKind.Wall or SketchKind.Castle or SketchKind.Garrison ? 6 : s.IsArea ? 3 : 0));
            if (s.Points.All(p => MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y)) > half.X)) continue;
            try { result.Add(new SketchShape(s.Kind, s.Points.Select(p => Vector2.Clamp(p, -half, half)))); }
            catch (FormatException) { } // squeezed to nothing at the border
        }
        return new Sketch(result);
    }

    public bool Equals(Sketch? other) => other is not null && Shapes.SequenceEqual(other.Shapes);
    public override bool Equals(object? obj) => Equals(obj as Sketch);
    public override int GetHashCode() => Shapes.Aggregate(17, HashCode.Combine);

    /// <summary>[{ "kind": "road", "points": [x, z, x, z, ...] }, ...]</summary>
    private sealed class SketchJson : JsonConverter<Sketch>
    {
        private sealed record Entry(string Kind, float[] Points);

        public override Sketch Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var entries = JsonSerializer.Deserialize<Entry[]>(ref reader, options) ?? [];
            return new Sketch(entries.Select(e =>
            {
                if (e?.Points is not { } v || v.Length % 2 != 0) throw new FormatException("A drawn line needs pairs of numbers.");
                if (!Enum.TryParse<SketchKind>(e.Kind, true, out var kind) || !Enum.IsDefined(kind)) throw new FormatException($"Unknown kind of line '{e.Kind}'.");
                return new SketchShape(kind, Enumerable.Range(0, v.Length / 2).Select(i => new Vector2(v[i * 2], v[i * 2 + 1])));
            }));
        }

        public override void Write(Utf8JsonWriter writer, Sketch value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var s in value.Shapes)
            {
                writer.WriteStartObject();
                writer.WriteString("kind", s.Name);
                writer.WritePropertyName("points");
                // One line per shape instead of one per number.
                writer.WriteRawValue("[" + string.Join(", ", s.Points.SelectMany(p => new[] { p.X, p.Y }).Select(v => v.ToString("0.##", CultureInfo.InvariantCulture))) + "]");
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
    }
}
