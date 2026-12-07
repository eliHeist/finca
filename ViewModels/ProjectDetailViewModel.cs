using CommunityToolkit.Mvvm.ComponentModel;
using FinanceTracker.Services;
using System.Collections.ObjectModel;
using System.Globalization;

namespace FinanceTracker.ViewModels;

public partial class ProjectDetailViewModel(
    ProjectService projectService) : ObservableObject
{
    public Guid ProjectId { get; set; }

    [ObservableProperty]
    private string projectName = string.Empty;

    [ObservableProperty]
    private string estimatedTotal = "UGX 0";

    [ObservableProperty]
    private string spentTotal = "UGX 0";

    [ObservableProperty]
    private string remainingTotal = "UGX 0";

    [ObservableProperty]
    private string differenceText = string.Empty;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    public ObservableCollection<GroupRow> Groups { get; } = [];

    public async Task LoadAsync()
    {
        if (IsBusy || ProjectId == Guid.Empty)
            return;

        try
        {
            IsBusy = true;
            ErrorMessage = string.Empty;

            var project = await projectService.GetProjectAsync(ProjectId);
            var items = project.Groups.SelectMany(g => g.Items).ToList();

            ProjectName = project.Name;
            EstimatedTotal = Money(items.Sum(i => i.Estimated));
            SpentTotal = Money(items.Sum(i => i.Spent));

            // Estimated cost of what is still to buy.
            RemainingTotal = Money(items
                .Where(i => !i.IsBought)
                .Sum(i => i.Estimated));

            // Bought items: actual (incl. charges) vs their estimates.
            var bought = items.Where(i => i.IsBought).ToList();
            DifferenceText = bought.Count == 0
                ? string.Empty
                : DescribeDifference(
                    bought.Sum(i => i.Spent) -
                    bought.Sum(i => i.Estimated),
                    "on bought items");

            Groups.Clear();

            foreach (var group in project.Groups)
                Groups.Add(new GroupRow(group));
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Unable to load project: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task AddGroupAsync(string name) =>
        RunAsync(() => projectService.CreateGroupAsync(ProjectId, name));

    public Task RenameGroupAsync(Guid id, string name) =>
        RunAsync(() => projectService.RenameGroupAsync(id, name));

    public Task DeleteGroupAsync(Guid id) =>
        RunAsync(() => projectService.DeleteGroupAsync(id));

    public Task AddItemAsync(Guid groupId, string name, long estimate) =>
        RunAsync(() => projectService.CreateItemAsync(groupId, name, estimate));

    public Task UpdateItemAsync(Guid id, string name, long estimate) =>
        RunAsync(() => projectService.UpdateItemAsync(id, name, estimate));

    public Task DeleteItemAsync(Guid id) =>
        RunAsync(() => projectService.DeleteItemAsync(id));

    public Task UndoPurchaseAsync(Guid itemId) =>
        RunAsync(() => projectService.UndoPurchaseAsync(itemId));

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

    internal static string Money(long amount) =>
        $"UGX {amount.ToString("N0", CultureInfo.InvariantCulture)}";

    internal static string DescribeDifference(long difference, string suffix) =>
        difference switch
        {
            > 0 => $"{Money(difference)} over estimate {suffix}",
            < 0 => $"{Money(-difference)} under estimate {suffix}",
            _ => $"Exactly on estimate {suffix}"
        };

    /// <summary>Parses a whole-shilling amount typed by the user.</summary>
    internal static bool TryParseAmount(string? text, out long amount) =>
        long.TryParse(
            text?.Trim(),
            NumberStyles.AllowThousands,
            CultureInfo.InvariantCulture,
            out amount) && amount >= 0;
}

public sealed class GroupRow : List<ItemRow>
{
    public GroupRow(ProjectGroupDetail group)
        : base(group.Items.Select(i => new ItemRow(i, group.Id)))
    {
        Id = group.Id;
        Name = group.Name;

        var estimate = group.Items.Sum(i => i.Estimated);
        var spent = group.Items.Sum(i => i.Spent);

        Summary = $"Est. {ProjectDetailViewModel.Money(estimate)}" +
                  $"  ·  Spent {ProjectDetailViewModel.Money(spent)}";

        IsEmpty = group.Items.Count == 0;
    }

    public Guid Id { get; }

    public string Name { get; }

    public string Summary { get; }

    public bool IsEmpty { get; }
}

public sealed class ItemRow(ProjectItemDetail item, Guid groupId)
{
    public Guid Id => item.Id;

    public Guid GroupId => groupId;

    public string Name => item.Name;

    public long Estimated => item.Estimated;

    public bool IsBought => item.IsBought;

    public string EstimateText =>
        $"Est. {ProjectDetailViewModel.Money(item.Estimated)}";

    public string StatusText => item.IsBought
        ? $"Bought {item.PurchasedAt:dd MMM yyyy}"
        : "To buy";

    // Price and each charge, e.g. "Price UGX 250,000 + Transport UGX 10,000".
    public string BreakdownText => item.IsBought
        ? string.Join(
            " + ",
            new[] { $"Price {ProjectDetailViewModel.Money(item.Price ?? 0)}" }
                .Concat(item.Charges.Select(c =>
                    $"{c.Name} {ProjectDetailViewModel.Money(c.Amount)}")))
        : string.Empty;

    public string SpentText => item.IsBought
        ? ProjectDetailViewModel.Money(item.Spent)
        : string.Empty;

    public string DifferenceText => item.IsBought
        ? ProjectDetailViewModel.DescribeDifference(
            item.Spent - item.Estimated, string.Empty).Trim()
        : string.Empty;

    public bool IsOverEstimate => item.IsBought && item.Spent > item.Estimated;
}
