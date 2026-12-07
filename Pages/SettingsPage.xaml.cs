using CommunityToolkit.Maui.Extensions;
using FinanceTracker.Services;

namespace FinanceTracker.Pages;

public partial class SettingsPage : ContentPage
{
    private readonly BackupService _backupService;
    private readonly RestoreService _restoreService;
    private readonly AppLockService _appLock;
    private readonly DriveBackupService _driveBackup;
    private bool _loadingDrive;

    public SettingsPage(
        BackupService backupService,
        RestoreService restoreService,
        AppLockService appLock,
        DriveBackupService driveBackup)
    {
        InitializeComponent();
        _backupService = backupService;
        _restoreService = restoreService;
        _appLock = appLock;
        _driveBackup = driveBackup;
        UpdateThemeButtons();
        UpdateAppLockStatus();
        LoadDriveSettings();
    }

    // ---------- App lock ----------

    private void UpdateAppLockStatus()
    {
        AppLockStatus.Text = !_appLock.IsEnabled
            ? "Off. Ask for a PIN when opening the app."
            : _appLock.UseBiometrics && AppLockService.BiometricsSupported
                ? "On: PIN or fingerprint"
                : "On: PIN";
    }

    private async void OnAppLockTapped(object? sender, TappedEventArgs e)
    {
        try
        {
            if (!_appLock.IsEnabled)
                await TurnOnAppLockAsync();
            else
                await ChangeAppLockAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("App lock", ex.Message, "OK");
        }

        UpdateAppLockStatus();
    }

    private async Task TurnOnAppLockAsync()
    {
        if (await AskNewPinAsync() is not string pin)
            return;

        await _appLock.SetPinAsync(pin);

        if (AppLockService.BiometricsSupported)
        {
            _appLock.UseBiometrics = await DisplayAlertAsync(
                "Fingerprint",
                "Also unlock with your fingerprint or face? The PIN always works too.",
                "Yes",
                "No");
        }

        await DisplayAlertAsync(
            "App lock on",
            "Arupiya will ask for your PIN when it opens and after 30 seconds away. " +
            "If you forget the PIN, the only way back in is clearing the app's data, which also erases your records, so keep a backup.",
            "OK");
    }

    private async Task ChangeAppLockAsync()
    {
        var options = new List<PopupOption> { new("change", "Change PIN") };

        if (AppLockService.BiometricsSupported)
        {
            options.Add(new PopupOption("biometrics", _appLock.UseBiometrics
                ? "Stop using fingerprint"
                : "Also use fingerprint"));
        }

        options.Add(new PopupOption("off", "Turn off app lock", IsDestructive: true));

        var result = await this.ShowPopupAsync<string>(new OptionsPopup("App lock", options));

        if (string.IsNullOrEmpty(result.Result))
            return;

        // Every change needs the current PIN.
        var current = await DisplayPromptAsync(
            "Current PIN", "Enter your current PIN:", keyboard: Keyboard.Numeric, maxLength: 8);

        if (current is null)
            return;

        if (!await _appLock.VerifyPinAsync(current))
        {
            await DisplayAlertAsync("App lock", "Wrong PIN.", "OK");
            return;
        }

        switch (result.Result)
        {
            case "change":
                if (await AskNewPinAsync() is string pin)
                    await _appLock.SetPinAsync(pin);
                break;

            case "biometrics":
                _appLock.UseBiometrics = !_appLock.UseBiometrics;
                break;

            case "off":
                _appLock.Disable();
                break;
        }
    }

    private async Task<string?> AskNewPinAsync()
    {
        var pin = await DisplayPromptAsync(
            "Choose a PIN", "4 to 8 digits:", keyboard: Keyboard.Numeric, maxLength: 8);

        if (pin is null)
            return null;

        if (!PinHasher.IsValidPin(pin))
        {
            await DisplayAlertAsync("App lock", "Use 4 to 8 digits.", "OK");
            return null;
        }

        var again = await DisplayPromptAsync(
            "Confirm PIN", "Enter the same PIN again:", keyboard: Keyboard.Numeric, maxLength: 8);

        if (again != pin)
        {
            if (again is not null)
                await DisplayAlertAsync("App lock", "The PINs did not match.", "OK");
            return null;
        }

        return pin;
    }

