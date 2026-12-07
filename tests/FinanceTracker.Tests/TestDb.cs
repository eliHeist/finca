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
