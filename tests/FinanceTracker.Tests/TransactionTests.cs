using FinanceTracker.Models;
using FinanceTracker.Services;

namespace FinanceTracker.Tests;

public class TransactionTests
{
    private static readonly DateTime Day = new(2026, 3, 15, 10, 0, 0);

    [Fact]
    public async Task Externally_funded_expense_writes_linked_offset()
    {
        await using var db = await TestDb.CreateAsync();
        var service = new TransactionService(db);

        var id = await service.RecordExpenseAsync(
            50_000, await db.CategoryAsync("Food"), "Lunch", Day,
            externallyFunded: true, externalSourceId: await db.OrganizationAsync());

        var rows = await db.TransactionsAsync();
        Assert.Equal(2, rows.Count);

        var expense = rows.Single(t => t.Id == id);
        var offset = rows.Single(t => t.Id != id);

        Assert.Equal(TransactionKind.Expense, expense.Kind);
        Assert.NotNull(expense.OrganizationId);
        Assert.True(offset.IsExternalFundingOffset);
        Assert.Equal(TransactionKind.Income, offset.Kind);
        Assert.Equal(50_000, offset.Amount);
        Assert.Equal(offset.Id, expense.RelatedTransactionId);
        Assert.Equal(expense.Id, offset.RelatedTransactionId);
    }

    [Fact]
    public async Task Deleting_expense_removes_its_offset()
    {
        await using var db = await TestDb.CreateAsync();
        var service = new TransactionService(db);

        var id = await service.RecordExpenseAsync(
            20_000, await db.CategoryAsync("Transport"), "", Day,
            externallyFunded: true, externalSourceId: await db.OrganizationAsync());

        await service.DeleteTransactionAsync(id);

        Assert.Empty(await db.TransactionsAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Rejects_non_positive_amounts(long amount)
    {
        await using var db = await TestDb.CreateAsync();
        var service = new TransactionService(db);

        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            service.RecordIncomeAsync(amount, Guid.Empty, "", Day));
    }
}
