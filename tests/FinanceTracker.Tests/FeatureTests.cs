using FinanceTracker.Models;
using FinanceTracker.Services;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Tests;

public class PaymentMethodTests
{
    [Fact]
    public async Task Transactions_keep_their_method_and_can_be_filtered_by_it()
    {
        await using var db = await TestDb.CreateAsync();
        var methods = await new PaymentMethodService(db).GetAllAsync();
        var cash = methods.Single(m => m.Name == "Cash").Id;
        var momo = methods.Single(m => m.Name == "Mobile Money").Id;
        var service = new TransactionService(db);

        await service.RecordExpenseAsync(5_000, await db.CategoryAsync("Food"), "Rolex", DateTime.Today, paymentMethodId: cash);
        await service.RecordExpenseAsync(30_000, await db.CategoryAsync("Bills"), "Yaka", DateTime.Today, paymentMethodId: momo);
        await service.RecordIncomeAsync(100_000, await db.CategoryAsync("Salary"), "", DateTime.Today, paymentMethodId: momo);

        var dashboard = new DashboardService(db);
        var momoRows = await dashboard.GetTransactionsAsync(new TransactionFilter(PaymentMethodId: momo));

        Assert.Equal(2, momoRows.Count);
        Assert.All(momoRows, r => Assert.Equal("Mobile Money", r.PaymentMethod));
    }

    [Fact]
    public async Task Inactive_method_is_refused_for_new_entries()
    {
        await using var db = await TestDb.CreateAsync();
        var methods = new PaymentMethodService(db);
        var bank = (await methods.GetAllAsync()).Single(m => m.Name == "Bank").Id;
        await methods.SetActiveAsync(bank, false);

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await new TransactionService(db).RecordExpenseAsync(
                1_000, await db.CategoryAsync("Food"), "", DateTime.Today, paymentMethodId: bank));
    }
}

public class FilterTests
{
    [Fact]
    public async Task Search_kind_and_dates_narrow_the_list()
    {
        await using var db = await TestDb.CreateAsync();
        var service = new TransactionService(db);
        var march = new DateTime(2026, 3, 10);
        var april = new DateTime(2026, 4, 10);

        await service.RecordExpenseAsync(5_000, await db.CategoryAsync("Food"), "Chapati", march);
        await service.RecordExpenseAsync(7_000, await db.CategoryAsync("Transport"), "Boda", april);
        await service.RecordIncomeAsync(50_000, await db.CategoryAsync("Salary"), "", april);
        await service.RecordExpenseAsync(9_000, await db.CategoryAsync("Transport"), "Taxi", april,
            externallyFunded: true, externalSourceId: await db.OrganizationAsync());

        var dashboard = new DashboardService(db);

        // Offsets never show up, even when filtering on income.
        var income = await dashboard.GetTransactionsAsync(new TransactionFilter(Kind: TransactionKind.Income));
        Assert.Single(income);

        var transport = await dashboard.GetTransactionsAsync(new TransactionFilter(Search: "transport"));
        Assert.Equal(2, transport.Count);

        var aprilOnly = await dashboard.GetTransactionsAsync(new TransactionFilter(
            From: new DateTime(2026, 4, 1), To: new DateTime(2026, 4, 30)));
        Assert.Equal(3, aprilOnly.Count);

        var bySource = await dashboard.GetTransactionsAsync(new TransactionFilter(Search: "employer"));
        Assert.Equal("Taxi", Assert.Single(bySource).Title);
    }

    [Fact]
    public async Task Template_copies_an_expense_with_its_source()
    {
        await using var db = await TestDb.CreateAsync();
        var service = new TransactionService(db);
        var source = await db.OrganizationAsync();

        var id = await service.RecordExpenseAsync(12_000, await db.CategoryAsync("Food"), "Lunch", DateTime.Today,
            externallyFunded: true, externalSourceId: source);

        var template = await service.GetTemplateAsync(id);

        Assert.Equal(TransactionKind.Expense, template.Kind);
        Assert.Equal(12_000, template.Amount);
        Assert.Equal("Lunch", template.Description);
        Assert.Equal(source, template.ExternalSourceId);
    }
}

