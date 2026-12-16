using Npgsql;

namespace Sample;

public static class Feeds
{
    public const string ReadOnRead = """
        SELECT p.id
        FROM posts p
        WHERE p.author_id IN (SELECT followee_id FROM follows WHERE follower_id = $1)
        ORDER BY p.created_at DESC
        LIMIT 20
        """;

    public const string ReadMaterialized = """
        SELECT post_id
        FROM feed_items
        WHERE user_id = $1
        ORDER BY created_at DESC
        LIMIT 20
        """;

    public const string ReadHybrid = """
        SELECT post_id, created_at FROM (
            (SELECT post_id, created_at FROM feed_items WHERE user_id = $1 ORDER BY created_at DESC LIMIT 20)
            UNION ALL
            (SELECT p.id, p.created_at
             FROM posts p
             WHERE p.author_id IN (
                 SELECT f.followee_id FROM follows f JOIN users u ON u.id = f.followee_id
                 WHERE f.follower_id = $1 AND u.is_celebrity)
             ORDER BY p.created_at DESC LIMIT 20)
        ) merged
        ORDER BY created_at DESC
        LIMIT 20
        """;

    public const string PublishWithFanOut = """
        WITH new_post AS (
            INSERT INTO posts (author_id, body) VALUES ($1, 'new post') RETURNING id, created_at
        )
        INSERT INTO feed_items (user_id, created_at, post_id)
        SELECT f.follower_id, new_post.created_at, new_post.id
        FROM follows f, new_post
        WHERE f.followee_id = $1
        """;

    public const string PublishOnly = "INSERT INTO posts (author_id, body) VALUES ($1, 'new post')";

    public static async Task<int> Read(NpgsqlDataSource db, string sql, int userId)
    {
        await using var command = db.CreateCommand(sql);
        command.Parameters.AddWithValue(userId);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = 0;

        while (await reader.ReadAsync())
        {
            rows++;
        }

        return rows;
    }

    public static async Task<string> Explain(NpgsqlDataSource db, string sql, int userId)
    {
        await using var command = db.CreateCommand("EXPLAIN " + sql);
        command.Parameters.AddWithValue(userId);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();

        return reader.GetString(0).Trim();
    }

    public static async Task<int> Publish(NpgsqlDataSource db, string sql, int authorId)
    {
        await using var command = db.CreateCommand(sql);
        command.Parameters.AddWithValue(authorId);

        return await command.ExecuteNonQueryAsync();
    }
}
