using System.Globalization;
using FinanceTracker.Services;

namespace FinanceTracker.Pages;

/// <summary>
/// Grouped bars per month: genuine income (green) next to personal
/// spending (orange), with external spending stacked on top in yellow.
/// Colors come from the active theme each time it draws.
/// </summary>
public sealed class TrendChartDrawable : IDrawable
{
    public IReadOnlyList<MonthTrend> Months { get; set; } = [];

    public void Draw(ICanvas canvas, RectF rect)
    {
        if (Months.Count == 0)
            return;

        var muted = ThemeColor("TextMuted", Colors.Gray);
        var border = ThemeColor("Border", Colors.LightGray);
        var income = ThemeColor("Success", Color.FromArgb("#2BC487"));
        var personal = ThemeColor("Accent", Color.FromArgb("#FA430E"));
        var external = ThemeColor("Warning", Color.FromArgb("#F5B942"));

        const float labelHeight = 18;
        const float topPadding = 16;
        var chartBottom = rect.Bottom - labelHeight;
        var chartHeight = chartBottom - rect.Top - topPadding;

        var max = Math.Max(1, Months.Max(m =>
            Math.Max(m.Income, m.PersonalExpenses + m.ExternalExpenses)));

        // Baseline
        canvas.StrokeColor = border;
        canvas.StrokeSize = 1;
        canvas.DrawLine(rect.Left, chartBottom, rect.Right, chartBottom);

        // Top value, abbreviated (e.g. 1.2M)
        canvas.FontColor = muted;
        canvas.FontSize = 10;
        canvas.DrawString(Abbreviate(max), rect.Left, rect.Top, rect.Width, topPadding,
            HorizontalAlignment.Left, VerticalAlignment.Top);

        var slot = rect.Width / Months.Count;
        var barWidth = Math.Min(18f, slot * 0.3f);

        for (var i = 0; i < Months.Count; i++)
        {
            var month = Months[i];
            var center = rect.Left + slot * i + slot / 2;

            float Height(long value) => (float)(value / (double)max * chartHeight);

            // Income bar (left)
            var h = Height(month.Income);
            canvas.FillColor = income;
            canvas.FillRoundedRectangle(center - barWidth - 2, chartBottom - h, barWidth, h, 3);

            // Personal spending (right), external stacked on top
            var hp = Height(month.PersonalExpenses);
            var he = Height(month.ExternalExpenses);
            canvas.FillColor = personal;
            canvas.FillRoundedRectangle(center + 2, chartBottom - hp, barWidth, hp, 3);
            canvas.FillColor = external;
            canvas.FillRoundedRectangle(center + 2, chartBottom - hp - he, barWidth, he, 3);

            canvas.FontColor = muted;
            canvas.FontSize = 11;
            canvas.DrawString(
                month.Month.ToString("MMM", CultureInfo.InvariantCulture),
                center - slot / 2, chartBottom + 2, slot, labelHeight,
                HorizontalAlignment.Center, VerticalAlignment.Top);
        }
    }

    internal static string Abbreviate(long amount) => amount switch
    {
        >= 1_000_000 => (amount / 1_000_000d).ToString("0.#", CultureInfo.InvariantCulture) + "M",
        >= 1_000 => (amount / 1_000d).ToString("0.#", CultureInfo.InvariantCulture) + "k",
        _ => amount.ToString(CultureInfo.InvariantCulture)
    };

    private static Color ThemeColor(string key, Color fallback) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true && value is Color color
            ? color
            : fallback;
}
