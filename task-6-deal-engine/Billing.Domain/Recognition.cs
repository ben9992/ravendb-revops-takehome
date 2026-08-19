namespace Billing.Domain;

/// <summary>Whether recognised revenue is contractually secured (the current signed
/// term) or contingent (a future renewal, or uncommitted Cloud usage).</summary>
public enum RiskClass
{
    Committed,
    AtRisk,
}

/// <summary>A slice of revenue recognised in a period, tagged by product and risk.
/// A deal can produce several slices (one per subscription, per amendment, and per
/// renewal); the reporter sums them by product and by risk.</summary>
public record RecognitionSlice(Product Product, decimal Amount, RiskClass Risk);

/// <summary>
/// Works out how much revenue a deal <em>earns</em> in a period — distinct from when its
/// cash is collected. Pure function of (deal, period).
///
/// Model:
///  * Professional / Enterprise are term licences, recognised straight-line. Each
///    subscription — and each co-termed core addition — is a "stream" that earns a fixed
///    amount per month over the months it is live. Months inside the current term are
///    Committed; months inside the first renewal term are AtRisk (a renewal can be cancelled).
///  * Cloud is usage billed in arrears: recognised point-in-time when billed, always AtRisk.
///
/// Each stream rounds once (monthly × months), so there is no month-by-month rounding drift.
/// </summary>
public static class RevenueRecognizer
{
    public static IReadOnlyList<RecognitionSlice> Recognize(Deal deal, Period period)
    {
        List<Product> products = deal.Subscriptions.Select(s => s.Product).Distinct().ToList();

        // Cloud is usage-billed and never mixed with a licence in one deal.
        if (products.Contains(Product.Cloud))
        {
            if (products.Count > 1)
            {
                throw new NotSupportedException(
                    $"Deal {deal.Id}: Cloud cannot be mixed with licence products in one deal.");
            }

            decimal billed = DealEvaluator.Evaluate(deal).Charges
                .Where(c => period.Contains(c.Date))
                .Sum(c => c.Amount);

            return billed == 0 ? [] : [new RecognitionSlice(Product.Cloud, billed, RiskClass.AtRisk)];
        }

        // An amendment is priced off a single subscription line, so a multi-line deal makes the
        // target ambiguous. Same predicate as DealEvaluator.Validate — one rule, one shape, so the
        // two cannot drift apart and disagree about which deals are representable.
        if (deal.Subscriptions.Count > 1 && deal.Amendments.Count > 0)
        {
            throw new NotSupportedException(
                $"Deal {deal.Id}: amendments are only modelled on a single-subscription deal.");
        }

        var slices = new List<RecognitionSlice>();
        DateOnly termEnd = deal.Start.AddMonths(deal.TermMonths);
        DateOnly renewalEnd = termEnd.AddMonths(deal.TermMonths);

        // Base subscriptions: earn over the whole term (Committed) and, if it renews, over the
        // first renewal term (AtRisk).
        foreach (Subscription sub in deal.Subscriptions)
        {
            decimal monthly = sub.Cores * sub.CapturedPricePerCorePerYear / 12m;
            AddStream(slices, sub.Product, monthly, deal.Start, termEnd, RiskClass.Committed, period);
            if (deal.Renews)
            {
                AddStream(slices, sub.Product, monthly, termEnd, renewalEnd, RiskClass.AtRisk, period);
            }
        }

        // Co-termed additions: earn from their effective date to the shared end date, and fold
        // into the renewal alongside the base cores.
        Product product = deal.Subscriptions[0].Product;
        decimal unitPrice = deal.Subscriptions[0].CapturedPricePerCorePerYear;
        foreach (Amendment a in deal.Amendments)
        {
            decimal monthly = a.Cores * unitPrice / 12m;
            AddStream(slices, product, monthly, a.Effective, termEnd, RiskClass.Committed, period);
            if (deal.Renews)
            {
                AddStream(slices, product, monthly, termEnd, renewalEnd, RiskClass.AtRisk, period);
            }
        }

        return slices;
    }

    /// <summary>Recognise <paramref name="monthlyAmount"/> for each month of the half-open
    /// window [start, end) whose first-of-month falls in the period. Rounds once.</summary>
    private static void AddStream(
        List<RecognitionSlice> slices, Product product, decimal monthlyAmount,
        DateOnly startInclusive, DateOnly endExclusive, RiskClass risk, Period period)
    {
        int months = 0;
        for (DateOnly month = startInclusive; month < endExclusive; month = month.AddMonths(1))
        {
            if (period.Contains(month))
            {
                months++;
            }
        }

        if (months == 0)
        {
            return;
        }

        decimal amount = Math.Round(monthlyAmount * months, 2, MidpointRounding.AwayFromZero);
        if (amount != 0)
        {
            slices.Add(new RecognitionSlice(product, amount, risk));
        }
    }
}
