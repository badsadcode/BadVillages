using System.Numerics;

namespace BadVillages.Core;

/// <summary>How crooked a style's wonky buildings can get. Lengths are metres at the ridge.</summary>
public sealed record Wonk
{
    public float Lean { get; init; } = 1.4f;
    /// <summary>Degrees around the middle, from the ground to the ridge.</summary>
    public float Twist { get; init; } = 15;
    /// <summary>How far the walls swing out to one side on their way up.</summary>
    public float Belly { get; init; } = 0.4f;
    /// <summary>How much higher one end of the roof is than the middle.</summary>
    public float Tilt { get; init; } = 1;
    /// <summary>How far eaves and sills go up and down along a wall.</summary>
    public float Wave { get; init; } = 0.3f;
    /// <summary>How much wider the building is at the ridge than on the ground, as a share.</summary>
    public float Swell { get; init; } = 0.16f;
}

/// <summary>
/// Bends a finished building. Everything that belongs to it goes through the same bend: all levels of detail, rooms, doors, and the places of
/// furniture and sails. That is why nothing comes apart. The ground floor stays flat and where it was, so foundations, steps and paths need not know.
/// </summary>
public sealed class Warp
{
    /// <summary>Size of the pieces that faces are cut into by level of detail, because corners bend and edges do not.</summary>
    private static readonly float[] Cuts = [1.9f, 2.7f, 5];
    /// <summary>Where the grid starts along X and Z, in cells. Walls rarely stand there.</summary>
    private const float Offset = 0.37f;

    private readonly Vector2 _middle, _lean, _belly, _tilt, _kink;
    private readonly float _height, _twist, _wave, _swell, _phase, _long;

    public Warp(BuildingPlan plan, Wonk wonk, ulong seed)
    {
        var rng = new Rng(seed);
        // Each a good part of the most there can be, to either side.
        float Some(float most) => rng.Range(0.6f, 1) * most * (rng.Chance(0.5f) ? 1 : -1);
        var h = plan.Hall;
        bool mill = plan.Kind is BuildingKind.PostMill or BuildingKind.TowerMill, row = plan.Row;
        _middle = plan.Shift;
        _height = mill ? 9 : plan.Kind == BuildingKind.Chapel ? plan.TowerHeight + 3 : h.RidgeHeight;
        float angle = rng.Range(0, MathF.Tau), lean = rng.Range(0.7f, 1) * wonk.Lean * Math.Clamp(_height / 6, 0.7f, 1.4f);
        _lean = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * lean;
        _belly = Vector2.Normalize(new Vector2(-_lean.Y, _lean.X)) * Some(wonk.Belly);
        _twist = Some(wonk.Twist) * MathF.PI / 180;
        _long = MathF.Max(plan.Half.X, 2);
        _tilt = new Vector2(Some(wonk.Tilt), Some(wonk.Tilt) * 0.4f);
        _wave = rng.Range(0.6f, 1) * wonk.Wave;
        _phase = rng.Range(0, MathF.Tau);
        _swell = wonk.Swell * rng.Range(0.6f, 1);
        _kink = Vector2.Normalize(_lean) * rng.Range(0.3f, 0.6f);
        // Houses in a row have neighbours. A windmill only leans sideways, or it would reach into its sails, and a watermill away from its wheel.
        if (row) (_lean, _belly, _twist, _swell, _tilt) = (new(0, _lean.Y), new(0, _belly.Y), _twist * 0.2f, 0, _tilt * 0.7f);
        if (mill) (_lean, _belly, _twist, _swell, _tilt, _kink) = (new(MathF.CopySign(lean, _lean.X), 0), _belly with { Y = 0 }, 0, 0, _tilt * 0.4f, Vector2.Zero);
        if (plan.Kind == BuildingKind.WaterMill) (_lean, _belly, _twist, _swell) = (_lean with { Y = MathF.Abs(_lean.Y) }, _belly with { Y = 0 }, _twist * 0.4f, _swell * 0.5f);
    }

    /// <summary>Where a point of the straight building goes.</summary>
    public Vector3 At(Vector3 p) => Between(p, Cuts[0], Exact);

