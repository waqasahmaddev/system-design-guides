using Microsoft.AspNetCore.SignalR;
using Npgsql;

namespace Sample;

public sealed record ServerOptions(bool UseBackplane);

public sealed class ChatHub(NpgsqlDataSource db, ServerOptions options) : Hub
{
    public static string Room(int conversationId)
    {
        return $"conversation-{conversationId}";
    }

    public async Task Join(int conversationId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, Room(conversationId));
    }

    public async Task Send(int conversationId, int senderId, string body)
    {
        var message = await Messages.Insert(db, conversationId, senderId, body);

        if (options.UseBackplane)
        {
            await Messages.Notify(db, message);
            return;
        }

        await Clients.Group(Room(conversationId)).SendAsync("message", message);
    }
}

public sealed class Backplane(NpgsqlDataSource db, IHubContext<ChatHub> hub) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var connection = await db.OpenConnectionAsync(stoppingToken);

        connection.Notification += (_, notification) =>
        {
            var message = Messages.Read(notification.Payload);

            if (message is not null)
            {
                _ = hub.Clients.Group(ChatHub.Room(message.ConversationId)).SendAsync("message", message, CancellationToken.None);
            }
        };

        await using (var listen = new NpgsqlCommand("LISTEN chat", connection))
        {
            await listen.ExecuteNonQueryAsync(stoppingToken);
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await connection.WaitAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}

public static class ChatServer
{
    public static async Task<WebApplication> Start(int port, bool useBackplane, NpgsqlDataSource db)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://localhost:{port}");
        builder.Services.AddSignalR();
        builder.Services.AddSingleton(db);
        builder.Services.AddSingleton(new ServerOptions(useBackplane));

        if (useBackplane)
        {
            builder.Services.AddHostedService<Backplane>();
        }

        var app = builder.Build();
        app.MapHub<ChatHub>("/chat");
        await app.StartAsync();

        return app;
    }
}