    // ---------- Google Drive ----------

    private void LoadDriveSettings()
    {
        DriveSection.IsVisible = DriveBackupService.IsSupported;

        _loadingDrive = true;
        DriveWeeklySwitch.IsToggled = DriveBackupService.WeeklyEnabled;
        _loadingDrive = false;

        UpdateDriveStatus();
    }

    private void UpdateDriveStatus()
    {
        DriveStatus.Text = DriveBackupService.LastBackupUtc is DateTime last
            ? $"Last backup: {last.ToLocalTime():dd MMM yyyy, HH:mm}"
            : "No backup from this phone yet.";
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        // The weekly backup may have run since the page was built.
        UpdateDriveStatus();
    }

    private async void OnDriveBackupClicked(object? sender, EventArgs e)
    {
        SetDriveBusy(true);

        try
        {
            if (await _driveBackup.BackupAsync(interactive: true))
            {
                UpdateDriveStatus();
                await DisplayAlertAsync("Google Drive", "Backup saved to your Google Drive.", "OK");
            }
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Drive backup failed", ex.Message, "OK");
        }
        finally
        {
            SetDriveBusy(false);
        }
    }

    private async void OnDriveRestoreClicked(object? sender, EventArgs e)
    {
        SetDriveBusy(true);

        try
        {
            var backups = await _driveBackup.GetBackupsAsync(interactive: true);

            if (backups is null)
                return;

            if (backups.Count == 0)
            {
                await DisplayAlertAsync("Google Drive", "There are no Arupiya backups in this Google account.", "OK");
                return;
            }

            var options = backups
                .Select(b => new PopupOption(
                    b.Id,
                    $"{b.CreatedAt:dd MMM yyyy, HH:mm}  ({b.SizeBytes / 1024.0 / 1024.0:0.0} MB)"))
                .ToList();

            var choice = await this.ShowPopupAsync<string>(
                new OptionsPopup("Restore which backup?", options));

            if (backups.FirstOrDefault(b => b.Id == choice.Result) is not DriveBackup backup)
                return;

            var restore = await _driveBackup.PrepareRestoreAsync(backup);
            var preview = restore.Preview;

            var last = preview.LastTransaction is DateTime date
                ? $", latest on {date:dd MMM yyyy}"
                : string.Empty;

            var photos = restore.ReceiptCount > 0
                ? $" and {restore.ReceiptCount} receipt photo(s)"
                : string.Empty;

            var confirmed = await DisplayAlertAsync(
                "Restore from Drive",
                $"This backup has {preview.TransactionCount} transaction(s){last}{photos}.\n\n" +
                "Restoring REPLACES all data in this app. A copy of your " +
                "current data is kept on the phone first.",
                "Restore",
                "Cancel");

            if (!confirmed)
                return;

            await _driveBackup.CompleteRestoreAsync(restore);

            await DisplayAlertAsync("Restore complete", "Your records have been restored.", "OK");

            // Rebuild the UI so every page loads the restored data.
            if (Application.Current?.Windows.FirstOrDefault() is Window window)
                window.Page = new AppShell();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Drive restore failed", ex.Message, "OK");
        }
        finally
        {
            SetDriveBusy(false);
        }
    }

    private void OnDriveWeeklyToggled(object? sender, ToggledEventArgs e)
    {
        if (_loadingDrive)
            return;

        DriveBackupService.WeeklyEnabled = e.Value;

        // Sign in now, so the silent weekly backup can run later.
        if (e.Value && DriveBackupService.LastBackupUtc is null)
            OnDriveBackupClicked(sender, EventArgs.Empty);
    }

    private void SetDriveBusy(bool busy)
    {
        DriveBackupButton.IsEnabled = !busy;
        DriveRestoreButton.IsEnabled = !busy;
        DriveIndicator.IsVisible = busy;
        DriveIndicator.IsRunning = busy;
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
