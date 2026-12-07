using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Data;

/// <summary>
/// Brings an existing on-device database up to the current schema.
///
/// The schema is created with EnsureCreated, which does nothing once the
/// database file exists. Every schema or data change after the first
/// release must therefore be added here as a new step with the next
/// version number. The applied version is stored in SQLite's
/// PRAGMA user_version, so each step runs exactly once per device.
///
/// Rules for steps:
/// - Never edit or reorder a step that has shipped; add a new one.
/// - A brand-new database is created from the current model and stamped
///   with <see cref="LatestVersion"/>, so steps only run on older databases.
/// - Use plain SQLite SQL (e.g. ALTER TABLE ... ADD COLUMN ... NOT NULL DEFAULT ...).
/// </summary>
public static class SchemaUpgrader
{
    private static readonly (int Version, string Sql)[] Steps =
    [
        // 1: Normalize accounts from the pre-1.0 data model into the
        //    single Personal + single External account model.
        (1, """
            UPDATE Accounts
            SET Type = 0, IsActive = 1
            WHERE Name = 'Personal Funds';

            UPDATE Accounts
            SET Type = 1, IsActive = 1
            WHERE Name = 'Company Funds';

            UPDATE Accounts
            SET Type = 1, IsActive = 0
            WHERE Name IN (
                'Company Owes Me',
                'I Owe Company',
                'Expenses',
                'Income'
            );

            UPDATE Accounts
            SET Type = 1, IsActive = 0
            WHERE Type NOT IN (0, 1);
            """),
    ];

    public static int LatestVersion => Steps[^1].Version;

    /// <summary>Marks a freshly created database as fully up to date.</summary>
    public static Task StampLatestAsync(FinanceDbContext db) =>
        SetVersionAsync(db, LatestVersion);

    /// <summary>Applies every step newer than the database's version.</summary>
    public static async Task UpgradeAsync(FinanceDbContext db)
    {
        var current = await GetVersionAsync(db);

        foreach (var (version, sql) in Steps)
        {
            if (version <= current)
                continue;

            // Each step and its version stamp commit together, so a
            // failure leaves the database at the last good version.
            await using var transaction =
                await db.Database.BeginTransactionAsync();

            await db.Database.ExecuteSqlRawAsync(sql);
            await SetVersionAsync(db, version);

            await transaction.CommitAsync();
        }
    }

    private static async Task<int> GetVersionAsync(FinanceDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;

        if (openedHere)
            await connection.OpenAsync();

        try
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version;";

            var result = await command.ExecuteScalarAsync();
            return Convert.ToInt32(result);
        }
        finally
        {
            if (openedHere)
                await connection.CloseAsync();
        }
    }

    private static Task SetVersionAsync(FinanceDbContext db, int version) =>
        // PRAGMA does not accept parameters; version is a trusted int.
        db.Database.ExecuteSqlRawAsync($"PRAGMA user_version = {version};");
}
