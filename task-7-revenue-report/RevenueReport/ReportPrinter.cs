using Billing.Domain;

namespace RevenueReport;

/// <summary>Formats a <see cref="PeriodReport"/> for a CFO: cash (collected vs still to
/// collect), revenue recognised, and committed vs at-risk — each with a per-product
/// breakdown, because a single total is not what a CFO needs.</summary>
public static class ReportPrinter
{
    private const int Width = 14;

    public static void Print(TextWriter w, PeriodReport r)
    {
        w.WriteLine("RavenDB revenue projection");
        w.WriteLine($"As of {r.Today:yyyy-MM-dd} · Period {r.Period.Label} " +
                    $"({r.Period.Start:yyyy-MM-dd} → {r.Period.LastDay:yyyy-MM-dd}) · " +
                    $"{r.DealCount} deals signed");
        w.WriteLine();

        w.WriteLine("CASH");
        Line(w, "  Already collected", r.CashAlreadyCollected);
        Line(w, "  Still to collect", r.CashToCollect);
        Line(w, "  Period total", r.CashPeriodTotal);
        Breakdown(w, r.CashByProduct);
        w.WriteLine();

        w.WriteLine("REVENUE RECOGNISED");
        Line(w, "  Period total", r.RevenueTotal);
        Breakdown(w, r.RevenueByProduct);
        w.WriteLine();

        w.WriteLine("COMMITTED vs AT RISK (revenue)");
        Line(w, "  Committed", r.Committed);
        Line(w, "  At risk", r.AtRisk);
    }

    private static void Breakdown(TextWriter w, IReadOnlyDictionary<Product, decimal> byProduct)
    {
        foreach (Product product in PeriodReport.Reportable)
        {
            Line(w, $"    {product}", byProduct[product]);
        }
    }

    private static void Line(TextWriter w, string label, decimal amount)
    {
        w.WriteLine($"{label.PadRight(26)}{Money.Usd(amount).PadLeft(Width)}");
    }
}
