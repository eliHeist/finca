using System.Globalization;
#if ANDROID
using Android.Graphics.Pdf;
using AColor = Android.Graphics.Color;
using ACanvas = Android.Graphics.Canvas;
using APaint = Android.Graphics.Paint;
#endif

namespace FinanceTracker.Services;

/// <summary>
/// Writes the report on screen as a one-or-more page A4 PDF summary
/// (totals, category breakdowns, external funding, 6-month trend) using
/// Android's built-in PdfDocument, so no extra library is needed.
/// </summary>
public sealed class ReportPdfService
{
    public Task<string> CreateAsync(FinanceReport report, IReadOnlyList<MonthTrend> trend)
    {
        var stamp = DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
        var path = Path.Combine(FileSystem.CacheDirectory, $"arupiya-report-{stamp}.pdf");

#if ANDROID
        return Task.Run(() =>
        {
            using var pdf = new PdfLayout();
            Write(pdf, report, trend);
            pdf.Save(path);
            return path;
        });
#else
        throw new PlatformNotSupportedException("PDF export is available on Android only.");
#endif
    }

#if ANDROID
    private static void Write(PdfLayout pdf, FinanceReport report, IReadOnlyList<MonthTrend> trend)
    {
        string D(DateTime d) => d.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);

        pdf.Text("Arupiya financial summary", 20, bold: true);
        pdf.Text($"{D(report.StartDate)} to {D(report.EndDate)}", 11, color: PdfLayout.Muted);
        pdf.Text($"Created {D(DateTime.Today)}", 9, color: PdfLayout.Muted);
        pdf.Space(10);

        pdf.Heading("Totals");
        pdf.Row("Genuine income", Money.Format(report.GenuineIncome));
        pdf.Row("Personal expenses", Money.Format(report.PersonalExpenses));
        pdf.Row("Externally funded expenses", Money.Format(report.ExternalExpenses));
        pdf.Row("Total funds (income + external)", Money.Format(report.TotalFunds));
        pdf.Row("Personal net (income - personal expenses)", Money.Format(report.PersonalNet), bold: true);

        if (report.ExpenseCategories.Count > 0)
        {
            pdf.Heading("Expenses by category");
            foreach (var row in report.ExpenseCategories)
            {
                pdf.Row(
                    $"{row.CategoryName}  ({row.Percentage.ToString("0.#", CultureInfo.InvariantCulture)}%)",
                    Money.Format(row.TotalAmount));

                if (row.EmployerAmount > 0)
                {
                    pdf.Row(
                        $"     personal {Money.Format(row.PersonalAmount)}, external {Money.Format(row.EmployerAmount)}",
                        string.Empty, size: 9, color: PdfLayout.Muted);
                }
            }
        }

        if (report.IncomeCategories.Count > 0)
        {
            pdf.Heading("Income by category");
            foreach (var row in report.IncomeCategories)
            {
                pdf.Row(
                    $"{row.CategoryName}  ({row.Percentage.ToString("0.#", CultureInfo.InvariantCulture)}%)",
                    Money.Format(row.Amount));
            }
        }

        if (report.ExternalFunding.Count > 0)
        {
            pdf.Heading("External funding by source");
            foreach (var row in report.ExternalFunding)
                pdf.Row(row.SourceName, Money.Format(row.Amount));
        }

        if (trend.Count > 0)
        {
            pdf.Heading("Last 6 months");
            pdf.Row("Month", "Income  /  Personal  /  External", size: 9, color: PdfLayout.Muted);
            foreach (var month in trend)
            {
                pdf.Row(
                    month.Month.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
                    $"{Money.Format(month.Income)}  /  {Money.Format(month.PersonalExpenses)}  /  {Money.Format(month.ExternalExpenses)}",
                    size: 10);
            }
        }

        pdf.Space(12);
        pdf.Text("Allowance claims and funding offsets are not counted as income.", 8, color: PdfLayout.Muted);
    }

    /// <summary>Top-to-bottom text layout over A4 pages.</summary>
    private sealed class PdfLayout : IDisposable
    {
        private const int Width = 595;
        private const int Height = 842;
        private const int Margin = 44;

        public static readonly AColor Ink = AColor.Rgb(0x14, 0x20, 0x2D);
        public static readonly AColor Muted = AColor.Rgb(0x6B, 0x7A, 0x8F);
        private static readonly AColor Accent = AColor.Rgb(0xFA, 0x43, 0x0E);
        private static readonly AColor Rule = AColor.Rgb(0xDA, 0xE3, 0xF0);

        private readonly PdfDocument _document = new();
        private readonly APaint _paint = new() { AntiAlias = true };
        private PdfDocument.Page? _page;
        private ACanvas? _canvas;
        private int _pageNumber;
        private float _y;

        public PdfLayout() => NewPage();

        public void Text(string text, float size, bool bold = false, AColor? color = null)
        {
            EnsureRoom(size + 8);
            Apply(size, bold, color ?? Ink);
            _canvas!.DrawText(text, Margin, _y + size, _paint);
            _y += size + 8;
        }

        public void Heading(string text)
        {
            Space(10);
            EnsureRoom(40);
            Text(text, 13, bold: true, color: Accent);
            _paint.Color = Rule;
            _paint.StrokeWidth = 1;
            _canvas!.DrawLine(Margin, _y - 3, Width - Margin, _y - 3, _paint);
            _y += 4;
        }

        public void Row(string left, string right, float size = 11, bool bold = false, AColor? color = null)
        {
            EnsureRoom(size + 8);
            Apply(size, bold, color ?? Ink);

            var rightWidth = _paint.MeasureText(right);
            var maxLeft = Width - 2 * Margin - rightWidth - 12;
            _canvas!.DrawText(Fit(left, maxLeft), Margin, _y + size, _paint);
            _canvas.DrawText(right, Width - Margin - rightWidth, _y + size, _paint);
            _y += size + 8;
        }

        public void Space(float points) => _y += points;

        public void Save(string path)
        {
            if (_page is not null)
            {
                _document.FinishPage(_page);
                _page = null;
            }

            using var file = File.Create(path);
            _document.WriteTo(file);
        }

        public void Dispose()
        {
            _document.Close();
            _paint.Dispose();
        }

        private void Apply(float size, bool bold, AColor color)
        {
            _paint.TextSize = size;
            _paint.FakeBoldText = bold;
            _paint.Color = color;
        }

        // Shortens text with "..." so it never runs into the right column.
        private string Fit(string text, float maxWidth)
        {
            if (maxWidth <= 0 || _paint.MeasureText(text) <= maxWidth)
                return text;

            while (text.Length > 1 && _paint.MeasureText(text + "...") > maxWidth)
                text = text[..^1];

            return text + "...";
        }

        private void EnsureRoom(float height)
        {
            if (_y + height > Height - Margin)
                NewPage();
        }

        private void NewPage()
        {
            if (_page is not null)
                _document.FinishPage(_page);

            _pageNumber++;
            using var info = new PdfDocument.PageInfo.Builder(Width, Height, _pageNumber).Create();
            _page = _document.StartPage(info);
            _canvas = _page!.Canvas;
            _y = Margin;
        }
    }
#endif
}
