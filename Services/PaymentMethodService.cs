using FinanceTracker.Data;
using FinanceTracker.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Services;

/// <summary>Cash, mobile money, bank... labels for transactions.</summary>
public sealed class PaymentMethodService(
    IDbContextFactory<FinanceDbContext> dbFactory)
{
    public async Task<List<PaymentMethod>> GetAllAsync(bool activeOnly = false)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        return await db.PaymentMethods
            .AsNoTracking()
            .Where(m => !activeOnly || m.IsActive)
            .OrderBy(m => m.SortOrder)
            .ThenBy(m => m.Name)
            .ToListAsync();
    }

    public async Task CreateAsync(string name)
    {
        name = ValidateName(name);

        await using var db = await dbFactory.CreateDbContextAsync();
        await EnsureUniqueAsync(db, name, null);

        var nextOrder = await db.PaymentMethods.AnyAsync()
            ? await db.PaymentMethods.MaxAsync(m => m.SortOrder) + 1
            : 0;

        db.PaymentMethods.Add(new PaymentMethod
        {
            Name = name,
            SortOrder = nextOrder
        });

        await db.SaveChangesAsync();
    }

    public async Task RenameAsync(Guid id, string name)
    {
        name = ValidateName(name);

        await using var db = await dbFactory.CreateDbContextAsync();

        var method = await db.PaymentMethods.FindAsync(id)
            ?? throw new InvalidOperationException("Payment method not found.");

        await EnsureUniqueAsync(db, name, id);

        method.Name = name;
        await db.SaveChangesAsync();
    }

    // Deactivated, never deleted: old transactions keep their label.
    public async Task SetActiveAsync(Guid id, bool isActive)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var method = await db.PaymentMethods.FindAsync(id)
            ?? throw new InvalidOperationException("Payment method not found.");

        method.IsActive = isActive;
        await db.SaveChangesAsync();
    }

    private static async Task EnsureUniqueAsync(
        FinanceDbContext db, string name, Guid? exceptId)
    {
        if (await db.PaymentMethods.AnyAsync(m =>
                m.Id != exceptId &&
                m.Name.ToLower() == name.ToLower()))
        {
            throw new InvalidOperationException(
                "A payment method with this name already exists.");
        }
    }

    private static string ValidateName(string name)
    {
        name = name.Trim();

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Payment method name is required.");

        if (name.Length > 60)
            throw new ArgumentException(
                "Payment method name cannot exceed 60 characters.");

        return name;
    }
}
