using System.Diagnostics;
using System.Text;
using Npgsql;

namespace Sample;

public static class Bench
{
    public static async Task Run(NpgsqlDataSource db)
    {
        Console.WriteLine($"Setting up {Schema.Posts:N0} published posts of about 6 KB...");
        await Database.Run(db, Schema.Create);
        await Database.Run(db, Schema.Seed);

        await EditsAndReads(db);
        await Rebuilds(db);
        await Sitemap(db);
    }

    private static async Task EditsAndReads(NpgsqlDataSource db)
    {
        Console.WriteLine();
        Console.WriteLine("Test 1: 100 published posts get an edit that is not published yet");

        Console.WriteLine($"  list of 20, from the content table:   {await AverageMs(() => Public.Rows(db, Public.ListFromContent)):F2} ms");
        Console.WriteLine($"  list of 20, from the read model:      {await AverageMs(() => Public.Rows(db, Public.ListFromReadModel)):F2} ms");
        Console.WriteLine($"  one article, from the content table:  {await AverageMs(() => Public.Body(db, Public.PageFromContent, "post-25000")):F2} ms");
        Console.WriteLine($"  one article, from the read model:     {await AverageMs(() => Public.Body(db, Public.PageFromReadModel, "post-25000")):F2} ms");

        await Database.Run(db, "UPDATE content SET body = 'DRAFT EDIT, NOT PUBLISHED' WHERE id % 500 = 0");
        var leaked = 0;
        var leakedFromReadModel = 0;

        for (var id = 500; id <= 50000; id += 500)
        {
            leaked += (await Public.Body(db, Public.PageFromContent, $"post-{id}")) == "DRAFT EDIT, NOT PUBLISHED" ? 1 : 0;
            leakedFromReadModel += (await Public.Body(db, Public.PageFromReadModel, $"post-{id}")) == "DRAFT EDIT, NOT PUBLISHED" ? 1 : 0;
        }

        Console.WriteLine($"  editor saves, status stays published: {leaked} of 100 readers see the draft text (read model: {leakedFromReadModel})");

        await Database.Run(db, "UPDATE content SET status = 'draft' WHERE id % 500 = 0");
        var vanished = 0;
        var vanishedFromReadModel = 0;

        for (var id = 500; id <= 50000; id += 500)
        {
            vanished += (await Public.Body(db, Public.PageFromContent, $"post-{id}")) is null ? 1 : 0;
            vanishedFromReadModel += (await Public.Body(db, Public.PageFromReadModel, $"post-{id}")) is null ? 1 : 0;
        }

        Console.WriteLine($"  editor saves, status set to draft:    {vanished} of 100 live pages disappear (read model: {vanishedFromReadModel})");
    }

    private static async Task Rebuilds(NpgsqlDataSource db)
    {
        Console.WriteLine();
        Console.WriteLine("Test 2: 200 publish events arrive over two seconds, one every 10 ms");

        var perEvent = await Simulate(db, coalesce: false);
        var merged = await Simulate(db, coalesce: true);
        Console.WriteLine($"  rebuild on every event:    {perEvent.Rebuilds} rebuilds, {perEvent.BusyMs:F0} ms of work, page final {perEvent.StaleMs:F0} ms after the last event");
        Console.WriteLine($"  rebuild after a quiet gap: {merged.Rebuilds} rebuilds, {merged.BusyMs:F0} ms of work, page final {merged.StaleMs:F0} ms after the last event");
    }

    private sealed record Outcome(int Rebuilds, double BusyMs, double StaleMs);

