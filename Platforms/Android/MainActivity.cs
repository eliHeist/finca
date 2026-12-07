using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AppModel = Microsoft.Maui.ApplicationModel;

namespace FinanceTracker;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
// App-icon shortcuts (AppActions: Add expense / Add income) arrive as this intent.
[IntentFilter(new[] { AppModel.Platform.Intent.ActionAppAction }, Categories = new[] { Intent.CategoryDefault })]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnResume()
    {
        base.OnResume();
        AppModel.Platform.OnResume(this);
    }

    // Google's consent screen for Drive backups reports back here.
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);

        if (requestCode == FinanceTracker.Services.GoogleDriveAuth.ConsentRequestCode)
            FinanceTracker.Services.GoogleDriveAuth.OnConsentResult(this, resultCode, data);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        AppModel.Platform.OnNewIntent(intent);
    }
}
