using FinanceTracker.Data;
using FinanceTracker.Services;

namespace FinanceTracker.Tests;

public class SchemaUpgradeTests
{
    [Fact]
    public async Task New_database_is_stamped_with_latest_version()
    {
        await using var db = await TestDb.CreateAsync();

        Assert.Equal(SchemaUpgrader.LatestVersion,
            await db.ScalarAsync("PRAGMA user_version"));
    }

    [Fact]
    public async Task Old_database_is_upgraded_and_keeps_its_data()
    {
        await using var db = await TestDb.CreateAsync();
        await new TransactionService(db).RecordIncomeAsync(
            250_000, await db.CategoryAsync("Salary"), "March", DateTime.Today);

        // Make it look like an install from before versioning existed:
        // a second External account, no project tables, user_version 0.
        await db.ExecuteAsync(BackToVersion2);
        await db.ExecuteAsync("""
            INSERT INTO Accounts (Id, Name, Type, IsActive, CreatedAtUtc)
            SELECT 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'Second external', Type, 1, CreatedAtUtc
            FROM Accounts WHERE Name = 'External';
            DROP TABLE ProjectItemCharges;
            DROP TABLE ProjectItems;
            DROP TABLE ProjectGroups;
            DROP TABLE Projects;
            PRAGMA user_version = 0;
            """);

        await db.InitializeAsync();

        Assert.Equal(SchemaUpgrader.LatestVersion,
            await db.ScalarAsync("PRAGMA user_version"));
        Assert.Equal(1, await db.ScalarAsync("SELECT COUNT(*) FROM Transactions"));
        Assert.Equal(3, await db.ScalarAsync("SELECT COUNT(*) FROM Accounts"));
        Assert.Equal(0, await db.ScalarAsync("SELECT COUNT(*) FROM Projects"));
    }

    // Undoes what each step added, newest first, giving the database
    // an install at that version would have. Add a block per new step.
    private const string BackToVersion3 = """
        ALTER TABLE "Projects" DROP COLUMN "TargetDate";
        ALTER TABLE "Projects" DROP COLUMN "SavedAmount";
        ALTER TABLE "ProjectItems" DROP COLUMN "Quantity";
        ALTER TABLE "ProjectItems" DROP COLUMN "IsMustHave";
        PRAGMA user_version = 3;
        """;

    private const string BackToVersion2 = BackToVersion3 + """

        DROP INDEX "IX_Transactions_PaymentMethodId";
        DROP INDEX "IX_RecurringEntries_NextDueDate";
        ALTER TABLE "Transactions" DROP COLUMN "PaymentMethodId";
        ALTER TABLE "Categories" DROP COLUMN "MonthlyBudget";
        DROP TABLE "RecurringEntries";
        DROP TABLE "PaymentMethods";
        PRAGMA user_version = 2;
        """;

    [Fact]
    public async Task Upgraded_database_matches_a_new_one()
    {
        await using var fresh = await TestDb.CreateAsync();
        await using var old = await TestDb.CreateAsync();

        await old.ExecuteAsync(BackToVersion2);
        await old.InitializeAsync();

        Assert.Equal(
            await SchemaSnapshot.TakeAsync(fresh.Path),
            await SchemaSnapshot.TakeAsync(old.Path));
    }

    [Fact]
    public async Task Upgrade_to_3_keeps_transactions_and_adds_methods()
    {
        await using var db = await TestDb.CreateAsync();
        await new TransactionService(db).RecordIncomeAsync(
            90_000, await db.CategoryAsync("Salary"), "", DateTime.Today);

        await db.ExecuteAsync(BackToVersion2);
        await db.InitializeAsync();

        Assert.Equal(1, await db.ScalarAsync("SELECT COUNT(*) FROM Transactions WHERE PaymentMethodId IS NULL"));
        Assert.Equal(3, await db.ScalarAsync("SELECT COUNT(*) FROM PaymentMethods"));
    }

    [Fact]
    public async Task Unstamped_up_to_date_database_still_starts()
    {
        // Schema already current but user_version lost: every step reruns.
        await using var db = await TestDb.CreateAsync();
        await db.ExecuteAsync("PRAGMA user_version = 0;");

        await db.InitializeAsync();

        Assert.Equal(SchemaUpgrader.LatestVersion,
            await db.ScalarAsync("PRAGMA user_version"));
    }

    [Fact]
    public async Task Running_startup_twice_changes_nothing()
    {
        await using var db = await TestDb.CreateAsync();
        var categories = await db.ScalarAsync("SELECT COUNT(*) FROM Categories");

        await db.InitializeAsync();

        Assert.Equal(categories, await db.ScalarAsync("SELECT COUNT(*) FROM Categories"));
        Assert.Equal(2, await db.ScalarAsync("SELECT COUNT(*) FROM Accounts"));
    }
}
