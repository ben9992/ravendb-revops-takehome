using Billing.Domain;

namespace DealEngine;

/// <summary>Renders a <see cref="DealResult"/> as text a reviewer can check against
/// the price book line by line. Term-1 and renewal charges are split by date so the
/// two totals can each be verified independently.</summary>
public static class DealPrinter
{
    public static void PrintFull(TextWriter w, DealResult r)
    {
        Deal deal = r.Deal;
        DateOnly renewalStart = deal.Start.AddMonths(deal.TermMonths);

        List<Charge> term1 = r.Charges.Where(c => c.Date < renewalStart).ToList();
        List<Charge> renewal = r.Charges.Where(c => c.Date >= renewalStart).ToList();

        w.WriteLine($"=== Deal {deal.Id} — sold by {deal.SoldBy} ===");
        foreach (Subscription s in deal.Subscriptions)
        {
            w.WriteLine($"{s.Product} · {s.Cores} cores · captured {Money.Usd(s.CapturedPricePerCorePerYear)}/core/year");
        }
        w.WriteLine($"Term: {deal.TermMonths} months from {deal.Start:yyyy-MM-dd} · " +
                    $"schedule: {deal.Schedule.Kind} · renews: {(deal.Renews ? "yes" : "no")}");
        w.WriteLine();

        w.WriteLine("Schedule of charges");
        foreach (Charge c in term1)
        {
            WriteCharge(w, c);
        }
        w.WriteLine($"  Term 1 total:  {Money.Usd(term1.Sum(c => c.Amount))}");
        if (renewal.Count > 0)
        {
            foreach (Charge c in renewal)
            {
                WriteCharge(w, c);
            }
            w.WriteLine($"  Renewal total: {Money.Usd(renewal.Sum(c => c.Amount))}");
        }
        w.WriteLine();

        w.WriteLine("Renewal");
        w.WriteLine($"  {r.RenewalOutcome}");
        w.WriteLine();

        w.WriteLine("Timeline (signing → end of first renewal period)");
        foreach (TimelineEvent e in r.Timeline)
        {
            string amount = e.Amount is null ? new string(' ', 12) : Money.Usd(e.Amount.Value).PadLeft(12);
            w.WriteLine($"  {e.Date:yyyy-MM-dd}  {amount}  {e.Description}");
        }
        w.WriteLine();
    }

    public static void PrintSummary(TextWriter w, DealResult r)
    {
        DateOnly renewalStart = r.Deal.Start.AddMonths(r.Deal.TermMonths);
        List<Charge> term1 = r.Charges.Where(c => c.Date < renewalStart).ToList();
        string count = term1.Count == 1 ? "1 charge" : $"{term1.Count} charges";
        w.WriteLine($"Deal {r.Deal.Id}: Term 1 total {Money.Usd(term1.Sum(c => c.Amount))} ({count})");
    }

    private static void WriteCharge(TextWriter w, Charge c)
    {
        w.WriteLine($"  {c.Date:yyyy-MM-dd}  {Money.Usd(c.Amount).PadLeft(12)}  {c.Description}");
        w.WriteLine($"  {new string(' ', 24)}= {c.Basis}");
    }
}
