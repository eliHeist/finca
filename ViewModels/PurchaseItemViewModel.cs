using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceTracker.Data;
using FinanceTracker.Models;
using FinanceTracker.Services;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;

namespace FinanceTracker.ViewModels;

public partial class PurchaseItemViewModel(
    IDbContextFactory<FinanceDbContext> dbFactory,
    ProjectService projectService) : ObservableObject
{
    public Guid ItemId { get; set; }

    [ObservableProperty] private string itemName = string.Empty;
    [ObservableProperty] private string context = string.Empty;
    [ObservableProperty] private string estimateText = string.Empty;
    [ObservableProperty] private string price = string.Empty;
    [ObservableProperty] private string totalText = "UGX 0";
    [ObservableProperty] private DateTime occurredAt = DateTime.Today;
    [ObservableProperty] private bool isExternallyFunded;
    [ObservableProperty] private Category? selectedCategory;
    [ObservableProperty] private Organization? selectedSource;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string statusMessage = string.Empty;

    private long _estimate;

    public ObservableCollection<ChargeEntry> Charges { get; } = [];
    public ObservableCollection<Category> Categories { get; } = [];
    public ObservableCollection<Organization> Sources { get; } = [];

    public async Task LoadAsync()
    {
        if (ItemId == Guid.Empty)
            return;

        try
        {
            var target = await projectService.GetPurchaseTargetAsync(ItemId);

            ItemName = target.ItemName;
            Context = $"{target.ProjectName} · {target.GroupName}";
            _estimate = target.Estimated;
            EstimateText =
                $"Estimated {ProjectDetailViewModel.Money(target.Estimated)}";

            if (target.IsBought)
                StatusMessage = "This item is already marked as bought.";

            await using var db = await dbFactory.CreateDbContextAsync();

            var categories = await db.Categories
                .AsNoTracking()
                .Where(c => c.IsActive && c.Kind == TransactionKind.Expense)
                .OrderBy(c => c.Name)
                .ToListAsync();

            var sources = await db.Organizations
                .AsNoTracking()
                .Where(o => o.IsActive)
                .OrderBy(o => o.Name)
                .ToListAsync();

            Categories.Clear();
            foreach (var category in categories)
                Categories.Add(category);

            Sources.Clear();
            foreach (var source in sources)
                Sources.Add(source);

            SelectedCategory = Categories.FirstOrDefault(c =>
                c.Id == SelectedCategory?.Id) ?? Categories.FirstOrDefault();

            SelectedSource = Sources.FirstOrDefault(s =>
                s.Id == SelectedSource?.Id) ?? Sources.FirstOrDefault();

            UpdateTotal();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Unable to load item: {ex.Message}";
        }
    }

    partial void OnPriceChanged(string value) => UpdateTotal();

    [RelayCommand]
    private void AddCharge()
    {
        var charge = new ChargeEntry();
        charge.PropertyChanged += (_, _) => UpdateTotal();
        Charges.Add(charge);
    }

    [RelayCommand]
    private void RemoveCharge(ChargeEntry? charge)
    {
        if (charge is null)
            return;

        Charges.Remove(charge);
        UpdateTotal();
    }

    private void UpdateTotal()
    {
        ProjectDetailViewModel.TryParseAmount(Price, out var price);

        var charges = Charges.Sum(c =>
            ProjectDetailViewModel.TryParseAmount(c.Amount, out var a) ? a : 0);

        var total = price + charges;

        TotalText = ProjectDetailViewModel.Money(total);

        if (total > 0)
        {
            TotalText += "  ·  " + ProjectDetailViewModel.DescribeDifference(
                total - _estimate, string.Empty).Trim();
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsBusy)
            return;

        StatusMessage = string.Empty;

        long price = 0;

        if (!string.IsNullOrWhiteSpace(Price) &&
            !ProjectDetailViewModel.TryParseAmount(Price, out price))
        {
            StatusMessage = "Enter the item price as a whole number of UGX.";
            return;
        }

        var charges = new List<ChargeDetail>();

        foreach (var charge in Charges)
        {
            // Skip rows left completely blank.
            if (string.IsNullOrWhiteSpace(charge.Name) &&
                string.IsNullOrWhiteSpace(charge.Amount))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(charge.Name))
            {
                StatusMessage = "Give every charge a name, e.g. Transport.";
                return;
            }

            if (!ProjectDetailViewModel.TryParseAmount(charge.Amount, out var amount) ||
                amount == 0)
            {
                StatusMessage = $"Enter a valid amount for '{charge.Name.Trim()}'.";
                return;
            }

            charges.Add(new ChargeDetail(charge.Name, amount));
        }

        if (price + charges.Sum(c => c.Amount) <= 0)
        {
            StatusMessage = "Enter the price or at least one charge.";
            return;
        }

        if (SelectedCategory is null)
        {
            StatusMessage = "Choose an expense category.";
            return;
        }

        if (IsExternallyFunded && SelectedSource is null)
        {
            StatusMessage = "Choose the external funding source.";
            return;
        }

        var saved = false;

        try
        {
            IsBusy = true;

            await projectService.PurchaseItemAsync(
                ItemId,
                price,
                charges,
                SelectedCategory.Id,
                OccurredAt,
                IsExternallyFunded,
                IsExternallyFunded ? SelectedSource!.Id : null);

            saved = true;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Unable to save purchase: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }

        // Stay on the form after a failure so the error stays visible.
        if (saved)
            await Shell.Current.GoToAsync("..");
    }
}

public partial class ChargeEntry : ObservableObject
{
    [ObservableProperty] private string name = string.Empty;
    [ObservableProperty] private string amount = string.Empty;
}
