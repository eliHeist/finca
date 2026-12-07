using CommunityToolkit.Mvvm.ComponentModel;
using FinanceTracker.Models;
using FinanceTracker.Services;
using System.Collections.ObjectModel;

namespace FinanceTracker.ViewModels;

public partial class AllowancesViewModel(
    AllowanceService allowanceService,
    PaymentMethodService paymentMethodService) : ObservableObject
{
    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private string totalText = string.Empty;

    public ObservableCollection<AllowanceSummary> Summaries { get; } = [];

    public async Task LoadAsync()
    {
        if (IsBusy)
            return;

        try
        {
            IsBusy = true;
            ErrorMessage = string.Empty;

            var summaries = await allowanceService.GetSummariesAsync(DateTime.Today);

            Summaries.Clear();
            foreach (var summary in summaries)
                Summaries.Add(summary);

            var total = await allowanceService.GetTotalOutstandingAsync();
            TotalText = total > 0
                ? $"Owed to you: {Money.Format(total)}"
                : "Nothing outstanding";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Unable to load allowances: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task<List<PaymentMethod>> GetPaymentMethodsAsync() =>
        paymentMethodService.GetAllAsync(activeOnly: true);

    public Task SetRateAsync(AllowanceSummary summary, long rate) =>
        RunAsync(() => allowanceService.SetDailyRateAsync(summary.OrganizationId, rate, DateTime.Today));

    public Task AddDaysAsync(AllowanceSummary summary, decimal days, DateTime date) =>
        RunAsync(() => allowanceService.AddDaysAsync(summary.OrganizationId, days, date, string.Empty));

    public Task AddAmountAsync(AllowanceSummary summary, long amount, string description) =>
        RunAsync(() => allowanceService.AddAmountAsync(summary.OrganizationId, amount, DateTime.Today, description));

    public Task RecordPaymentAsync(AllowanceSummary summary, long amount, Guid? methodId) =>
        RunAsync(async () =>
        {
            var category = await allowanceService.GetDefaultPaymentCategoryAsync()
                ?? throw new InvalidOperationException("Add an income category first.");

            await allowanceService.RecordPaymentAsync(
                summary.OrganizationId, amount, DateTime.Today, category, methodId);
        });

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
