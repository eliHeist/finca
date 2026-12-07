using CommunityToolkit.Mvvm.ComponentModel;
using FinanceTracker.Services;
using System.Collections.ObjectModel;

namespace FinanceTracker.ViewModels;

public partial class RecurringViewModel(
    RecurringService recurringService) : ObservableObject
{
    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    public ObservableCollection<RecurringRow> Entries { get; } = [];

    public async Task LoadAsync()
    {
        if (IsBusy)
            return;

        try
        {
            IsBusy = true;
            ErrorMessage = string.Empty;

            var entries = await recurringService.GetAllAsync();

            Entries.Clear();

            foreach (var entry in entries)
                Entries.Add(entry);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load recurring entries: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task StopAsync(RecurringRow entry)
    {
        try
        {
            ErrorMessage = string.Empty;
            await recurringService.DeleteAsync(entry.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }
}
