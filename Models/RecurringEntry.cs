namespace FinanceTracker.Models;

/// <summary>
/// An income or expense that comes back every week or month. When it is
/// due, Home asks whether to record it; nothing is recorded on its own.
/// </summary>
public sealed class RecurringEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public TransactionKind Kind { get; set; }

    // Whole UGX shillings
    public long Amount { get; set; }

    public string Description { get; set; } = string.Empty;

    public Guid CategoryId { get; set; }

    public Guid? PaymentMethodId { get; set; }

    // Set for externally funded expenses.
    public Guid? OrganizationId { get; set; }

    public RecurrenceFrequency Frequency { get; set; }

    // First occurrence; later ones are counted from it so monthly
    // dates do not drift (31 Jan -> 28 Feb -> 31 Mar).
    public DateTime StartDate { get; set; }

    public DateTime NextDueDate { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public enum RecurrenceFrequency
{
    Weekly,
    Monthly
}
