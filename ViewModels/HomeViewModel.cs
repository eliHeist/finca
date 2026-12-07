using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceTracker.Services;
using System.Collections.ObjectModel;

namespace FinanceTracker.ViewModels;

public partial class HomeViewModel(
    ReportService reportService,
    DashboardService dashboardService,
    RecurringService recurringService,
    AllowanceService allowanceService) : ObservableObject
{
    [ObservableProperty]
    private string totalFunds = "UGX 0";

    [ObservableProperty]
    private string genuineIncome = "UGX 0";

    [ObservableProperty]
    private string personalExpenses = "UGX 0";

    [ObservableProperty]
    private string externalExpenses = "UGX 0";

    [ObservableProperty]
    private string personalNet = "UGX 0";

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    public ObservableCollection<RecentTransaction> RecentTransactions { get; } = [];

    public ObservableCollection<RecurringRow> DueEntries { get; } = [];

    public ObservableCollection<BudgetRow> Budgets { get; } = [];

    [ObservableProperty]
    private bool hasDue;

    [ObservableProperty]
    private bool hasBudgets;

    [ObservableProperty]
    private bool hasOwed;

    [ObservableProperty]
    private string owedText = string.Empty;

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsBusy)
            return;

        try
        {
            IsBusy = true;
            ErrorMessage = string.Empty;

            var today = DateTime.Today;
            var start = new DateTime(today.Year, today.Month, 1);

            var report = await reportService.GetReportAsync(start, today);
            var recent = await dashboardService.GetRecentAsync();
            var due = await recurringService.GetDueAsync(today);
            var budgets = await reportService.GetBudgetsAsync(today);
            var owed = await allowanceService.GetTotalOutstandingAsync();

            TotalFunds = Money.Format(report.TotalFunds);
            GenuineIncome = Money.Format(report.GenuineIncome);
            PersonalExpenses = Money.Format(report.PersonalExpenses);
            ExternalExpenses = Money.Format(report.ExternalExpenses);
            PersonalNet = Money.Format(report.PersonalNet);

            RecentTransactions.Clear();

            foreach (var transaction in recent)
                RecentTransactions.Add(transaction);

            DueEntries.Clear();
            foreach (var entry in due)
                DueEntries.Add(entry);
            HasDue = DueEntries.Count > 0;

            Budgets.Clear();
            foreach (var budget in budgets)
                Budgets.Add(budget);
            HasBudgets = Budgets.Count > 0;

            OwedText = Money.Format(owed);
            HasOwed = owed > 0;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Unable to load dashboard: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task RecordDueAsync(RecurringRow entry, long amount) =>
        RunAsync(() => recurringService.RecordAsync(entry.Id, amount));

    public Task SkipDueAsync(RecurringRow entry) =>
        RunAsync(() => recurringService.SkipAsync(entry.Id));

    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            ErrorMessage = string.Empty;
            await action();
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            return;
        }

        await LoadAsync();
    }
}
