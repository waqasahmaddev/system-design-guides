using System.Diagnostics;
using Npgsql;

namespace Sample;

public static class Bench
{
    public static async Task Run(NpgsqlDataSource db)
    {
        await Database.Run(db, Schema.Create);

        await MissedEvents(db);
        await CrashBetweenHandlerAndCheckpoint(db);
        await Replay(db);
    }

    private static async Task MissedEvents(NpgsqlDataSource db)
    {
        Console.WriteLine("Test 1: 8 writers append 2,000 events each while a subscriber reads");

        foreach (var (label, isSafe) in new[] { ("read by id only", false), ("read by transaction id, then id", true) })
        {
            await Database.Run(db, Schema.Reset);
            var writing = true;
            var seen = new HashSet<long>();

            var reader = Task.Run(async () =>
            {
                await using var connection = await db.OpenConnectionAsync();
                var position = new Store.Position(0, 0);
                var quietRounds = 0;

                while (writing || quietRounds < 20)
                {
                    var rows = isSafe
                        ? await Store.ReadSafe(connection, position, 500)
                        : await Store.ReadNaive(connection, position.Id, 500);

                    if (rows.Count == 0)
                    {
                        quietRounds = writing ? 0 : quietRounds + 1;
                        await Task.Delay(5);
                        continue;
                    }

                    foreach (var row in rows)
                    {
                        seen.Add(row.Id);
                    }

                    position = new Store.Position(rows[^1].Tx, rows[^1].Id);
                }
            });

            await Task.WhenAll(Enumerable.Range(0, 8).Select(async writer =>
            {
                var random = new Random(writer);

                for (var i = 0; i < 2000; i++)
                {
                    await Store.Append(db, writer * 2000 + i, random.NextDouble() * 0.005);
                }
            }));

            writing = false;
            await reader;
            var stored = await Store.Count(db, "SELECT count(*) FROM events");
            Console.WriteLine($"  {label,-38} read {seen.Count:N0} of {stored:N0}, missed {stored - seen.Count:N0}");
        }
    }

    private static async Task CrashBetweenHandlerAndCheckpoint(NpgsqlDataSource db)
    {
        Console.WriteLine();
        Console.WriteLine("Test 2: 10,000 events, batches of 100, a crash after the handler in 10% of batches");

        foreach (var sameTransaction in new[] { false, true })
        {
            await Database.Run(db, Schema.Reset);
            await Database.Run(db, "INSERT INTO events (type, payload) SELECT 'thing-happened', jsonb_build_object('n', g) FROM generate_series(1, 10000) g");
            var random = new Random(3);
            await using var connection = await db.OpenConnectionAsync();

            while (true)
            {
                var position = await Store.Load(connection, "billing");
                var ids = await Store.ReadSafe(connection, position, 100);

                if (ids.Count == 0)
                {
                    break;
                }

                var crash = random.NextDouble() < 0.10;

                if (sameTransaction)
                {
                    await using var transaction = await connection.BeginTransactionAsync();
                    await Store.Apply(connection, transaction, "billing", ids);

                    if (crash)
                    {
                        await transaction.RollbackAsync();
                        continue;
                    }

                    await Store.Save(connection, transaction, "billing", ids[^1]);
                    await transaction.CommitAsync();
                }
                else
                {
                    await Store.Apply(connection, null, "billing", ids);

                    if (crash)
                    {
                        continue;
                    }

                    await Store.Save(connection, null, "billing", ids[^1]);
                }
            }

            var total = await Store.Count(db, "SELECT count(*) FROM effects");
            var distinct = await Store.Count(db, "SELECT count(DISTINCT event_id) FROM effects");
            var label = sameTransaction ? "effect and checkpoint in one transaction" : "effect first, checkpoint after";
            Console.WriteLine($"  {label,-42} effects {total:N0}, handled twice {total - distinct:N0}, never handled {10000 - distinct:N0}");
        }
    }

    private static async Task Replay(NpgsqlDataSource db)
    {
        Console.WriteLine();
        Console.WriteLine("Test 3: a new subscriber replays 1,000,000 events from the start");
        await Database.Run(db, Schema.Reset);
        await Database.Run(db, "INSERT INTO events (type, payload) SELECT 'thing-happened', jsonb_build_object('n', g, 'note', 'order placed') FROM generate_series(1, 1000000) g");
        await Database.Run(db, "ANALYZE events");
        var size = await Store.Count(db, "SELECT pg_total_relation_size('events')");
        Console.WriteLine($"  table and index size: {size / 1024.0 / 1024.0:N0} MB, about {size / 1000000.0:N0} bytes per event");

        foreach (var batch in new[] { 100, 1000, 10000 })
        {
            await using var connection = await db.OpenConnectionAsync();
            var position = new Store.Position(0, 0);
            long read = 0;
            var watch = Stopwatch.StartNew();

            while (true)
            {
                var rows = await Store.ReadSafe(connection, position, batch);

                if (rows.Count == 0)
                {
                    break;
                }

                position = new Store.Position(rows[^1].Tx, rows[^1].Id);
                read += rows.Count;
            }

            Console.WriteLine($"  batches of {batch,6:N0}: {read / watch.Elapsed.TotalSeconds,10:N0} events per second");
        }
    }
}
