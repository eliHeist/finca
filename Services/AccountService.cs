
using FinanceTracker.Data;
using FinanceTracker.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Services;

public sealed class AccountService(
    IDbContextFactory<FinanceDbContext> dbFactory)
{
    public async Task<List<AccountBalance>> GetBalancesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var accounts = await db.Accounts
            .AsNoTracking()
            .OrderBy(a => a.Type)
            .ToListAsync();

        var posted = db.Transactions.Where(t => t.IsPosted);

        // Sums are computed by SQLite, not by loading every row.
        var incomeByAccount = await posted
            .Where(t =>
                t.Kind == TransactionKind.Income &&
                !t.IsExternalFundingOffset &&
                t.DestinationAccountId != null)
            .GroupBy(t => t.DestinationAccountId!.Value)
            .Select(g => new { g.Key, Total = g.Sum(t => t.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Total);

        var expensesByAccount = await posted
            .Where(t =>
                t.Kind == TransactionKind.Expense &&
                t.SourceAccountId != null)
            .GroupBy(t => t.SourceAccountId!.Value)
            .Select(g => new { g.Key, Total = g.Sum(t => t.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Total);

        var results = new List<AccountBalance>();

        foreach (var account in accounts)
        {
            var expenses = expensesByAccount.GetValueOrDefault(account.Id);

            // Personal shows what is left; External shows what it has covered.
            var amount = account.Type == AccountType.Personal
                ? incomeByAccount.GetValueOrDefault(account.Id) - expenses
                : expenses;

            results.Add(new AccountBalance(
                account.Id,
                account.Name,
                account.Type,
                account.IsActive,
                amount));
        }

        return results;
    }

    public async Task RenameAsync(Guid id, string name)
    {
        name = name.Trim();

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Account name is required.");

        await using var db = await dbFactory.CreateDbContextAsync();

        var account = await db.Accounts.FindAsync(id)
            ?? throw new InvalidOperationException("Account not found.");

        if (await db.Accounts.AnyAsync(a =>
            a.Id != id &&
            a.Name.ToLower() == name.ToLower()))
        {
            throw new InvalidOperationException(
                "An account with this name already exists.");
        }

        account.Name = name;
        await db.SaveChangesAsync();
    }

    public async Task SetActiveAsync(Guid id, bool isActive)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var account = await db.Accounts.FindAsync(id)
            ?? throw new InvalidOperationException("Account not found.");

        account.IsActive = isActive;
        await db.SaveChangesAsync();
    }
}

public sealed record AccountBalance(
    Guid Id,
    string Name,
    AccountType Type,
    bool IsActive,
    long Balance);
