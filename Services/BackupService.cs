using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinanceTracker.Data;
using FinanceTracker.Models;
using Microsoft.EntityFrameworkCore;

namespace FinanceTracker.Services;

/// <summary>
/// Writes backup files to the cache directory; the caller shares them
/// (Settings uses the system share sheet so the user can save to Files,
/// Drive, WhatsApp, etc.). Export only: nothing here modifies data.
/// </summary>
public sealed class BackupService(
    IDbContextFactory<FinanceDbContext> dbFactory)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Complete copy of the database, openable with any SQLite tool.
    /// Uses VACUUM INTO, which produces a consistent snapshot.
    /// </summary>
    public async Task<BackupFile> ExportSqliteAsync()
    {
        var path = NewPath("db");

        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Database.ExecuteSqlAsync($"VACUUM INTO {path}");

        return new BackupFile(path, "application/vnd.sqlite3");
    }

    /// <summary>All tables in one JSON document.</summary>
    public async Task<BackupFile> ExportJsonAsync()
    {
        var path = NewPath("json");
        var data = await LoadAsync();

        var document = new
        {
            format = "arupiya-backup",
            schemaVersion = SchemaUpgrader.LatestVersion,
            appVersion = AppInfo.Current.VersionString,
            exportedAtUtc = DateTime.UtcNow,
            data.Accounts,
            data.Organizations,
            data.Categories,
            data.Transactions,
            data.Projects,
            data.ProjectGroups,
            data.ProjectItems,
            data.ProjectItemCharges,
            data.LedgerEntries,
            data.AllowancePolicies,
            data.PaymentMethods,
            data.RecurringEntries
        };

        await using (var stream = File.Create(path))
        {
            await JsonSerializer.SerializeAsync(stream, document, JsonOptions);
        }

        return new BackupFile(path, "application/json");
    }

    /// <summary>
    /// A zip with one CSV per table, plus transactions-readable.csv with
    /// names instead of ids (for spreadsheets).
    /// </summary>
    public async Task<BackupFile> ExportCsvAsync()
    {
        var path = NewPath("zip");
        var data = await LoadAsync();

        await using (var stream = File.Create(path))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            AddCsv(zip, "transactions-readable.csv", BuildReadableTransactions(data));
            AddCsv(zip, "accounts.csv", ToCsv(data.Accounts));
            AddCsv(zip, "organizations.csv", ToCsv(data.Organizations));
            AddCsv(zip, "categories.csv", ToCsv(data.Categories));
            AddCsv(zip, "transactions.csv", ToCsv(data.Transactions));
            AddCsv(zip, "projects.csv", ToCsv(data.Projects));
            AddCsv(zip, "project-groups.csv", ToCsv(data.ProjectGroups));
            AddCsv(zip, "project-items.csv", ToCsv(data.ProjectItems));
            AddCsv(zip, "project-item-charges.csv", ToCsv(data.ProjectItemCharges));
            AddCsv(zip, "ledger-entries.csv", ToCsv(data.LedgerEntries));
            AddCsv(zip, "allowance-policies.csv", ToCsv(data.AllowancePolicies));
            AddCsv(zip, "payment-methods.csv", ToCsv(data.PaymentMethods));
            AddCsv(zip, "recurring-entries.csv", ToCsv(data.RecurringEntries));
        }

        return new BackupFile(path, "application/zip");
    }

    // ---------- Helpers ----------

    private static string NewPath(string extension)
    {
        var stamp = DateTime.Now.ToString(
            "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);

        var path = Path.Combine(
            FileSystem.CacheDirectory,
            $"arupiya-backup-{stamp}.{extension}");

        if (File.Exists(path))
            File.Delete(path);

        return path;
    }

    private async Task<BackupData> LoadAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        return new BackupData(
            await db.Accounts.AsNoTracking().ToListAsync(),
            await db.Organizations.AsNoTracking().ToListAsync(),
            await db.Categories.AsNoTracking().ToListAsync(),
            await db.Transactions.AsNoTracking()
                .OrderBy(t => t.OccurredAt).ToListAsync(),
            await db.Projects.AsNoTracking().ToListAsync(),
            await db.ProjectGroups.AsNoTracking().ToListAsync(),
            await db.ProjectItems.AsNoTracking().ToListAsync(),
            await db.ProjectItemCharges.AsNoTracking().ToListAsync(),
            await db.LedgerEntries.AsNoTracking().ToListAsync(),
            await db.AllowancePolicies.AsNoTracking().ToListAsync(),
            await db.PaymentMethods.AsNoTracking().ToListAsync(),
            await db.RecurringEntries.AsNoTracking().ToListAsync());
    }

    private static string BuildReadableTransactions(BackupData data)
    {
        var categories = data.Categories.ToDictionary(c => c.Id, c => c.Name);
        var sources = data.Organizations.ToDictionary(o => o.Id, o => o.Name);
        var accounts = data.Accounts.ToDictionary(a => a.Id, a => a.Name);

        var csv = new StringBuilder();
        AppendRow(csv, ["Date", "Type", "Description", "Category",
            "Account", "Funded by", "Amount (UGX)"]);

        // Funding offsets are internal bookkeeping, not real income.
        foreach (var t in data.Transactions.Where(t =>
                     t.IsPosted && !t.IsExternalFundingOffset))
        {
            var accountId = t.Kind == TransactionKind.Income
                ? t.DestinationAccountId
                : t.SourceAccountId;

            AppendRow(csv,
            [
                t.OccurredAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                t.Kind.ToString(),
                t.Description,
                Lookup(categories, t.CategoryId),
                Lookup(accounts, accountId),
                Lookup(sources, t.OrganizationId),
                t.Amount.ToString(CultureInfo.InvariantCulture)
            ]);
        }

        return csv.ToString();
    }

    private static string Lookup(Dictionary<Guid, string> names, Guid? id) =>
        id is Guid key && names.TryGetValue(key, out var name)
            ? name
            : string.Empty;

    /// <summary>Header row of property names, then one row per entity.</summary>
    private static string ToCsv<T>(IEnumerable<T> rows)
    {
        var properties = typeof(T).GetProperties(
            BindingFlags.Public | BindingFlags.Instance);

        var csv = new StringBuilder();
        AppendRow(csv, properties.Select(p => p.Name));

        foreach (var row in rows)
            AppendRow(csv, properties.Select(p => Format(p.GetValue(row))));

        return csv.ToString();
    }

    private static string Format(object? value) => value switch
    {
        null => string.Empty,
        DateTime d => d.ToString("o", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };

    private static void AppendRow(StringBuilder csv, IEnumerable<string> fields)
    {
        csv.AppendJoin(',', fields.Select(Escape));
        csv.Append("\r\n");
    }

    // RFC 4180: quote fields containing commas, quotes or line breaks.
    private static string Escape(string field) =>
        field.IndexOfAny([',', '"', '\r', '\n']) >= 0
            ? $"\"{field.Replace("\"", "\"\"")}\""
            : field;

    private static void AddCsv(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(
            entry.Open(),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        writer.Write(content);
    }

    private sealed record BackupData(
        List<Account> Accounts,
        List<Organization> Organizations,
        List<Category> Categories,
        List<FinanceTransaction> Transactions,
        List<Project> Projects,
        List<ProjectGroup> ProjectGroups,
        List<ProjectItem> ProjectItems,
        List<ProjectItemCharge> ProjectItemCharges,
        List<LedgerEntry> LedgerEntries,
        List<AllowancePolicy> AllowancePolicies,
        List<PaymentMethod> PaymentMethods,
        List<RecurringEntry> RecurringEntries);
}

public sealed record BackupFile(string Path, string ContentType);
