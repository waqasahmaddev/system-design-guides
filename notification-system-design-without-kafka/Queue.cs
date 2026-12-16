using Npgsql;

namespace Sample;

public static class Queue
{
    public const int MaxAttempts = 5;

    public static async Task Seed(NpgsqlDataSource db, int count)
    {
        await Database.Run(db, Schema.Reset);
        await using var command = db.CreateCommand(Schema.Seed);
        command.Parameters.AddWithValue(count);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<List<long>> PendingIds(NpgsqlDataSource db, int batch)
    {
        await using var command = db.CreateCommand("SELECT id FROM notifications WHERE status = 'pending' ORDER BY id LIMIT $1");
        command.Parameters.AddWithValue(batch);

        return await ReadIds(command);
    }

    public static async Task<List<long>> Claim(NpgsqlDataSource db, int batch, int leaseSeconds)
    {
        await using var command = db.CreateCommand("""
            UPDATE notifications
            SET status = 'processing', attempts = attempts + 1, locked_until = now() + make_interval(secs => $2)
            WHERE id IN (
                SELECT id FROM notifications
                WHERE (status = 'pending' AND next_attempt_at <= now())
                   OR (status = 'processing' AND locked_until < now())
                ORDER BY id
                LIMIT $1
                FOR UPDATE SKIP LOCKED)
            RETURNING id
            """);
        command.Parameters.AddWithValue(batch);
        command.Parameters.AddWithValue((double)leaseSeconds);

        return await ReadIds(command);
    }

    public static async Task Send(NpgsqlDataSource db, long id, int worker)
    {
        await using var command = db.CreateCommand("INSERT INTO sends (notification_id, worker) VALUES ($1, $2)");
        command.Parameters.AddWithValue(id);
        command.Parameters.AddWithValue(worker);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task MarkSent(NpgsqlDataSource db, long id)
    {
        await using var command = db.CreateCommand("UPDATE notifications SET status = 'sent', sent_at = now() WHERE id = $1");
        command.Parameters.AddWithValue(id);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task MarkFailed(NpgsqlDataSource db, long id)
    {
        await using var command = db.CreateCommand("""
            UPDATE notifications
            SET status = CASE WHEN attempts >= $2 THEN 'failed' ELSE 'pending' END,
                next_attempt_at = now() + make_interval(secs => 0.1 * attempts)
            WHERE id = $1
            """);
        command.Parameters.AddWithValue(id);
        command.Parameters.AddWithValue(MaxAttempts);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<bool> Insert(NpgsqlDataSource db, int userId, string eventKey)
    {
        await using var command = db.CreateCommand("""
            INSERT INTO notifications (user_id, kind, event_key) VALUES ($1, 'welcome', $2)
            ON CONFLICT (user_id, event_key) DO NOTHING
            """);
        command.Parameters.AddWithValue(userId);
        command.Parameters.AddWithValue(eventKey);

        return await command.ExecuteNonQueryAsync() == 1;
    }

    public static async Task InsertAndNotify(NpgsqlDataSource db, int userId, string eventKey)
    {
        await using var command = db.CreateCommand("""
            WITH added AS (
                INSERT INTO notifications (user_id, kind, event_key) VALUES ($1, 'welcome', $2) RETURNING id)
            SELECT pg_notify('new_notification', id::text) FROM added
            """);
        command.Parameters.AddWithValue(userId);
        command.Parameters.AddWithValue(eventKey);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<long> Count(NpgsqlDataSource db, string sql)
    {
        await using var command = db.CreateCommand(sql);

        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static async Task<List<long>> ReadIds(NpgsqlCommand command)
    {
        var ids = new List<long>();
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetInt64(0));
        }

        return ids;
    }
}
