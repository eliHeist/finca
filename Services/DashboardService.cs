using FinanceTracker.Data;
using FinanceTracker.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Services;

public sealed class DashboardService(
    IDbContextFactory<FinanceDbContext> dbFactory)
{
    public Task<List<RecentTransaction>> GetRecentAsync() =>
        GetTransactionsAsync(limit: 10);

    public async Task<List<RecentTransaction>> GetTransactionsAsync(
        TransactionFilter? filter = null,
        int? limit = null)
    {
        filter ??= TransactionFilter.None;

        await using var db = await dbFactory.CreateDbContextAsync();

        var query = db.Transactions
            .AsNoTracking()
            .Where(t => t.IsPosted && !t.IsExternalFundingOffset);

        if (filter.Kind is TransactionKind kind)
            query = query.Where(t => t.Kind == kind);

        if (filter.From is DateTime from)
            query = query.Where(t => t.OccurredAt >= from.Date);

        // End date is inclusive, like reports.
        if (filter.To is DateTime to)
        {
            var until = to.Date.AddDays(1);
            query = query.Where(t => t.OccurredAt < until);
        }

        if (filter.PaymentMethodId is Guid methodId)
            query = query.Where(t => t.PaymentMethodId == methodId);

        var ordered = query
            .OrderByDescending(t => t.OccurredAt)
            .ThenByDescending(t => t.CreatedAtUtc);

        // Text search also matches category and source names, so it is
        // applied after the names are looked up; limit only without it.
        var search = filter.Search?.Trim();
        var hasSearch = !string.IsNullOrEmpty(search);

        var transactions = limit.HasValue && !hasSearch
            ? await ordered.Take(limit.Value).ToListAsync()
            : await ordered.ToListAsync();

        // Inactive categories, sources and methods still label old rows.
        var categories = await db.Categories
            .AsNoTracking()
            .ToDictionaryAsync(c => c.Id, c => c.Name);

        var organizations = await db.Organizations
            .AsNoTracking()
            .ToDictionaryAsync(o => o.Id, o => o.Name);

        var methods = await db.PaymentMethods
            .AsNoTracking()
            .ToDictionaryAsync(m => m.Id, m => m.Name);

        var rows = transactions.Select(t =>
        {
            var category = t.CategoryId is Guid categoryId &&
                categories.TryGetValue(categoryId, out var categoryName)
                    ? categoryName
                    : t.Kind.ToString();

            var source = t.OrganizationId is Guid organizationId &&
                organizations.TryGetValue(organizationId, out var sourceName)
                    ? sourceName
                    : string.Empty;

            var method = t.PaymentMethodId is Guid id &&
                methods.TryGetValue(id, out var methodName)
                    ? methodName
                    : string.Empty;

            var isExternallyFunded =
                t.Kind == TransactionKind.Expense &&
                t.OrganizationId.HasValue;

            return new RecentTransaction(
                t.Id,
                string.IsNullOrWhiteSpace(t.Description)
                    ? category
                    : t.Description,
                category,
                t.Kind.ToString(),
                t.Amount,
                t.OccurredAt,
                source,
                isExternallyFunded,
                method);
        });

        if (hasSearch)
        {
            rows = rows.Where(r =>
                Contains(r.Title, search!) ||
                Contains(r.Category, search!) ||
                Contains(r.SourceName, search!) ||
                Contains(r.PaymentMethod, search!) ||
                r.Amount.ToString().Contains(search!.Replace(",", "")));

            if (limit.HasValue)
                rows = rows.Take(limit.Value);
        }

        return rows.ToList();
    }

    private static bool Contains(string text, string search) =>
        text.Contains(search, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Narrows the transaction list; null parts match everything.</summary>
public sealed record TransactionFilter(
    string? Search = null,
    TransactionKind? Kind = null,
    DateTime? From = null,
    DateTime? To = null,
    Guid? PaymentMethodId = null)
{
    public static TransactionFilter None { get; } = new();

    public bool IsEmpty => this == None || (
        string.IsNullOrWhiteSpace(Search) &&
        Kind is null && From is null && To is null &&
        PaymentMethodId is null);
}

public sealed record RecentTransaction(
    Guid Id,
    string Title,
    string Category,
    string Kind,
    long Amount,
    DateTime OccurredAt,
    string SourceName,
    bool IsExternallyFunded,
    string PaymentMethod = "",
    bool HasReceipt = false)
{
    public bool HasPaymentMethod => !string.IsNullOrEmpty(PaymentMethod);

    // Owed by an organisation, not money yet (see AllowanceService).
    public bool IsAllowance => Kind == nameof(TransactionKind.Allowance);

    // "Employer · Mobile Money": who paid and how, whichever are set.
    public string Details => string.Join(" · ",
        new[] { SourceName, PaymentMethod, HasReceipt ? "Receipt" : string.Empty }
            .Where(s => !string.IsNullOrEmpty(s)));
}
