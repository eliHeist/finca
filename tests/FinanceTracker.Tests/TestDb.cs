using FinanceTracker.Data;
using FinanceTracker.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Tests;

/// <summary>
/// A fresh SQLite file set up the way the app does it on first run.
/// </summary>
public sealed class TestDb : IDbContextFactory<FinanceDbContext>, IAsyncDisposable
{
    public string Path { get; } = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(), $"ft-test-{Guid.NewGuid():N}.db");

    private DbContextOptions<FinanceDbContext> Options =>
        new DbContextOptionsBuilder<FinanceDbContext>()
            .UseSqlite($"Data Source={Path}")
            .Options;

    public FinanceDbContext CreateDbContext() => new(Options);

    public static async Task<TestDb> CreateAsync()
    {
        var db = new TestDb();
        await db.InitializeAsync();
        return db;
    }

    /// <summary>Runs the app's startup steps (schema, accounts, categories).</summary>
    public async Task InitializeAsync()
    {
        await new DatabaseInitializer(this).InitializeAsync();
        await new DefaultDataSeeder(this).SeedAsync();
    }

    public async Task<Guid> CategoryAsync(string name)
    {
        await using var db = CreateDbContext();
        return (await db.Categories.SingleAsync(c => c.Name == name)).Id;
    }

    public async Task<Guid> OrganizationAsync()
    {
        await using var db = CreateDbContext();
        return (await db.Organizations.FirstAsync()).Id;
    }

    public async Task<List<FinanceTransaction>> TransactionsAsync()
    {
        await using var db = CreateDbContext();
        return await db.Transactions.AsNoTracking().ToListAsync();
    }

    public async Task<long> ScalarAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={Path}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={Path}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        try { File.Delete(Path); } catch (IOException) { }
        return ValueTask.CompletedTask;
    }
}

public static class SchemaSnapshot
{
    /// <summary>
    /// Every table's columns (name, type, not-null) and every index name,
    /// as text, so two databases can be compared.
    /// </summary>
    public static async Task<string> TakeAsync(string path)
    {
        await using var connection = new SqliteConnection($"Data Source={path}");
        await connection.OpenAsync();

        var tables = new List<string>();
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = """
                SELECT name FROM sqlite_master
                WHERE type = 'table' AND name NOT LIKE 'sqlite_%'
                ORDER BY name
                """;
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                tables.Add(reader.GetString(0));
        }

        var lines = new List<string>();

        foreach (var table in tables)
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = $"PRAGMA table_info(\"{table}\")";
            await using var reader = await cmd.ExecuteReaderAsync();
            var columns = new List<string>();
            while (await reader.ReadAsync())
                columns.Add($"{reader.GetString(1)} {reader.GetString(2)} {(reader.GetInt64(3) == 1 ? "NOT NULL" : "NULL")}");
            columns.Sort(StringComparer.Ordinal);
            lines.Add($"{table}: {string.Join(", ", columns)}");
        }

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = """
                SELECT name FROM sqlite_master
                WHERE type = 'index' AND name NOT LIKE 'sqlite_%'
                ORDER BY name
                """;
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                lines.Add($"index {reader.GetString(0)}");
        }

        return string.Join("\n", lines);
    }
}
