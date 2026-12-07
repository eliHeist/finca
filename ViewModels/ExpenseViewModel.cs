using CommunityToolkit.Mvvm.ComponentModel;
using FinanceTracker.Data;
using FinanceTracker.Models;
using FinanceTracker.Services;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;

namespace FinanceTracker.ViewModels;

public partial class ExpenseViewModel(
    IDbContextFactory<FinanceDbContext> dbFactory,
    TransactionService transactionService,
    RecurringService recurringService)
    : EntryFormViewModel(dbFactory, transactionService, recurringService)
{
    [ObservableProperty] private bool isExternallyFunded;
    [ObservableProperty] private Organization? selectedSource;

    public ObservableCollection<Organization> Sources { get; } = [];

    protected override TransactionKind Kind => TransactionKind.Expense;

    protected override async Task LoadOptionsAsync(FinanceDbContext db)
    {
        var sourceId = SelectedSource?.Id;

        var sources = await db.Organizations
            .AsNoTracking()
            .Where(o => o.IsActive)
            .OrderBy(o => o.Name)
            .ToListAsync();

        Sources.Clear();
        foreach (var source in sources)
            Sources.Add(source);

        SelectedSource = Sources.FirstOrDefault(s => s.Id == sourceId)
            ?? Sources.FirstOrDefault();
    }

    protected override void ApplyTemplate(TransactionTemplate template)
    {
        var source = Sources.FirstOrDefault(s => s.Id == template.ExternalSourceId);

        // A copy of an expense from a since-deactivated source is personal.
        IsExternallyFunded = source is not null;
        if (source is not null)
            SelectedSource = source;
    }

    protected override string? Validate() =>
        IsExternallyFunded && SelectedSource is null
            ? "Choose the external funding source."
            : null;

    protected override Guid? ExternalSourceId =>
        IsExternallyFunded ? SelectedSource?.Id : null;

    protected override void Reset() => IsExternallyFunded = false;

    protected override Task RecordAsync(long amount, Guid categoryId, Guid? paymentMethodId) =>
        Transactions.RecordExpenseAsync(
            amount: amount,
            categoryId: categoryId,
            description: Description.Trim(),
            occurredAt: OccurredAt,
            externallyFunded: IsExternallyFunded,
            externalSourceId: ExternalSourceId,
            paymentMethodId: paymentMethodId);
}
