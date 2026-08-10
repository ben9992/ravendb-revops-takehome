using System.Globalization;

namespace Billing.Domain;

/// <summary>Single place that renders money, so every figure the program prints
/// looks the same and is culture-independent (invariant: comma thousands, dot cents).
/// USD is assumed throughout — the exercise has no currency conversion.</summary>
public static class Money
{
    public static string Usd(decimal amount)
    {
        return "$" + amount.ToString("#,##0.00", CultureInfo.InvariantCulture);
    }
}
