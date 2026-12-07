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
    public async Task Quantity_multiplies_the_estimate_and_must_haves_come_first()
    {
        await using var db = await TestDb.CreateAsync();
        var (service, _) = await ItemAsync(db);
        var project = (await service.GetProjectsAsync())[0];
        var groupId = (await service.GetProjectAsync(project.Id)).Groups[0].Id;

        await service.CreateItemAsync(groupId, "Bucket", 12_000, quantity: 3, isMustHave: true);

        var items = (await service.GetProjectAsync(project.Id)).Groups[0].Items;
        var bucket = items[0];

        Assert.Equal("Bucket", bucket.Name);
        Assert.Equal(36_000, bucket.Estimated);
        Assert.Equal(12_000, bucket.UnitEstimate);
        Assert.Equal(436_000, (await service.GetProjectsAsync())[0].Estimated);
    }

    [Fact]
    public async Task Savings_cannot_go_below_zero()
    {
        await using var db = await TestDb.CreateAsync();
        var (service, _) = await ItemAsync(db);
        var id = (await service.GetProjectsAsync())[0].Id;

        await service.ChangeSavingsAsync(id, 150_000);
        await service.ChangeSavingsAsync(id, -50_000);

        Assert.Equal(100_000, (await service.GetProjectAsync(id)).Saved);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeSavingsAsync(id, -200_000));
    }

    [Fact]
    public void Savings_plan_rounds_up_to_reach_the_target()
    {
        var today = new DateTime(2026, 1, 1);

        var plan = ProjectService.PlanSavings(100_000, today.AddDays(21), today)!;
        Assert.Equal(33_334, plan.PerWeek);
        Assert.False(plan.IsOverdue);

        Assert.True(ProjectService.PlanSavings(100_000, today.AddDays(-1), today)!.IsOverdue);
        Assert.Null(ProjectService.PlanSavings(0, today.AddDays(30), today));
        Assert.Null(ProjectService.PlanSavings(5_000, null, today));
    }

    [Fact]
    public void Shopping_list_marks_bought_items()
    {
        var group = new ProjectGroupDetail(Guid.NewGuid(), "Sleep",
        [
            new ProjectItemDetail(Guid.NewGuid(), "Mattress", 400_000, 380_000, DateTime.Today, [], 1, true),
            new ProjectItemDetail(Guid.NewGuid(), "Bucket", 36_000, null, null, [], 3, true),
        ]);

        var text = ProjectService.BuildShoppingList("Living alone", group);

        Assert.Contains("✅ Mattress - paid UGX 380,000", text);
        Assert.Contains("⬜ Bucket x3 (must have) - about UGX 36,000", text);
        Assert.EndsWith("Still to buy: about UGX 36,000", text);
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
