using System.Numerics;

namespace BadVillages.Core;

/// <summary>One mesh for all water. It reaches a little under the banks, which hide its edge, and no two parts overlap.</summary>
public static class WaterMesher
{
    /// <summary>How far a stream's surface reaches past its edge.</summary>
    public const float Under = 0.8f;
    /// <summary>Streams have their texture coordinates this far along U, where no pond reaches, so that a shader can tell them apart.</summary>
    public const float StreamU = 100;

    public static MeshData Build(VillagePlan plan)
    {
        var vertices = new List<Vertex>();
        var indices = new List<int>();
        foreach (var (shore, level) in plan.Sea is { } sea ? plan.Ponds.Select(w => (w.Shore, w.Level)).Append((sea.Area, sea.Level)) : plan.Ponds.Select(w => (w.Shore, w.Level)))
        {
            int first = vertices.Count;
            vertices.AddRange(shore.Points.Select(p => new Vertex(new Vector3(p.X, level, p.Y), Vector3.UnitY, p / 4, 0xFFFFFFFF)));
            indices.AddRange(shore.Triangulate().Select(i => i + first));
        }
        for (int i = 0; i < plan.Watercourses.Count; i++) Ribbon(i);
        return new MeshData([.. vertices], [.. indices]);

        // Texture coordinates run downstream along V, so an engine can let the surface flow.
        void Ribbon(int number)
        {
            var stream = plan.Watercourses[number];
            var line = stream.Line;
            int last = line.Points.Length - 1;
            float reach = stream.Width / 2 + Under, half = plan.Terrain.Size / 2;
            float[] lanes = [-reach, 0, reach];
            // A spring or a dead end is round, and the ribbon goes on under its bank.
            int extra = line.IsLoop ? 0 : 1;
            var rows = Enumerable.Range(-extra, last + 1 + 2 * extra).Select(i =>
            {
                int at = Math.Clamp(i, 0, last);
                Vector2 before = Way(at - 1), after = Way(at), t = before + after;
                t = t.LengthSquared() > 1e-4f ? Vector2.Normalize(t) : after;
                // Wider in corners, so that the outside of a bend is filled.
                float wide = 1 / MathF.Max(0.6f, Vector2.Dot(t, after));
                var p = line.Points[at] + t * (i < 0 ? -reach : i > last ? reach : 0);
                return lanes.Select(x => p + new Vector2(-t.Y, t.X) * x * wide).ToArray();
            }).ToList();
            // Direction of the segment after a point.
            Vector2 Way(int i)
            {
                i = line.IsLoop ? (i + last) % last : Math.Clamp(i, 0, last - 1);
                return Vector2.Normalize(line.Points[i + 1] - line.Points[i]);
            }
            float Level(int row) => stream.Levels[Math.Clamp(row - extra, 0, last)];
            float Along(int row) => row - extra < 0 ? -reach : row - extra > last ? line.Length + reach : (row - extra) * line.Length / last;
            var hidden = rows.Select(row => row.Select(Hidden).ToArray()).ToList();
            for (int i = 0; i + 1 < rows.Count; i++)
                for (int k = 0; k + 1 < lanes.Length; k++)
                {
                    // Walk around the cell and keep the part that is not covered.
                    (int Row, int Lane)[] corners = [(i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1)];
                    var visible = new List<Vertex>();
                    for (int c = 0; c < 4; c++)
                    {
                        var (here, next) = (corners[c], corners[(c + 1) % 4]);
                        bool covered = hidden[here.Row][here.Lane];
                        if (!covered) visible.Add(At(here, here, 0));
                        if (covered != hidden[next.Row][next.Lane]) visible.Add(covered ? At(next, here, Reach(next, here)) : At(here, next, Reach(here, next)));
                    }
                    for (int c = 2; c < visible.Count; c++) Triangle(visible[0], visible[c - 1], visible[c]);
                }

            Vertex At((int Row, int Lane) a, (int Row, int Lane) b, float t)
            {
                float Mix(float x, float y) => x + (y - x) * t;
                var p = Vector2.Lerp(rows[a.Row][a.Lane], rows[b.Row][b.Lane], t);
                // A moat stands still like a pond.
                var uv = line.IsLoop ? p / 4 : new Vector2(StreamU + Mix(lanes[a.Lane], lanes[b.Lane]) / 4, Mix(Along(a.Row), Along(b.Row)) / 4);
                return new Vertex(new Vector3(p.X, Mix(Level(a.Row), Level(b.Row)), p.Y), Vector3.UnitY, uv, 0xFFFFFFFF);
            }

            // How far one gets from an open corner towards a covered one.
            float Reach((int Row, int Lane) open, (int Row, int Lane) covered)
            {
                float low = 0, high = 1;
                for (int step = 0; step < 12; step++)
                {
                    float middle = (low + high) / 2;
                    if (Hidden(Vector2.Lerp(rows[open.Row][open.Lane], rows[covered.Row][covered.Lane], middle))) high = middle; else low = middle;
                }
                return low;
            }

            // Other water and the end of the land cut the ribbon off. Streams overlap a little, because in bends a ribbon is narrower than its reach.
            bool Hidden(Vector2 p) => MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y)) > half || plan.Sea?.Distance(p) < 0 || plan.Ponds.Any(w => w.Shore.Contains(p)) || plan.Watercourses.Take(number).Any(w => w.Distance(p) < Under - 0.35f);
        }

        void Triangle(Vertex a, Vertex b, Vertex c)
        {
            float up = Vector3.Cross(b.Position - a.Position, c.Position - a.Position).Y;
            if (MathF.Abs(up) < 1e-3f) return;
            int first = vertices.Count;
            // In a tight bend the inner edge runs backwards.
            vertices.AddRange(up > 0 ? [a, b, c] : [a, c, b]);
            indices.AddRange([first, first + 1, first + 2]);
        }
    }
}
