using FinanceTracker.Data;
using FinanceTracker.Models;
using FinanceTracker.Services;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.ViewModels;

public partial class IncomeViewModel(
    IDbContextFactory<FinanceDbContext> dbFactory,
    TransactionService transactionService,
    RecurringService recurringService)
    : EntryFormViewModel(dbFactory, transactionService, recurringService)
{
    protected override TransactionKind Kind => TransactionKind.Income;

    protected override Task RecordAsync(long amount, Guid categoryId, Guid? paymentMethodId) =>
        Transactions.RecordIncomeAsync(
            amount: amount,
            categoryId: categoryId,
            description: Description.Trim(),
            occurredAt: OccurredAt,
            paymentMethodId: paymentMethodId);
}