    private static async Task<Outcome> Simulate(NpgsqlDataSource db, bool coalesce)
    {
        var rebuilds = 0;
        double busy = 0;
        var dirty = 0;
        long lastEvent = 0;
        var finished = false;
        var done = new TaskCompletionSource<double>();
        var pending = new SemaphoreSlim(0);

        async Task Rebuild()
        {
            var watch = Stopwatch.StartNew();
            await using var command = db.CreateCommand("SELECT slug, title, excerpt FROM content_list_items ORDER BY published_at DESC LIMIT 50");
            await using var reader = await command.ExecuteReaderAsync();
            var html = new StringBuilder();

            while (await reader.ReadAsync())
            {
                html.Append("<li><a href=\"/").Append(reader.GetString(0)).Append("\">").Append(reader.GetString(1)).Append("</a></li>");
            }

            await Task.Delay(40);
            busy += watch.Elapsed.TotalMilliseconds;
            rebuilds++;
        }

        var worker = Task.Run(async () =>
        {
            while (!finished || Volatile.Read(ref dirty) > 0 || pending.CurrentCount > 0)
            {
                if (coalesce)
                {
                    if (Volatile.Read(ref dirty) == 0)
                    {
                        await Task.Delay(5);
                        continue;
                    }

                    if (Stopwatch.GetElapsedTime(Interlocked.Read(ref lastEvent)).TotalMilliseconds < 200 && !finished)
                    {
                        await Task.Delay(10);
                        continue;
                    }

                    Interlocked.Exchange(ref dirty, 0);
                    await Rebuild();
                }
                else
                {
                    if (!await pending.WaitAsync(50))
                    {
                        continue;
                    }

                    Interlocked.Decrement(ref dirty);
                    await Rebuild();
                }
            }

            done.SetResult(Stopwatch.GetElapsedTime(Interlocked.Read(ref lastEvent)).TotalMilliseconds);
        });

        for (var i = 0; i < 200; i++)
        {
            Interlocked.Exchange(ref lastEvent, Stopwatch.GetTimestamp());
            Interlocked.Increment(ref dirty);

            if (!coalesce)
            {
                pending.Release();
            }

            await Task.Delay(10);
        }

        finished = true;
        await worker;

        return new Outcome(rebuilds, busy, await done.Task);
    }

    private static async Task Sitemap(NpgsqlDataSource db)
    {
        Console.WriteLine();
        Console.WriteLine("Test 3: a sitemap of 50,000 posts, loaded into a list or streamed");

        foreach (var streamed in new[] { false, true })
        {
            GC.Collect();
            var before = GC.GetTotalAllocatedBytes(true);
            var watch = Stopwatch.StartNew();
            await using var output = new MemoryStream();
            await using var writer = new StreamWriter(output);
            await using var command = db.CreateCommand("SELECT slug, published_at FROM content_list_items ORDER BY id");
            await using var reader = await command.ExecuteReaderAsync();

            if (streamed)
            {
                while (await reader.ReadAsync())
                {
                    await writer.WriteAsync($"<url><loc>/{reader.GetString(0)}</loc><lastmod>{reader.GetFieldValue<DateTimeOffset>(1):O}</lastmod></url>\n");
                }
            }
            else
            {
                var rows = new List<(string Slug, DateTimeOffset Date)>();

                while (await reader.ReadAsync())
                {
                    rows.Add((reader.GetString(0), reader.GetFieldValue<DateTimeOffset>(1)));
                }

                var all = string.Concat(rows.Select(row => $"<url><loc>/{row.Slug}</loc><lastmod>{row.Date:O}</lastmod></url>\n"));
                await writer.WriteAsync(all);
            }

            await writer.FlushAsync();
            var label = streamed ? "streamed row by row" : "loaded into a list first";
            Console.WriteLine($"  {label,-24} {watch.Elapsed.TotalMilliseconds,6:F0} ms, {(GC.GetTotalAllocatedBytes(true) - before) / 1024.0 / 1024.0,6:F1} MB allocated");
        }
    }

    private static async Task<double> AverageMs<T>(Func<Task<T>> action)
    {
        await action();
        var watch = Stopwatch.StartNew();

        for (var i = 0; i < 100; i++)
        {
            await action();
        }

        return watch.Elapsed.TotalMilliseconds / 100;
    }
}
