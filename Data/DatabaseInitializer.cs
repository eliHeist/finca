using FinanceTracker.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Data;

public sealed class DatabaseInitializer(
    IDbContextFactory<FinanceDbContext> dbFactory)
{
    public async Task InitializeAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var created = await db.Database.EnsureCreatedAsync();

        // A new database already matches the current model; an existing
        // one may predate later schema/data changes and needs upgrading.
        if (created)
            await SchemaUpgrader.StampLatestAsync(db);
        else
            await SchemaUpgrader.UpgradeAsync(db);

        if (await db.Accounts.AnyAsync())
            return;

        var employer = new Organization
        {
            Name = "My Employer"
        };

        db.Organizations.Add(employer);

        db.Accounts.AddRange(
            new Account
            {
                Name = "Personal",
                Type = AccountType.Personal
            },
            new Account
            {
                Name = "External",
                Type = AccountType.External,
                OrganizationId = employer.Id
            }
        );

        await db.SaveChangesAsync();
    }
}
