using SkiaSharp;

namespace Sample;

public static class Thumbnails
{
    public static readonly (int Width, int Height)[] Sizes = [(380, 200), (760, 400), (1200, 630)];

    public static List<byte[]> Create(byte[] original)
    {
        using var codec = SKCodec.Create(new MemoryStream(original))
            ?? throw new InvalidDataException("not an image");
        using var bitmap = new SKBitmap(codec.Info);

        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
        {
            throw new InvalidDataException("the image could not be decoded");
        }

        using var image = SKImage.FromBitmap(bitmap);
        var results = new List<byte[]>();

        foreach (var (width, height) in Sizes)
        {
            results.Add(Cover(image, width, height));
        }

        return results;
    }

    private static byte[] Cover(SKImage image, int width, int height)
    {
        var scale = Math.Max((double)width / image.Width, (double)height / image.Height);
        var cropWidth = (float)(width / scale);
        var cropHeight = (float)(height / scale);
        var source = SKRect.Create((image.Width - cropWidth) / 2, (image.Height - cropHeight) / 2, cropWidth, cropHeight);

        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.DrawImage(image, source, SKRect.Create(width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var resized = surface.Snapshot();
        using var data = resized.Encode(SKEncodedImageFormat.Webp, 80);

        return data.ToArray();
    }
}
