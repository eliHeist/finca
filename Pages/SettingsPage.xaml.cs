using FinanceTracker.Services;

namespace FinanceTracker.Pages;

public partial class SettingsPage : ContentPage
{
    private readonly BackupService _backupService;

    public SettingsPage(BackupService backupService)
    {
        InitializeComponent();
        _backupService = backupService;
        UpdateThemeButtons();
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
}
