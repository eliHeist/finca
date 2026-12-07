using System.Data.Common;
using System.Text.RegularExpressions;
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
/// - Make steps safe to repeat: CREATE ... IF NOT EXISTS, and write
///   ALTER TABLE "T" ADD COLUMN "C" exactly so (quoted names), which the
///   runner skips when the column already exists.
/// - Add the step's reverse to BackToVersion... in SchemaUpgradeTests so the
///   parity test proves an upgraded database matches a new one.
/// </summary>
public static class SchemaUpgrader
{
    private static readonly (int Version, string Sql)[] Steps =
    [
        // 1: Baseline. Marks databases from v1.12 and earlier as tracked
        //    without changing any data. Existing accounts, sources and
        //    transactions on users' phones are left exactly as they are.
        (1, string.Empty),

        // 2: Financial projects (projects > groups > items > charges).
        //    Mirrors the EF SQLite mapping of Models/Project.cs.
        (2, """
            CREATE TABLE IF NOT EXISTS "Projects" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_Projects" PRIMARY KEY,
                "Name" TEXT NOT NULL,
                "CreatedAtUtc" TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS "ProjectGroups" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_ProjectGroups" PRIMARY KEY,
                "ProjectId" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "CreatedAtUtc" TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS "ProjectItems" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_ProjectItems" PRIMARY KEY,
                "GroupId" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "EstimatedAmount" INTEGER NOT NULL,
                "ActualAmount" INTEGER NULL,
                "PurchasedAt" TEXT NULL,
                "ExpenseTransactionId" TEXT NULL,
                "CreatedAtUtc" TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS "ProjectItemCharges" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_ProjectItemCharges" PRIMARY KEY,
                "ItemId" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "Amount" INTEGER NOT NULL
            );

            CREATE INDEX IF NOT EXISTS "IX_ProjectGroups_ProjectId"
                ON "ProjectGroups" ("ProjectId");

            CREATE INDEX IF NOT EXISTS "IX_ProjectItems_GroupId"
                ON "ProjectItems" ("GroupId");

            CREATE INDEX IF NOT EXISTS "IX_ProjectItems_ExpenseTransactionId"
                ON "ProjectItems" ("ExpenseTransactionId");

            CREATE INDEX IF NOT EXISTS "IX_ProjectItemCharges_ItemId"
                ON "ProjectItemCharges" ("ItemId");
            """),

        // 3: Payment methods, monthly category budgets and recurring entries.
        //    Mirrors Models/PaymentMethod.cs, Models/RecurringEntry.cs and the
        //    new FinanceTransaction.PaymentMethodId / Category.MonthlyBudget.
        //    Existing rows get NULL (no method, no budget).
        (3, """
            CREATE TABLE IF NOT EXISTS "PaymentMethods" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_PaymentMethods" PRIMARY KEY,
                "Name" TEXT NOT NULL,
                "IsActive" INTEGER NOT NULL,
                "SortOrder" INTEGER NOT NULL,
                "CreatedAtUtc" TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS "RecurringEntries" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_RecurringEntries" PRIMARY KEY,
                "Kind" INTEGER NOT NULL,
                "Amount" INTEGER NOT NULL,
                "Description" TEXT NOT NULL,
                "CategoryId" TEXT NOT NULL,
                "PaymentMethodId" TEXT NULL,
                "OrganizationId" TEXT NULL,
                "Frequency" INTEGER NOT NULL,
                "StartDate" TEXT NOT NULL,
                "NextDueDate" TEXT NOT NULL,
                "IsActive" INTEGER NOT NULL,
                "CreatedAtUtc" TEXT NOT NULL
            );

            ALTER TABLE "Transactions" ADD COLUMN "PaymentMethodId" TEXT NULL;

            ALTER TABLE "Categories" ADD COLUMN "MonthlyBudget" INTEGER NULL;

            CREATE INDEX IF NOT EXISTS "IX_Transactions_PaymentMethodId"
                ON "Transactions" ("PaymentMethodId");

            CREATE INDEX IF NOT EXISTS "IX_RecurringEntries_NextDueDate"
                ON "RecurringEntries" ("NextDueDate");
            """),

        // 4: Project upgrades: target date and savings on projects, quantity
        //    and must-have on items. EstimatedAmount stays the total, so
        //    existing items (quantity 1) and all sums are unchanged.
        (4, """
            ALTER TABLE "Projects" ADD COLUMN "TargetDate" TEXT NULL;

            ALTER TABLE "Projects" ADD COLUMN "SavedAmount" INTEGER NOT NULL DEFAULT 0;

            ALTER TABLE "ProjectItems" ADD COLUMN "Quantity" INTEGER NOT NULL DEFAULT 1;

            ALTER TABLE "ProjectItems" ADD COLUMN "IsMustHave" INTEGER NOT NULL DEFAULT 0;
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

            var pending = await DropExistingColumnsAsync(db, sql);

            if (!string.IsNullOrWhiteSpace(pending))
                await db.Database.ExecuteSqlRawAsync(pending);

            await SetVersionAsync(db, version);

            await transaction.CommitAsync();
        }
    }

    private static readonly Regex AddColumn = new(
        """ALTER TABLE "(\w+)" ADD COLUMN "(\w+)"[^;]*;""",
        RegexOptions.IgnoreCase);

    /// <summary>
    /// SQLite has no ADD COLUMN IF NOT EXISTS, so a step re-run on a database
    /// that already has the column (e.g. created by a newer model but never
    /// stamped) would fail every start. Such statements are left out; the
    /// CREATE ... IF NOT EXISTS statements are already safe to repeat.
    /// </summary>
    private static async Task<string> DropExistingColumnsAsync(
        FinanceDbContext db, string sql)
    {
        foreach (Match match in AddColumn.Matches(sql))
        {
            var table = match.Groups[1].Value;
            var column = match.Groups[2].Value;

            var exists = await db.Database
                .SqlQuery<int>($"SELECT COUNT(*) AS \"Value\" FROM pragma_table_info({table}) WHERE name = {column}")
                .SingleAsync() > 0;

            if (exists)
                sql = sql.Replace(match.Value, string.Empty);
        }

        return sql;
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

#pragma warning disable EF1002
    private static Task SetVersionAsync(FinanceDbContext db, int version) =>
        // PRAGMA does not accept parameters; version is a trusted int.
        db.Database.ExecuteSqlRawAsync($"PRAGMA user_version = {version};");
#pragma warning restore EF1002
}
