using System.Globalization;
using FinanceTracker.Services;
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
                new PopupOption("share", "Share as shopping list"),
                new PopupOption("delete", "Delete group", IsDestructive: true)
            }));

        switch (result.Result)
        {
            case "share":
                if (_viewModel.GetShoppingList(group.Id) is string list)
                {
                    await Share.Default.RequestAsync(new ShareTextRequest
                    {
                        Title = group.Name,
                        Text = list
                    });
                }
                break;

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

        var quantity = await PromptQuantityAsync(1);
        if (quantity is null)
            return;

        var estimate = await PromptEstimateAsync(name, quantity.Value, initialValue: null);

        if (estimate is long amount)
            await _viewModel.AddItemAsync(group.Id, name, amount, quantity.Value);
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

        options.Add(new PopupOption("edit", "Edit name, quantity and estimate"));
        options.Add(new PopupOption("musthave", item.IsMustHave ? "Not a must-have" : "Mark as must-have"));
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

                var quantity = await PromptQuantityAsync(item.Quantity);
                if (quantity is null)
                    return;

                var estimate = await PromptEstimateAsync(name, quantity.Value, item.UnitEstimate);

                if (estimate is long amount)
                    await _viewModel.UpdateItemAsync(item.Id, name, amount, quantity.Value);
                break;

            case "musthave":
                await _viewModel.SetMustHaveAsync(item.Id, !item.IsMustHave);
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
        int quantity,
        long? initialValue)
    {
        while (true)
        {
            var text = await DisplayPromptAsync(
                quantity > 1 ? "Estimated price each" : "Estimated amount",
                quantity > 1
                    ? $"About how much is one '{itemName.Trim()}' (UGX)? You need {quantity}."
                    : $"How much do you expect '{itemName.Trim()}' to cost (UGX)?",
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

    private async Task<int?> PromptQuantityAsync(int initial)
    {
        while (true)
        {
            var text = await DisplayPromptAsync(
                "Quantity",
                "How many do you need?",
                initialValue: initial.ToString(CultureInfo.InvariantCulture),
                keyboard: Keyboard.Numeric,
                maxLength: 5);

            if (text is null)
                return null;

            if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) && quantity >= 1)
                return quantity;

            await DisplayAlertAsync("Invalid quantity", "Enter a whole number, 1 or more.", "OK");
        }
    }

    // ---------- Savings and target date ----------

    private async void OnSavingsClicked(object? sender, EventArgs e)
    {
        var options = new List<PopupOption> { new("add", "Add to savings") };

        if (_viewModel.Saved > 0)
            options.Add(new PopupOption("take", "Take from savings"));

        var result = await this.ShowPopupAsync<string>(new OptionsPopup("Savings", options));

        if (result.Result is not ("add" or "take"))
            return;

        var adding = result.Result == "add";

        var text = await DisplayPromptAsync(
            adding ? "Add to savings" : "Take from savings",
            adding
                ? "How much did you set aside for this project (UGX)? It stays in your Personal balance."
                : $"How much are you taking back (UGX)? Saved: {Money.Format(_viewModel.Saved)}.",
            keyboard: Keyboard.Numeric,
            maxLength: 15);

        if (text is null)
            return;

        if (!ProjectDetailViewModel.TryParseAmount(text, out var amount) || amount == 0)
        {
            await DisplayAlertAsync("Invalid amount", "Enter a whole number of shillings.", "OK");
            return;
        }

        await _viewModel.ChangeSavingsAsync(adding ? amount : -amount);
    }

    private async void OnTargetDateClicked(object? sender, EventArgs e)
    {
        var today = DateTime.Today;
        var options = new List<PopupOption>
        {
            new("1", "In 1 month"),
            new("3", "In 3 months"),
            new("6", "In 6 months"),
            new("12", "In a year"),
            new("pick", "Enter a date")
        };

        if (_viewModel.TargetDate is not null)
            options.Add(new PopupOption("clear", "Remove target date", IsDestructive: true));

        var result = await this.ShowPopupAsync<string>(new OptionsPopup("Target date", options));

        switch (result.Result)
        {
            case "clear":
                await _viewModel.SetTargetDateAsync(null);
                break;

            case "pick":
                var text = await DisplayPromptAsync(
                    "Target date",
                    "Enter the date as day/month/year, e.g. 31/12/2027:",
                    initialValue: _viewModel.TargetDate?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                    maxLength: 10);

                if (text is null)
                    return;

                if (DateTime.TryParseExact(text.Trim(), ["d/M/yyyy", "d-M-yyyy", "d.M.yyyy"],
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && date > today)
                {
                    await _viewModel.SetTargetDateAsync(date);
                }
                else
                {
                    await DisplayAlertAsync("Invalid date", "Enter a future date like 31/12/2027.", "OK");
                }
                break;

            case string months when int.TryParse(months, out var count):
                await _viewModel.SetTargetDateAsync(today.AddMonths(count));
                break;
        }
    }

    private async void OnBackClicked(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync("..", animate: true);
    }
}
