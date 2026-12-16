using System.Diagnostics;
using Npgsql;

namespace Sample;

public static class Bench
{
    private const int Lookups = 100;
    private const int Workers = 32;
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(5);

    public static async Task Run(NpgsqlDataSource db)
    {
        Console.WriteLine("Setting up 1,000,000 links...");
        await Database.Run(db, Stage1Schema.Create);
        await Database.Run(db, Stage1Schema.Seed);

        Console.WriteLine();
        Console.WriteLine("Stage 1: find a link by code, no index");
        Console.WriteLine("  plan: " + await Links.Explain(db, "000f4240"));
        Console.WriteLine($"  average lookup: {await AverageLookupMs(db):F2} ms");

        await Database.Run(db, "CREATE UNIQUE INDEX links_code_key ON links (code); ANALYZE links;");

        Console.WriteLine();
        Console.WriteLine("Stage 2: the same lookup with a unique index on code");
        Console.WriteLine("  plan: " + await Links.Explain(db, "000f4240"));
        Console.WriteLine($"  average lookup: {await AverageLookupMs(db):F3} ms");

        Console.WriteLine();
        Console.WriteLine($"Stage 3: {Workers} workers count clicks on one popular link for {Window.TotalSeconds:F0} seconds");
        var inPlace = await CountOps(db, Links.CountClickInPlace);
        var appended = await CountOps(db, Links.AppendClickEvent);
        Console.WriteLine($"  update the counter row in place: {inPlace:N0} clicks, {inPlace / Window.TotalSeconds:N0} per second");
        Console.WriteLine($"  append an event row instead:     {appended:N0} clicks, {appended / Window.TotalSeconds:N0} per second");

        Console.WriteLine();
        Console.WriteLine("Stage 4: a background step adds the appended events to the counter");
        var rolled = 0;
        var watch = Stopwatch.StartNew();
        int batch;

        while ((batch = await Links.RollUpClicks(db)) > 0)
        {
            rolled += batch;
        }

        Console.WriteLine($"  rolled up in {watch.Elapsed.TotalSeconds:F1} s, counter now {await ReadClicks(db):N0}");
    }

    private static async Task<double> AverageLookupMs(NpgsqlDataSource db)
    {
        var random = new Random(7);
        var watch = Stopwatch.StartNew();

        for (var i = 0; i < Lookups; i++)
        {
            var code = random.Next(1, 1_000_001).ToString("x8");
            await Links.FindUrl(db, code);
        }

        return watch.Elapsed.TotalMilliseconds / Lookups;
    }

    private static async Task<long> CountOps(NpgsqlDataSource db, Func<NpgsqlDataSource, long, Task> operation)
    {
        long done = 0;
        using var stop = new CancellationTokenSource(Window);

        var workers = Enumerable.Range(0, Workers).Select(async _ =>
        {
            while (!stop.IsCancellationRequested)
            {
                await operation(db, 1);
                Interlocked.Increment(ref done);
            }
        });

        await Task.WhenAll(workers);

        return done;
    }

    private static async Task<long> ReadClicks(NpgsqlDataSource db)
    {
        await using var command = db.CreateCommand("SELECT clicks FROM links WHERE id = 1");

        return (long)(await command.ExecuteScalarAsync())!;
    }
}
