using System.Diagnostics;
using Npgsql;

namespace Sample;

public static class Bench
{
    private const int Workers = 4;

    public static async Task Run(NpgsqlDataSource db)
    {
        await Database.Run(db, Schema.Create);

        Console.WriteLine("Test 1: four workers, 5,000 notifications, batches of 10");
        await Queue.Seed(db, 5000);
        await RunWorkers(db, Naive);
        Console.WriteLine($"  read pending, send, then mark sent:  {await Duplicates(db):N0} notifications sent more than once");

        await Queue.Seed(db, 5000);
        await RunWorkers(db, (source, worker) => Claiming(source, worker, 10));
        Console.WriteLine($"  claim with FOR UPDATE SKIP LOCKED:   {await Duplicates(db):N0} notifications sent more than once");

        Console.WriteLine();
        Console.WriteLine("Test 2: speed of four workers, 20,000 notifications, batches of 10");
        await Queue.Seed(db, 20000);
        var watch = Stopwatch.StartNew();
        await RunWorkers(db, (source, worker) => Claiming(source, worker, 10));
        Console.WriteLine($"  {20000 / watch.Elapsed.TotalSeconds:N0} notifications per second");

        Console.WriteLine();
        Console.WriteLine("Test 3: the producer retries the same event three times");
        await Queue.Seed(db, 0);
        var added = 0;

        for (var attempt = 0; attempt < 3; attempt++)
        {
            added += await Queue.Insert(db, 7, "order-1001-shipped") ? 1 : 0;
        }

        Console.WriteLine($"  3 inserts, {added} row stored (unique user_id and event_key)");

        Console.WriteLine();
        Console.WriteLine("Test 4: a worker sends 100 notifications and crashes before marking them");
        await Queue.Seed(db, 100);
        var claimed = await Queue.Claim(db, 100, leaseSeconds: 1);

        foreach (var id in claimed)
        {
            await Queue.Send(db, id, worker: 0);
        }

        await Task.Delay(1200);
        await RunWorkers(db, (source, worker) => Claiming(source, worker + 1, 10), workers: 1);
        Console.WriteLine($"  all sent after the lease ran out: {await Queue.Count(db, "SELECT count(*) FROM notifications WHERE status = 'sent'")} of 100");
        Console.WriteLine($"  sent twice (crash after send):    {await Duplicates(db)}");

        Console.WriteLine();
        Console.WriteLine("Test 5: 30% of sends fail, up to five attempts, short back-off");
        await Queue.Seed(db, 2000);
        await RunWorkers(db, (source, worker) => Claiming(source, worker, 20, failureRate: 0.3), untilIdle: true);
        Console.WriteLine($"  sent:   {await Queue.Count(db, "SELECT count(*) FROM notifications WHERE status = 'sent'"):N0}");
        Console.WriteLine($"  failed: {await Queue.Count(db, "SELECT count(*) FROM notifications WHERE status = 'failed'"):N0}");
        Console.WriteLine($"  average attempts: {await Queue.Count(db, "SELECT round(avg(attempts) * 100) FROM notifications") / 100.0:F2}");

        Console.WriteLine();
        Console.WriteLine("Test 6: time from insert to pickup, 30 notifications each");
        Console.WriteLine($"  polling every 500 ms:  {await PollingLatency(db):F0} ms on average");
        Console.WriteLine($"  LISTEN and NOTIFY:     {await ListenLatency(db):F1} ms on average");
    }

    private static async Task Naive(NpgsqlDataSource db, int worker)
    {
        while (true)
        {
            var ids = await Queue.PendingIds(db, 10);

            if (ids.Count == 0)
            {
                return;
            }

            foreach (var id in ids)
            {
                await Queue.Send(db, id, worker);
                await Queue.MarkSent(db, id);
            }
        }
    }

    private static async Task Claiming(NpgsqlDataSource db, int worker, int batch, double failureRate = 0)
    {
        while (true)
        {
            var ids = await Queue.Claim(db, batch, leaseSeconds: 30);

            if (ids.Count == 0)
            {
                if (failureRate > 0 && await Queue.Count(db, "SELECT count(*) FROM notifications WHERE status IN ('pending', 'processing')") > 0)
                {
                    await Task.Delay(50);
                    continue;
                }

                return;
            }

            foreach (var id in ids)
            {
                if (Random.Shared.NextDouble() < failureRate)
                {
                    await Queue.MarkFailed(db, id);
                    continue;
                }

                await Queue.Send(db, id, worker);
                await Queue.MarkSent(db, id);
            }
        }
    }

    private static async Task RunWorkers(NpgsqlDataSource db, Func<NpgsqlDataSource, int, Task> work, int workers = Workers, bool untilIdle = false)
    {
        await Task.WhenAll(Enumerable.Range(1, workers).Select(worker => work(db, worker)));
    }

    private static async Task<long> Duplicates(NpgsqlDataSource db)
    {
        return await Queue.Count(db, "SELECT count(*) FROM (SELECT notification_id FROM sends GROUP BY notification_id HAVING count(*) > 1) d");
    }

    private static async Task<double> PollingLatency(NpgsqlDataSource db)
    {
        await Queue.Seed(db, 0);
        var latencies = new List<double>();
        long insertedAt = 0;
        var stop = new CancellationTokenSource();

        var worker = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                var ids = await Queue.Claim(db, 10, 30);

                if (ids.Count > 0)
                {
                    lock (latencies)
                    {
                        latencies.Add(Stopwatch.GetElapsedTime(Interlocked.Read(ref insertedAt)).TotalMilliseconds);
                    }

                    foreach (var id in ids)
                    {
                        await Queue.MarkSent(db, id);
                    }
                }
                else
                {
                    await Task.Delay(500);
                }
            }
        });

        for (var i = 0; i < 30; i++)
        {
            await Task.Delay(Random.Shared.Next(100, 700));
            Interlocked.Exchange(ref insertedAt, Stopwatch.GetTimestamp());
            await Queue.Insert(db, i + 1, $"poll-{i}");
            await Task.Delay(600);
        }

        stop.Cancel();
        await worker;

        return latencies.Average();
    }

    private static async Task<double> ListenLatency(NpgsqlDataSource db)
    {
        await Queue.Seed(db, 0);
        var latencies = new List<double>();
        long insertedAt = 0;
        var stop = new CancellationTokenSource();
        await using var connection = await db.OpenConnectionAsync();
        await using (var listen = new NpgsqlCommand("LISTEN new_notification", connection))
        {
            await listen.ExecuteNonQueryAsync();
        }

        var worker = Task.Run(async () =>
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    await connection.WaitAsync(stop.Token);
                    var ids = await Queue.Claim(db, 10, 30);

                    if (ids.Count > 0)
                    {
                        lock (latencies)
                        {
                            latencies.Add(Stopwatch.GetElapsedTime(Interlocked.Read(ref insertedAt)).TotalMilliseconds);
                        }

                        foreach (var id in ids)
                        {
                            await Queue.MarkSent(db, id);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        });

        for (var i = 0; i < 30; i++)
        {
            await Task.Delay(Random.Shared.Next(100, 700));
            Interlocked.Exchange(ref insertedAt, Stopwatch.GetTimestamp());
            await Queue.InsertAndNotify(db, i + 1, $"listen-{i}");
            await Task.Delay(600);
        }

        stop.Cancel();
        await worker;

        return latencies.Average();
    }
}
