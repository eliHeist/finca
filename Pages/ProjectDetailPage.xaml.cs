using FinanceTracker.ViewModels;

using CommunityToolkit.Maui.Extensions;

namespace FinanceTracker.Pages;

public partial class ProjectDetailPage : ContentPage, IQueryAttributable
{
    private readonly ProjectDetailViewModel _viewModel;

    public ProjectDetailPage(ProjectDetailViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("projectId", out var value) &&
            value is Guid projectId)
        {
            _viewModel.ProjectId = projectId;
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // Also reloads after returning from the purchase page.
        await _viewModel.LoadAsync();
    }

    // ---------- Groups ----------

    private async void OnAddGroupClicked(object? sender, EventArgs e)
    {
        var name = await DisplayPromptAsync(
            "Add group",
            "Name the group, e.g. Sleep and sanitation",
            maxLength: 100);

        if (!string.IsNullOrWhiteSpace(name))
            await _viewModel.AddGroupAsync(name);
    }

    private async void OnGroupOptionsClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: GroupRow group })
            return;

        var result = await this.ShowPopupAsync<string>(new OptionsPopup(
            "Group options",
            new[]
            {
                new PopupOption("rename", "Rename group"),
                new PopupOption("delete", "Delete group", IsDestructive: true)
            }));

        switch (result.Result)
        {
            case "rename":
                var name = await DisplayPromptAsync(
                    "Rename group",
                    "Enter the new group name:",
                    initialValue: group.Name,
                    maxLength: 100);

                if (name is not null)
                    await _viewModel.RenameGroupAsync(group.Id, name);
                break;

            case "delete":
                if (await DisplayAlertAsync(
                        "Delete group",
                        $"Delete '{group.Name}' and its {group.Count} item(s)? " +
                        "Expenses already recorded for bought items stay in your transactions.",
                        "Delete",
                        "Cancel"))
                {
                    await _viewModel.DeleteGroupAsync(group.Id);
                }
                break;
        }
    }

    // ---------- Items ----------

    private async void OnAddItemClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: GroupRow group })
            return;

        var name = await DisplayPromptAsync(
            $"Add item to {group.Name}",
            "What do you want to buy? e.g. Mattress",
            maxLength: 100);

        if (string.IsNullOrWhiteSpace(name))
            return;

        var estimate = await PromptEstimateAsync(name, initialValue: null);

        if (estimate is long amount)
            await _viewModel.AddItemAsync(group.Id, name, amount);
    }

    private async void OnItemOptionsClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: ItemRow item })
            return;

        var options = new List<PopupOption>();

        if (item.IsBought)
            options.Add(new PopupOption("undo", "Undo purchase", IsDestructive: true));
        else
            options.Add(new PopupOption("buy", "Mark as bought"));

        options.Add(new PopupOption("edit", "Edit name and estimate"));
        options.Add(new PopupOption("delete", "Delete item", IsDestructive: true));

        var result = await this.ShowPopupAsync<string>(
            new OptionsPopup("Item options", options));

        switch (result.Result)
        {
            case "buy":
                await Shell.Current.GoToAsync(
                    nameof(PurchaseItemPage),
                    new Dictionary<string, object> { ["itemId"] = item.Id });
                break;

            case "undo":
                if (await DisplayAlertAsync(
                        "Undo purchase",
                        $"Mark '{item.Name}' as not bought? " +
                        "Its recorded expense will be deleted.",
                        "Undo purchase",
                        "Cancel"))
                {
                    await _viewModel.UndoPurchaseAsync(item.Id);
                }
                break;

            case "edit":
                var name = await DisplayPromptAsync(
                    "Edit item",
                    "Item name:",
                    initialValue: item.Name,
                    maxLength: 100);

                if (string.IsNullOrWhiteSpace(name))
                    return;

                var estimate = await PromptEstimateAsync(name, item.Estimated);

                if (estimate is long amount)
                    await _viewModel.UpdateItemAsync(item.Id, name, amount);
                break;

            case "delete":
                if (await DisplayAlertAsync(
                        "Delete item",
                        item.IsBought
                            ? $"Delete '{item.Name}'? Its recorded expense stays in your transactions."
                            : $"Delete '{item.Name}'?",
                        "Delete",
                        "Cancel"))
                {
                    await _viewModel.DeleteItemAsync(item.Id);
                }
                break;
        }
    }

    private async Task<long?> PromptEstimateAsync(
        string itemName,
        long? initialValue)
    {
        while (true)
        {
            var text = await DisplayPromptAsync(
                "Estimated amount",
                $"How much do you expect '{itemName.Trim()}' to cost (UGX)?",
                initialValue: initialValue?.ToString(),
                keyboard: Keyboard.Numeric,
                maxLength: 15);

            if (text is null)
                return null;

            if (ProjectDetailViewModel.TryParseAmount(text, out var amount))
                return amount;

            await DisplayAlertAsync(
                "Invalid amount",
                "Enter a whole number of shillings, e.g. 150000.",
                "OK");
        }
    }

    private async void OnBackClicked(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync("..", animate: true);
    }
}
