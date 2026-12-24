using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace BadVillages.Core;

/// <summary>RGBA8, sRGB, top row first.</summary>
public sealed class Image(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public byte[] Pixels { get; } = new byte[width * height * 4];

    public void Set(int x, int y, Vector3 color)
    {
        int i = (y * Width + x) * 4;
        Pixels[i] = Byte(color.X); Pixels[i + 1] = Byte(color.Y); Pixels[i + 2] = Byte(color.Z); Pixels[i + 3] = 255;
        static byte Byte(float v) => (byte)Math.Clamp(v * 255 + 0.5f, 0, 255);
    }

    public Vector3 Get(int x, int y)
    {
        int i = (y * Width + x) * 4;
        return new Vector3(Pixels[i], Pixels[i + 1], Pixels[i + 2]) / 255;
    }

    /// <summary>Half as wide and high, every pixel the average of four.</summary>
    public Image Half()
    {
        var half = new Image(Width / 2, Height / 2);
        Parallel.For(0, half.Height, y =>
        {
            for (int x = 0; x < half.Width; x++)
                for (int c = 0; c < 4; c++)
                {
                    int i = (y * 2 * Width + x * 2) * 4 + c;
                    half.Pixels[(y * half.Width + x) * 4 + c] = (byte)((Pixels[i] + Pixels[i + 4] + Pixels[i + Width * 4] + Pixels[i + Width * 4 + 4] + 2) / 4);
                }
        });
        return half;
    }

    /// <summary>The alpha channel as a grey picture.</summary>
    public Image AlphaAsGrey()
    {
        var grey = new Image(Width, Height);
        for (int i = 0; i < Pixels.Length; i += 4) (grey.Pixels[i], grey.Pixels[i + 1], grey.Pixels[i + 2], grey.Pixels[i + 3]) = (Pixels[i + 3], Pixels[i + 3], Pixels[i + 3], 255);
        return grey;
    }

    /// <param name="alpha">Most pictures here have nothing transparent and go without.</param>
    public byte[] ToPng(bool alpha = false)
    {
        int channels = alpha ? 4 : 3;
        var raw = new byte[Height * (Width * channels + 1)];
        for (int y = 0, o = 0; y < Height; y++)
        {
            // The "up" filter: smooth painted textures shrink to about half with it.
            raw[o++] = 2;
            for (int x = 0; x < Width; x++)
                for (int c = 0; c < channels; c++)
                {
                    int i = (y * Width + x) * 4 + c;
                    raw[o++] = (byte)(Pixels[i] - (y == 0 ? 0 : Pixels[i - Width * 4]));
                }
        }
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Optimal, true)) z.Write(raw);

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        header[8] = 8; header[9] = (byte)(alpha ? 6 : 2);
        Chunk("IHDR", header); Chunk("IDAT", packed.ToArray()); Chunk("IEND", []);
        return png.ToArray();

        void Chunk(string type, byte[] data)
        {
            Span<byte> number = stackalloc byte[4];
            byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            png.Write(number);
            png.Write(body);
            BinaryPrimitives.WriteUInt32BigEndian(number, Crc(body));
            png.Write(number);
        }
    }

    private static uint Crc(byte[] data)
    {
        uint crc = uint.MaxValue;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        return ~crc;
    }

    /// <summary>"#rrggbb" to 0..1 sRGB.</summary>
    public static Vector3 Color(string hex)
    {
        if (hex.Length != 7 || hex[0] != '#' || !uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v))
            throw new FormatException($"'{hex}' is not a colour like #a08a58.");
        return new Vector3(v >> 16, v >> 8 & 255, v & 255) / 255;
    }
}
