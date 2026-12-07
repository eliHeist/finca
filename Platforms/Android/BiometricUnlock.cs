using System.Runtime.Versioning;
using Android.Content.PM;
using Android.Hardware.Biometrics;
using Android.OS;
using Java.Util.Concurrent;

namespace FinanceTracker.Services;

/// <summary>
/// Fingerprint/face unlock with the framework BiometricPrompt (Android 9+),
/// so no AndroidX package is needed. The PIN always remains the fallback.
/// </summary>
[SupportedOSPlatform("android28.0")]
internal static class BiometricUnlock
{
    public static bool IsAvailable()
    {
        var context = Platform.AppContext;

        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            var manager = (BiometricManager?)context.GetSystemService(global::Android.Content.Context.BiometricService);
            if (manager is null)
                return false;

            // 0 is BIOMETRIC_SUCCESS: enrolled and ready.
            var status = OperatingSystem.IsAndroidVersionAtLeast(30)
                ? manager.CanAuthenticate((int)BiometricManagerAuthenticators.BiometricWeak)
                : manager.CanAuthenticate();

            return (int)status == 0;
        }

        var packages = context.PackageManager;
        return packages?.HasSystemFeature(PackageManager.FeatureFingerprint) == true;
    }

    public static Task<bool> AuthenticateAsync(string title)
    {
        var activity = Platform.CurrentActivity;

        if (activity is null)
            return Task.FromResult(false);

        var result = new TaskCompletionSource<bool>();
        var executor = activity.MainExecutor!;

        var prompt = new BiometricPrompt.Builder(activity)
            .SetTitle(title)
            .SetNegativeButton("Use PIN", executor, new CancelListener(result))
            .Build();

        prompt.Authenticate(new CancellationSignal(), executor, new Callback(result));

        return result.Task;
    }

    private sealed class Callback(TaskCompletionSource<bool> result)
        : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? r) =>
            result.TrySetResult(true);

        // Cancelled, too many tries, no enrolled finger...: fall back to PIN.
        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString) =>
            result.TrySetResult(false);

        // A finger that did not match: the system prompt lets them retry.
        public override void OnAuthenticationFailed() { }
    }

    private sealed class CancelListener(TaskCompletionSource<bool> result)
        : Java.Lang.Object, global::Android.Content.IDialogInterfaceOnClickListener
    {
        public void OnClick(global::Android.Content.IDialogInterface? dialog, int which) =>
            result.TrySetResult(false);
    }
}
