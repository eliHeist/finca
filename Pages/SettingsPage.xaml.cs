using FinanceTracker.Services;

namespace FinanceTracker.Pages;

public partial class SettingsPage : ContentPage
{
    private readonly BackupService _backupService;
    private readonly RestoreService _restoreService;

    public SettingsPage(
        BackupService backupService,
        RestoreService restoreService)
    {
        InitializeComponent();
        _backupService = backupService;
        _restoreService = restoreService;
        UpdateThemeButtons();
    }

    // ---------- Import ----------

    private async void OnImportClicked(object? sender, EventArgs e)
    {
        FileResult? picked;

        try
        {
            picked = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Choose an Arupiya .db backup"
            });
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Import failed", ex.Message, "OK");
            return;
        }

        if (picked is null)
            return;

        SetBackupBusy(true);

        try
        {
            BackupPreview preview;

            await using (var stream = await picked.OpenReadAsync())
            {
                preview = await _restoreService.PrepareAsync(stream);
            }

            var last = preview.LastTransaction is DateTime date
                ? $", latest on {date:dd MMM yyyy}"
                : string.Empty;

            var source = preview.IsFromOldApp
                ? "This backup is from the old Arupiya app. "
                : string.Empty;

            var confirmed = await DisplayAlertAsync(
                "Import backup",
                $"{source}It has {preview.TransactionCount} transaction(s){last}.\n\n" +
                "Importing REPLACES all data in this app. A copy of your " +
                "current data is kept on the phone first.",
                "Import",
                "Cancel");

            if (!confirmed)
                return;

            await _restoreService.ImportAsync(preview);

            await DisplayAlertAsync(
                "Import complete",
                "Your records have been imported.",
                "OK");

            // Rebuild the UI so every page loads the imported data.
            if (Application.Current?.Windows.FirstOrDefault() is Window window)
                window.Page = new AppShell();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Import failed", ex.Message, "OK");
        }
        finally
        {
            SetBackupBusy(false);
        }
    }

    // ---------- Backup ----------

    private void OnExportSqliteClicked(object? sender, EventArgs e) =>
        _ = ExportAsync(_backupService.ExportSqliteAsync);

    private void OnExportJsonClicked(object? sender, EventArgs e) =>
        _ = ExportAsync(_backupService.ExportJsonAsync);

    private void OnExportCsvClicked(object? sender, EventArgs e) =>
        _ = ExportAsync(_backupService.ExportCsvAsync);

    private async Task ExportAsync(Func<Task<BackupFile>> export)
    {
        SetBackupBusy(true);

        try
        {
            var file = await export();

            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "Save Arupiya backup",
                File = new ShareFile(file.Path, file.ContentType)
            });
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync(
                "Backup failed",
                $"The backup could not be created: {ex.Message}",
                "OK");
        }
        finally
        {
            SetBackupBusy(false);
        }
    }

    private void SetBackupBusy(bool busy)
    {
        ExportSqliteButton.IsEnabled = !busy;
        ExportJsonButton.IsEnabled = !busy;
        ExportCsvButton.IsEnabled = !busy;
        ImportButton.IsEnabled = !busy;
        BackupIndicator.IsVisible = busy;
        BackupIndicator.IsRunning = busy;
    }

    private void OnThemeClicked(object? sender, EventArgs e)
    {
        var choice = sender == LightThemeButton ? ThemeChoice.Light
            : sender == DarkThemeButton ? ThemeChoice.Dark
            : ThemeChoice.System;

        ThemeService.SetChoice(choice);
        UpdateThemeButtons();
    }

    // Selected option is filled with the accent; others are plain.
    private void UpdateThemeButtons()
    {
        var choice = ThemeService.Choice;

        StyleThemeButton(SystemThemeButton, choice == ThemeChoice.System);
        StyleThemeButton(LightThemeButton, choice == ThemeChoice.Light);
        StyleThemeButton(DarkThemeButton, choice == ThemeChoice.Dark);
    }

    private static void StyleThemeButton(Button button, bool selected)
    {
        if (selected)
        {
            button.SetDynamicResource(BackgroundColorProperty, "Accent");
            button.SetDynamicResource(Button.TextColorProperty, "White");
        }
        else
        {
            button.SetDynamicResource(BackgroundColorProperty, "Surface");
            button.SetDynamicResource(Button.TextColorProperty, "TextMuted");
        }
    }

    private async void OnAccountsTapped(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(AccountsPage));
    }

    private async void OnSourcesTapped(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(OrganizationsPage));
    }

    private async void OnCategoriesTapped(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(CategoriesPage));
    }

    private async void OnPaymentMethodsTapped(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(PaymentMethodsPage));
    }

    private async void OnAllowancesTapped(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(AllowancesPage));
    }

    private async void OnRecurringTapped(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(RecurringPage));
    }
}
