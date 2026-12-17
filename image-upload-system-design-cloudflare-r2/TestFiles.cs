using System.Text;
using SkiaSharp;

namespace Sample;

public static class TestFiles
{
    private const string TinyGif = "R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7";

    public static byte[] Photo(int width, int height, int seed)
    {
        return Encode(width, height, seed, SKEncodedImageFormat.Jpeg, 85);
    }

    public static List<(string Name, byte[] Bytes)> Set()
    {
        var small = Photo(800, 600, 1);

        return
        [
            ("photo.jpg", small),
            ("diagram.png", Encode(400, 300, 1, SKEncodedImageFormat.Png, 100)),
            ("banner.webp", Encode(400, 300, 2, SKEncodedImageFormat.Webp, 80)),
            ("pixel.gif", Convert.FromBase64String(TinyGif)),
            ("notes.jpg", Encoding.UTF8.GetBytes("hello, this is not an image")),
            ("page.png", Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>")),
            ("archive.jpg", [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00]),
            ("renamed.jpg", Encode(400, 300, 4, SKEncodedImageFormat.Png, 100)),
            ("logo.svg", Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")),
            ("truncated.jpg", small[..2048]),
            ("bomb.png", Bomb())
        ];
    }

    private static byte[] Encode(int width, int height, int seed, SKEncodedImageFormat format, int quality)
    {
        var random = new Random(seed);
        using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        var pixels = bitmap.GetPixelSpan();

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var noise = random.Next(-6, 7);
                var offset = (y * width + x) * 4;
                pixels[offset] = (byte)Math.Clamp(150 + ((x + y) % 97) + noise, 0, 255);
                pixels[offset + 1] = (byte)Math.Clamp(90 + y * 100 / height + noise, 0, 255);
                pixels[offset + 2] = (byte)Math.Clamp(60 + x * 120 / width + noise, 0, 255);
                pixels[offset + 3] = 255;
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, quality);

        return data.ToArray();
    }

    private static byte[] Bomb()
    {
        var bytes = Encode(100, 100, 1, SKEncodedImageFormat.Png, 100);
        WriteInt(bytes, 16, 30000);
        WriteInt(bytes, 20, 30000);
        WriteInt(bytes, 29, (int)Crc32(bytes, 12, 17));

        return bytes;
    }

    private static void WriteInt(byte[] bytes, int offset, int value)
    {
        bytes[offset] = (byte)(value >> 24);
        bytes[offset + 1] = (byte)(value >> 16);
        bytes[offset + 2] = (byte)(value >> 8);
        bytes[offset + 3] = (byte)value;
    }

    private static uint Crc32(byte[] bytes, int offset, int length)
    {
        var crc = 0xFFFFFFFFu;

        for (var i = offset; i < offset + length; i++)
        {
            crc ^= bytes[i];

            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