public class BudgetTests
{
    [Fact]
    public async Task Budget_counts_personal_spending_in_the_month_only()
    {
        await using var db = await TestDb.CreateAsync();
        var food = await db.CategoryAsync("Food");
        await new CategoryService(db).SetBudgetAsync(food, 100_000);
        var service = new TransactionService(db);

        await service.RecordExpenseAsync(30_000, food, "", new DateTime(2026, 5, 2));
        await service.RecordExpenseAsync(80_000, food, "", new DateTime(2026, 5, 20));
        await service.RecordExpenseAsync(40_000, food, "", new DateTime(2026, 4, 30));
        await service.RecordExpenseAsync(50_000, food, "", new DateTime(2026, 5, 3),
            externallyFunded: true, externalSourceId: await db.OrganizationAsync());

        var budget = Assert.Single(await new ReportService(db).GetBudgetsAsync(new DateTime(2026, 5, 25)));

        Assert.Equal(110_000, budget.Spent);
        Assert.True(budget.IsOver);
        Assert.Equal(1d, budget.Progress);
    }

    [Fact]
    public async Task Zero_clears_a_budget_and_income_categories_cannot_have_one()
    {
        await using var db = await TestDb.CreateAsync();
        var categories = new CategoryService(db);
        var food = await db.CategoryAsync("Food");

        await categories.SetBudgetAsync(food, 50_000);
        await categories.SetBudgetAsync(food, 0);

        Assert.Empty(await new ReportService(db).GetBudgetsAsync(DateTime.Today));
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await categories.SetBudgetAsync(await db.CategoryAsync("Salary"), 10_000));
    }
}

public class RecurringTests
{
    [Theory]
    [InlineData("2026-01-31", "2026-01-31", "2026-02-28")]
    [InlineData("2026-01-31", "2026-02-28", "2026-03-31")]
    [InlineData("2026-01-15", "2026-12-15", "2027-01-15")]
    public void Monthly_dates_do_not_drift(string start, string current, string expected)
    {
        var next = RecurringService.NextAfter(
            DateTime.Parse(start), DateTime.Parse(current), RecurrenceFrequency.Monthly);

        Assert.Equal(DateTime.Parse(expected), next);
    }

    [Fact]
    public async Task Recording_a_due_entry_adds_a_transaction_and_moves_it_on()
    {
        await using var db = await TestDb.CreateAsync();
        var recurring = new RecurringService(db);
        var start = DateTime.Today.AddMonths(-1);

        await recurring.CreateAsync(TransactionKind.Expense, 250_000, await db.CategoryAsync("Bills"),
            "Rent", null, null, RecurrenceFrequency.Monthly, start);

        var due = Assert.Single(await recurring.GetDueAsync(DateTime.Today));
        Assert.Equal(start.AddMonths(1), due.NextDueDate);

        await recurring.RecordAsync(due.Id);

        var expense = Assert.Single(await db.TransactionsAsync());
        Assert.Equal(250_000, expense.Amount);
        Assert.Equal(due.NextDueDate, expense.OccurredAt);
        Assert.Empty(await recurring.GetDueAsync(DateTime.Today));
    }

    [Fact]
    public async Task Skipping_records_nothing()
    {
        await using var db = await TestDb.CreateAsync();
        var recurring = new RecurringService(db);

        await recurring.CreateAsync(TransactionKind.Income, 900_000, await db.CategoryAsync("Salary"),
            "", null, null, RecurrenceFrequency.Weekly, DateTime.Today.AddDays(-7));

        var due = Assert.Single(await recurring.GetDueAsync(DateTime.Today));
        await recurring.SkipAsync(due.Id);

        Assert.Empty(await db.TransactionsAsync());
        Assert.Empty(await recurring.GetDueAsync(DateTime.Today));
    }
}

public class PinTests
{
    [Fact]
    public void Pin_hash_verifies_only_the_same_pin_and_is_salted()
    {
        var first = PinHasher.Hash("2580");
        var second = PinHasher.Hash("2580");

        Assert.NotEqual(first, second);
        Assert.True(PinHasher.Verify("2580", first));
        Assert.False(PinHasher.Verify("2581", first));
        Assert.False(PinHasher.Verify("2580", "garbage"));
        Assert.False(PinHasher.Verify("2580", null));
        Assert.DoesNotContain("2580", first);
    }

    [Theory]
    [InlineData("1234", true)]
    [InlineData("12345678", true)]
    [InlineData("123", false)]
    [InlineData("123456789", false)]
    [InlineData("12a4", false)]
    public void Pin_must_be_4_to_8_digits(string pin, bool valid) =>
        Assert.Equal(valid, PinHasher.IsValidPin(pin));
}
