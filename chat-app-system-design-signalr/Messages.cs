using System.Text.Json;
using Npgsql;

namespace Sample;

public sealed record ChatMessage(long Id, int ConversationId, int SenderId, string Body, DateTimeOffset CreatedAt);

public static class Messages
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<ChatMessage> Insert(NpgsqlDataSource db, int conversationId, int senderId, string body)
    {
        await using var command = db.CreateCommand("""
            INSERT INTO messages (conversation_id, sender_id, body) VALUES ($1, $2, $3)
            RETURNING id, created_at
            """);
        command.Parameters.AddWithValue(conversationId);
        command.Parameters.AddWithValue(senderId);
        command.Parameters.AddWithValue(body);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();

        return new ChatMessage(reader.GetInt64(0), conversationId, senderId, body, reader.GetFieldValue<DateTimeOffset>(1));
    }

    public static async Task Notify(NpgsqlDataSource db, ChatMessage message)
    {
        await using var command = db.CreateCommand("SELECT pg_notify('chat', $1)");
        command.Parameters.AddWithValue(JsonSerializer.Serialize(message, Json));
        await command.ExecuteNonQueryAsync();
    }

    public static ChatMessage? Read(string payload)
    {
        return JsonSerializer.Deserialize<ChatMessage>(payload, Json);
    }

    public static async Task<int> CatchUp(NpgsqlDataSource db, int conversationId, long lastSeenId, int pageSize)
    {
        var total = 0;

        while (true)
        {
            await using var command = db.CreateCommand("""
                SELECT id, body FROM messages
                WHERE conversation_id = $1 AND id > $2
                ORDER BY id
                LIMIT $3
                """);
            command.Parameters.AddWithValue(conversationId);
            command.Parameters.AddWithValue(lastSeenId);
            command.Parameters.AddWithValue(pageSize);
            await using var reader = await command.ExecuteReaderAsync();
            var rows = 0;

            while (await reader.ReadAsync())
            {
                lastSeenId = reader.GetInt64(0);
                rows++;
            }

            total += rows;

            if (rows < pageSize)
            {
                return total;
            }
        }
    }

    public static async Task<int> PageByOffset(NpgsqlDataSource db, int conversationId, int offset)
    {
        await using var command = db.CreateCommand("""
            SELECT id, body FROM messages WHERE conversation_id = $1
            ORDER BY id DESC LIMIT 50 OFFSET $2
            """);
        command.Parameters.AddWithValue(conversationId);
        command.Parameters.AddWithValue(offset);

        return await Drain(command);
    }

    public static async Task<int> PageByCursor(NpgsqlDataSource db, int conversationId, long beforeId)
    {
        await using var command = db.CreateCommand("""
            SELECT id, body FROM messages WHERE conversation_id = $1 AND id < $2
            ORDER BY id DESC LIMIT 50
            """);
        command.Parameters.AddWithValue(conversationId);
        command.Parameters.AddWithValue(beforeId);

        return await Drain(command);
    }

    private static async Task<int> Drain(NpgsqlCommand command)
    {
        await using var reader = await command.ExecuteReaderAsync();
        var rows = 0;

        while (await reader.ReadAsync())
        {
            rows++;
        }

        return rows;
    }
}
