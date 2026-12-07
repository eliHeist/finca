using FinanceTracker.Data;
using FinanceTracker.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Services;

/// <summary>
/// Financial projects: Project > Group > Item (> Charges once bought).
///
/// Buying an item records ONE normal Expense (price + all charges) via
/// <see cref="TransactionService.AddExpenseAsync"/>, in the same database
/// transaction as the item update, so it shows in Home, Transactions and
/// Reports. Deleting that expense (here via Undo, or from the Transactions
/// screen) resets the item to not bought. Deleting projects, groups or items
/// removes planning data only; recorded expenses stay, since the money was
/// really spent.
/// </summary>
public sealed class ProjectService(
    IDbContextFactory<FinanceDbContext> dbFactory,
    TransactionService transactionService)
{
    // ---------- Projects ----------

    public async Task<List<ProjectSummary>> GetProjectsAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var projects = await db.Projects
            .AsNoTracking()
            .OrderByDescending(p => p.CreatedAtUtc)
            .ToListAsync();

        var groups = await db.ProjectGroups.AsNoTracking().ToListAsync();
        var items = await db.ProjectItems.AsNoTracking().ToListAsync();
        var chargeTotals = await GetChargeTotalsAsync(db);

        return projects.Select(project =>
        {
            var groupIds = groups
                .Where(g => g.ProjectId == project.Id)
                .Select(g => g.Id)
                .ToHashSet();

            var projectItems = items
                .Where(i => groupIds.Contains(i.GroupId))
                .ToList();

            return new ProjectSummary(
                project.Id,
                project.Name,
                projectItems.Sum(i => i.EstimatedAmount),
                projectItems.Sum(i => SpentOn(i, chargeTotals)),
                projectItems.Count,
                projectItems.Count(i => i.PurchasedAt.HasValue),
                project.TargetDate,
                project.SavedAmount);
        }).ToList();
    }

    public async Task<ProjectDetail> GetProjectAsync(Guid projectId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var project = await db.Projects
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == projectId)
            ?? throw new InvalidOperationException("Project not found.");

        var groups = await db.ProjectGroups
            .AsNoTracking()
            .Where(g => g.ProjectId == projectId)
            .OrderBy(g => g.CreatedAtUtc)
            .ToListAsync();

        var groupIds = groups.Select(g => g.Id).ToList();

        var items = await db.ProjectItems
            .AsNoTracking()
            .Where(i => groupIds.Contains(i.GroupId))
            .OrderByDescending(i => i.IsMustHave)
            .ThenBy(i => i.CreatedAtUtc)
            .ToListAsync();

        var itemIds = items.Select(i => i.Id).ToList();

        var charges = await db.ProjectItemCharges
            .AsNoTracking()
            .Where(c => itemIds.Contains(c.ItemId))
            .ToListAsync();

        var groupDetails = groups.Select(group =>
            new ProjectGroupDetail(
                group.Id,
                group.Name,
                items
                    .Where(i => i.GroupId == group.Id)
                    .Select(i => new ProjectItemDetail(
                        i.Id,
                        i.Name,
                        i.EstimatedAmount,
                        i.ActualAmount,
                        i.PurchasedAt,
                        charges
                            .Where(c => c.ItemId == i.Id)
                            .Select(c => new ChargeDetail(c.Name, c.Amount))
                            .ToList(),
                        i.Quantity,
                        i.IsMustHave))
                    .ToList()))
            .ToList();

        return new ProjectDetail(
            project.Id, project.Name, groupDetails, project.TargetDate, project.SavedAmount);
    }

    public async Task<Guid> CreateProjectAsync(string name)
    {
        name = ValidateName(name, "Project");

        await using var db = await dbFactory.CreateDbContextAsync();

        if (await db.Projects.AnyAsync(p =>
            p.Name.ToLower() == name.ToLower()))
        {
            throw new InvalidOperationException(
                "A project with this name already exists.");
        }

        var project = new Project { Name = name };
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        return project.Id;
    }

    public async Task RenameProjectAsync(Guid id, string name)
    {
        name = ValidateName(name, "Project");

        await using var db = await dbFactory.CreateDbContextAsync();

        var project = await db.Projects.FindAsync(id)
            ?? throw new InvalidOperationException("Project not found.");

        if (await db.Projects.AnyAsync(p =>
            p.Id != id &&
            p.Name.ToLower() == name.ToLower()))
        {
            throw new InvalidOperationException(
                "A project with this name already exists.");
        }

        project.Name = name;
        await db.SaveChangesAsync();
    }

    public async Task DeleteProjectAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var dbTransaction =
            await db.Database.BeginTransactionAsync();

        var project = await db.Projects.FindAsync(id)
            ?? throw new InvalidOperationException("Project not found.");

        var groupIds = await db.ProjectGroups
            .Where(g => g.ProjectId == id)
            .Select(g => g.Id)
            .ToListAsync();

        await RemoveGroupsAsync(db, groupIds);
        db.Projects.Remove(project);

        await db.SaveChangesAsync();
        await dbTransaction.CommitAsync();
    }

    // ---------- Groups ----------

    public async Task CreateGroupAsync(Guid projectId, string name)
    {
        name = ValidateName(name, "Group");

        await using var db = await dbFactory.CreateDbContextAsync();

        if (!await db.Projects.AnyAsync(p => p.Id == projectId))
            throw new InvalidOperationException("Project not found.");

        if (await db.ProjectGroups.AnyAsync(g =>
            g.ProjectId == projectId &&
            g.Name.ToLower() == name.ToLower()))
        {
            throw new InvalidOperationException(
                "This project already has a group with this name.");
        }

        db.ProjectGroups.Add(new ProjectGroup
        {
            ProjectId = projectId,
            Name = name
        });

        await db.SaveChangesAsync();
    }

    public async Task RenameGroupAsync(Guid id, string name)
    {
        name = ValidateName(name, "Group");

        await using var db = await dbFactory.CreateDbContextAsync();

        var group = await db.ProjectGroups.FindAsync(id)
            ?? throw new InvalidOperationException("Group not found.");

        if (await db.ProjectGroups.AnyAsync(g =>
            g.Id != id &&
            g.ProjectId == group.ProjectId &&
            g.Name.ToLower() == name.ToLower()))
        {
            throw new InvalidOperationException(
                "This project already has a group with this name.");
        }

        group.Name = name;
        await db.SaveChangesAsync();
    }

    public async Task DeleteGroupAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var dbTransaction =
            await db.Database.BeginTransactionAsync();

        await RemoveGroupsAsync(db, [id]);

        await db.SaveChangesAsync();
        await dbTransaction.CommitAsync();
    }

    // ---------- Items ----------

    /// <summary>Adds an item; the estimate is stored as quantity x unit estimate.</summary>
    public async Task CreateItemAsync(
        Guid groupId,
        string name,
        long unitEstimate,
        int quantity = 1,
        bool isMustHave = false)
    {
        name = ValidateName(name, "Item");
        var estimatedAmount = TotalEstimate(unitEstimate, quantity);

        await using var db = await dbFactory.CreateDbContextAsync();

        if (!await db.ProjectGroups.AnyAsync(g => g.Id == groupId))
            throw new InvalidOperationException("Group not found.");

        db.ProjectItems.Add(new ProjectItem
        {
            GroupId = groupId,
            Name = name,
            EstimatedAmount = estimatedAmount,
            Quantity = quantity,
            IsMustHave = isMustHave
        });

        await db.SaveChangesAsync();
    }

    public async Task UpdateItemAsync(
        Guid id,
        string name,
        long unitEstimate,
        int quantity = 1)
    {
        name = ValidateName(name, "Item");
        var estimatedAmount = TotalEstimate(unitEstimate, quantity);

        await using var db = await dbFactory.CreateDbContextAsync();

        var item = await db.ProjectItems.FindAsync(id)
            ?? throw new InvalidOperationException("Item not found.");

        item.Name = name;
        item.EstimatedAmount = estimatedAmount;
        item.Quantity = quantity;

        await db.SaveChangesAsync();
    }

    public async Task DeleteItemAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var dbTransaction =
            await db.Database.BeginTransactionAsync();

        var item = await db.ProjectItems.FindAsync(id)
            ?? throw new InvalidOperationException("Item not found.");

        await RemoveItemsAsync(db, [item]);

        await db.SaveChangesAsync();
        await dbTransaction.CommitAsync();
    }

    public async Task SetMustHaveAsync(Guid id, bool isMustHave)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var item = await db.ProjectItems.FindAsync(id)
            ?? throw new InvalidOperationException("Item not found.");

        item.IsMustHave = isMustHave;
        await db.SaveChangesAsync();
    }

    // ---------- Target date and savings ----------

    public async Task SetTargetDateAsync(Guid projectId, DateTime? targetDate)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var project = await db.Projects.FindAsync(projectId)
            ?? throw new InvalidOperationException("Project not found.");

        project.TargetDate = targetDate?.Date;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Adds to (or, with a negative amount, takes from) what is set aside
    /// for the project. Never goes below zero.
    /// </summary>
    public async Task ChangeSavingsAsync(Guid projectId, long change)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var project = await db.Projects.FindAsync(projectId)
            ?? throw new InvalidOperationException("Project not found.");

        if (project.SavedAmount + change < 0)
            throw new InvalidOperationException(
                $"Only {Money.Format(project.SavedAmount)} is saved.");

        project.SavedAmount += change;
        await db.SaveChangesAsync();
    }

    public async Task<PurchaseTarget> GetPurchaseTargetAsync(Guid itemId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var item = await db.ProjectItems
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == itemId)
            ?? throw new InvalidOperationException("Item not found.");

        var group = await db.ProjectGroups
            .AsNoTracking()
            .FirstAsync(g => g.Id == item.GroupId);

        var project = await db.Projects
            .AsNoTracking()
            .FirstAsync(p => p.Id == group.ProjectId);

        return new PurchaseTarget(
            item.Id,
            item.Name,
            group.Name,
            project.Name,
            item.EstimatedAmount,
            item.PurchasedAt.HasValue);
    }

    // ---------- Purchases ----------

    public async Task PurchaseItemAsync(
        Guid itemId,
        long price,
        IReadOnlyList<ChargeDetail> charges,
        Guid categoryId,
        DateTime occurredAt,
        bool externallyFunded,
        Guid? externalSourceId)
    {
        if (price < 0)
            throw new ArgumentException("Price cannot be negative.");

        var cleanCharges = charges
            .Select(c => c with { Name = c.Name.Trim() })
            .ToList();

        foreach (var charge in cleanCharges)
        {
            if (string.IsNullOrWhiteSpace(charge.Name))
                throw new ArgumentException("Every charge needs a name.");

            if (charge.Amount <= 0)
                throw new ArgumentException(
                    $"Enter an amount for '{charge.Name}'.");
        }

        var total = price + cleanCharges.Sum(c => c.Amount);

        if (total <= 0)
            throw new ArgumentException(
                "Enter the price or at least one charge.");

        await using var db = await dbFactory.CreateDbContextAsync();
        await using var dbTransaction =
            await db.Database.BeginTransactionAsync();

        var item = await db.ProjectItems.FindAsync(itemId)
            ?? throw new InvalidOperationException("Item not found.");

        if (item.PurchasedAt.HasValue)
            throw new InvalidOperationException(
                "This item is already marked as bought.");

        var group = await db.ProjectGroups.FirstAsync(
            g => g.Id == item.GroupId);

        var project = await db.Projects.FirstAsync(
            p => p.Id == group.ProjectId);

        var expense = await TransactionService.AddExpenseAsync(
            db,
            total,
            categoryId,
            $"{item.Name} ({project.Name})",
            occurredAt,
            externallyFunded,
            externallyFunded ? externalSourceId : null);

        item.ActualAmount = price;
        item.PurchasedAt = occurredAt;
        item.ExpenseTransactionId = expense.Id;

        foreach (var charge in cleanCharges)
        {
            db.ProjectItemCharges.Add(new ProjectItemCharge
            {
                ItemId = item.Id,
                Name = charge.Name,
                Amount = charge.Amount
            });
        }

        await db.SaveChangesAsync();
        await dbTransaction.CommitAsync();
    }

    /// <summary>
    /// Deletes the purchase's expense (and its funding offset) and marks the
    /// item as not bought.
    /// </summary>
    public async Task UndoPurchaseAsync(Guid itemId)
    {
        Guid? expenseId;

        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var item = await db.ProjectItems.FindAsync(itemId)
                ?? throw new InvalidOperationException("Item not found.");

            expenseId = item.ExpenseTransactionId;

            if (expenseId is null ||
                !await db.Transactions.AnyAsync(t => t.Id == expenseId))
            {
                // No expense behind it any more; just clear the purchase.
                ResetPurchase(db, item, await db.ProjectItemCharges
                    .Where(c => c.ItemId == item.Id)
                    .ToListAsync());

                await db.SaveChangesAsync();
                return;
            }
        }

        // Single code path for deleting expenses; it also resets the item.
        await transactionService.DeleteTransactionAsync(expenseId.Value);
    }

    /// <summary>
    /// Called while deleting an expense: marks any item bought with it as
    /// not bought. Stages changes on <paramref name="db"/> without saving.
    /// </summary>
    internal static async Task ResetPurchasesForExpenseAsync(
        FinanceDbContext db,
        Guid expenseId)
    {
        var items = await db.ProjectItems
            .Where(i => i.ExpenseTransactionId == expenseId)
            .ToListAsync();

        if (items.Count == 0)
            return;

        var itemIds = items.Select(i => i.Id).ToList();

        var charges = await db.ProjectItemCharges
            .Where(c => itemIds.Contains(c.ItemId))
            .ToListAsync();

        foreach (var item in items)
        {
            ResetPurchase(
                db,
                item,
                charges.Where(c => c.ItemId == item.Id));
        }
    }

    // ---------- Helpers ----------

    private static void ResetPurchase(
        FinanceDbContext db,
        ProjectItem item,
        IEnumerable<ProjectItemCharge> charges)
    {
        item.ActualAmount = null;
        item.PurchasedAt = null;
        item.ExpenseTransactionId = null;

        db.ProjectItemCharges.RemoveRange(charges);
    }

    private static async Task RemoveGroupsAsync(
        FinanceDbContext db,
        List<Guid> groupIds)
    {
        var items = await db.ProjectItems
            .Where(i => groupIds.Contains(i.GroupId))
            .ToListAsync();

        await RemoveItemsAsync(db, items);

        var groups = await db.ProjectGroups
            .Where(g => groupIds.Contains(g.Id))
            .ToListAsync();

        db.ProjectGroups.RemoveRange(groups);
    }

    private static async Task RemoveItemsAsync(
        FinanceDbContext db,
        List<ProjectItem> items)
    {
        var itemIds = items.Select(i => i.Id).ToList();

        var charges = await db.ProjectItemCharges
            .Where(c => itemIds.Contains(c.ItemId))
            .ToListAsync();

        db.ProjectItemCharges.RemoveRange(charges);
        db.ProjectItems.RemoveRange(items);
    }

    private static async Task<Dictionary<Guid, long>> GetChargeTotalsAsync(
        FinanceDbContext db)
    {
        var charges = await db.ProjectItemCharges
            .AsNoTracking()
            .ToListAsync();

        return charges
            .GroupBy(c => c.ItemId)
            .ToDictionary(g => g.Key, g => g.Sum(c => c.Amount));
    }

    private static long SpentOn(
        ProjectItem item,
        Dictionary<Guid, long> chargeTotals) =>
        item.PurchasedAt.HasValue
            ? (item.ActualAmount ?? 0) +
              chargeTotals.GetValueOrDefault(item.Id)
            : 0;

    private static string ValidateName(string name, string label)
    {
        name = name.Trim();

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException($"{label} name is required.");

        if (name.Length > 100)
            throw new ArgumentException(
                $"{label} name cannot exceed 100 characters.");

        return name;
    }

    private static void ValidateEstimate(long amount)
    {
        if (amount < 0)
            throw new ArgumentException(
                "Estimated amount cannot be negative.");
    }

    /// <summary>
    /// How much to put aside each week (and month) from <paramref name="today"/>
    /// to have <paramref name="stillNeeded"/> by <paramref name="targetDate"/>.
    /// Null when nothing is needed or there is no target.
    /// </summary>
    public static SavingsPlan? PlanSavings(
        long stillNeeded, DateTime? targetDate, DateTime today)
    {
        if (targetDate is not DateTime target || stillNeeded <= 0)
            return null;

        var days = (target.Date - today.Date).Days;

        if (days <= 0)
            return new SavingsPlan(stillNeeded, stillNeeded, 0, IsOverdue: true);

        // Round up so the target is reached, never just missed.
        var weeks = Math.Max(1, (int)Math.Ceiling(days / 7d));
        var months = Math.Max(1, (int)Math.Ceiling(days / 30.44));

        return new SavingsPlan(
            (stillNeeded + weeks - 1) / weeks,
            (stillNeeded + months - 1) / months,
            days,
            IsOverdue: false);
    }

    /// <summary>A group as a plain-text checklist to share (WhatsApp, SMS...).</summary>
    public static string BuildShoppingList(string projectName, ProjectGroupDetail group)
    {
        var text = new System.Text.StringBuilder();
        text.AppendLine($"{group.Name} ({projectName})");
        text.AppendLine();

        foreach (var item in group.Items)
        {
            var mark = item.IsBought ? "✅" : "⬜"; // ✅ / ⬜
            var quantity = item.Quantity > 1 ? $" x{item.Quantity}" : string.Empty;
            var must = item.IsMustHave && !item.IsBought ? " (must have)" : string.Empty;
            var cost = item.IsBought
                ? $"paid {Money.Format(item.Spent)}"
                : $"about {Money.Format(item.Estimated)}";

            text.AppendLine($"{mark} {item.Name}{quantity}{must} - {cost}");
        }

        var left = group.Items.Where(i => !i.IsBought).Sum(i => i.Estimated);
        text.AppendLine();
        text.Append($"Still to buy: about {Money.Format(left)}");

        return text.ToString();
    }

    private static long TotalEstimate(long unitEstimate, int quantity)
    {
        ValidateEstimate(unitEstimate);

        if (quantity < 1)
            throw new ArgumentException("Quantity must be at least 1.");

        return checked(unitEstimate * quantity);
    }
}

