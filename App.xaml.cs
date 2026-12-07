using FinanceTracker.Data;
using FinanceTracker.Services;

namespace FinanceTracker;

public partial class App : Application
{
    private readonly DatabaseInitializer _databaseInitializer;
    private readonly DefaultDataSeeder _defaultDataSeeder;

    public App(
        DatabaseInitializer databaseInitializer,
        DefaultDataSeeder defaultDataSeeder)
    {
        InitializeComponent();

        _databaseInitializer = databaseInitializer;
        _defaultDataSeeder = defaultDataSeeder;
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

        InitializeDatabaseAsync(window);

        return window;
    }

    private async void InitializeDatabaseAsync(Window window)
    {
        try
        {
            await _databaseInitializer.InitializeAsync();
            await _defaultDataSeeder.SeedAsync();

            window.Page = new AppShell();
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