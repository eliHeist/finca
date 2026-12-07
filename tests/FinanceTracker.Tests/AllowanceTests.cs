using FinanceTracker.Services;

namespace FinanceTracker.Tests;

public class AllowanceTests
{
    [Fact]
    public async Task Days_are_owed_at_the_rate_of_their_date_and_payment_settles_them()
    {
        await using var db = await TestDb.CreateAsync();
        var allowances = new AllowanceService(db);
        var org = await db.OrganizationAsync();

        await allowances.SetDailyRateAsync(org, 30_000, new DateTime(2026, 1, 1));
        await allowances.SetDailyRateAsync(org, 40_000, new DateTime(2026, 3, 1));

        Assert.Equal(450_000, await allowances.AddDaysAsync(org, 15, new DateTime(2026, 2, 10), ""));
        Assert.Equal(200_000, await allowances.AddDaysAsync(org, 5, new DateTime(2026, 3, 10), "Gulu trip"));

        await allowances.RecordPaymentAsync(org, 450_000, new DateTime(2026, 3, 20),
            (await allowances.GetDefaultPaymentCategoryAsync())!.Value, null);

        var summary = (await allowances.GetSummariesAsync(new DateTime(2026, 3, 25)))
            .Single(s => s.OrganizationId == org);

        Assert.Equal(40_000, summary.DailyRate);
        Assert.Equal(650_000, summary.Owed);
        Assert.Equal(450_000, summary.Paid);
        Assert.Equal(200_000, summary.Outstanding);
        Assert.Equal(200_000, await allowances.GetTotalOutstandingAsync());
    }

    [Fact]
    public async Task Owed_allowance_is_not_income_but_payment_is()
    {
        await using var db = await TestDb.CreateAsync();
        var allowances = new AllowanceService(db);
        var org = await db.OrganizationAsync();
        var day = new DateTime(2026, 5, 5);

        await allowances.AddAmountAsync(org, 300_000, day, "Per diem");

        var reports = new ReportService(db);
        var before = await reports.GetReportAsync(day, day);
        Assert.Equal(0, before.GenuineIncome);
        Assert.Equal(0, (await new AccountService(db).GetBalancesAsync()).Sum(b => b.Balance));

        await allowances.RecordPaymentAsync(org, 300_000, day,
            (await allowances.GetDefaultPaymentCategoryAsync())!.Value, null);

        var after = await reports.GetReportAsync(day, day);
        Assert.Equal(300_000, after.GenuineIncome);
    }

    [Fact]
    public async Task Funding_offsets_do_not_count_as_payments()
    {
        await using var db = await TestDb.CreateAsync();
        var allowances = new AllowanceService(db);
        var org = await db.OrganizationAsync();

        await allowances.AddAmountAsync(org, 100_000, DateTime.Today, "");
        await new TransactionService(db).RecordExpenseAsync(
            60_000, await db.CategoryAsync("Transport"), "", DateTime.Today,
            externallyFunded: true, externalSourceId: org);

        Assert.Equal(100_000, await allowances.GetTotalOutstandingAsync());
    }

    [Fact]
    public async Task Days_without_a_rate_are_refused()
    {
        await using var db = await TestDb.CreateAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await new AllowanceService(db).AddDaysAsync(await db.OrganizationAsync(), 3, DateTime.Today, ""));
    }
}
