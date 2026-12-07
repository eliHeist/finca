
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinanceTracker.Services;
using System.Collections.ObjectModel;

namespace FinanceTracker.ViewModels;

public partial class ReportsViewModel(
    ReportService reportService) : ObservableObject
{
    [ObservableProperty]
    private DateTime startDate = new(
        DateTime.Today.Year, DateTime.Today.Month, 1);

    [ObservableProperty]
    private DateTime endDate = DateTime.Today;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private string incomeTotal = "UGX 0";

    [ObservableProperty]
    private string personalExpensesTotal = "UGX 0";

    [ObservableProperty]
    private string externalExpensesTotal = "UGX 0";

    [ObservableProperty]
    private string totalFunds = "UGX 0";

    [ObservableProperty]
    private string personalNetTotal = "UGX 0";

    public ObservableCollection<ExternalFundingDisplay> ExternalFunding { get; } = [];

    public ObservableCollection<ExpenseCategoryDisplay> ExpenseCategories { get; } = [];

    public ObservableCollection<IncomeCategoryDisplay> IncomeCategories { get; } = [];

    [ObservableProperty]
    private IReadOnlyList<MonthTrend> trend = [];

    [ObservableProperty]
    private string trendSummary = string.Empty;

    /// <summary>The report on screen, for the PDF export.</summary>
    public FinanceReport? LastReport { get; private set; }

    private bool _hasLoaded;

    [RelayCommand]
    public async Task LoadAsync()
    {
        // Keep a range the user picked when they come back to the tab.
        if (!_hasLoaded)
        {
            SetRange("month");
            _hasLoaded = true;
        }

        await RefreshAsync();
        await LoadTrendAsync();
    }

    [RelayCommand]
    public async Task SetRangeAsync(string range)
    {
        SetRange(range);
        await RefreshAsync();
    }

    private void SetRange(string range)
    {
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);

        (StartDate, EndDate) = range switch
        {
            "last" => (monthStart.AddMonths(-1), monthStart.AddDays(-1)),
            "3m" => (monthStart.AddMonths(-2), today),
            "year" => (new DateTime(today.Year, 1, 1), today),
            "12m" => (monthStart.AddMonths(-11), today),
            _ => (monthStart, today)
        };
    }

    private async Task LoadTrendAsync()
    {
        try
        {
            var trend = await reportService.GetMonthlyTrendAsync(DateTime.Today);
            Trend = trend;

            var full = trend.Take(trend.Count - 1).ToList(); // completed months
            TrendSummary = full.Count == 0
                ? string.Empty
                : $"Average over {full.Count} full months: income {Money.Format((long)full.Average(m => m.Income))}, " +
                  $"personal spending {Money.Format((long)full.Average(m => m.PersonalExpenses))}.";
        }
        catch (Exception ex)
        {
            TrendSummary = $"Unable to load the trend: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (IsBusy)
            return;

        ErrorMessage = string.Empty;

        if (StartDate.Date > EndDate.Date)
        {
            ErrorMessage = "Start date must be on or before end date.";
            return;
        }

        try
        {
            IsBusy = true;

            var report = await reportService.GetReportAsync(
                StartDate,
                EndDate);

            LastReport = report;

            IncomeTotal = Money.Format(report.GenuineIncome);
            PersonalExpensesTotal = Money.Format(report.PersonalExpenses);
            ExternalExpensesTotal = Money.Format(report.ExternalExpenses);
            TotalFunds = Money.Format(report.TotalFunds);
            PersonalNetTotal = Money.Format(report.PersonalNet);

            ExternalFunding.Clear();

            foreach (var source in report.ExternalFunding)
            {
                ExternalFunding.Add(new ExternalFundingDisplay(
                    source.SourceName,
                    Money.Format(source.Amount)));
            }

            ExpenseCategories.Clear();

            foreach (var category in report.ExpenseCategories)
            {
                ExpenseCategories.Add(new ExpenseCategoryDisplay(
                    category.CategoryName,
                    Money.Format(category.PersonalAmount),
                    Money.Format(category.EmployerAmount),
                    Money.Format(category.TotalAmount),
                    category.Percentage,
                    category.Percentage / 100d));
            }

            IncomeCategories.Clear();

            foreach (var category in report.IncomeCategories)
            {
                IncomeCategories.Add(new IncomeCategoryDisplay(
                    category.CategoryName,
                    Money.Format(category.Amount),
                    category.Percentage,
                    category.Percentage / 100d));
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Unable to load report: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}

public sealed record ExternalFundingDisplay(
    string SourceName,
    string Amount);

public sealed record ExpenseCategoryDisplay(
    string CategoryName,
    string PersonalAmount,
    string EmployerAmount,
    string TotalAmount,
    double Percentage,
    double Progress);

public sealed record IncomeCategoryDisplay(
    string CategoryName,
    string Amount,
    double Percentage,
    double Progress);
