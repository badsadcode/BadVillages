using System.Numerics;
using System.Runtime.InteropServices;

namespace BadVillages.Core;

/// <summary>
/// Ground that already exists, for a village in someone else's world: a square grid of heights in metres, row by row
/// from -Z to +Z. The file is nothing but 32-bit little-endian floats, the ".r32" most terrain tools know.
/// </summary>
public sealed class Land
{
    private readonly float[] _heights;
    private readonly int _side;

    public int Side => _side;

    public Land(float[] heights)
    {
        _side = (int)MathF.Round(MathF.Sqrt(heights.Length));
        if (_side < 2 || _side * _side != heights.Length) throw new FormatException("Land has to be a square grid of 32-bit heights.");
        if (!heights.All(float.IsFinite)) throw new FormatException("Some heights of the land are not numbers.");
        _heights = heights;
    }

    public static Land Load(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length % 4 != 0) throw new FormatException("Land has to be a square grid of 32-bit heights.");
        return new Land(MemoryMarshal.Cast<byte, float>(bytes).ToArray());
    }

    public void Save(string path) => File.WriteAllBytes(path, MemoryMarshal.AsBytes(_heights.AsSpan()).ToArray());

    /// <param name="at">0 to 1 across the square.</param>
    public float HeightAt(Vector2 at)
    {
        float x = Math.Clamp(at.X, 0, 1) * (_side - 1), z = Math.Clamp(at.Y, 0, 1) * (_side - 1);
        int i = Math.Min((int)x, _side - 2), j = Math.Min((int)z, _side - 2);
        float fx = x - i, fz = z - j;
        int p = j * _side + i;
        return (_heights[p] * (1 - fx) + _heights[p + 1] * fx) * (1 - fz) + (_heights[p + _side] * (1 - fx) + _heights[p + _side + 1] * fx) * fz;
    }
}