    /// <summary>
    /// The bend at the corners of a grid, and blended between them. Within a cell nearly straight things stay straight,
    /// so windows stay on their walls and thin strips do not turn over, however large the cells are.
    /// </summary>
    private static Vector3 Between(Vector3 p, float cell, Func<Vector3, Vector3> exact)
    {
        if (p.Y <= 0) return p;
        Vector3 start = new Vector3(Offset, 0, Offset) * cell, at = (p - start) / cell, low = new(MathF.Floor(at.X), MathF.Floor(at.Y), MathF.Floor(at.Z)), share = at - low, sum = Vector3.Zero;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new(i & 1, i >> 1 & 1, i >> 2), weight = Vector3.One - Vector3.Abs(corner - share);
            var node = start + (low + corner) * cell;
            // How far it moves is blended, not where it is, which would lose digits.
            sum += (exact(node) - node) * (weight.X * weight.Y * weight.Z);
        }
        return p + sum;
    }

    private Vector3 Exact(Vector3 p)
    {
        if (p.Y <= 0) return p;
        float u = p.Y / _height, far = MathF.Pow(u, 1.35f);
        Vector2 flat = new Vector2(p.X, p.Z) - _middle;
        // Lifted a little, so the low end does not get too low for its windows.
        float up = MathF.Abs(_tilt.X) * 0.35f + flat.X / _long * _tilt.X + flat.Y / _long * _tilt.Y + _wave * (MathF.Sin(flat.X * 1.1f + _phase) + MathF.Sin(flat.Y * 1.3f + _phase * 2)) * 0.5f;
        var (sin, cos) = MathF.SinCos(_twist * far);
        flat = new Vector2(flat.X * cos + flat.Y * sin, flat.Y * cos - flat.X * sin) * (1 + _swell * far);
        // Chimneys and whatever else stands on the roof give up entirely.
        flat -= _kink * MathF.Max(0, p.Y - _height);
        flat += _middle + _lean * far + _belly * MathF.Sin(MathF.Min(u, 1.3f) * MathF.PI * 1.5f);
        return new Vector3(flat.X, p.Y + up * MathF.Min(u, 1.2f), flat.Y);
    }

    /// <summary>How far something upright has to turn around +Y to stay along its wall.</summary>
    public float TurnAt(Vector3 p)
    {
        var x = At(p + Vector3.UnitX * 0.05f) - At(p - Vector3.UnitX * 0.05f);
        return MathF.Atan2(-x.Z, x.X);
    }

    private Vector3 NormalAt(Vector3 p, Vector3 n)
    {
        // Two directions along the face, bent, and what is square to both.
        Vector3 a = Vector3.Normalize(Vector3.Cross(n, MathF.Abs(n.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)), b = Vector3.Cross(n, a);
        const float step = 0.01f;
        return Vector3.Normalize(Vector3.Cross(Exact(p + a * step) - Exact(p - a * step), Exact(p + b * step) - Exact(p - b * step)));
    }

    public MeshData Bend(MeshData mesh, int lod = 0)
    {
        var cut = Cut(mesh, Cuts[lod]);
        var known = new Dictionary<Vector3, Vector3>();
        Vector3 Node(Vector3 p) => known.TryGetValue(p, out var there) ? there : known[p] = Exact(p);
        Vertex[] vertices = [.. cut.Vertices.Select(v => v with { Position = Between(v.Position, Cuts[lod], Node), Normal = v.Position.Y > 0.02f ? NormalAt(v.Position, v.Normal) : v.Normal })];
        // A few splinters still turn over. They go back.
        var faces = cut.Indices;
        for (int i = 0; i < faces.Length; i += 3)
        {
            Vertex a = vertices[faces[i]], b = vertices[faces[i + 1]], c = vertices[faces[i + 2]];
            if (Vector3.Dot(Vector3.Cross(b.Position - a.Position, c.Position - a.Position), a.Normal + b.Normal + c.Normal) < 0) (faces[i + 1], faces[i + 2]) = (faces[i + 2], faces[i + 1]);
        }
        return new(vertices, faces);
    }

    /// <summary>A mesh that is placed at <paramref name="origin"/> and turned by <paramref name="yaw"/>, bent as if it were part of the building. It still turns around its origin.</summary>
    public (MeshData Mesh, Vector3 Origin) Bend(MeshData mesh, Vector3 origin, float yaw)
    {
        var turn = Matrix4x4.CreateRotationY(yaw);
        var there = new MeshData([.. mesh.Vertices.Select(v => v with { Position = Vector3.Transform(v.Position, turn) + origin, Normal = Vector3.TransformNormal(v.Normal, turn) })], mesh.Indices);
        var back = Matrix4x4.CreateRotationY(-yaw);
        var at = At(origin);
        var bent = Bend(there);
        return (new([.. bent.Vertices.Select(v => v with { Position = Vector3.Transform(v.Position - at, back), Normal = Vector3.Normalize(Vector3.TransformNormal(v.Normal, back)) })], bent.Indices), at);
    }

    /// <summary>
    /// Slices all faces along a grid. Where a face is cut depends on nothing but the place, so faces that meet still do,
    /// and both sides of a thin strip are cut side by side. Below the ground nothing bends, so nothing is cut.
    /// </summary>
    private static MeshData Cut(MeshData mesh, float cell)
    {
        const float near = 0.004f;
        var vertices = new List<Vertex>(mesh.Vertices);
        var faces = new List<int>(mesh.Indices);
        for (int axis = 0; axis < 3; axis++)
        {
            float start = axis == 1 ? 0 : cell * Offset;
            float Along(int v) => (vertices[v].Position[axis] - start) / cell;
            var middles = new Dictionary<(int, int, int), int>();
            var result = new List<int>();
            var work = new Stack<(int, int, int)>();
            for (int i = faces.Count - 3; i >= 0; i -= 3) work.Push((faces[i], faces[i + 1], faces[i + 2]));
            while (work.TryPop(out var t))
            {
                var (a, b, c) = t;
                float x = Along(a), y = Along(b), z = Along(c), low = MathF.Min(x, MathF.Min(y, z)), high = MathF.Max(x, MathF.Max(y, z));
                int plane = (int)MathF.Floor(low + near / cell) + 1;
                bool small = high - low < 0.25f * cell, under = MathF.Max(vertices[a].Position.Y, MathF.Max(vertices[b].Position.Y, vertices[c].Position.Y)) <= 0;
                if (axis == 1) plane = Math.Max(plane, 0);
                if (small || under || plane >= high - near / cell) { result.Add(a); result.Add(b); result.Add(c); continue; }
                int Side(float at) => at < plane - near / cell ? -1 : at > plane + near / cell ? 1 : 0;
                var (p, q, r) = (Side(x), Side(y), Side(z));
                // Turned so that the first corner is on the plane, or else alone on its side.
                if (p != 0 && (q == 0 || r == p)) { work.Push((b, c, a)); continue; }
                if (p != 0 && (r == 0 || q == p)) { work.Push((c, a, b)); continue; }
                if (p == 0) { int m = Middle(b, c, plane); work.Push((a, b, m)); work.Push((a, m, c)); continue; }
                int d = Middle(a, b, plane), e = Middle(a, c, plane);
                work.Push((a, d, e)); work.Push((d, b, c)); work.Push((d, c, e));
            }
            faces = result;

            int Middle(int a, int b, int plane)
            {
                if (a > b) (a, b) = (b, a);
                if (middles.TryGetValue((a, b, plane), out int known)) return known;
                Vertex p = vertices[a], q = vertices[b];
                float share = (plane - Along(a)) / (Along(b) - Along(a));
                uint color = 0;
                for (int s = 0; s < 32; s += 8) color |= (uint)MathF.Round((p.Color >> s & 255) * (1 - share) + (q.Color >> s & 255) * share) << s;
                vertices.Add(new(Vector3.Lerp(p.Position, q.Position, share), Vector3.Normalize(Vector3.Lerp(p.Normal, q.Normal, share)), Vector2.Lerp(p.Uv, q.Uv, share), color));
                return middles[(a, b, plane)] = vertices.Count - 1;
            }
        }
        // Splinters nobody can see.
        var kept = new List<int>(faces.Count);
        for (int i = 0; i < faces.Count; i += 3)
            if (Vector3.Cross(vertices[faces[i + 1]].Position - vertices[faces[i]].Position, vertices[faces[i + 2]].Position - vertices[faces[i]].Position).Length() > 1e-6f) kept.AddRange([faces[i], faces[i + 1], faces[i + 2]]);
        return new([.. vertices], [.. kept]);
    }
}
