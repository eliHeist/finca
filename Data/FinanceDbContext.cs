using FinanceTracker.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Data;

public sealed class FinanceDbContext(
    DbContextOptions<FinanceDbContext> options
) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<FinanceTransaction> Transactions =>
        Set<FinanceTransaction>();

    public DbSet<LedgerEntry> LedgerEntries =>
        Set<LedgerEntry>();

    public DbSet<AllowancePolicy> AllowancePolicies =>
        Set<AllowancePolicy>();

    // Project tables are also created by SchemaUpgrader step 2 for
    // databases that existed before projects were added; keep in sync.
    public DbSet<Project> Projects => Set<Project>();

    public DbSet<ProjectGroup> ProjectGroups => Set<ProjectGroup>();

    public DbSet<ProjectItem> ProjectItems => Set<ProjectItem>();

    public DbSet<ProjectItemCharge> ProjectItemCharges =>
        Set<ProjectItemCharge>();

    // Also created by SchemaUpgrader step 3; keep in sync.
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();

    public DbSet<RecurringEntry> RecurringEntries => Set<RecurringEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ProjectGroup>()
            .HasIndex(x => x.ProjectId);

        modelBuilder.Entity<ProjectItem>()
            .HasIndex(x => x.GroupId);

        modelBuilder.Entity<ProjectItem>()
            .HasIndex(x => x.ExpenseTransactionId);

        modelBuilder.Entity<ProjectItemCharge>()
            .HasIndex(x => x.ItemId);

        modelBuilder.Entity<Account>()
            .HasKey(x => x.Id);

        modelBuilder.Entity<Organization>()
            .HasKey(x => x.Id);

        modelBuilder.Entity<Category>()
            .HasKey(x => x.Id);

        modelBuilder.Entity<FinanceTransaction>()
            .HasKey(x => x.Id);

        modelBuilder.Entity<LedgerEntry>()
            .HasKey(x => x.Id);

        modelBuilder.Entity<AllowancePolicy>()
            .HasKey(x => x.Id);

        modelBuilder.Entity<Account>()
            .HasIndex(x => x.Name);

        modelBuilder.Entity<FinanceTransaction>()
            .HasIndex(x => x.OccurredAt);

        modelBuilder.Entity<LedgerEntry>()
            .HasIndex(x => new
            {
                x.AccountId,
                x.CreatedAtUtc
            });

        modelBuilder.Entity<LedgerEntry>()
            .HasIndex(x => x.TransactionId);

        modelBuilder.Entity<FinanceTransaction>()
            .HasIndex(x => x.RelatedTransactionId);

        modelBuilder.Entity<FinanceTransaction>()
            .HasIndex(x => x.PaymentMethodId);

        modelBuilder.Entity<RecurringEntry>()
            .HasIndex(x => x.NextDueDate);
    }
}
