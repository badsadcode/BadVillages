using System.Collections.Concurrent;
using System.Numerics;
using StbImageSharp;

namespace BadVillages.Core;

/// <summary>A picture from the disk, made to repeat and ready to be sampled at any size.</summary>
public sealed class Picture
{
    private const int MaxSide = 8192, KeptSide = 2048;
    private const long MaxBytes = 100_000_000;
    public static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".bmp", ".tga"];

    private static readonly ConcurrentDictionary<string, Picture> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every one half the size of the one before.</summary>
    private readonly List<Image> _levels = [];

    /// <summary>Why it cannot be used, or null if it can.</summary>
    public string? Problem { get; private init; }
    internal long Stamp { get; private init; }
    public Vector3 Average { get; private init; }
    /// <summary>Height by width.</summary>
    public float Aspect => (float)_levels[0].Height / _levels[0].Width;
    public Image Image => _levels[0];

    private Picture() { }

    /// <summary>Never throws. A file that changed is read again.</summary>
    public static Picture Get(string path)
    {
        long stamp = 0;
        try { if (new FileInfo(path) is { Exists: true } info) stamp = info.LastWriteTimeUtc.Ticks ^ info.Length; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        if (Cache.TryGetValue(path, out var known) && known.Stamp == stamp) return known;
        if (Cache.Count > 24) Cache.Clear();
        return Cache[path] = Read(path, stamp);
    }

    private static Picture Read(string path, long stamp)
    {
        try
        {
            if (stamp == 0) return new Picture { Problem = "there is no such file." };
            using var stream = File.OpenRead(path);
            if (stream.Length > MaxBytes) return new Picture { Stamp = stamp, Problem = "it is larger than 100 MB." };
            if (ImageInfo.FromStream(stream) is not { } info) return new Picture { Stamp = stamp, Problem = "it is not a PNG, JPG, BMP or TGA picture." };
            if (info.Width > MaxSide || info.Height > MaxSide || info.Width < 4 || info.Height < 4) return new Picture { Stamp = stamp, Problem = $"it is {info.Width} x {info.Height} pixels, and 4 to {MaxSide} work." };
            stream.Position = 0;
            var read = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            var image = new Image(read.Width, read.Height);
            read.Data.CopyTo(image.Pixels, 0);
            return Of(image, stamp);
        }
        // The decoder reports broken files with whatever exception it runs into.
        catch (Exception e) when (e is not OutOfMemoryException) { return new Picture { Stamp = stamp, Problem = e is IOException or UnauthorizedAccessException ? e.Message : "it is damaged or of a kind that is not supported." }; }
    }

    internal static Picture Of(Image image, long stamp = 1)
    {
        while (Math.Max(image.Width, image.Height) > KeptSide && Math.Min(image.Width, image.Height) >= 8) image = image.Half();
        image = Repeating(Repeating(image, true), false);
        var sum = Vector3.Zero;
        for (int y = 0; y < image.Height; y++) for (int x = 0; x < image.Width; x++) sum += image.Get(x, y);
        var picture = new Picture { Stamp = stamp, Average = sum / (image.Width * image.Height) };
        picture._levels.Add(image);
        while (Math.Min(image.Width, image.Height) >= 4) picture._levels.Add(image = image.Half());
        return picture;
    }

    /// <summary>
    /// Photos rarely continue at their edges. If this one does not, its last eighth fades into what comes before its
    /// beginning, which costs that eighth. Pictures made to repeat are left alone.
    /// </summary>
    private static Image Repeating(Image image, bool sideways)
    {
        int length = sideways ? image.Width : image.Height, across = sideways ? image.Height : image.Width;
        Vector3 At(int along, int side) => sideways ? image.Get(along, side) : image.Get(side, along);
        float Step(int a, int b) { float sum = 0; for (int s = 0; s < across; s++) sum += Vector3.Abs(At(a, s) - At(b, s)).Length(); return sum / across; }
        float usual = 0;
        const int probes = 24;
        for (int k = 0; k < probes; k++) { int i = (length - 2) * k / probes; usual = MathF.Max(usual, Step(i, i + 1)); }
        if (Step(length - 1, 0) <= usual * 1.5f + 0.012f) return image;

        int fade = length / 8, kept = length - fade;
        var result = sideways ? new Image(kept, image.Height) : new Image(image.Width, kept);
        for (int i = 0; i < kept; i++)
            for (int s = 0; s < across; s++)
            {
                // The start carries on from the end that was cut off.
                var color = i < fade ? Vector3.Lerp(At(kept + i, s), At(i, s), Curve.Smooth(0, 1, (i + 0.5f) / fade)) : At(i, s);
                if (sideways) result.Set(i, s, color); else result.Set(s, i, color);
            }
        return result;
    }

    /// <summary>The colour at a place that repeats every 1, with y up.</summary>
    /// <param name="step">How far apart the samples are, as a share of the picture's width, so that small ones do not flicker.</param>
    public Vector3 Sample(float x, float y, float step)
    {
        int level = Math.Clamp((int)MathF.Round(MathF.Log2(MathF.Max(1, step * _levels[0].Width))), 0, _levels.Count - 1);
        var image = _levels[level];
        float px = (x - MathF.Floor(x)) * image.Width - 0.5f, py = (1 - (y - MathF.Floor(y))) * image.Height - 0.5f;
        int x0 = (int)MathF.Floor(px), y0 = (int)MathF.Floor(py);
        float fx = px - x0, fy = py - y0;
        Vector3 At(int cx, int cy) => image.Get((cx + image.Width) % image.Width, (cy + image.Height) % image.Height);
        return Vector3.Lerp(Vector3.Lerp(At(x0, y0), At(x0 + 1, y0), fx), Vector3.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), fx), fy);
    }
}
