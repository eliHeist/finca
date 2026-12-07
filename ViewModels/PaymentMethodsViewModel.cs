using CommunityToolkit.Mvvm.ComponentModel;
using FinanceTracker.Services;
using System.Collections.ObjectModel;

namespace FinanceTracker.ViewModels;

public partial class PaymentMethodsViewModel(
    PaymentMethodService paymentMethodService) : ObservableObject
{
    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    public ObservableCollection<PaymentMethodRow> Methods { get; } = [];

    public async Task LoadAsync()
    {
        if (IsBusy)
            return;

        try
        {
            IsBusy = true;
            ErrorMessage = string.Empty;

            var methods = await paymentMethodService.GetAllAsync();

            Methods.Clear();

            foreach (var method in methods)
                Methods.Add(new PaymentMethodRow(method.Id, method.Name, method.IsActive));
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load payment methods: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task CreateAsync(string name) =>
        RunAsync(() => paymentMethodService.CreateAsync(name));

    public Task RenameAsync(Guid id, string name) =>
        RunAsync(() => paymentMethodService.RenameAsync(id, name));

    public Task SetActiveAsync(PaymentMethodRow method, bool isActive) =>
        RunAsync(() => paymentMethodService.SetActiveAsync(method.Id, isActive));

    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            ErrorMessage = string.Empty;
            await action();
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }
}

public sealed record PaymentMethodRow(
    Guid Id,
    string Name,
    bool IsActive)
{
    public string Subtitle => IsActive
        ? "Shown on new entries"
        : "Hidden from new entries";
}
