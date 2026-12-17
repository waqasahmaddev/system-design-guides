using Npgsql;

namespace Sample;

public static class Public
{
    public const string ListFromContent = """
        SELECT slug, title, excerpt, published_at FROM content
        WHERE status = 'published' ORDER BY published_at DESC LIMIT 20
        """;

    public const string ListFromReadModel = """
        SELECT slug, title, excerpt, published_at FROM content_list_items
        ORDER BY published_at DESC LIMIT 20
        """;

    public const string PageFromContent = "SELECT body FROM content WHERE slug = $1 AND status = 'published'";

    public const string PageFromReadModel = """
        SELECT v.body FROM content_list_items l JOIN published_versions v ON v.content_id = l.id
        WHERE l.slug = $1
        """;

    public static async Task<int> Rows(NpgsqlDataSource db, string sql, params object[] values)
    {
        await using var command = db.CreateCommand(sql);

        foreach (var value in values)
        {
            command.Parameters.AddWithValue(value);
        }

        await using var reader = await command.ExecuteReaderAsync();
        var rows = 0;

        while (await reader.ReadAsync())
        {
            rows++;
        }

        return rows;
    }

    public static async Task<string?> Body(NpgsqlDataSource db, string sql, string slug)
    {
        await using var command = db.CreateCommand(sql);
        command.Parameters.AddWithValue(slug);

        return (string?)await command.ExecuteScalarAsync();
    }
}
