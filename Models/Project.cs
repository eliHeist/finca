namespace FinanceTracker.Models;

// A savings/shopping plan, e.g. "Living alone".
public sealed class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

// A group of items within a project, e.g. "Sleep and sanitation".
public sealed class ProjectGroup
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

// Something to buy, e.g. "Mattress".
public sealed class ProjectItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GroupId { get; set; }

    public string Name { get; set; } = string.Empty;

    // Whole UGX shillings
    public long EstimatedAmount { get; set; }

    // Set when bought: the item price, excluding extra charges.
    public long? ActualAmount { get; set; }

    public DateTime? PurchasedAt { get; set; }

    // The Expense recorded for this purchase (price + all charges).
    // Deleting that expense resets the item to not bought.
    public Guid? ExpenseTransactionId { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

// An extra cost paid when buying an item, e.g. "Transport".
public sealed class ProjectItemCharge
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ItemId { get; set; }

    public string Name { get; set; } = string.Empty;

    // Whole UGX shillings
    public long Amount { get; set; }
}
