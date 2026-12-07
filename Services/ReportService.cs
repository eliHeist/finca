
using FinanceTracker.Data;
using FinanceTracker.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Services;

public sealed class ReportService(
    IDbContextFactory<FinanceDbContext> dbFactory)
{
    public async Task<FinanceReport> GetReportAsync(
        DateTime startDate,
        DateTime endDate)
    {
        if (startDate.Date > endDate.Date)
        {
            throw new ArgumentException(
                "Start date must be on or before end date.");
        }

        await using var db = await dbFactory.CreateDbContextAsync();

        var from = startDate.Date;
        var until = endDate.Date.AddDays(1);

        var transactions = await db.Transactions
            .AsNoTracking()
            .Where(t =>
                t.IsPosted &&
                t.OccurredAt >= from &&
                t.OccurredAt < until)
            .ToListAsync();

        // Include inactive accounts for historical reports.
        var accounts = await db.Accounts
            .AsNoTracking()
            .ToListAsync();

        var personalAccountIds = accounts
            .Where(a => a.Type == AccountType.Personal)
            .Select(a => a.Id)
            .ToHashSet();

        var externalAccountIds = accounts
            .Where(a => a.Type == AccountType.External)
            .Select(a => a.Id)
            .ToHashSet();

        // Include inactive categories for historical reports.
        var categories = await db.Categories
            .AsNoTracking()
            .ToDictionaryAsync(c => c.Id, c => c.Name);

        var sources = await db.Organizations
            .AsNoTracking()
            .ToDictionaryAsync(o => o.Id, o => o.Name);

        // Genuine income credited to Personal accounts.
        var genuineIncomeTransactions = transactions
            .Where(t =>
                t.Kind == TransactionKind.Income &&
                !t.IsExternalFundingOffset &&
                t.DestinationAccountId.HasValue &&
                personalAccountIds.Contains(
                    t.DestinationAccountId.Value))
            .ToList();

        var genuineIncome = genuineIncomeTransactions
            .Sum(t => t.Amount);

        // Personal expenses.
        var personalExpenseTransactions = transactions
            .Where(t =>
                t.Kind == TransactionKind.Expense &&
                t.SourceAccountId.HasValue &&
                personalAccountIds.Contains(t.SourceAccountId.Value))
            .ToList();

        var personalExpenses = personalExpenseTransactions
            .Sum(t => t.Amount);

        // Employer-funded expenses.
        var externalExpenseTransactions = transactions
            .Where(t =>
                t.Kind == TransactionKind.Expense &&
                t.SourceAccountId.HasValue &&
                externalAccountIds.Contains(t.SourceAccountId.Value))
            .ToList();

        var externalFunding = externalExpenseTransactions
            .GroupBy(t => t.OrganizationId)
            .Select(group => new ExternalFundingRow(
                group.Key is Guid sourceId &&
                sources.TryGetValue(sourceId, out var name)
                    ? name
                    : "Unspecified source",
                group.Sum(t => t.Amount)))
            .OrderByDescending(row => row.Amount)
            .ToList();

        var externalExpenses = externalFunding.Sum(row => row.Amount);

        // Expense breakdown by category.
        var allExpenseTransactions = personalExpenseTransactions
            .Concat(externalExpenseTransactions)
            .ToList();

        var totalExpenses = personalExpenses + externalExpenses;

        var expenseCategories = allExpenseTransactions
            .GroupBy(t => t.CategoryId)
            .Select(group =>
            {
                var personalAmount = group
                    .Where(t =>
                        t.SourceAccountId.HasValue &&
                        personalAccountIds.Contains(
                            t.SourceAccountId.Value))
                    .Sum(t => t.Amount);

                var employerAmount = group
                    .Where(t =>
                        t.SourceAccountId.HasValue &&
                        externalAccountIds.Contains(
                            t.SourceAccountId.Value))
                    .Sum(t => t.Amount);

                var totalAmount = personalAmount + employerAmount;

                return new ExpenseCategoryRow(
                    GetCategoryName(group.Key, categories),
                    personalAmount,
                    employerAmount,
                    totalAmount,
                    CalculatePercentage(totalAmount, totalExpenses));
            })
            .OrderByDescending(row => row.TotalAmount)
            .ToList();

        // Genuine income breakdown by category.
        var incomeCategories = genuineIncomeTransactions
            .GroupBy(t => t.CategoryId)
            .Select(group =>
            {
                var amount = group.Sum(t => t.Amount);

                return new IncomeCategoryRow(
                    GetCategoryName(group.Key, categories),
                    amount,
                    CalculatePercentage(amount, genuineIncome));
            })
            .OrderByDescending(row => row.Amount)
            .ToList();

        return new FinanceReport(
            from,
            endDate.Date,
            genuineIncome,
            personalExpenses,
            externalExpenses,
            genuineIncome + externalExpenses,
            externalFunding,
            expenseCategories,
            incomeCategories);
    }

    /// <summary>
    /// Month-by-month totals for the <paramref name="months"/> months ending
    /// with the one containing <paramref name="today"/> (oldest first). The
    /// current month runs to today. Each month uses <see cref="GetReportAsync"/>
    /// so the figures always match the report.
    /// </summary>
    public async Task<List<MonthTrend>> GetMonthlyTrendAsync(DateTime today, int months = 6)
    {
        var trend = new List<MonthTrend>(months);
        var first = new DateTime(today.Year, today.Month, 1).AddMonths(-(months - 1));

        for (var i = 0; i < months; i++)
        {
            var start = first.AddMonths(i);
            var end = i == months - 1 ? today.Date : start.AddMonths(1).AddDays(-1);
            var report = await GetReportAsync(start, end);

            trend.Add(new MonthTrend(
                start,
                report.GenuineIncome,
                report.PersonalExpenses,
                report.ExternalExpenses));
        }

        return trend;
    }

    /// <summary>
    /// Budgeted expense categories with what was spent on them from the
    /// personal account in the month containing <paramref name="day"/>,
    /// up to and including that day. Externally funded spending does not
    /// use up a budget.
    /// </summary>
    public async Task<List<BudgetRow>> GetBudgetsAsync(DateTime day)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var budgeted = await db.Categories
            .AsNoTracking()
            .Where(c =>
                c.IsActive &&
                c.Kind == TransactionKind.Expense &&
                c.MonthlyBudget != null &&
                c.MonthlyBudget > 0)
            .OrderBy(c => c.Name)
            .ToListAsync();

        if (budgeted.Count == 0)
            return [];

        var from = new DateTime(day.Year, day.Month, 1);
        var until = day.Date.AddDays(1);

        var personalIds = await db.Accounts
            .Where(a => a.Type == AccountType.Personal)
            .Select(a => a.Id)
            .ToListAsync();

        var ids = budgeted.Select(c => c.Id).ToList();

        var spent = await db.Transactions
            .Where(t =>
                t.IsPosted &&
                t.Kind == TransactionKind.Expense &&
                t.OccurredAt >= from &&
                t.OccurredAt < until &&
                t.SourceAccountId != null &&
                personalIds.Contains(t.SourceAccountId.Value) &&
                t.CategoryId != null &&
                ids.Contains(t.CategoryId.Value))
            .GroupBy(t => t.CategoryId!.Value)
            .Select(g => new { g.Key, Total = g.Sum(t => t.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Total);

        return budgeted
            .Select(c => new BudgetRow(
                c.Id,
                c.Name,
                c.MonthlyBudget!.Value,
                spent.GetValueOrDefault(c.Id)))
            .OrderByDescending(b => b.Progress)
            .ToList();
    }

    private static string GetCategoryName(
        Guid? categoryId,
        Dictionary<Guid, string> categories)
    {
        if (categoryId.HasValue &&
            categories.TryGetValue(categoryId.Value, out var name))
        {
            return name;
        }

        return "Uncategorised";
    }

    private static double CalculatePercentage(
        long amount,
        long total)
    {
        return total == 0
            ? 0
            : amount * 100d / total;
    }
}

public sealed record MonthTrend(
    DateTime Month,
    long Income,
    long PersonalExpenses,
    long ExternalExpenses)
{
    public long Net => Income - PersonalExpenses;
}

public sealed record BudgetRow(
    Guid CategoryId,
    string CategoryName,
    long Budget,
    long Spent)
{
    public long Remaining => Budget - Spent;

    public bool IsOver => Spent > Budget;

    // 0..1 for a ProgressBar; over budget shows full.
    public double Progress => Budget <= 0 ? 0 : Math.Min(1d, (double)Spent / Budget);

    public string SpentText => $"{Money.Format(Spent)} of {Money.Format(Budget)}";

    public string RemainingText => IsOver
        ? $"{Money.Format(-Remaining)} over"
        : $"{Money.Format(Remaining)} left";
}

public sealed record ExternalFundingRow(
    string SourceName,
    long Amount);

public sealed record ExpenseCategoryRow(
    string CategoryName,
    long PersonalAmount,
    long EmployerAmount,
    long TotalAmount,
    double Percentage);

public sealed record IncomeCategoryRow(
    string CategoryName,
    long Amount,
    double Percentage);

public sealed record FinanceReport(
    DateTime StartDate,
    DateTime EndDate,
    long GenuineIncome,
    long PersonalExpenses,
    long ExternalExpenses,
    long TotalFunds,
    List<ExternalFundingRow> ExternalFunding,
    List<ExpenseCategoryRow> ExpenseCategories,
    List<IncomeCategoryRow> IncomeCategories)
{
    public long PersonalNet => GenuineIncome - PersonalExpenses;
}
