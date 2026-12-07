using System.Globalization;
using FinanceTracker.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Services;

/// <summary>
/// Imports a .db backup: from this app's Settings > Backup, or from the old
/// com.dakdot.financetracker app (legacy-export build). The backup REPLACES
/// all data in this app.
///
/// Steps, so a bad file never touches the live database:
/// 1. Copy the picked file to a work file and check it is an Arupiya
///    database (integrity check, required tables, not from a newer app).
/// 2. Upgrade the work file with SchemaUpgrader (old backups are at
///    user_version 0 and lack later tables/columns).
/// 3. Save a safety copy of the current data, then copy the work file into
///    the live database with SQLite's online backup API.
/// 4. Re-run the startup initializer/seeder.
/// </summary>
public sealed class RestoreService(
    IDbContextFactory<FinanceDbContext> dbFactory,
    DatabaseInitializer databaseInitializer,
    DefaultDataSeeder defaultDataSeeder)
{
    private static readonly string[] RequiredTables =
    [
        "Accounts",
        "Categories",
        "Organizations",
        "Transactions"
    ];

    /// <summary>Validates a backup and summarises what it contains.</summary>
    public async Task<BackupPreview> PrepareAsync(Stream backup)
    {
        var workPath = Path.Combine(
            FileSystem.CacheDirectory, "restore-candidate.db");

        DeleteDatabaseFiles(workPath);

        await using (var file = File.Create(workPath))
        {
            await backup.CopyToAsync(file);
        }

        await using var connection = Open(workPath);

        string integrity;
        try
        {
            integrity = (string?)await Scalar(
                connection, "PRAGMA integrity_check;") ?? string.Empty;
        }
        catch (SqliteException)
        {
            throw new InvalidOperationException(
                "This file is not a database backup.");
        }

        if (!string.Equals(integrity, "ok", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "This backup is damaged and cannot be imported.");

        foreach (var table in RequiredTables)
        {
            var exists = Convert.ToInt64(await Scalar(
                connection,
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;",
                ("$name", table)));

            if (exists == 0)
                throw new InvalidOperationException(
                    "This file is not an Arupiya backup.");
        }

        var version = Convert.ToInt32(
            await Scalar(connection, "PRAGMA user_version;"));

        if (version > SchemaUpgrader.LatestVersion)
            throw new InvalidOperationException(
                "This backup was made by a newer version of Arupiya. " +
                "Update the app, then import it.");

        var transactions = Convert.ToInt64(await Scalar(
            connection,
            "SELECT COUNT(*) FROM Transactions WHERE IsExternalFundingOffset = 0;"));

        var lastDate = await Scalar(
            connection, "SELECT MAX(OccurredAt) FROM Transactions;") as string;

        return new BackupPreview(
            workPath,
            transactions,
            DateTime.TryParse(
                lastDate,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed)
                ? parsed
                : null,
            IsFromOldApp: version == 0);
    }

    /// <summary>
    /// Replaces this app's data with a prepared backup. Returns the path of
    /// the safety copy taken of the previous data.
    /// </summary>
    public async Task<string> ImportAsync(BackupPreview preview)
    {
        // Bring the backup up to the current schema first.
        var options = new DbContextOptionsBuilder<FinanceDbContext>()
            .UseSqlite($"Data Source={preview.WorkPath};Pooling=False")
            .Options;

        await using (var candidate = new FinanceDbContext(options))
        {
            await SchemaUpgrader.UpgradeAsync(candidate);
        }

        // Safety copy of the current data, kept in app storage.
        var safetyDirectory = Path.Combine(
            FileSystem.AppDataDirectory, "backups");
        Directory.CreateDirectory(safetyDirectory);

        var safetyPath = Path.Combine(
            safetyDirectory,
            $"before-import-{DateTime.Now:yyyy-MM-dd_HHmmss}.db");

        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            await db.Database.ExecuteSqlAsync($"VACUUM INTO {safetyPath}");

            var livePath = db.Database.GetDbConnection().DataSource;

            // Online backup API: safe while the app holds the database open,
            // and it replaces every page (tables, data, user_version).
            await using var source = Open(preview.WorkPath);
            await using var destination = Open(livePath);
            source.BackupDatabase(destination);
        }

        SqliteConnection.ClearAllPools();
        DeleteDatabaseFiles(preview.WorkPath);

        await databaseInitializer.InitializeAsync();
        await defaultDataSeeder.SeedAsync();

        return safetyPath;
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(
            $"Data Source={path};Pooling=False");
        connection.Open();
        return connection;
    }

    private static async Task<object?> Scalar(
        SqliteConnection connection,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);

        return await command.ExecuteScalarAsync();
    }

    private static void DeleteDatabaseFiles(string path)
    {
        foreach (var file in new[] { path, path + "-wal", path + "-shm" })
        {
            if (File.Exists(file))
                File.Delete(file);
        }
    }
}

public sealed record BackupPreview(
    string WorkPath,
    long TransactionCount,
    DateTime? LastTransaction,
    bool IsFromOldApp);
