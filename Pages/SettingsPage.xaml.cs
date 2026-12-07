using System.Globalization;
using Microsoft.Data.Sqlite;

namespace FinanceTracker.Pages;

public partial class SettingsPage : ContentPage
{
    public SettingsPage()
    {
        InitializeComponent();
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

    /// <summary>
    /// Writes a consistent copy of the database (VACUUM INTO) and opens the
    /// share sheet so it can be saved and imported into the new app.
    /// Read-only: the app's own data is not changed.
    /// </summary>
    private async void OnExportClicked(object? sender, EventArgs e)
    {
        ExportButton.IsEnabled = false;

        try
        {
            var source = Path.Combine(FileSystem.AppDataDirectory, "ft.db");

            var stamp = DateTime.Now.ToString(
                "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);

            var target = Path.Combine(
                FileSystem.CacheDirectory,
                $"arupiya-old-backup-{stamp}.db");

            if (File.Exists(target))
                File.Delete(target);

            await using (var connection = new SqliteConnection(
                $"Data Source={source}"))
            {
                await connection.OpenAsync();

                await using var command = connection.CreateCommand();
                command.CommandText = "VACUUM INTO $target;";
                command.Parameters.AddWithValue("$target", target);
                await command.ExecuteNonQueryAsync();
            }

            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "Save Arupiya backup",
                File = new ShareFile(target, "application/vnd.sqlite3")
            });
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync(
                "Export failed",
                $"The database could not be exported: {ex.Message}",
                "OK");
        }
        finally
        {
            ExportButton.IsEnabled = true;
        }
    }
}
