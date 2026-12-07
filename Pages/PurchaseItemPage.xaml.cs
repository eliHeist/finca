using FinanceTracker.ViewModels;

namespace FinanceTracker.Pages;

public partial class PurchaseItemPage : ContentPage, IQueryAttributable
{
    private readonly PurchaseItemViewModel _viewModel;

    public PurchaseItemPage(PurchaseItemViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("itemId", out var value) &&
            value is Guid itemId)
        {
            _viewModel.ItemId = itemId;
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }

    private void OnRemoveChargeClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: ChargeEntry charge })
            _viewModel.RemoveChargeCommand.Execute(charge);
    }

    private async void OnCancelClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("..", animate: true);
    }
}
