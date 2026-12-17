using System.Diagnostics;

namespace Sample;

public static class Bench
{
    public static async Task Run()
    {
        await UploadChecks();
        await ThumbnailCost();
        await Keys();
    }

    private static async Task UploadChecks()
    {
        Console.WriteLine("Test 1: 11 uploaded files, checked by extension only and by content");
        var files = TestFiles.Set();
        var byExtension = 0;
        var byContent = 0;
        var thumbnailsFailed = 0;

        foreach (var (name, bytes) in files)
        {
            var naive = UploadCheck.ExtensionOnly(name);
            var watch = Stopwatch.StartNew();
            var result = await UploadCheck.Check(name, bytes);
            var elapsed = watch.Elapsed.TotalMilliseconds;
            var note = result.Reason;

            if (result.Accepted)
            {
                try
                {
                    Thumbnails.Create(bytes);
                }
                catch (Exception)
                {
                    thumbnailsFailed++;
                    note = "passed the header check, failed when decoding";
                }
            }

            byExtension += naive ? 1 : 0;
            byContent += result.Accepted ? 1 : 0;
            Console.WriteLine($"  {name,-14} extension only: {(naive ? "accept" : "reject"),-7} content check: {(result.Accepted ? "accept" : "reject"),-7} {elapsed,6:F1} ms  {note}");
        }

        Console.WriteLine($"  extension only accepted {byExtension} of 11; the content check accepted {byContent}; decoding rejected {thumbnailsFailed} more");
    }

    private static async Task ThumbnailCost()
    {
        Console.WriteLine();
        Console.WriteLine("Test 2: three thumbnail sizes (380x200, 760x400, 1200x630) from a 4000x3000 JPEG");
        var original = TestFiles.Photo(4000, 3000, 9);
        Thumbnails.Create(original);
        var watch = Stopwatch.StartNew();
        List<byte[]> made = [];

        for (var i = 0; i < 5; i++)
        {
            made = Thumbnails.Create(original);
        }

        var perImage = watch.Elapsed.TotalMilliseconds / 5;
        Console.WriteLine($"  original: {original.Length / 1024.0:N0} KB");
        Console.WriteLine($"  thumbnails: {string.Join(", ", made.Select(item => $"{item.Length / 1024.0:F1} KB"))}");
        Console.WriteLine($"  time to make all three at upload: {perImage:F0} ms per image");

        var path = Path.Combine(Path.GetTempPath(), "sample-thumb.webp");
        await File.WriteAllBytesAsync(path, made[0]);
        var read = Stopwatch.StartNew();

        for (var i = 0; i < 100; i++)
        {
            await File.ReadAllBytesAsync(path);
        }

        Console.WriteLine($"  reading a stored thumbnail: {read.Elapsed.TotalMilliseconds / 100:F2} ms");
        File.Delete(path);
    }

    private static async Task Keys()
    {
        Console.WriteLine();
        Console.WriteLine("Test 3: object keys built from the content hash");
        var first = TestFiles.Photo(800, 600, 1);
        var edited = TestFiles.Photo(800, 600, 2);
        var keys = new HashSet<string>();

        foreach (var content in new[] { first, first, edited })
        {
            var made = Thumbnails.Create(content);

            for (var size = 0; size < made.Count; size++)
            {
                keys.Add(ObjectKeys.For(made[size], Thumbnails.Sizes[size].Width, Thumbnails.Sizes[size].Height));
            }
        }

        Console.WriteLine($"  3 uploads (the same file twice, then an edited file): {keys.Count} stored objects (2 different images, 3 sizes each)");
        Console.WriteLine($"  example key: {keys.First()}");
    }
}
