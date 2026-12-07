namespace FinanceTracker.Models;

/// <summary>
/// How money moved (cash, mobile money, bank...). A label on a
/// transaction only: it does not hold a balance like an account does.
/// </summary>
public sealed class PaymentMethod
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
