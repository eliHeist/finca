using FinanceTracker.Services;

namespace FinanceTracker.Tests;

public class ReportTests
{
    [Fact]
    public async Task Offsets_are_not_genuine_income_and_external_spend_is_separate()
    {
        await using var db = await TestDb.CreateAsync();
        var transactions = new TransactionService(db);
        var day = new DateTime(2026, 3, 10);

        await transactions.RecordIncomeAsync(
            1_000_000, await db.CategoryAsync("Salary"), "", day);
        await transactions.RecordExpenseAsync(
            200_000, await db.CategoryAsync("Food"), "", day);
        await transactions.RecordExpenseAsync(
            300_000, await db.CategoryAsync("Transport"), "", day,
            externallyFunded: true, externalSourceId: await db.OrganizationAsync());

        var report = await new ReportService(db).GetReportAsync(
            new DateTime(2026, 3, 1), new DateTime(2026, 3, 31));

        Assert.Equal(1_000_000, report.GenuineIncome);
        Assert.Equal(200_000, report.PersonalExpenses);
        Assert.Equal(300_000, report.ExternalExpenses);
        Assert.Equal(800_000, report.PersonalNet);
        Assert.Equal(300_000, report.ExternalFunding.Sum(r => r.Amount));
    }

    [Fact]
    public async Task End_date_includes_the_whole_last_day()
    {
        await using var db = await TestDb.CreateAsync();
        var transactions = new TransactionService(db);

        await transactions.RecordExpenseAsync(
            10_000, await db.CategoryAsync("Food"), "",
            new DateTime(2026, 3, 31, 23, 30, 0));
        await transactions.RecordExpenseAsync(
            99_000, await db.CategoryAsync("Food"), "",
            new DateTime(2026, 4, 1, 0, 0, 0));

        var report = await new ReportService(db).GetReportAsync(
            new DateTime(2026, 3, 1), new DateTime(2026, 3, 31));

        Assert.Equal(10_000, report.PersonalExpenses);
    }

    [Fact]
    public async Task Account_balances_match_the_report()
    {
        await using var db = await TestDb.CreateAsync();
        var transactions = new TransactionService(db);
        var day = new DateTime(2026, 3, 10);

        await transactions.RecordIncomeAsync(
            500_000, await db.CategoryAsync("Salary"), "", day);
        await transactions.RecordExpenseAsync(
            120_000, await db.CategoryAsync("Food"), "", day);
        await transactions.RecordExpenseAsync(
            70_000, await db.CategoryAsync("Bills"), "", day,
            externallyFunded: true, externalSourceId: await db.OrganizationAsync());

        var balances = await new AccountService(db).GetBalancesAsync();

        Assert.Equal(380_000, balances.Single(b => b.Type == Models.AccountType.Personal).Balance);
        Assert.Equal(70_000, balances.Single(b => b.Type == Models.AccountType.External).Balance);
    }
}

public class TrendTests
{
    [Fact]
    public async Task Trend_has_one_row_per_month_matching_the_report()
    {
        await using var db = await TestDb.CreateAsync();
        var transactions = new TransactionService(db);

        await transactions.RecordIncomeAsync(900_000, await db.CategoryAsync("Salary"), "", new DateTime(2026, 2, 28));
        await transactions.RecordExpenseAsync(100_000, await db.CategoryAsync("Food"), "", new DateTime(2026, 3, 1));
        await transactions.RecordExpenseAsync(40_000, await db.CategoryAsync("Food"), "", new DateTime(2026, 4, 16));

        var trend = await new ReportService(db).GetMonthlyTrendAsync(new DateTime(2026, 4, 15), months: 3);

        Assert.Equal([new DateTime(2026, 2, 1), new DateTime(2026, 3, 1), new DateTime(2026, 4, 1)],
            trend.Select(t => t.Month));
        Assert.Equal(900_000, trend[0].Income);
        Assert.Equal(100_000, trend[1].PersonalExpenses);
        // The current month only runs to "today".
        Assert.Equal(0, trend[2].PersonalExpenses);
    }
}
