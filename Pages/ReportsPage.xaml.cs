using System.ComponentModel;
using FinanceTracker.Services;
using FinanceTracker.ViewModels;

namespace FinanceTracker.Pages;

public partial class ReportsPage : ContentPage
{
    private readonly ReportsViewModel _viewModel;
    private readonly ReportPdfService _pdfService;
    private readonly TrendChartDrawable _trendChart = new();

    public ReportsPage(ReportsViewModel viewModel, ReportPdfService pdfService)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _pdfService = pdfService;
        BindingContext = viewModel;

        TrendChart.Drawable = _trendChart;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ReportsViewModel.Trend))
            return;

        _trendChart.Months = _viewModel.Trend;
        TrendChart.Invalidate();
    }

    private async void OnExportPdfClicked(object? sender, EventArgs e)
    {
        // Make sure the PDF matches the dates currently picked.
        await _viewModel.RefreshAsync();

        if (_viewModel.LastReport is not { } report)
            return;

        if (sender is Button button)
            button.IsEnabled = false;

        try
        {
            var path = await _pdfService.CreateAsync(report, _viewModel.Trend);

            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "Arupiya report",
                File = new ShareFile(path, "application/pdf")
            });
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("PDF export failed", ex.Message, "OK");
        }
        finally
        {
            if (sender is Button b)
                b.IsEnabled = true;
        }
    }
}
