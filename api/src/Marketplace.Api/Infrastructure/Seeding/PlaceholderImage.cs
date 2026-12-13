using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Marketplace.Api.Infrastructure.Seeding;

// Draws a simple PNG (a soft vertical gradient in one colour) without any image library.
// Used for demo ads when the photo websites cannot be reached, so seeding also works offline.
public static class PlaceholderImage
{
    public static byte[] Create(int width, int height, (byte R, byte G, byte B) color)
    {
        // Raw pixel rows; each row starts with a filter byte (0 = none), then RGB triples.
        var raw = new byte[height * (1 + width * 3)];

        for (int y = 0; y < height; y++)
        {
            double light = 1.15 - 0.3 * y / height; // lighter at the top
            byte r = Clamp(color.R * light), g = Clamp(color.G * light), b = Clamp(color.B * light);
            int row = y * (1 + width * 3);

            for (int x = 0; x < width; x++)
            {
                int i = row + 1 + x * 3;
                raw[i] = r;
                raw[i + 1] = g;
                raw[i + 2] = b;
            }
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]); // PNG signature

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;  // bits per channel
        header[9] = 2;  // colour type: RGB
        WriteChunk(png, "IHDR", header);

        using (var compressed = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            {
                zlib.Write(raw);
            }

            WriteChunk(png, "IDAT", compressed.ToArray());
        }

        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static byte Clamp(double v) => (byte)Math.Clamp(v, 0, 255);

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buffer, data.Length);
        s.Write(buffer);

        byte[] typeAndData = [.. Encoding.ASCII.GetBytes(type), .. data];
        s.Write(typeAndData);

        BinaryPrimitives.WriteUInt32BigEndian(buffer, Crc32(typeAndData));
        s.Write(buffer);
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++)
        {
            c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }
        return c;
    }).ToArray();

    private static uint Crc32(byte[] data)
    {
        uint c = 0xFFFFFFFFu;
        foreach (byte b in data)
        {
            c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        }
        return c ^ 0xFFFFFFFFu;
    }
}
