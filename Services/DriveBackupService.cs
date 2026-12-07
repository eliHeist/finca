using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FinanceTracker.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Services;

/// <summary>
/// Backups to the hidden "app data" folder of the user's own Google Drive
/// (drive.appdata scope: only this app can see it, and it sees nothing
/// else). Each backup is a zip holding arupiya.db (a VACUUM INTO snapshot,
/// the same file as Settings > Database file) and receipts/*.jpg. The
/// newest <see cref="KeepCount"/> are kept. Restoring goes through
/// <see cref="RestoreService"/>, so it gets the same checks, schema
/// upgrade and safety copy as importing a .db file.
/// </summary>
public sealed partial class DriveBackupService(
    IDbContextFactory<FinanceDbContext> dbFactory,
    RestoreService restoreService)
{
    public const int KeepCount = 5;

    private const string WeeklyKey = "drive.weekly";
    private const string LastBackupKey = "drive.lastBackupUtc";
    private const string DatabaseEntry = "arupiya.db";
    private const string ReceiptsPrefix = "receipts/";

    private const string FilesUrl = "https://www.googleapis.com/drive/v3/files";
    private const string UploadUrl = "https://www.googleapis.com/upload/drive/v3/files?uploadType=resumable";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    // A manual backup and the weekly one must not run at the same time.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static string ReceiptsFolder => Path.Combine(FileSystem.AppDataDirectory, "receipts");

    public static bool IsSupported => OperatingSystem.IsAndroid();

    public static bool WeeklyEnabled
    {
        get => Preferences.Default.Get(WeeklyKey, false);
        set => Preferences.Default.Set(WeeklyKey, value);
    }

    public static DateTime? LastBackupUtc
    {
        get
        {
            var text = Preferences.Default.Get(LastBackupKey, string.Empty);
            return DateTime.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var value) ? value : null;
        }
        private set => Preferences.Default.Set(LastBackupKey,
            value?.ToString("o", CultureInfo.InvariantCulture) ?? string.Empty);
    }

    // ---------- Backup ----------

    /// <summary>
    /// Uploads a new backup and removes the oldest beyond <see cref="KeepCount"/>.
    /// Returns false if Google sign-in is needed but <paramref name="interactive"/>
    /// is false (or the user cancelled it).
    /// </summary>
    public async Task<bool> BackupAsync(bool interactive)
    {
        await Gate.WaitAsync();

        string? zipPath = null;

        try
        {
            if (await GetTokenAsync(interactive) is not string token)
                return false;

            zipPath = await CreateZipAsync();

            var name = $"arupiya-{DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture)}.zip";
            await UploadAsync(token, zipPath, name);

            LastBackupUtc = DateTime.UtcNow;

            // Keep the newest few; a failed clean-up is retried next time.
            try
            {
                var backups = await ListAsync(token);
                foreach (var old in backups.Skip(KeepCount))
                    await DeleteAsync(token, old.Id);
            }
            catch (Exception) { }

            return true;
        }
        finally
        {
            if (zipPath is not null && File.Exists(zipPath))
                File.Delete(zipPath);

            Gate.Release();
        }
    }

    /// <summary>Best-effort weekly backup at start-up; never asks the user anything.</summary>
    public async Task BackupIfDueAsync()
    {
        if (!IsSupported || !WeeklyEnabled)
            return;

        if (LastBackupUtc is DateTime last && DateTime.UtcNow - last < TimeSpan.FromDays(7))
            return;

        try
        {
            await BackupAsync(interactive: false);
        }
        catch (Exception)
        {
            // No network, signed out, etc.: try again next start.
        }
    }

    // ---------- Restore ----------

    /// <summary>Backups on Drive, newest first. Null if sign-in was cancelled.</summary>
    public async Task<IReadOnlyList<DriveBackup>?> GetBackupsAsync(bool interactive)
    {
        if (await GetTokenAsync(interactive) is not string token)
            return null;

        return await ListAsync(token);
    }

    /// <summary>Downloads a backup and checks it (nothing is changed yet).</summary>
    public async Task<DriveRestore> PrepareRestoreAsync(DriveBackup backup)
    {
        var token = await GetTokenAsync(interactive: true)
            ?? throw new InvalidOperationException("Google sign-in was cancelled.");

        var zipPath = Path.Combine(FileSystem.CacheDirectory, "drive-restore.zip");

        using (var request = new HttpRequestMessage(HttpMethod.Get, $"{FilesUrl}/{backup.Id}?alt=media"))
        {
            Authorize(request, token);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            await EnsureSuccessAsync(response);

            await using var file = File.Create(zipPath);
            await response.Content.CopyToAsync(file);
        }

        using var zip = ZipFile.OpenRead(zipPath);
        var entry = zip.GetEntry(DatabaseEntry)
            ?? throw new InvalidOperationException("This Drive backup has no database in it.");

        await using var database = entry.Open();
        var preview = await restoreService.PrepareAsync(database);

        var receipts = zip.Entries.Count(e => IsReceiptEntry(e.FullName));
        return new DriveRestore(zipPath, preview, receipts);
    }

    /// <summary>Replaces this app's data (and receipt photos) with the backup.</summary>
    public async Task CompleteRestoreAsync(DriveRestore restore)
    {
        await restoreService.ImportAsync(restore.Preview);

        using (var zip = ZipFile.OpenRead(restore.ZipPath))
        {
            Directory.CreateDirectory(ReceiptsFolder);

            foreach (var entry in zip.Entries.Where(e => IsReceiptEntry(e.FullName)))
            {
                var target = Path.Combine(ReceiptsFolder, entry.Name);
                entry.ExtractToFile(target, overwrite: true);
            }
        }

        File.Delete(restore.ZipPath);
    }

    // ---------- Helpers ----------

    private static async Task<string?> GetTokenAsync(bool interactive)
    {
#if ANDROID
        return await GoogleDriveAuth.GetAccessTokenAsync(interactive);
#else
        await Task.CompletedTask;
        throw new PlatformNotSupportedException("Google Drive backup needs Android.");
#endif
    }

    private async Task<string> CreateZipAsync()
    {
        var databasePath = Path.Combine(FileSystem.CacheDirectory, "drive-backup.db");
        var zipPath = Path.Combine(FileSystem.CacheDirectory, "drive-backup.zip");

        foreach (var path in new[] { databasePath, zipPath })
        {
            if (File.Exists(path))
                File.Delete(path);
        }

        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            await db.Database.ExecuteSqlAsync($"VACUUM INTO {databasePath}");
        }

        await using (var stream = File.Create(zipPath))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(databasePath, DatabaseEntry, CompressionLevel.Optimal);

            if (Directory.Exists(ReceiptsFolder))
            {
                foreach (var photo in Directory.GetFiles(ReceiptsFolder, "*.jpg"))
                {
                    var name = ReceiptsPrefix + Path.GetFileName(photo);
                    if (IsReceiptEntry(name))
                        zip.CreateEntryFromFile(photo, name, CompressionLevel.NoCompression);
                }
            }
        }

        File.Delete(databasePath);
        return zipPath;
    }

    // Resumable upload: start a session with the metadata, then send the file.
    private static async Task UploadAsync(string token, string zipPath, string name)
    {
        var metadata = JsonSerializer.Serialize(
            new { name, parents = new[] { "appDataFolder" } });

        Uri session;

        using (var start = new HttpRequestMessage(HttpMethod.Post, UploadUrl))
        {
            Authorize(start, token);
            start.Headers.Add("X-Upload-Content-Type", "application/zip");
            start.Content = new StringContent(metadata, Encoding.UTF8, "application/json");

            using var response = await Http.SendAsync(start);
            await EnsureSuccessAsync(response);

            session = response.Headers.Location
                ?? throw new InvalidOperationException("Google Drive did not start the upload.");
        }

        await using var file = File.OpenRead(zipPath);
        using var upload = new HttpRequestMessage(HttpMethod.Put, session)
        {
            Content = new StreamContent(file)
        };
        upload.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");

        using var done = await Http.SendAsync(upload);
        await EnsureSuccessAsync(done);
    }

    private static async Task<List<DriveBackup>> ListAsync(string token)
    {
        var url = $"{FilesUrl}?spaces=appDataFolder&pageSize=100" +
                  "&orderBy=createdTime%20desc&fields=files(id,name,size,createdTime)";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        Authorize(request, token);

        using var response = await Http.SendAsync(request);
        await EnsureSuccessAsync(response);

        var list = await response.Content.ReadFromJsonAsync(DriveJson.Default.DriveFileList);

        return (list?.Files ?? [])
            .Where(f => f.Name.StartsWith("arupiya-", StringComparison.Ordinal))
            .Select(f => new DriveBackup(
                f.Id,
                f.Name,
                f.CreatedTime.ToLocalTime(),
                long.TryParse(f.Size, out var size) ? size : 0))
            .ToList();
    }

    private static async Task DeleteAsync(string token, string id)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{FilesUrl}/{id}");
        Authorize(request, token);

        using var response = await Http.SendAsync(request);
        await EnsureSuccessAsync(response);
    }

    private static void Authorize(HttpRequestMessage request, string token) =>
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return;

        var body = await response.Content.ReadAsStringAsync();
        var detail = body.Length > 300 ? body[..300] : body;

        throw new InvalidOperationException(
            $"Google Drive answered {(int)response.StatusCode} {response.ReasonPhrase}. {detail}".Trim());
    }

    // Only <32 hex digits>.jpg directly under receipts/: never a path elsewhere.
    private static bool IsReceiptEntry(string name) => ReceiptEntryRegex().IsMatch(name);

    [GeneratedRegex(@"^receipts/[0-9a-f]{32}\.jpg$")]
    private static partial Regex ReceiptEntryRegex();
}

public sealed record DriveBackup(string Id, string Name, DateTime CreatedAt, long SizeBytes);

public sealed record DriveRestore(string ZipPath, BackupPreview Preview, int ReceiptCount);

internal sealed class DriveFileList
{
    [JsonPropertyName("files")]
    public List<DriveFile>? Files { get; set; }
}

internal sealed class DriveFile
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    // Drive sends size as a string.
    [JsonPropertyName("size")]
    public string? Size { get; set; }

    [JsonPropertyName("createdTime")]
    public DateTime CreatedTime { get; set; }
}

[JsonSerializable(typeof(DriveFileList))]
internal sealed partial class DriveJson : JsonSerializerContext;
