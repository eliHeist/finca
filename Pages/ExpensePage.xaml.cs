using FinanceTracker.ViewModels;

namespace FinanceTracker.Pages;

public partial class ExpensePage : ContentPage, IQueryAttributable
{
    private readonly ExpenseViewModel _viewModel;

    public ExpensePage(ExpenseViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    // "copyOf" pre-fills the form from another transaction (Duplicate).
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("copyOf", out var value) &&
            Guid.TryParse(value?.ToString(), out var id))
        {
            _viewModel.CopyFromId = id;
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }

    private async void OnCancelClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("..", animate: true);
    }

}
