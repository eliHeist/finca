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
    private string savingsText = string.Empty;

    [ObservableProperty]
    private string planText = string.Empty;

    private ProjectDetail? _project;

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
            _project = project;
            var items = project.Groups.SelectMany(g => g.Items).ToList();

            ProjectName = project.Name;
            EstimatedTotal = Money.Format(items.Sum(i => i.Estimated));
            SpentTotal = Money.Format(items.Sum(i => i.Spent));

            // Estimated cost of what is still to buy.
            RemainingTotal = Money.Format(items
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

            var stillNeeded = Math.Max(0, items.Where(i => !i.IsBought).Sum(i => i.Estimated) - project.Saved);

            SavingsText = project.Saved > 0
                ? $"Saved {Money.Format(project.Saved)}  ·  {Money.Format(stillNeeded)} more needed"
                : $"Nothing saved yet  ·  {Money.Format(stillNeeded)} needed";

            PlanText = DescribePlan(project.TargetDate, stillNeeded);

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

    public Task AddItemAsync(Guid groupId, string name, long unitEstimate, int quantity) =>
        RunAsync(() => projectService.CreateItemAsync(groupId, name, unitEstimate, quantity));

    public Task UpdateItemAsync(Guid id, string name, long unitEstimate, int quantity) =>
        RunAsync(() => projectService.UpdateItemAsync(id, name, unitEstimate, quantity));

    public Task SetMustHaveAsync(Guid id, bool isMustHave) =>
        RunAsync(() => projectService.SetMustHaveAsync(id, isMustHave));

    public Task SetTargetDateAsync(DateTime? date) =>
        RunAsync(() => projectService.SetTargetDateAsync(ProjectId, date));

    public Task ChangeSavingsAsync(long change) =>
        RunAsync(() => projectService.ChangeSavingsAsync(ProjectId, change));

    public DateTime? TargetDate => _project?.TargetDate;

    public long Saved => _project?.Saved ?? 0;

    /// <summary>The group as a checklist to share, or null if not loaded.</summary>
    public string? GetShoppingList(Guid groupId) =>
        _project?.Groups.FirstOrDefault(g => g.Id == groupId) is { } group
            ? ProjectService.BuildShoppingList(_project.Name, group)
            : null;

    private static string DescribePlan(DateTime? targetDate, long stillNeeded)
    {
        if (targetDate is null)
            return "Set a target date to see how much to save each week.";

        var plan = ProjectService.PlanSavings(stillNeeded, targetDate, DateTime.Today);

        return plan switch
        {
            null => $"Target {targetDate:dd MMM yyyy}  ·  fully covered",
            { IsOverdue: true } => $"Target {targetDate:dd MMM yyyy} has passed",
            _ => $"Target {targetDate:dd MMM yyyy}  ·  save {Money.Format(plan.PerWeek)} a week ({Money.Format(plan.PerMonth)} a month)"
        };
    }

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

    internal static string DescribeDifference(long difference, string suffix) =>
        difference switch
        {
            > 0 => $"{Money.Format(difference)} over estimate {suffix}",
            < 0 => $"{Money.Format(-difference)} under estimate {suffix}",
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

        Summary = $"Est. {Money.Format(estimate)}" +
                  $"  ·  Spent {Money.Format(spent)}";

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

    public long UnitEstimate => item.UnitEstimate;

    public int Quantity => item.Quantity;

    public bool IsMustHave => item.IsMustHave;

    public bool IsBought => item.IsBought;

    // "Must have  ·  3 x UGX 12,000 = UGX 36,000"
    public string EstimateText =>
        (item.IsMustHave ? "Must have  ·  " : string.Empty) +
        (item.Quantity > 1
            ? $"Est. {item.Quantity} x {Money.Format(item.UnitEstimate)} = {Money.Format(item.Estimated)}"
            : $"Est. {Money.Format(item.Estimated)}");

    public string StatusText => item.IsBought
        ? $"Bought {item.PurchasedAt:dd MMM yyyy}"
        : "To buy";

    // Price and each charge, e.g. "Price UGX 250,000 + Transport UGX 10,000".
    public string BreakdownText => item.IsBought
        ? string.Join(
            " + ",
            new[] { $"Price {Money.Format(item.Price ?? 0)}" }
                .Concat(item.Charges.Select(c =>
                    $"{c.Name} {Money.Format(c.Amount)}")))
        : string.Empty;

    public string SpentText => item.IsBought
        ? Money.Format(item.Spent)
        : string.Empty;

    public string DifferenceText => item.IsBought
        ? ProjectDetailViewModel.DescribeDifference(
            item.Spent - item.Estimated, string.Empty).Trim()
        : string.Empty;

    public bool IsOverEstimate => item.IsBought && item.Spent > item.Estimated;
}
