using FinanceTracker.Services;
using System.Globalization;
using FinanceTracker.ViewModels;

namespace FinanceTracker.Pages;

public partial class HomePage : ContentPage
{
    private readonly HomeViewModel _viewModel;

    public HomePage(HomeViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }

    private async void OnAddIncomeClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(IncomePage));
    }

    private async void OnAddExpenseClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(ExpensePage));
    }

    private async void OnRecordDueClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: RecurringRow entry })
            return;

        // Confirms the entry and lets this occurrence's amount differ.
        var text = await DisplayPromptAsync(
            $"Record {entry.Title}",
            $"Amount in UGX for {entry.NextDueDate:dd MMM yyyy}:",
            "Record",
            "Cancel",
            initialValue: entry.Amount.ToString(CultureInfo.InvariantCulture),
            keyboard: Keyboard.Numeric);

        if (text is null)
            return;

        if (!long.TryParse(text, NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var amount) ||
            amount <= 0)
        {
            await DisplayAlertAsync("Invalid amount", "Enter a whole amount in UGX.", "OK");
            return;
        }

        await _viewModel.RecordDueAsync(entry, amount);
    }

    private async void OnSkipDueClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: RecurringRow entry })
            return;

        var confirmed = await DisplayAlertAsync(
            "Skip this time",
            $"Skip '{entry.Title}' due {entry.NextDueDate:dd MMM}? Nothing is recorded; it will come up again next time.",
            "Skip",
            "Cancel");

        if (confirmed)
            await _viewModel.SkipDueAsync(entry);
    }

    private async void OnOwedTapped(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(AllowancesPage));
    }

    private async void OnViewAllTransactionsClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(TransactionsPage));
    }
}
