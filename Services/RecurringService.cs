using FinanceTracker.Data;
using FinanceTracker.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Services;

/// <summary>
/// Weekly or monthly incomes and expenses. Due entries are shown on Home
/// and only become transactions when the user records them.
/// </summary>
public sealed class RecurringService(
    IDbContextFactory<FinanceDbContext> dbFactory)
{
    public async Task<List<RecurringRow>> GetAllAsync() =>
        await LoadRowsAsync(dueBy: null);

    /// <summary>Active entries due on or before <paramref name="today"/>.</summary>
    public async Task<List<RecurringRow>> GetDueAsync(DateTime today) =>
        await LoadRowsAsync(dueBy: today.Date);

    /// <summary>
    /// Starts repeating an entry the user has just recorded on
    /// <paramref name="firstDate"/>; the next one is due a period later.
    /// </summary>
    public async Task CreateAsync(
        TransactionKind kind,
        long amount,
        Guid categoryId,
        string description,
        Guid? externalSourceId,
        Guid? paymentMethodId,
        RecurrenceFrequency frequency,
        DateTime firstDate)
    {
        if (kind is not (TransactionKind.Income or TransactionKind.Expense))
            throw new ArgumentException("Only income and expenses can repeat.");

        if (amount <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(amount), "Amount must be greater than zero.");

        await using var db = await dbFactory.CreateDbContextAsync();

        var start = firstDate.Date;

        db.RecurringEntries.Add(new RecurringEntry
        {
            Kind = kind,
            Amount = amount,
            CategoryId = categoryId,
            Description = description.Trim(),
            OrganizationId = kind == TransactionKind.Expense
                ? externalSourceId
                : null,
            PaymentMethodId = paymentMethodId,
            Frequency = frequency,
            StartDate = start,
            NextDueDate = NextAfter(start, start, frequency)
        });

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Records the due occurrence as a normal transaction dated on its due
    /// date and moves the entry to its next date, in one DB transaction.
    /// <paramref name="amount"/> overrides the usual amount for this time only.
    /// </summary>
    public async Task RecordAsync(Guid id, long? amount = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var dbTransaction = await db.Database.BeginTransactionAsync();

        var entry = await db.RecurringEntries.FindAsync(id)
            ?? throw new InvalidOperationException("Recurring entry not found.");

        if (entry.Kind == TransactionKind.Expense)
        {
            await TransactionService.AddExpenseAsync(
                db,
                amount ?? entry.Amount,
                entry.CategoryId,
                entry.Description,
                entry.NextDueDate,
                externallyFunded: entry.OrganizationId.HasValue,
                externalSourceId: entry.OrganizationId,
                paymentMethodId: await ActiveMethodOrNullAsync(db, entry.PaymentMethodId));
        }
        else
        {
            await TransactionService.AddIncomeAsync(
                db,
                amount ?? entry.Amount,
                entry.CategoryId,
                entry.Description,
                entry.NextDueDate,
                await ActiveMethodOrNullAsync(db, entry.PaymentMethodId));
        }

        entry.NextDueDate = NextAfter(
            entry.StartDate, entry.NextDueDate, entry.Frequency);

        await db.SaveChangesAsync();
        await dbTransaction.CommitAsync();
    }

    /// <summary>Skips the due occurrence without recording anything.</summary>
    public async Task SkipAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var entry = await db.RecurringEntries.FindAsync(id)
            ?? throw new InvalidOperationException("Recurring entry not found.");

        entry.NextDueDate = NextAfter(
            entry.StartDate, entry.NextDueDate, entry.Frequency);

        await db.SaveChangesAsync();
    }

    /// <summary>Stops an entry. Transactions already recorded stay.</summary>
    public async Task DeleteAsync(Guid id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var entry = await db.RecurringEntries.FindAsync(id);

        if (entry is null)
            return;

        db.RecurringEntries.Remove(entry);
        await db.SaveChangesAsync();
    }

    /// <summary>The first occurrence after <paramref name="current"/>.</summary>
    internal static DateTime NextAfter(
        DateTime start, DateTime current, RecurrenceFrequency frequency)
    {
        if (frequency == RecurrenceFrequency.Weekly)
            return current.Date.AddDays(7);

        // Count months from the start so a 31st stays the 31st (or the
        // month's last day) instead of drifting to the 28th.
        var months = (current.Year - start.Year) * 12
            + current.Month - start.Month + 1;

        return start.Date.AddMonths(months);
    }

    // A method deactivated since the entry was set up is simply left off.
    private static async Task<Guid?> ActiveMethodOrNullAsync(
        FinanceDbContext db, Guid? methodId) =>
        methodId is Guid id &&
        await db.PaymentMethods.AnyAsync(m => m.Id == id && m.IsActive)
            ? id
            : null;

    private async Task<List<RecurringRow>> LoadRowsAsync(DateTime? dueBy)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var query = db.RecurringEntries.AsNoTracking().Where(e => e.IsActive);

        if (dueBy is DateTime limit)
        {
            var until = limit.AddDays(1);
            query = query.Where(e => e.NextDueDate < until);
        }

        var entries = await query.OrderBy(e => e.NextDueDate).ToListAsync();

        var categories = await db.Categories
            .AsNoTracking()
            .ToDictionaryAsync(c => c.Id, c => c.Name);

        return entries.Select(e => new RecurringRow(
            e.Id,
            string.IsNullOrWhiteSpace(e.Description)
                ? categories.GetValueOrDefault(e.CategoryId, "Uncategorised")
                : e.Description,
            categories.GetValueOrDefault(e.CategoryId, "Uncategorised"),
            e.Kind,
            e.Amount,
            e.Frequency,
            e.NextDueDate,
            e.OrganizationId.HasValue)).ToList();
    }
}

public sealed record RecurringRow(
    Guid Id,
    string Title,
    string Category,
    TransactionKind Kind,
    long Amount,
    RecurrenceFrequency Frequency,
    DateTime NextDueDate,
    bool IsExternallyFunded)
{
    public bool IsIncome => Kind == TransactionKind.Income;

    public string AmountText =>
        (IsIncome ? "+ " : "- ") + Money.Format(Amount);

    public string Summary => $"{Category}  ·  {FrequencyText}  ·  {DueText}";

    public string FrequencyText =>
        Frequency == RecurrenceFrequency.Weekly ? "Every week" : "Every month";

    public string DueText => NextDueDate.Date == DateTime.Today
        ? "Due today"
        : NextDueDate.Date < DateTime.Today
            ? $"Due since {NextDueDate:dd MMM}"
            : $"Next {NextDueDate:dd MMM yyyy}";
}
