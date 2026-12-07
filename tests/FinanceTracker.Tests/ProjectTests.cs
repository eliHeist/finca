using FinanceTracker.Models;
using FinanceTracker.Services;

namespace FinanceTracker.Tests;

public class ProjectTests
{
    private static async Task<(ProjectService Service, Guid ItemId)> ItemAsync(TestDb db)
    {
        var service = new ProjectService(db, new TransactionService(db));
        var projectId = await service.CreateProjectAsync("Living alone");
        await service.CreateGroupAsync(projectId, "Sleep");
        var groupId = (await service.GetProjectAsync(projectId)).Groups[0].Id;
        await service.CreateItemAsync(groupId, "Mattress", 400_000);
        var itemId = (await service.GetProjectAsync(projectId)).Groups[0].Items[0].Id;
        return (service, itemId);
    }

    [Fact]
    public async Task Buying_records_one_expense_for_price_plus_charges()
    {
        await using var db = await TestDb.CreateAsync();
        var (service, itemId) = await ItemAsync(db);

        await service.PurchaseItemAsync(
            itemId, 380_000,
            [new ChargeDetail("Transport", 15_000), new ChargeDetail("Tip", 5_000)],
            await db.CategoryAsync("Shopping"), DateTime.Today, false, null);

        var expense = Assert.Single(await db.TransactionsAsync());
        Assert.Equal(TransactionKind.Expense, expense.Kind);
        Assert.Equal(400_000, expense.Amount);

        var summary = Assert.Single(await service.GetProjectsAsync());
        Assert.Equal(1, summary.BoughtCount);
        Assert.Equal(400_000, summary.Spent);
    }

    [Fact]
    public async Task Deleting_the_expense_marks_the_item_not_bought()
    {
        await using var db = await TestDb.CreateAsync();
        var (service, itemId) = await ItemAsync(db);

        await service.PurchaseItemAsync(
            itemId, 380_000, [], await db.CategoryAsync("Shopping"),
            DateTime.Today, false, null);

        var expense = Assert.Single(await db.TransactionsAsync());
        await new TransactionService(db).DeleteTransactionAsync(expense.Id);

        var summary = Assert.Single(await service.GetProjectsAsync());
        Assert.Equal(0, summary.BoughtCount);
    }

    [Fact]
    public async Task Deleting_a_project_keeps_recorded_expenses()
    {
        await using var db = await TestDb.CreateAsync();
        var (service, itemId) = await ItemAsync(db);

        await service.PurchaseItemAsync(
            itemId, 100_000, [], await db.CategoryAsync("Shopping"),
            DateTime.Today, false, null);

        var project = Assert.Single(await service.GetProjectsAsync());
        await service.DeleteProjectAsync(project.Id);

        Assert.Single(await db.TransactionsAsync());
    }
}
