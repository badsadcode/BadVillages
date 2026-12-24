using System.Numerics;

namespace BadVillages.Core;

/// <summary>Small pictures of furniture seen from above, for floor plans. The back (-Z) is at the top.</summary>
public static class TopView
{
    /// <summary>Paints a piece with the colours of a village. What it does not cover stays transparent.</summary>
    public static Image Paint(string furniture, Image atlas, int pixelsPerMetre = 72)
    {
        var mesh = Furniture.Mesh(furniture);
        var half = Furniture.Get(furniture).Half;
        var image = new Image(Math.Max(1, (int)MathF.Round(half.X * 2 * pixelsPerMetre)), Math.Max(1, (int)MathF.Round(half.Y * 2 * pixelsPerMetre)));
        var height = new float[image.Width * image.Height];
        Array.Fill(height, float.NegativeInfinity);
        var light = Vector3.Normalize(new Vector3(-0.45f, 1, -0.35f));
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vertex a = mesh.Vertices[mesh.Indices[i]], b = mesh.Vertices[mesh.Indices[i + 1]], c = mesh.Vertices[mesh.Indices[i + 2]];
            Vector2 p = At(a), q = At(b), r = At(c);
            float area = (q.X - p.X) * (r.Y - p.Y) - (r.X - p.X) * (q.Y - p.Y);
            // Faces that look down or stand upright.
            if (area > -1e-4f) continue;
            int x0 = Math.Max(0, (int)MathF.Min(p.X, MathF.Min(q.X, r.X))), x1 = Math.Min(image.Width - 1, (int)MathF.Max(p.X, MathF.Max(q.X, r.X))), y0 = Math.Max(0, (int)MathF.Min(p.Y, MathF.Min(q.Y, r.Y))), y1 = Math.Min(image.Height - 1, (int)MathF.Max(p.Y, MathF.Max(q.Y, r.Y)));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var s = new Vector2(x + 0.5f, y + 0.5f);
                    float v = ((s.X - p.X) * (r.Y - p.Y) - (r.X - p.X) * (s.Y - p.Y)) / area, w = ((q.X - p.X) * (s.Y - p.Y) - (s.X - p.X) * (q.Y - p.Y)) / area, u = 1 - v - w;
                    if (u < -1e-3f || v < -1e-3f || w < -1e-3f) continue;
                    float top = u * a.Position.Y + v * b.Position.Y + w * c.Position.Y;
                    if (top <= height[y * image.Width + x]) continue;
                    height[y * image.Width + x] = top;
                    var uv = u * a.Uv + v * b.Uv + w * c.Uv;
                    var paint = atlas.Get(Texel(uv.X, atlas.Width), Texel(uv.Y, atlas.Height));
                    var tint = new Vector3(a.Color & 255, a.Color >> 8 & 255, a.Color >> 16 & 255) / 255;
                    var normal = Vector3.Normalize(u * a.Normal + v * b.Normal + w * c.Normal);
                    // Higher things are a little lighter, so a mug stands out on its table.
                    float shade = 0.7f + 0.6f * MathF.Max(0, Vector3.Dot(normal, light)) + 0.12f * MathF.Min(top, 1.5f);
                    image.Set(x, y, paint * Vector3.SquareRoot(tint) * shade);
                }
        }
        return image;

        Vector2 At(Vertex v) => new((v.Position.X + half.X) * pixelsPerMetre, (v.Position.Z + half.Y) * pixelsPerMetre);
        static int Texel(float v, int size) => Math.Clamp((int)((v - MathF.Floor(v)) * size), 0, size - 1);
    }
}
