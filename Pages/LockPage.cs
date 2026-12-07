using FinanceTracker.Services;

namespace FinanceTracker.Pages;

/// <summary>
/// Shown at start and on return to the app when the app lock is on.
/// Built in code so it can appear before the Shell exists.
/// </summary>
public sealed class LockPage : ContentPage
{
    private readonly AppLockService _appLock;
    private readonly Func<Task> _onUnlocked;
    private readonly Entry _pinEntry;
    private readonly Label _message;
    private bool _triedBiometrics;
    private bool _unlocked;

    public LockPage(AppLockService appLock, Func<Task> onUnlocked)
    {
        _appLock = appLock;
        _onUnlocked = onUnlocked;

        Shell.SetNavBarIsVisible(this, false);
        this.SetDynamicResource(BackgroundColorProperty, "PageBackground");

        var icon = new Image
        {
            Source = "icons/wallet.png",
            WidthRequest = 56,
            HeightRequest = 56,
            HorizontalOptions = LayoutOptions.Center
        };

        var title = new Label
        {
            Text = "Arupiya is locked",
            FontSize = 24,
            FontAttributes = FontAttributes.Bold,
            HorizontalOptions = LayoutOptions.Center
        };
        title.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        _pinEntry = new Entry
        {
            Placeholder = "PIN",
            IsPassword = true,
            Keyboard = Keyboard.Numeric,
            MaxLength = 8,
            FontSize = 22,
            HorizontalTextAlignment = TextAlignment.Center,
            BackgroundColor = Colors.Transparent
        };
        _pinEntry.SetDynamicResource(Entry.TextColorProperty, "TextPrimary");
        _pinEntry.SetDynamicResource(Entry.PlaceholderColorProperty, "TextMuted");
        _pinEntry.Completed += async (_, _) => await UnlockWithPinAsync();

        var pinBox = new Border
        {
            Padding = new Thickness(16, 4),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
            Content = _pinEntry
        };
        pinBox.SetDynamicResource(BackgroundColorProperty, "Surface");
        pinBox.SetDynamicResource(Border.StrokeProperty, "Border");

        var unlock = new Button
        {
            Text = "Unlock",
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            CornerRadius = 14,
            HeightRequest = 50
        };
        unlock.SetDynamicResource(BackgroundColorProperty, "Accent");
        unlock.Clicked += async (_, _) => await UnlockWithPinAsync();

        var biometrics = new Button
        {
            Text = "Use fingerprint",
            CornerRadius = 14,
            HeightRequest = 46,
            IsVisible = _appLock.UseBiometrics && AppLockService.BiometricsSupported
        };
        biometrics.SetDynamicResource(BackgroundColorProperty, "SurfaceAlt");
        biometrics.SetDynamicResource(Button.TextColorProperty, "TextPrimary");
        biometrics.Clicked += async (_, _) => await UnlockWithBiometricsAsync();

        _message = new Label
        {
            FontSize = 13,
            HorizontalTextAlignment = TextAlignment.Center
        };
        _message.SetDynamicResource(Label.TextColorProperty, "Error");

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(32),
            Spacing = 18,
            VerticalOptions = LayoutOptions.Center,
            Children = { icon, title, pinBox, unlock, biometrics, _message }
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (!_triedBiometrics && _appLock.UseBiometrics && AppLockService.BiometricsSupported)
        {
            _triedBiometrics = true;
            await UnlockWithBiometricsAsync();
        }
        else
        {
            _pinEntry.Focus();
        }
    }

    // Back leaves the app (to the home screen) instead of skipping the lock.
    protected override bool OnBackButtonPressed()
    {
#if ANDROID
        Platform.CurrentActivity?.MoveTaskToBack(true);
#endif
        return true;
    }

    private async Task UnlockWithPinAsync()
    {
        var wait = _appLock.LockoutRemaining;

        if (wait > TimeSpan.Zero)
        {
            _message.Text = $"Too many wrong PINs. Try again in {Math.Ceiling(wait.TotalSeconds)} s.";
            return;
        }

        if (await _appLock.VerifyPinAsync(_pinEntry.Text ?? string.Empty))
        {
            await FinishAsync();
            return;
        }

        _pinEntry.Text = string.Empty;
        wait = _appLock.LockoutRemaining;
        _message.Text = wait > TimeSpan.Zero
            ? $"Too many wrong PINs. Try again in {Math.Ceiling(wait.TotalSeconds)} s."
            : "Wrong PIN.";
    }

    private async Task UnlockWithBiometricsAsync()
    {
        if (await _appLock.AuthenticateWithBiometricsAsync())
            await FinishAsync();
        else
            _pinEntry.Focus();
    }

    private async Task FinishAsync()
    {
        if (_unlocked)
            return;

        _unlocked = true;
        _message.Text = string.Empty;
        await _onUnlocked();
    }
}