public sealed record ChargeDetail(string Name, long Amount);

public sealed record ProjectSummary(
    Guid Id,
    string Name,
    long Estimated,
    long Spent,
    int ItemCount,
    int BoughtCount,
    DateTime? TargetDate = null,
    long Saved = 0);

public sealed record ProjectItemDetail(
    Guid Id,
    string Name,
    long Estimated,
    long? Price,
    DateTime? PurchasedAt,
    List<ChargeDetail> Charges,
    int Quantity = 1,
    bool IsMustHave = false)
{
    public bool IsBought => PurchasedAt.HasValue;

    // Estimate for one; rounded down when it does not divide evenly.
    public long UnitEstimate => Quantity > 1 ? Estimated / Quantity : Estimated;

    public long ChargesTotal => Charges.Sum(c => c.Amount);

    // Price + charges once bought; 0 before.
    public long Spent => IsBought ? (Price ?? 0) + ChargesTotal : 0;
}

public sealed record ProjectGroupDetail(
    Guid Id,
    string Name,
    List<ProjectItemDetail> Items);

public sealed record ProjectDetail(
    Guid Id,
    string Name,
    List<ProjectGroupDetail> Groups,
    DateTime? TargetDate = null,
    long Saved = 0);

public sealed record SavingsPlan(
    long PerWeek,
    long PerMonth,
    int DaysLeft,
    bool IsOverdue);

public sealed record PurchaseTarget(
    Guid ItemId,
    string ItemName,
    string GroupName,
    string ProjectName,
    long Estimated,
    bool IsBought);
