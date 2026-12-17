using Npgsql;

namespace Sample;

public static class Database
{
    public static NpgsqlDataSource Open()
    {
        var connectionString = Environment.GetEnvironmentVariable("SAMPLE_DB")
            ?? "Host=localhost;Port=5544;Database=sample;Username=postgres;Password=sample;Maximum Pool Size=64";

        return NpgsqlDataSource.Create(connectionString);
    }

    public static async Task Run(NpgsqlDataSource db, string sql)
    {
        await using var command = db.CreateCommand(sql);
        command.CommandTimeout = 600;
        await command.ExecuteNonQueryAsync();
    }
}
