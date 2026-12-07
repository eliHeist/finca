using FinanceTracker.Services;
using FinanceTracker.ViewModels;

using CommunityToolkit.Maui.Extensions;

namespace FinanceTracker.Pages;

public partial class RecurringPage : ContentPage
{
    private readonly RecurringViewModel _viewModel;

    public RecurringPage(RecurringViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }

    private async void OnOptionsClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: RecurringRow entry })
            return;

        var popup = new OptionsPopup(
            "Recurring entry",
            [new PopupOption("stop", "Stop repeating", IsDestructive: true)]);

        var result = await this.ShowPopupAsync<string>(popup);

        if (result.Result != "stop")
            return;

        var confirmed = await DisplayAlertAsync(
            "Stop repeating",
            $"Stop reminders for '{entry.Title}'? Transactions already recorded stay.",
            "Stop",
            "Cancel");

        if (confirmed)
            await _viewModel.StopAsync(entry);
    }

    private async void OnBackClicked(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync("..", animate: true);
    }
}
