using System.Security.Cryptography;

namespace Sample;

public static class ObjectKeys
{
    public static string For(byte[] content, int width, int height)
    {
        var hash = Convert.ToHexString(SHA256.HashData(content))[..16].ToLowerInvariant();

        return $"images/{hash}-{width}x{height}.webp";
    }
}
