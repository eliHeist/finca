using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceTracker.Models;
using FinanceTracker.Services;
using System.Collections.ObjectModel;

namespace FinanceTracker.ViewModels;

public partial class TransactionsViewModel(
    DashboardService dashboardService,
    TransactionService transactionService,
    PaymentMethodService paymentMethodService,
    ReceiptService receiptService) : ObservableObject
{
    private CancellationTokenSource? _searchDelay;
    private bool _reloadQueued;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private string summary = string.Empty;

    [ObservableProperty]
    private string kindLabel = "All types";

    [ObservableProperty]
    private string periodLabel = "All time";

    [ObservableProperty]
    private string methodLabel = "Any method";

    [ObservableProperty]
    private bool hasFilters;

    private TransactionKind? _kind;
    private TransactionPeriod _period = TransactionPeriod.AllTime;
    private Guid? _methodId;

    public ObservableCollection<RecentTransaction> Transactions { get; } = [];

    public static IReadOnlyList<(TransactionPeriod Period, string Label)> Periods { get; } =
    [
        (TransactionPeriod.AllTime, "All time"),
        (TransactionPeriod.ThisMonth, "This month"),
        (TransactionPeriod.LastMonth, "Last month"),
        (TransactionPeriod.Last90Days, "Last 90 days"),
        (TransactionPeriod.ThisYear, "This year"),
    ];

    public Task<List<PaymentMethod>> GetPaymentMethodsAsync() =>
        paymentMethodService.GetAllAsync();

    // Wait for a pause in typing before searching.
    partial void OnSearchTextChanged(string value)
    {
        _searchDelay?.Cancel();
        _searchDelay = new CancellationTokenSource();
        var token = _searchDelay.Token;

        Task.Delay(350, token).ContinueWith(
            async _ => await LoadAsync(),
            token,
            TaskContinuationOptions.OnlyOnRanToCompletion,
            TaskScheduler.FromCurrentSynchronizationContext());
    }

    public Task SetKindAsync(TransactionKind? kind)
    {
        _kind = kind;
        KindLabel = kind switch
        {
            TransactionKind.Income => "Income",
            TransactionKind.Expense => "Expenses",
            TransactionKind.Allowance => "Allowances owed",
            _ => "All types"
        };
        return LoadAsync();
    }

    public Task SetPeriodAsync(TransactionPeriod period)
    {
        _period = period;
        PeriodLabel = Periods.First(p => p.Period == period).Label;
        return LoadAsync();
    }

    public Task SetMethodAsync(Guid? methodId, string label)
    {
        _methodId = methodId;
        MethodLabel = methodId is null ? "Any method" : label;
        return LoadAsync();
    }

    [RelayCommand]
    public Task ClearFiltersAsync()
    {
        _kind = null;
        _period = TransactionPeriod.AllTime;
        _methodId = null;
        KindLabel = "All types";
        PeriodLabel = "All time";
        MethodLabel = "Any method";

        if (SearchText.Length > 0)
            SearchText = string.Empty; // reloads after the search delay

        return LoadAsync();
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        // A filter changed while loading: load again once this one ends.
        if (IsBusy)
        {
            _reloadQueued = true;
            return;
        }

        try
        {
            IsBusy = true;
            ErrorMessage = string.Empty;

            do
            {
                _reloadQueued = false;

                var filter = BuildFilter();
                var items = await dashboardService.GetTransactionsAsync(filter);

                Transactions.Clear();

                foreach (var item in items)
                    Transactions.Add(receiptService.Has(item.Id) ? item with { HasReceipt = true } : item);

                HasFilters = !filter.IsEmpty;
                Summary = BuildSummary(items, HasFilters);
            }
            while (_reloadQueued);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Unable to load transactions: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task DeleteAsync(RecentTransaction? item)
    {
        if (item is null || IsBusy)
            return;

        try
        {
            IsBusy = true;
            ErrorMessage = string.Empty;

            await transactionService.DeleteTransactionAsync(item.Id);
            receiptService.Delete(item.Id);
            Transactions.Remove(item);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Unable to delete transaction: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task AttachReceiptAsync(RecentTransaction item, FileResult photo)
    {
        try
        {
            ErrorMessage = string.Empty;
            await receiptService.SaveAsync(item.Id, photo);
            Replace(item, item with { HasReceipt = true });
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Unable to save the receipt: {ex.Message}";
        }
    }

    public void RemoveReceipt(RecentTransaction item)
    {
        receiptService.Delete(item.Id);
        Replace(item, item with { HasReceipt = false });
    }

    private void Replace(RecentTransaction old, RecentTransaction updated)
    {
        var index = Transactions.IndexOf(old);
        if (index >= 0)
            Transactions[index] = updated;
    }

    private TransactionFilter BuildFilter()
    {
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);

        (DateTime? from, DateTime? to) = _period switch
        {
            TransactionPeriod.ThisMonth => (monthStart, today),
            TransactionPeriod.LastMonth => (monthStart.AddMonths(-1), monthStart.AddDays(-1)),
            TransactionPeriod.Last90Days => (today.AddDays(-89), today),
            TransactionPeriod.ThisYear => (new DateTime(today.Year, 1, 1), today),
            _ => ((DateTime?)null, (DateTime?)null)
        };

        return new TransactionFilter(
            string.IsNullOrWhiteSpace(SearchText) ? null : SearchText,
            _kind,
            from,
            to,
            _methodId);
    }

    private static string BuildSummary(List<RecentTransaction> items, bool filtered)
    {
        if (items.Count == 0)
            return string.Empty;

        var income = items.Where(i => i.Kind == nameof(TransactionKind.Income)).Sum(i => i.Amount);
        var spent = items.Where(i => i.Kind == nameof(TransactionKind.Expense)).Sum(i => i.Amount);
        var count = items.Count == 1 ? "1 transaction" : $"{items.Count} transactions";

        return filtered
            ? $"{count}  ·  In {Money.Format(income)}  ·  Out {Money.Format(spent)}"
            : count;
    }

    public static string FormatAmount(long amount) => Money.Format(amount);
}

public enum TransactionPeriod
{
    AllTime,
    ThisMonth,
    LastMonth,
    Last90Days,
    ThisYear
}
