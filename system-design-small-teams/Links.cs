using Npgsql;

namespace Sample;

public static class Links
{
    public static async Task<string?> FindUrl(NpgsqlDataSource db, string code)
    {
        await using var command = db.CreateCommand("SELECT url FROM links WHERE code = $1");
        command.Parameters.AddWithValue(code);

        return (string?)await command.ExecuteScalarAsync();
    }

    public static async Task<string> Explain(NpgsqlDataSource db, string code)
    {
        await using var command = db.CreateCommand("EXPLAIN SELECT url FROM links WHERE code = $1");
        command.Parameters.AddWithValue(code);

        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();

        return reader.GetString(0).Trim();
    }

    public static async Task CountClickInPlace(NpgsqlDataSource db, long linkId)
    {
        await using var command = db.CreateCommand("UPDATE links SET clicks = clicks + 1 WHERE id = $1");
        command.Parameters.AddWithValue(linkId);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task AppendClickEvent(NpgsqlDataSource db, long linkId)
    {
        await using var command = db.CreateCommand("INSERT INTO click_events (link_id) VALUES ($1)");
        command.Parameters.AddWithValue(linkId);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<int> RollUpClicks(NpgsqlDataSource db)
    {
        await using var command = db.CreateCommand("""
            WITH moved AS (
                DELETE FROM click_events
                WHERE id IN (SELECT id FROM click_events ORDER BY id LIMIT 10000 FOR UPDATE SKIP LOCKED)
                RETURNING link_id
            ),
            totals AS (
                SELECT link_id, count(*) AS clicks FROM moved GROUP BY link_id
            )
            UPDATE links SET clicks = links.clicks + totals.clicks
            FROM totals WHERE links.id = totals.link_id
            """);

        return await command.ExecuteNonQueryAsync();
    }
}
