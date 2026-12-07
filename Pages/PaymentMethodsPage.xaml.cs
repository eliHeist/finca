using FinanceTracker.ViewModels;

using CommunityToolkit.Maui.Extensions;

namespace FinanceTracker.Pages;

public partial class PaymentMethodsPage : ContentPage
{
    private readonly PaymentMethodsViewModel _viewModel;

    public PaymentMethodsPage(PaymentMethodsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }

    private async void OnAddClicked(object? sender, EventArgs e)
    {
        var name = await DisplayPromptAsync(
            "Add payment method",
            "e.g. Airtel Money, Stanbic, Visa card:",
            maxLength: 60);

        if (!string.IsNullOrWhiteSpace(name))
            await _viewModel.CreateAsync(name);
    }

    private async void OnOptionsClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PaymentMethodRow method })
            return;

        var popup = new OptionsPopup(
            "Payment method options",
            [
                new PopupOption("rename", "Rename"),
                new PopupOption("toggle", method.IsActive ? "Deactivate" : "Activate")
            ]);

        var result = await this.ShowPopupAsync<string>(popup);

        switch (result.Result)
        {
            case "rename":
                var name = await DisplayPromptAsync(
                    "Rename payment method",
                    "Enter the new name:",
                    initialValue: method.Name,
                    maxLength: 60);

                if (name is not null)
                    await _viewModel.RenameAsync(method.Id, name);
                break;

            case "toggle":
                var activate = !method.IsActive;

                var confirmed = await DisplayAlertAsync(
                    activate ? "Activate payment method" : "Deactivate payment method",
                    activate
                        ? $"Activate '{method.Name}'?"
                        : $"Deactivate '{method.Name}'? Past transactions keep it; new entries can't use it.",
                    activate ? "Activate" : "Deactivate",
                    "Cancel");

                if (confirmed)
                    await _viewModel.SetActiveAsync(method, activate);
                break;
        }
    }

    private async void OnBackClicked(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync("..", animate: true);
    }
}
