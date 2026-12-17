using System.Diagnostics;
using Microsoft.AspNetCore.SignalR.Client;
using Npgsql;

namespace Sample;

public static class Bench
{
    public static async Task Run(NpgsqlDataSource db)
    {
        await Database.Run(db, Schema.Create);

        await OneServer(db);
        await Ordering(db);
        await CatchUp(db);
        await TwoServers(db);
        await Paging(db);
    }

    private static async Task OneServer(NpgsqlDataSource db)
    {
        Console.WriteLine("Test 1: one server, 200 clients in 20 chats of 10, each client sends 10 messages");
        var server = await ChatServer.Start(5101, useBackplane: false, db);
        var latencies = new List<double>();
        var clients = new List<HubConnection>();

        for (var chat = 1; chat <= 20; chat++)
        {
            for (var member = 0; member < 10; member++)
            {
                clients.Add(await Connect(5101, chat, message =>
                {
                    var elapsed = Stopwatch.GetElapsedTime(long.Parse(message.Body)).TotalMilliseconds;

                    lock (latencies)
                    {
                        latencies.Add(elapsed);
                    }
                }));
            }
        }

        var watch = Stopwatch.StartNew();

        await Task.WhenAll(clients.Select(async (client, index) =>
        {
            var chat = index / 10 + 1;

            for (var i = 0; i < 10; i++)
            {
                await client.InvokeAsync("Send", chat, index, Stopwatch.GetTimestamp().ToString());
                await Task.Delay(100);
            }
        }));

        await Task.Delay(500);
        latencies.Sort();
        Console.WriteLine($"  deliveries: {latencies.Count:N0} of 20,000, over {watch.Elapsed.TotalSeconds:F1} s");
        Console.WriteLine($"  send to receive: median {latencies[latencies.Count / 2]:F1} ms, 95th percentile {latencies[(int)(latencies.Count * 0.95)]:F1} ms");

        await Stop(clients, server);
    }

    private static async Task Ordering(NpgsqlDataSource db)
    {
        Console.WriteLine();
        Console.WriteLine("Test 2: one chat, 20 senders each sending 100 messages as fast as they can");
        var server = await ChatServer.Start(5102, useBackplane: false, db);
        var arrivals = new List<long>();
        var receiver = await Connect(5102, 50, message =>
        {
            lock (arrivals)
            {
                arrivals.Add(message.Id);
            }
        });
        var senders = new List<HubConnection>();

        for (var i = 0; i < 20; i++)
        {
            senders.Add(await Connect(5102, 50, _ => { }));
        }

        await Task.WhenAll(senders.Select(async (sender, index) =>
        {
            for (var i = 0; i < 100; i++)
            {
                await sender.InvokeAsync("Send", 50, index, "x");
            }
        }));

        await Task.Delay(1000);
        long highest = 0;
        var outOfOrder = 0;

        foreach (var id in arrivals)
        {
            if (id < highest)
            {
                outOfOrder++;
            }

            highest = Math.Max(highest, id);
        }

        Console.WriteLine($"  messages received: {arrivals.Count:N0} of 2,000");
        Console.WriteLine($"  arrived after a newer message: {outOfOrder:N0}");

        await Stop(senders.Append(receiver).ToList(), server);
    }

    private static async Task CatchUp(NpgsqlDataSource db)
    {
        Console.WriteLine();
        Console.WriteLine("Test 3: a user comes back online after 10,000 missed messages");
        await using (var seed = db.CreateCommand(Schema.SeedConversation))
        {
            seed.Parameters.AddWithValue(60);
            seed.Parameters.AddWithValue(10000);
            await seed.ExecuteNonQueryAsync();
        }

        var watch = Stopwatch.StartNew();
        var loaded = await Messages.CatchUp(db, 60, 0, 500);
        Console.WriteLine($"  loaded {loaded:N0} messages in pages of 500 in {watch.Elapsed.TotalMilliseconds:F0} ms");
    }

    private static async Task TwoServers(NpgsqlDataSource db)
    {
        Console.WriteLine();
        Console.WriteLine("Test 4: two servers, 50 clients on each, one chat, 20 messages sent from server A");

        foreach (var useBackplane in new[] { false, true })
        {
            var portA = useBackplane ? 5105 : 5103;
            var portB = portA + 1;
            var serverA = await ChatServer.Start(portA, useBackplane, db);
            var serverB = await ChatServer.Start(portB, useBackplane, db);
            var received = 0;
            var latencies = new List<double>();
            var clients = new List<HubConnection>();

            foreach (var port in new[] { portA, portB })
            {
                for (var i = 0; i < 50; i++)
                {
                    clients.Add(await Connect(port, 70, message =>
                    {
                        Interlocked.Increment(ref received);

                        lock (latencies)
                        {
                            latencies.Add(Stopwatch.GetElapsedTime(long.Parse(message.Body)).TotalMilliseconds);
                        }
                    }));
                }
            }

            await Task.Delay(500);

            for (var i = 0; i < 20; i++)
            {
                await clients[0].InvokeAsync("Send", 70, 1, Stopwatch.GetTimestamp().ToString());
                await Task.Delay(50);
            }

            await Task.Delay(1000);
            latencies.Sort();
            var label = useBackplane ? "with a PostgreSQL backplane" : "no backplane";
            var median = latencies.Count > 0 ? latencies[latencies.Count / 2] : 0;
            Console.WriteLine($"  {label,-30} {received:N0} of 2,000 deliveries, median {median:F1} ms");

            await Stop(clients, serverA);
            await serverB.StopAsync();
            await serverB.DisposeAsync();
        }
    }

    private static async Task Paging(NpgsqlDataSource db)
    {
        Console.WriteLine();
        Console.WriteLine("Test 5: history of one chat with 2,000,000 messages");
        await using (var seed = db.CreateCommand(Schema.SeedConversation))
        {
            seed.Parameters.AddWithValue(90);
            seed.Parameters.AddWithValue(2000000);
            seed.CommandTimeout = 600;
            await seed.ExecuteNonQueryAsync();
        }

        await Database.Run(db, "ANALYZE messages");
        await using var top = db.CreateCommand("SELECT max(id) FROM messages WHERE conversation_id = 90");
        var newest = (long)(await top.ExecuteScalarAsync())!;

        Console.WriteLine($"  newest page, OFFSET 0:                 {await AverageMs(() => Messages.PageByOffset(db, 90, 0)):F2} ms");
        Console.WriteLine($"  page 20,000 (OFFSET 1,000,000):        {await AverageMs(() => Messages.PageByOffset(db, 90, 1000000)):F1} ms");
        Console.WriteLine($"  same page by id (keyset, before id):   {await AverageMs(() => Messages.PageByCursor(db, 90, newest - 1000000)):F2} ms");
    }

    private static async Task<double> AverageMs(Func<Task<int>> action)
    {
        await action();
        var watch = Stopwatch.StartNew();

        for (var i = 0; i < 10; i++)
        {
            await action();
        }

        return watch.Elapsed.TotalMilliseconds / 10;
    }

    private static async Task<HubConnection> Connect(int port, int conversationId, Action<ChatMessage> onMessage)
    {
        var connection = new HubConnectionBuilder().WithUrl($"http://localhost:{port}/chat").Build();
        connection.On("message", onMessage);
        await connection.StartAsync();
        await connection.InvokeAsync("Join", conversationId);

        return connection;
    }

    private static async Task Stop(List<HubConnection> clients, WebApplication server)
    {
        foreach (var client in clients)
        {
            await client.DisposeAsync();
        }

        await server.StopAsync();
        await server.DisposeAsync();
    }
}
