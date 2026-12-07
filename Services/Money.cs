using System.Globalization;

namespace FinanceTracker.Services;

/// <summary>Formats whole-shilling amounts, e.g. "UGX 125,000".</summary>
public static class Money
{
    public static string Format(long amount) =>
        $"UGX {amount.ToString("N0", CultureInfo.InvariantCulture)}";
}
