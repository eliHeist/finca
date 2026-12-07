using FinanceTracker.Resources.Styles;

namespace FinanceTracker.Services;

public enum ThemeChoice
{
    System,
    Light,
    Dark
}

/// <summary>
/// Light/dark mode. The user's choice (System, Light or Dark) is saved in
/// Preferences. The active palette is applied by swapping the
/// LightTheme/DarkTheme dictionary in Application.Resources, which updates
/// every DynamicResource on screen.
/// </summary>
public static class ThemeService
{
    private const string PreferenceKey = "app_theme";

    private static bool _initialized;

    public static ThemeChoice Choice
    {
        get => Enum.TryParse<ThemeChoice>(
                Preferences.Default.Get(PreferenceKey, nameof(ThemeChoice.System)),
                out var choice)
            ? choice
            : ThemeChoice.System;
        private set => Preferences.Default.Set(PreferenceKey, value.ToString());
    }

    /// <summary>Applies the saved choice and follows system changes.</summary>
    public static void Initialize(Application app)
    {
        if (!_initialized)
        {
            app.RequestedThemeChanged += (_, e) => Apply(app, e.RequestedTheme);
            _initialized = true;
        }

        app.UserAppTheme = ToAppTheme(Choice);
        Apply(app, app.RequestedTheme);
    }

    public static void SetChoice(ThemeChoice choice)
    {
        if (Application.Current is not Application app)
            return;

        Choice = choice;
        app.UserAppTheme = ToAppTheme(choice);

        // RequestedThemeChanged does not fire if the effective theme
        // stays the same, so apply explicitly.
        Apply(app, app.RequestedTheme);
    }

    private static AppTheme ToAppTheme(ThemeChoice choice) => choice switch
    {
        ThemeChoice.Light => AppTheme.Light,
        ThemeChoice.Dark => AppTheme.Dark,
        _ => AppTheme.Unspecified
    };

    private static void Apply(Application app, AppTheme theme)
    {
        var isDark = theme != AppTheme.Light;
        var dictionaries = app.Resources.MergedDictionaries;

        var current = dictionaries.FirstOrDefault(d =>
            d is LightTheme or DarkTheme);

        if ((isDark && current is DarkTheme) ||
            (!isDark && current is LightTheme))
        {
            UpdateStatusBar(isDark);
            return;
        }

        ResourceDictionary replacement = isDark
            ? new DarkTheme()
            : new LightTheme();

        if (current is null)
        {
            dictionaries.Add(replacement);
        }
        else
        {
            // Keep the position so Styles.xaml still merges after it.
            var list = dictionaries.ToList();
            var index = list.IndexOf(current);

            dictionaries.Clear();
            list[index] = replacement;

            foreach (var dictionary in list)
                dictionaries.Add(dictionary);
        }

        UpdateStatusBar(isDark);
    }

    private static void UpdateStatusBar(bool isDark)
    {
#if ANDROID
        // Status bar colour and icon style need Android 6+.
        if (!OperatingSystem.IsAndroidVersionAtLeast(23))
            return;

        try
        {
            if (Application.Current?.Resources.TryGetValue(
                    "PageBackground", out var value) == true &&
                value is Color color)
            {
                CommunityToolkit.Maui.Core.Platform.StatusBar.SetColor(color);
            }

            CommunityToolkit.Maui.Core.Platform.StatusBar.SetStyle(isDark
                ? CommunityToolkit.Maui.Core.StatusBarStyle.LightContent
                : CommunityToolkit.Maui.Core.StatusBarStyle.DarkContent);
        }
        catch (Exception)
        {
            // No activity yet (very early startup); the next Apply fixes it.
        }
#endif
    }
}
