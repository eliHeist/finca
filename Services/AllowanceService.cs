using FinanceTracker.Data;
using FinanceTracker.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Services;

/// <summary>
/// Allowances an organisation owes you (e.g. a daily rate for days
/// worked away) and their settlement.
///
/// - Owed: a posted transaction of kind <see cref="TransactionKind.Allowance"/>
///   with the organisation. It is a claim, not money, so it is never part
///   of income, expense or account totals.
/// - Paid: a normal genuine Income to Personal carrying the organisation's
///   <see cref="FinanceTransaction.OrganizationId"/> (the settlement).
/// - Outstanding = owed - paid. Deleting either row (delete + re-enter)
///   simply changes the balance.
/// </summary>
public sealed class AllowanceService(
    IDbContextFactory<FinanceDbContext> dbFactory)
{
    public async Task<List<AllowanceSummary>> GetSummariesAsync(DateTime today)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var organizations = await db.Organizations
            .AsNoTracking()
            .OrderBy(o => o.Name)
            .ToListAsync();

        var owed = await SumByOrganizationAsync(db, TransactionKind.Allowance);
        var paid = await SumByOrganizationAsync(db, TransactionKind.Income);

        var date = DateOnly.FromDateTime(today);
        var policies = await db.AllowancePolicies
            .AsNoTracking()
            .Where(p => p.IsActive)
            .ToListAsync();

        return organizations
            .Select(o => new AllowanceSummary(
                o.Id,
                o.Name,
                o.IsActive,
                RateOn(policies, o.Id, date),
                owed.GetValueOrDefault(o.Id),
                paid.GetValueOrDefault(o.Id)))
            // Inactive organisations only while something is still open.
            .Where(s => s.IsActive || s.Outstanding != 0)
            .ToList();
    }

    /// <summary>Total still owed by all organisations (for Home).</summary>
    public async Task<long> GetTotalOutstandingAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var owed = await SumByOrganizationAsync(db, TransactionKind.Allowance);
        var paid = await SumByOrganizationAsync(db, TransactionKind.Income);

        // Overpaid organisations do not cancel out what others owe.
        return owed.Sum(o => Math.Max(0, o.Value - paid.GetValueOrDefault(o.Key)));
    }

    /// <summary>
    /// Sets the daily rate from <paramref name="from"/> on. The current
    /// rate ends the day before, so earlier claims keep their old rate.
    /// A rate of 0 just ends the current one.
    /// </summary>
    public async Task SetDailyRateAsync(Guid organizationId, long dailyRate, DateTime from)
    {
        if (dailyRate < 0)
            throw new ArgumentException("Daily rate cannot be negative.");

        await using var db = await dbFactory.CreateDbContextAsync();

        if (!await db.Organizations.AnyAsync(o => o.Id == organizationId))
            throw new InvalidOperationException("Organisation not found.");

        var start = DateOnly.FromDateTime(from);

        var open = await db.AllowancePolicies
            .Where(p =>
                p.OrganizationId == organizationId &&
                p.IsActive &&
                (p.EffectiveUntil == null || p.EffectiveUntil >= start))
            .ToListAsync();

        foreach (var policy in open)
        {
            // A rate starting on the same day (or later) is replaced.
            if (policy.EffectiveFrom >= start)
                policy.IsActive = false;
            else
                policy.EffectiveUntil = start.AddDays(-1);
        }

        if (dailyRate > 0)
        {
            db.AllowancePolicies.Add(new AllowancePolicy
            {
                OrganizationId = organizationId,
                DailyRate = dailyRate,
                EffectiveFrom = start
            });
        }

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Records <paramref name="days"/> days owed at the rate in force on
    /// <paramref name="date"/>.
    /// </summary>
    public async Task<long> AddDaysAsync(
        Guid organizationId, decimal days, DateTime date, string description)
    {
        if (days <= 0)
            throw new ArgumentException("Enter the number of days.");

        await using var db = await dbFactory.CreateDbContextAsync();

        var policies = await db.AllowancePolicies
            .AsNoTracking()
            .Where(p => p.OrganizationId == organizationId && p.IsActive)
            .ToListAsync();

        var rate = RateOn(policies, organizationId, DateOnly.FromDateTime(date))
            ?? throw new InvalidOperationException(
                "Set a daily rate first, or enter an amount instead.");

        var amount = (long)Math.Round(days * rate, MidpointRounding.AwayFromZero);
        var label = days == 1 ? "1 day" : $"{days:0.#} days";

        await AddOwedAsync(db, organizationId, amount, date,
            string.IsNullOrWhiteSpace(description)
                ? $"Allowance: {label}"
                : $"{description.Trim()} ({label})");

        return amount;
    }

    /// <summary>Records an allowance owed as a fixed amount.</summary>
    public async Task AddAmountAsync(
        Guid organizationId, long amount, DateTime date, string description)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        await AddOwedAsync(db, organizationId, amount, date,
            string.IsNullOrWhiteSpace(description) ? "Allowance" : description.Trim());
    }

    /// <summary>
    /// The organisation paid: records genuine income to Personal tagged
    /// with the organisation, which lowers what it still owes.
    /// </summary>
    public async Task RecordPaymentAsync(
        Guid organizationId,
        long amount,
        DateTime date,
        Guid categoryId,
        Guid? paymentMethodId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var organization = await db.Organizations.FindAsync(organizationId)
            ?? throw new InvalidOperationException("Organisation not found.");

        await TransactionService.AddIncomeAsync(
            db,
            amount,
            categoryId,
            $"Allowance paid by {organization.Name}",
            date,
            paymentMethodId,
            organizationId);

        await db.SaveChangesAsync();
    }

    /// <summary>The income category settlements default to.</summary>
    public async Task<Guid?> GetDefaultPaymentCategoryAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var income = await db.Categories
            .AsNoTracking()
            .Where(c => c.IsActive && c.Kind == TransactionKind.Income)
            .OrderBy(c => c.Name)
            .ToListAsync();

        return (income.FirstOrDefault(c =>
                    c.Name.Equals("Allowance", StringComparison.OrdinalIgnoreCase))
                ?? income.FirstOrDefault())?.Id;
    }

    internal static long? RateOn(
        IEnumerable<AllowancePolicy> policies, Guid organizationId, DateOnly date) =>
        policies
            .Where(p =>
                p.IsActive &&
                p.OrganizationId == organizationId &&
                p.EffectiveFrom <= date &&
                (p.EffectiveUntil == null || p.EffectiveUntil >= date))
            .OrderByDescending(p => p.EffectiveFrom)
            .Select(p => (long?)p.DailyRate)
            .FirstOrDefault();

    private static async Task AddOwedAsync(
        FinanceDbContext db, Guid organizationId, long amount, DateTime date, string description)
    {
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(amount), "Amount must be greater than zero.");

        if (!await db.Organizations.AnyAsync(o => o.Id == organizationId && o.IsActive))
            throw new InvalidOperationException("The organisation is unavailable.");

        db.Transactions.Add(new FinanceTransaction
        {
            Kind = TransactionKind.Allowance,
            Amount = amount,
            OccurredAt = date,
            Description = description,
            OrganizationId = organizationId,
            IsPosted = true
        });

        await db.SaveChangesAsync();
    }

    // Owed (Allowance) or paid (Income that is not a funding offset).
    private static Task<Dictionary<Guid, long>> SumByOrganizationAsync(
        FinanceDbContext db, TransactionKind kind) =>
        db.Transactions
            .Where(t =>
                t.IsPosted &&
                t.Kind == kind &&
                !t.IsExternalFundingOffset &&
                t.OrganizationId != null)
            .GroupBy(t => t.OrganizationId!.Value)
            .Select(g => new { g.Key, Total = g.Sum(t => t.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Total);
}

public sealed record AllowanceSummary(
    Guid OrganizationId,
    string Name,
    bool IsActive,
    long? DailyRate,
    long Owed,
    long Paid)
{
    public long Outstanding => Owed - Paid;

    public string OutstandingText => Outstanding >= 0
        ? Money.Format(Outstanding)
        : $"{Money.Format(-Outstanding)} overpaid";

    public string RateText => DailyRate is long rate
        ? $"{Money.Format(rate)} a day"
        : "No daily rate set";

    public string TotalsText => $"Owed {Money.Format(Owed)}  ·  Paid {Money.Format(Paid)}";
}
