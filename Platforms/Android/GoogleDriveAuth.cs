using Android.App;
using Android.Content;
using Android.Gms.Auth.Api.Identity;
using Android.Gms.Common.Apis;
using Android.Gms.Extensions;

namespace FinanceTracker.Services;

/// <summary>
/// Gets a Google access token for the Drive "app data" folder with Google
/// Play Services' AuthorizationClient. Google recognises the app by package
/// name + signing-key SHA-1 (the Android OAuth clients in the Cloud
/// project), so no client id lives in the app. Only the drive.appdata
/// scope is asked for: the app cannot see any other Drive files.
/// </summary>
public static class GoogleDriveAuth
{
    public const string DriveAppDataScope = "https://www.googleapis.com/auth/drive.appdata";

    // Request code for the Google consent screen (MainActivity.OnActivityResult).
    public const int ConsentRequestCode = 4931;

    private static TaskCompletionSource<string?>? _pendingConsent;

    /// <summary>
    /// Returns an access token, or null if the user must be asked and
    /// <paramref name="interactive"/> is false (or they said no).
    /// </summary>
    public static async Task<string?> GetAccessTokenAsync(bool interactive)
    {
        var activity = Platform.CurrentActivity
            ?? throw new InvalidOperationException("The app is not in front.");

        var request = AuthorizationRequest.InvokeBuilder()
            .SetRequestedScopes([new Scope(DriveAppDataScope)])
            .Build();

        var result = await Identity.GetAuthorizationClient(activity)
            .Authorize(request)
            .AsAsync<AuthorizationResult>();

        if (!result.HasResolution)
            return result.AccessToken;

        if (!interactive || result.PendingIntent is null)
            return null;

        // Show Google's account picker / consent screen.
        _pendingConsent?.TrySetResult(null);
        var consent = new TaskCompletionSource<string?>();
        _pendingConsent = consent;

        await MainThread.InvokeOnMainThreadAsync(() =>
            activity.StartIntentSenderForResult(
                result.PendingIntent.IntentSender,
                ConsentRequestCode,
                null,
                0,
                0,
                0,
                null));

        return await consent.Task;
    }

    /// <summary>Called by MainActivity with the consent screen's result.</summary>
    public static void OnConsentResult(Activity activity, Result resultCode, Intent? data)
    {
        var consent = _pendingConsent;
        _pendingConsent = null;

        if (consent is null)
            return;

        if (resultCode != Result.Ok || data is null)
        {
            consent.TrySetResult(null);
            return;
        }

        try
        {
            var result = Identity.GetAuthorizationClient(activity)
                .GetAuthorizationResultFromIntent(data);
            consent.TrySetResult(result.AccessToken);
        }
        catch (Exception ex)
        {
            consent.TrySetException(ex);
        }
    }
}
