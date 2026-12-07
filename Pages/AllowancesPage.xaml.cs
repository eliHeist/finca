using System.Globalization;
using FinanceTracker.Services;
using FinanceTracker.ViewModels;

using CommunityToolkit.Maui.Extensions;

namespace FinanceTracker.Pages;

public partial class AllowancesPage : ContentPage
{
    private readonly AllowancesViewModel _viewModel;

    public AllowancesPage(AllowancesViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }

    private async void OnAddDaysClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: AllowanceSummary summary })
            return;

        if (summary.DailyRate is null)
        {
            await SetRateAsync(summary);
            if (_viewModel.Summaries.FirstOrDefault(s => s.OrganizationId == summary.OrganizationId)
                    is not { DailyRate: not null } updated)
                return;
            summary = updated;
        }

        var text = await DisplayPromptAsync(
            $"Days for {summary.Name}",
            $"How many days? ({summary.RateText}, dated today)",
            "Add",
            "Cancel",
            placeholder: "e.g. 5 or 2.5",
            keyboard: Keyboard.Numeric);

        if (text is null)
            return;

        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var days) || days <= 0)
        {
            await DisplayAlertAsync("Invalid number", "Enter the number of days, e.g. 5 or 2.5.", "OK");
            return;
        }

        await _viewModel.AddDaysAsync(summary, days, DateTime.Today);
    }

    private async void OnRecordPaymentClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: AllowanceSummary summary })
            return;

        var amount = await PromptAmountAsync(
            $"Payment from {summary.Name}",
            "Amount received in UGX (recorded as income today):",
            Math.Max(0, summary.Outstanding));

        if (amount is null)
            return;

        var methods = await _viewModel.GetPaymentMethodsAsync();
        Guid? methodId = null;

        if (methods.Count > 0)
        {
            var result = await this.ShowPopupAsync<string>(new OptionsPopup(
                "Received via",
                methods.Select(m => new PopupOption(m.Id.ToString(), m.Name))
                    .Append(new PopupOption("none", "Not set"))));

            if (string.IsNullOrEmpty(result.Result))
                return;

            methodId = methods.FirstOrDefault(m => m.Id.ToString() == result.Result)?.Id;
        }

        await _viewModel.RecordPaymentAsync(summary, amount.Value, methodId);
    }

    private async void OnOptionsClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: AllowanceSummary summary })
            return;

        var result = await this.ShowPopupAsync<string>(new OptionsPopup(
            summary.Name,
            [
                new PopupOption("rate", summary.DailyRate is null ? "Set daily rate" : "Change daily rate"),
                new PopupOption("amount", "Add an amount owed")
            ]));

        switch (result.Result)
        {
            case "rate":
                await SetRateAsync(summary);
                break;

            case "amount":
                var amount = await PromptAmountAsync(
                    $"Owed by {summary.Name}",
                    "Amount owed in UGX (e.g. a fixed per diem):",
                    null);

                if (amount is null)
                    return;

                var note = await DisplayPromptAsync(
                    "What for?",
                    "Optional note, e.g. Gulu workshop:",
                    "Save",
                    "Skip",
                    maxLength: 100);

                await _viewModel.AddAmountAsync(summary, amount.Value, note ?? string.Empty);
                break;
        }
    }

    private async Task SetRateAsync(AllowanceSummary summary)
    {
        var rate = await PromptAmountAsync(
            $"Daily rate for {summary.Name}",
            "UGX per day from today. Days added before today keep the old rate. 0 removes the rate.",
            summary.DailyRate,
            allowZero: true);

        if (rate is not null)
            await _viewModel.SetRateAsync(summary, rate.Value);
    }

    private async Task<long?> PromptAmountAsync(
        string title, string message, long? initial, bool allowZero = false)
    {
        var text = await DisplayPromptAsync(
            title,
            message,
            "OK",
            "Cancel",
            initialValue: initial?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            keyboard: Keyboard.Numeric);

        if (text is null)
            return null;

        if (long.TryParse(text, NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var amount) &&
            (amount > 0 || (allowZero && amount == 0)))
        {
            return amount;
        }

        await DisplayAlertAsync("Invalid amount", "Enter a whole amount in UGX.", "OK");
        return null;
    }

    private async void OnBackClicked(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync("..", animate: true);
    }
}
