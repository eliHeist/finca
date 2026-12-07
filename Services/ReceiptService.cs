using FinanceTracker.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Services;

/// <summary>
/// Receipt photos, one per transaction, kept as files named after the
/// transaction id in AppData/receipts (no database change). They are not
/// inside .db/JSON/CSV backups. Files whose transaction is gone are
/// removed by <see cref="PruneAsync"/> at start-up.
/// </summary>
public sealed class ReceiptService(
    IDbContextFactory<FinanceDbContext> dbFactory)
{
    private static string Folder => Path.Combine(FileSystem.AppDataDirectory, "receipts");

    public static string PathFor(Guid transactionId) =>
        Path.Combine(Folder, $"{transactionId:N}.jpg");

    public bool Has(Guid transactionId) => File.Exists(PathFor(transactionId));

    /// <summary>Copies the photo in, replacing any earlier one.</summary>
    public async Task SaveAsync(Guid transactionId, FileResult photo)
    {
        Directory.CreateDirectory(Folder);

        var target = PathFor(transactionId);
        var temp = target + ".tmp";

        await using (var source = await photo.OpenReadAsync())
        await using (var file = File.Create(temp))
        {
            await source.CopyToAsync(file);
        }

        File.Move(temp, target, overwrite: true);
    }

    public void Delete(Guid transactionId)
    {
        var path = PathFor(transactionId);

        if (File.Exists(path))
            File.Delete(path);
    }

    /// <summary>Removes photos whose transaction was deleted (anywhere in the app).</summary>
    public async Task PruneAsync()
    {
        if (!Directory.Exists(Folder))
            return;

        var files = Directory.GetFiles(Folder, "*.jpg");

        if (files.Length == 0)
            return;

        await using var db = await dbFactory.CreateDbContextAsync();
        var ids = (await db.Transactions.Select(t => t.Id).ToListAsync()).ToHashSet();

        foreach (var file in files)
        {
            if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var id) &&
                !ids.Contains(id))
            {
                File.Delete(file);
            }
        }
    }
}
