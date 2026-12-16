using System.Diagnostics;
using Npgsql;

namespace Sample;

public static class Bench
{
    private const int Readers = 100;
    private const int Writers = 20;

    public static async Task Run(NpgsqlDataSource db)
    {
        Console.WriteLine($"Setting up {Schema.Users:N0} users, about {Schema.Users * (Schema.FollowsPerUser + 1):N0} follows and {Schema.Posts:N0} posts...");
        await Database.Run(db, Schema.Create);
        await Database.Run(db, Schema.Seed);

        var users = Enumerable.Range(0, Readers).Select(i => 2 + (i * 487) % (Schema.Users - 1)).ToList();

        Console.WriteLine();
        Console.WriteLine("Stage 1: build the feed when the reader asks (fan-out on read)");
        Console.WriteLine($"  no index on posts.author_id:        {await AverageMs(db, Feeds.ReadOnRead, users):F1} ms per feed");

        await Database.Run(db, Schema.PostsByAuthorIndex);

        Console.WriteLine($"  with an index on (author_id, time): {await AverageMs(db, Feeds.ReadOnRead, users):F2} ms per feed");

        Console.WriteLine();
        Console.WriteLine("Stage 2: write each post into every follower's feed (fan-out on write)");
        await Database.Run(db, Schema.FollowersIndex);
        await Database.Run(db, Schema.Materialize);
        Console.WriteLine($"  reading a feed from feed_items:     {await AverageMs(db, Feeds.ReadMaterialized, users):F2} ms per feed");
        await PrintSizes(db);

        var normalAuthors = Enumerable.Range(0, Writers).Select(i => 100 + i * 1999).ToList();
        var normalMs = await AveragePublishMs(db, Feeds.PublishWithFanOut, normalAuthors);
        var celebrityMs = await AveragePublishMs(db, Feeds.PublishWithFanOut, Enumerable.Repeat(Schema.CelebrityId, 5).ToList());
        Console.WriteLine($"  publish by a normal author (about 20 followers): {normalMs:F1} ms");
        Console.WriteLine($"  publish by the celebrity ({Schema.Users - 1:N0} followers):   {celebrityMs:F0} ms");

        Console.WriteLine();
        Console.WriteLine("Stage 3: do not fan out for the celebrity; add the celebrity's posts when reading (hybrid)");
        var hybridPublishMs = await AveragePublishMs(db, Feeds.PublishOnly, Enumerable.Repeat(Schema.CelebrityId, 5).ToList());
        Console.WriteLine($"  publish by the celebrity:           {hybridPublishMs:F1} ms");
        Console.WriteLine($"  reading a hybrid feed:              {await AverageMs(db, Feeds.ReadHybrid, users):F2} ms per feed");
    }

    private static async Task<double> AverageMs(NpgsqlDataSource db, string sql, List<int> users)
    {
        await Feeds.Read(db, sql, users[0]);
        var watch = Stopwatch.StartNew();

        foreach (var user in users)
        {
            await Feeds.Read(db, sql, user);
        }

        return watch.Elapsed.TotalMilliseconds / users.Count;
    }

    private static async Task<double> AveragePublishMs(NpgsqlDataSource db, string sql, List<int> authors)
    {
        var watch = Stopwatch.StartNew();

        foreach (var author in authors)
        {
            await Feeds.Publish(db, sql, author);
        }

        return watch.Elapsed.TotalMilliseconds / authors.Count;
    }

    private static async Task PrintSizes(NpgsqlDataSource db)
    {
        await using var command = db.CreateCommand("""
            SELECT pg_size_pretty(pg_total_relation_size('posts')),
                   pg_size_pretty(pg_total_relation_size('feed_items')),
                   (SELECT count(*) FROM feed_items)
            """);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        Console.WriteLine($"  size: posts {reader.GetString(0)}, feed_items {reader.GetString(1)} ({reader.GetInt64(2):N0} rows)");
    }
}
