using FinanceTracker.Services;

namespace FinanceTracker.Pages;

public partial class SettingsPage : ContentPage
{
    public SettingsPage()
    {
        InitializeComponent();
        UpdateThemeButtons();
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
