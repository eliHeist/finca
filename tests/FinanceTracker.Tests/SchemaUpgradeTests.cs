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
