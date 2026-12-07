using FinanceTracker.Data;
using FinanceTracker.Pages;
using FinanceTracker.Services;

namespace FinanceTracker;

public partial class App : Application
{
    private readonly DatabaseInitializer _databaseInitializer;
    private readonly DefaultDataSeeder _defaultDataSeeder;
    private readonly AppLockService _appLock;

    private DateTime _backgroundedAtUtc = DateTime.MaxValue;
    private bool _isLockShowing;

    public App(
        DatabaseInitializer databaseInitializer,
        DefaultDataSeeder defaultDataSeeder,
        AppLockService appLock)
    {
        InitializeComponent();

        _databaseInitializer = databaseInitializer;
        _defaultDataSeeder = defaultDataSeeder;
        _appLock = appLock;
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
        }), animated: false);
    }

    private async void InitializeDatabaseAsync(Window window)
    {
        try
        {
            await _databaseInitializer.InitializeAsync();
            await _defaultDataSeeder.SeedAsync();

            if (await _appLock.ShouldLockAsync())
            {
                _isLockShowing = true;
                window.Page = new LockPage(_appLock, () =>
                {
                    _isLockShowing = false;
                    window.Page = new AppShell();
                    return Task.CompletedTask;
                });
            }
            else
            {
                window.Page = new AppShell();
            }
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