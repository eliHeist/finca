namespace FinanceTracker.Services;

/// <summary>
/// Optional PIN lock (with fingerprint/face unlock where the phone
/// supports it). Asked for at start and when returning to the app after
/// <see cref="RelockAfter"/> in the background.
///
/// The PIN hash lives in SecureStorage (Android Keystore-backed); the
/// on/off switches live in Preferences. If the hash cannot be read
/// (e.g. secure storage was reset) the lock turns itself off rather
/// than locking the user out of their data.
/// </summary>
public sealed class AppLockService
{
    private const string EnabledKey = "app_lock_enabled";
    private const string BiometricsKey = "app_lock_biometrics";
    private const string PinKey = "app_lock_pin";

    private const int FreeAttempts = 5;

    public static readonly TimeSpan RelockAfter = TimeSpan.FromSeconds(30);

    private int _failedAttempts;
    private DateTime _lockedOutUntil = DateTime.MinValue;

    public bool IsEnabled => Preferences.Default.Get(EnabledKey, false);

    public bool UseBiometrics
    {
        get => Preferences.Default.Get(BiometricsKey, false);
        set => Preferences.Default.Set(BiometricsKey, value);
    }

    /// <summary>True when this phone can offer fingerprint/face unlock.</summary>
    public static bool BiometricsSupported =>
#if ANDROID
        OperatingSystem.IsAndroidVersionAtLeast(28) &&
        BiometricUnlock.IsAvailable();
#else
        false;
#endif

    /// <summary>Turns the lock on, or changes the PIN.</summary>
    public async Task SetPinAsync(string pin)
    {
        if (!PinHasher.IsValidPin(pin))
            throw new ArgumentException("Use 4 to 8 digits.");

        await SecureStorage.Default.SetAsync(PinKey, PinHasher.Hash(pin));
        Preferences.Default.Set(EnabledKey, true);
        ResetAttempts();
    }

    public void Disable()
    {
        Preferences.Default.Set(EnabledKey, false);
        Preferences.Default.Set(BiometricsKey, false);
        SecureStorage.Default.Remove(PinKey);
        ResetAttempts();
    }

    /// <summary>
    /// Waiting time before another PIN attempt is allowed, after
    /// <see cref="FreeAttempts"/> wrong ones (doubles each time).
    /// </summary>
    public TimeSpan LockoutRemaining =>
        _lockedOutUntil > DateTime.UtcNow ? _lockedOutUntil - DateTime.UtcNow : TimeSpan.Zero;

    public async Task<bool> VerifyPinAsync(string pin)
    {
        if (LockoutRemaining > TimeSpan.Zero)
            return false;

        var stored = await ReadPinHashAsync();

        if (stored is null)
            return true; // lock was switched off because the hash is gone

        if (PinHasher.Verify(pin, stored))
        {
            ResetAttempts();
            return true;
        }

        _failedAttempts++;

        if (_failedAttempts >= FreeAttempts)
        {
            var extra = _failedAttempts - FreeAttempts;
            _lockedOutUntil = DateTime.UtcNow.AddSeconds(30 * Math.Pow(2, Math.Min(extra, 6)));
        }

        return false;
    }

    public Task<bool> AuthenticateWithBiometricsAsync()
    {
#if ANDROID
        if (OperatingSystem.IsAndroidVersionAtLeast(28))
            return BiometricUnlock.AuthenticateAsync("Unlock Arupiya");
#endif
        return Task.FromResult(false);
    }

    /// <summary>
    /// Whether the lock screen should show now. Turns the lock off if it
    /// is on but its PIN can no longer be read.
    /// </summary>
    public async Task<bool> ShouldLockAsync()
    {
        if (!IsEnabled)
            return false;

        if (await ReadPinHashAsync() is null)
        {
            Preferences.Default.Set(EnabledKey, false);
            return false;
        }

        return true;
    }

    private static async Task<string?> ReadPinHashAsync()
    {
        try
        {
            return await SecureStorage.Default.GetAsync(PinKey);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void ResetAttempts()
    {
        _failedAttempts = 0;
        _lockedOutUntil = DateTime.MinValue;
    }
}
