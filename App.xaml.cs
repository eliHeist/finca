using FinanceTracker.Data;
using FinanceTracker.Pages;
using FinanceTracker.Services;

namespace FinanceTracker;

public partial class App : Application
{
    private readonly DatabaseInitializer _databaseInitializer;
    private readonly DefaultDataSeeder _defaultDataSeeder;
    private readonly AppLockService _appLock;
    private readonly ReceiptService _receipts;
    private readonly DriveBackupService _driveBackup;

    public const string QuickAddExpense = "add_expense";
    public const string QuickAddIncome = "add_income";

    // A shortcut tapped before the Shell is ready (cold start, or locked).
    private string? _pendingQuickAction;

    private DateTime _backgroundedAtUtc = DateTime.MaxValue;
    private bool _isLockShowing;

    public App(
        DatabaseInitializer databaseInitializer,
        DefaultDataSeeder defaultDataSeeder,
        AppLockService appLock,
        ReceiptService receipts,
        DriveBackupService driveBackup)
    {
        InitializeComponent();

        _databaseInitializer = databaseInitializer;
        _defaultDataSeeder = defaultDataSeeder;
        _appLock = appLock;
        _receipts = receipts;
        _driveBackup = driveBackup;
    }

    protected override Window CreateWindow(
        IActivationState? activationState)
    {
        ThemeService.Initialize(this);

        var indicator = new ActivityIndicator
        {
            IsRunning = true,
            HorizontalOptions = LayoutOptions.Center
        };
        indicator.SetDynamicResource(
            ActivityIndicator.ColorProperty, "Accent");

        var label = new Label
        {
            Text = "Preparing your finances...",
            HorizontalOptions = LayoutOptions.Center
        };
        label.SetDynamicResource(Label.TextColorProperty, "TextMuted");

        var loadingPage = new ContentPage
        {
            Content = new VerticalStackLayout
            {
                VerticalOptions = LayoutOptions.Center,
                Spacing = 12,
                Children = { indicator, label }
            }
        };
        loadingPage.SetDynamicResource(
            VisualElement.BackgroundColorProperty, "PageBackground");

        var window = new Window(loadingPage);

        window.Stopped += (_, _) => _backgroundedAtUtc = DateTime.UtcNow;
        window.Resumed += async (_, _) => await LockAfterBackgroundAsync(window);

        InitializeDatabaseAsync(window);

        return window;
    }

    /// <summary>Opens the entry form for an app-icon shortcut.</summary>
    public void OpenQuickAction(string actionId)
    {
        _pendingQuickAction = actionId;

        if (!_isLockShowing && Windows.FirstOrDefault()?.Page is Shell)
            MainThread.BeginInvokeOnMainThread(async () => await RunPendingQuickActionAsync());
    }

    private async Task RunPendingQuickActionAsync()
    {
        var action = _pendingQuickAction;
        _pendingQuickAction = null;

        var page = action switch
        {
            QuickAddExpense => nameof(ExpensePage),
            QuickAddIncome => nameof(IncomePage),
            _ => null
        };

        if (page is null || Shell.Current is null)
            return;

        // Start from Home so Save (which returns to Home) and Back behave.
        await Shell.Current.GoToAsync("//HomePage", animate: false);
        await Shell.Current.GoToAsync(page);
    }

    // Covers the app with the lock screen when it comes back after a while
    // in the background; the Shell underneath keeps its place.
    private async Task LockAfterBackgroundAsync(Window window)
    {
        var away = DateTime.UtcNow - _backgroundedAtUtc;
        _backgroundedAtUtc = DateTime.MaxValue;

        if (_isLockShowing ||
            away < AppLockService.RelockAfter ||
            window.Page is not Shell shell ||
            !await _appLock.ShouldLockAsync())
        {
            return;
        }

        _isLockShowing = true;

        await shell.Navigation.PushModalAsync(new LockPage(_appLock, async () =>
        {
            await shell.Navigation.PopModalAsync(animated: false);
            _isLockShowing = false;
            await RunPendingQuickActionAsync();
        }), animated: false);
    }

    private async void InitializeDatabaseAsync(Window window)
    {
        try
        {
            await _databaseInitializer.InitializeAsync();
            await _defaultDataSeeder.SeedAsync();

            // Best effort: a failure here must not stop the app opening.
            try { await _receipts.PruneAsync(); } catch (Exception) { }

            if (await _appLock.ShouldLockAsync())
            {
                _isLockShowing = true;
                window.Page = new LockPage(_appLock, () =>
                {
                    _isLockShowing = false;
                    window.Page = new AppShell();
                    return RunPendingQuickActionAsync();
                });
            }
            else
            {
                window.Page = new AppShell();
                await RunPendingQuickActionAsync();
            }

            // Weekly Google Drive backup, if turned on. Silent and best effort;
            // waits a little so it does not slow down opening the app.
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(10));
                await _driveBackup.BackupIfDueAsync();
            });
        }
        catch (Exception ex)
        {
            if (window.Page is Page page)
            {
                await page.DisplayAlertAsync(
                    "Database error",
                    ex.Message,
                    "OK");
            }
        }
    }
}