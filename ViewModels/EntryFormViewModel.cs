using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceTracker.Data;
using FinanceTracker.Models;
using FinanceTracker.Services;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;
using System.Globalization;

namespace FinanceTracker.ViewModels;

/// <summary>
/// What the income and expense forms share: amount, category, date,
/// description, payment method, repeat, and pre-filling from another
/// transaction (Duplicate).
/// </summary>
public abstract partial class EntryFormViewModel(
    IDbContextFactory<FinanceDbContext> dbFactory,
    TransactionService transactionService,
    RecurringService recurringService) : ObservableObject
{
    private const string LastMethodKey = "last_payment_method";

    public static readonly string[] RepeatChoices =
        ["Doesn't repeat", "Every week", "Every month"];

    [ObservableProperty] private string amount = string.Empty;
    [ObservableProperty] private string description = string.Empty;
    [ObservableProperty] private DateTime occurredAt = DateTime.Today;
    [ObservableProperty] private Category? selectedCategory;
    [ObservableProperty] private PaymentMethodOption? selectedPaymentMethod;
    [ObservableProperty] private string selectedRepeat = RepeatChoices[0];
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string statusMessage = string.Empty;

    public ObservableCollection<Category> Categories { get; } = [];
    public ObservableCollection<PaymentMethodOption> PaymentMethods { get; } = [];
    public IReadOnlyList<string> RepeatOptions => RepeatChoices;

    /// <summary>Set by the page to pre-fill from this transaction once.</summary>
    public Guid? CopyFromId { get; set; }

    protected abstract TransactionKind Kind { get; }

    protected TransactionService Transactions => transactionService;

    [RelayCommand]
    public async Task LoadAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var categories = await db.Categories
            .AsNoTracking()
            .Where(c => c.IsActive && c.Kind == Kind)
            .OrderBy(c => c.Name)
            .ToListAsync();

        var methods = await db.PaymentMethods
            .AsNoTracking()
            .Where(m => m.IsActive)
            .OrderBy(m => m.SortOrder)
            .ThenBy(m => m.Name)
            .ToListAsync();

        var categoryId = SelectedCategory?.Id;
        var methodId = SelectedPaymentMethod?.Id ?? LastMethodId();

        Categories.Clear();
        foreach (var category in categories)
            Categories.Add(category);

        PaymentMethods.Clear();
        PaymentMethods.Add(PaymentMethodOption.NotSet);
        foreach (var method in methods)
            PaymentMethods.Add(new PaymentMethodOption(method.Id, method.Name));

        SelectedCategory = Categories.FirstOrDefault(c => c.Id == categoryId)
            ?? Categories.FirstOrDefault();
        SelectedPaymentMethod = PaymentMethods.FirstOrDefault(m => m.Id == methodId)
            ?? PaymentMethodOption.NotSet;

        await LoadOptionsAsync(db);

        if (CopyFromId is Guid copyId)
        {
            CopyFromId = null;
            await CopyFromAsync(copyId);
        }
    }

    /// <summary>Loads anything else the form lists (e.g. funding sources).</summary>
    protected virtual Task LoadOptionsAsync(FinanceDbContext db) => Task.CompletedTask;

    protected virtual void ApplyTemplate(TransactionTemplate template) { }

    private async Task CopyFromAsync(Guid id)
    {
        try
        {
            var template = await transactionService.GetTemplateAsync(id);

            if (template.Kind != Kind)
                return;

            Amount = template.Amount.ToString("N0", CultureInfo.InvariantCulture);
            Description = template.Description;
            OccurredAt = DateTime.Today;

            SelectedCategory = Categories.FirstOrDefault(c => c.Id == template.CategoryId)
                ?? SelectedCategory;
            SelectedPaymentMethod = PaymentMethods.FirstOrDefault(m => m.Id == template.PaymentMethodId)
                ?? PaymentMethodOption.NotSet;

            ApplyTemplate(template);
            StatusMessage = "Copied. Check the date and amount, then save.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Unable to copy transaction: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task SaveAsync()
    {
        if (IsBusy)
            return;

        StatusMessage = string.Empty;

        if (!long.TryParse(
                Amount,
                NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out var parsedAmount) || parsedAmount <= 0)
        {
            StatusMessage = "Enter a valid amount in UGX.";
            return;
        }

        if (SelectedCategory is null)
        {
            StatusMessage = $"Choose an {Kind.ToString().ToLowerInvariant()} category.";
            return;
        }

        var error = Validate();
        if (error is not null)
        {
            StatusMessage = error;
            return;
        }

        var saved = false;
        var methodId = SelectedPaymentMethod?.Id;

        try
        {
            IsBusy = true;

            await RecordAsync(parsedAmount, SelectedCategory.Id, methodId);
            Preferences.Default.Set(LastMethodKey, methodId?.ToString() ?? string.Empty);

            var frequency = Array.IndexOf(RepeatChoices, SelectedRepeat) switch
            {
                1 => RecurrenceFrequency.Weekly,
                2 => RecurrenceFrequency.Monthly,
                _ => (RecurrenceFrequency?)null
            };

            if (frequency is RecurrenceFrequency repeat)
            {
                await recurringService.CreateAsync(
                    Kind,
                    parsedAmount,
                    SelectedCategory.Id,
                    Description,
                    ExternalSourceId,
                    methodId,
                    repeat,
                    OccurredAt);
            }

            Amount = string.Empty;
            Description = string.Empty;
            OccurredAt = DateTime.Today;
            SelectedRepeat = RepeatChoices[0];
            Reset();
            saved = true;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Unable to save {Kind.ToString().ToLowerInvariant()}: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }

        // Stay on the form after a failure so the error stays visible.
        if (saved)
            await Shell.Current.GoToAsync("//HomePage");
    }

    /// <summary>An error message, or null when the form-specific fields are fine.</summary>
    protected virtual string? Validate() => null;

    protected virtual Guid? ExternalSourceId => null;

    protected virtual void Reset() { }

    protected abstract Task RecordAsync(long amount, Guid categoryId, Guid? paymentMethodId);

    private static Guid? LastMethodId() =>
        Guid.TryParse(Preferences.Default.Get(LastMethodKey, string.Empty), out var id)
            ? id
            : null;
}

/// <summary>A payment method in a picker; <see cref="NotSet"/> has no id.</summary>
public sealed record PaymentMethodOption(Guid? Id, string Name)
{
    public static PaymentMethodOption NotSet { get; } = new(null, "Not set");
}
