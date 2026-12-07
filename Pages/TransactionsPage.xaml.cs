using FinanceTracker.Models;
using FinanceTracker.Services;
using FinanceTracker.ViewModels;

using CommunityToolkit.Maui.Extensions;

namespace FinanceTracker.Pages;

public partial class TransactionsPage : ContentPage
{
    private readonly TransactionsViewModel _viewModel;

    public TransactionsPage(TransactionsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }

    private async Task<string?> ChooseAsync(string title, IEnumerable<PopupOption> options)
    {
        var result = await this.ShowPopupAsync<string>(new OptionsPopup(title, options));
        return string.IsNullOrEmpty(result.Result) ? null : result.Result;
    }

    private async void OnKindFilterClicked(object? sender, EventArgs e)
    {
        var choice = await ChooseAsync("Show",
        [
            new PopupOption("all", "All types"),
            new PopupOption("income", "Income"),
            new PopupOption("expense", "Expenses"),
            new PopupOption("allowance", "Allowances owed")
        ]);

        if (choice is null)
            return;

        await _viewModel.SetKindAsync(choice switch
        {
            "income" => TransactionKind.Income,
            "expense" => TransactionKind.Expense,
            "allowance" => TransactionKind.Allowance,
            _ => null
        });
    }

    private async void OnPeriodFilterClicked(object? sender, EventArgs e)
    {
        var choice = await ChooseAsync("Period",
            TransactionsViewModel.Periods.Select(p =>
                new PopupOption(p.Period.ToString(), p.Label)));

        if (Enum.TryParse<TransactionPeriod>(choice, out var period))
            await _viewModel.SetPeriodAsync(period);
    }

    private async void OnMethodFilterClicked(object? sender, EventArgs e)
    {
        // Inactive methods are listed too: old transactions still use them.
        var methods = await _viewModel.GetPaymentMethodsAsync();

        var choice = await ChooseAsync("Paid with",
            new[] { new PopupOption("any", "Any method") }
                .Concat(methods.Select(m => new PopupOption(m.Id.ToString(), m.Name))));

        if (choice is null)
            return;

        var method = methods.FirstOrDefault(m => m.Id.ToString() == choice);
        await _viewModel.SetMethodAsync(method?.Id, method?.Name ?? string.Empty);
    }

    private async void OnOptionsClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: RecentTransaction item })
            return;

        var options = new List<PopupOption>();

        // Allowances owed are re-entered from the Allowances page.
        if (item.Kind is nameof(TransactionKind.Income) or nameof(TransactionKind.Expense))
            options.Add(new PopupOption("duplicate", "Duplicate (enter again for today)"));

        if (item.HasReceipt)
        {
            options.Add(new PopupOption("view_receipt", "View receipt"));
            options.Add(new PopupOption("remove_receipt", "Remove receipt photo", IsDestructive: true));
        }
        else
        {
            options.Add(new PopupOption("photo_receipt", "Take receipt photo"));
            options.Add(new PopupOption("pick_receipt", "Attach receipt from gallery"));
        }

        options.Add(new PopupOption("delete", "Delete transaction", IsDestructive: true));

        var choice = await ChooseAsync("Transaction options", options);

        switch (choice)
        {
            case "duplicate":
                var page = item.Kind == nameof(TransactionKind.Income)
                    ? nameof(IncomePage)
                    : nameof(ExpensePage);
                await Shell.Current.GoToAsync($"{page}?copyOf={item.Id}");
                break;

            case "delete":
                await DeleteTransactionAsync(item);
                break;

            case "photo_receipt":
            case "pick_receipt":
                await AttachReceiptAsync(item, choice == "photo_receipt");
                break;

            case "view_receipt":
                await Navigation.PushModalAsync(new ReceiptPage(item.Title, ReceiptService.PathFor(item.Id)));
                break;

            case "remove_receipt":
                if (await DisplayAlertAsync("Remove receipt", $"Remove the receipt photo from '{item.Title}'?", "Remove", "Cancel"))
                    _viewModel.RemoveReceipt(item);
                break;
        }
    }

    private async Task AttachReceiptAsync(RecentTransaction item, bool useCamera)
    {
        try
        {
            if (useCamera && !MediaPicker.Default.IsCaptureSupported)
            {
                await DisplayAlertAsync("Camera", "This phone has no camera available. Attach from the gallery instead.", "OK");
                return;
            }

            var photo = useCamera
                ? await MediaPicker.Default.CapturePhotoAsync()
                : (await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions { SelectionLimit = 1 }))?.FirstOrDefault();

            if (photo is not null)
                await _viewModel.AttachReceiptAsync(item, photo);
        }
        catch (PermissionException)
        {
            await DisplayAlertAsync("Camera", "Allow camera access in the phone settings to take receipt photos.", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Receipt", ex.Message, "OK");
        }
    }

    private async Task DeleteTransactionAsync(RecentTransaction item)
    {
        var confirmed = await DisplayAlertAsync(
            "Delete transaction",
            $"Delete '{item.Title}'? This action cannot be undone.",
            "Delete",
            "Cancel");

        if (!confirmed)
            return;

        await _viewModel.DeleteCommand.ExecuteAsync(item);
    }

    private async void OnBackClicked(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync("..", animate: true);
    }
}
