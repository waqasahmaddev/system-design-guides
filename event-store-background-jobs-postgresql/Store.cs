using Npgsql;

namespace Sample;

public static class Store
{
    public sealed record Position(long Tx, long Id);

    public sealed record Row(long Id, long Tx);

    public static async Task Append(NpgsqlDataSource db, int number, double sleepSeconds)
    {
        await using var connection = await db.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await using (var insert = new NpgsqlCommand("INSERT INTO events (type, payload) VALUES ('thing-happened', jsonb_build_object('n', $1::int))", connection, transaction))
        {
            insert.Parameters.AddWithValue(number);
            await insert.ExecuteNonQueryAsync();
        }

        if (sleepSeconds > 0)
        {
            await using var sleep = new NpgsqlCommand("SELECT pg_sleep($1)", connection, transaction);
            sleep.Parameters.AddWithValue(sleepSeconds);
            await sleep.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
    }

    public static async Task<List<Row>> ReadNaive(NpgsqlConnection connection, long afterId, int limit)
    {
        await using var command = new NpgsqlCommand(Schema.NaiveRead, connection);
        command.Parameters.AddWithValue(afterId);
        command.Parameters.AddWithValue(limit);

        return await Rows(command);
    }

    public static async Task<List<Row>> ReadSafe(NpgsqlConnection connection, Position after, int limit)
    {
        await using var command = new NpgsqlCommand(Schema.SafeRead, connection);
        command.Parameters.AddWithValue(after.Tx);
        command.Parameters.AddWithValue(after.Id);
        command.Parameters.AddWithValue(limit);

        return await Rows(command);
    }

    public static async Task<Position> Load(NpgsqlConnection connection, string name)
    {
        await using var command = new NpgsqlCommand("SELECT position_tx, position_id FROM subscriptions WHERE name = $1", connection);
        command.Parameters.AddWithValue(name);
        await using var reader = await command.ExecuteReaderAsync();

        return await reader.ReadAsync() ? new Position(reader.GetInt64(0), reader.GetInt64(1)) : new Position(0, 0);
    }

    public static async Task Save(NpgsqlConnection connection, NpgsqlTransaction? transaction, string name, Row last)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO subscriptions (name, position_tx, position_id) VALUES ($1, $2, $3)
            ON CONFLICT (name) DO UPDATE SET position_tx = EXCLUDED.position_tx, position_id = EXCLUDED.position_id
            """, connection, transaction);
        command.Parameters.AddWithValue(name);
        command.Parameters.AddWithValue(last.Tx);
        command.Parameters.AddWithValue(last.Id);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task Apply(NpgsqlConnection connection, NpgsqlTransaction? transaction, string name, List<Row> rows)
    {
        await using var command = new NpgsqlCommand("INSERT INTO effects (subscriber, event_id) SELECT $1, unnest($2::bigint[])", connection, transaction);
        command.Parameters.AddWithValue(name);
        command.Parameters.AddWithValue(rows.Select(row => row.Id).ToArray());
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<long> Count(NpgsqlDataSource db, string sql)
    {
        await using var command = db.CreateCommand(sql);

        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static async Task<List<Row>> Rows(NpgsqlCommand command)
    {
        var rows = new List<Row>();
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            rows.Add(new Row(reader.GetInt64(0), reader.GetInt64(1)));
        }

        return rows;
    }
}
