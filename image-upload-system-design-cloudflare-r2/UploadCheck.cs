using SkiaSharp;

namespace Sample;

public static class UploadCheck
{
    public const int MaxBytes = 10 * 1024 * 1024;
    public const long MaxPixels = 40_000_000;

    private static readonly Dictionary<string, string[]> Extensions = new()
    {
        ["jpeg"] = [".jpg", ".jpeg"],
        ["png"] = [".png"],
        ["webp"] = [".webp"],
        ["gif"] = [".gif"]
    };

    public sealed record Result(bool Accepted, string Reason);

    public static bool ExtensionOnly(string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        return Extensions.Values.Any(allowed => allowed.Contains(extension));
    }

    public static async Task<Result> Check(string fileName, byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length > MaxBytes)
        {
            return new Result(false, "size is not allowed");
        }

        var kind = Sniff(bytes);

        if (kind is null)
        {
            return new Result(false, "not a supported image");
        }

        if (!Extensions[kind].Contains(Path.GetExtension(fileName).ToLowerInvariant()))
        {
            return new Result(false, $"extension does not match the {kind} content");
        }

        using var codec = SKCodec.Create(new MemoryStream(bytes));

        if (codec is null)
        {
            return new Result(false, "image header is unreadable");
        }

        if ((long)codec.Info.Width * codec.Info.Height > MaxPixels)
        {
            return new Result(false, "too many pixels");
        }

        return new Result(true, "ok");
    }

    private static string? Sniff(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return "jpeg";
        }

        if (bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return "png";
        }

        if (bytes.Length >= 6 && (bytes.AsSpan(0, 6).SequenceEqual("GIF87a"u8) || bytes.AsSpan(0, 6).SequenceEqual("GIF89a"u8)))
        {
            return "gif";
        }

        if (bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8))
        {
            return "webp";
        }

        return null;
    }
}
