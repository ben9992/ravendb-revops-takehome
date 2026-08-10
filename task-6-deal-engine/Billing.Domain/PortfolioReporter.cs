namespace Billing.Domain;

/// <summary>Rolls the whole portfolio up into one <see cref="PeriodReport"/> for a period.
/// Cash comes from the deal engine's charges; revenue from the recogniser. Only deals
/// signed on or before <c>today</c> are counted — the report is "from deals already signed".</summary>
public static class PortfolioReporter
{
    public static PeriodReport Build(IEnumerable<Deal> deals, Period period, DateOnly today)
    {
        List<Deal> signed = deals.Where(d => d.Start <= today).ToList();

        Dictionary<Product, decimal> cashByProduct = NewMap();
        Dictionary<Product, decimal> revenueByProduct = NewMap();
        decimal alreadyCollected = 0m;
        decimal toCollect = 0m;
        decimal committed = 0m;
        decimal atRisk = 0m;

        foreach (Deal deal in signed)
        {
            // Cash: each charge attributed to its product, dated in the period, split by
            // whether it falls before "today" (already collected) or on/after it (to collect).
            foreach ((Product product, Charge charge) in ProductCharges(deal))
            {
                if (!period.Contains(charge.Date))
                {
                    continue;
                }

                cashByProduct[product] += charge.Amount;
                if (charge.Date < today)
                {
                    alreadyCollected += charge.Amount;
                }
                else
                {
                    toCollect += charge.Amount;
                }
            }

            // Revenue: earned in the period, tagged committed vs at-risk, per product.
            foreach (RecognitionSlice slice in RevenueRecognizer.Recognize(deal, period))
            {
                revenueByProduct[slice.Product] += slice.Amount;
                if (slice.Risk == RiskClass.Committed)
                {
                    committed += slice.Amount;
                }
                else
                {
                    atRisk += slice.Amount;
                }
            }
        }

        return new PeriodReport
        {
            Period = period,
            Today = today,
            DealCount = signed.Count,
            CashAlreadyCollected = alreadyCollected,
            CashToCollect = toCollect,
            CashByProduct = cashByProduct,
            RevenueByProduct = revenueByProduct,
            Committed = committed,
            AtRisk = atRisk,
        };
    }

    /// <summary>The deal's charges, each attributed to a product. A single-product deal
    /// (including one with co-termed amendments) attributes every charge to that product.
    /// A multi-product deal is split into its lines and each priced on its own, so each
    /// line's cash lands on its own product.</summary>
    private static IEnumerable<(Product Product, Charge Charge)> ProductCharges(Deal deal)
    {
        List<Product> products = deal.Subscriptions.Select(s => s.Product).Distinct().ToList();

        if (products.Count == 1)
        {
            Product only = products[0];
            foreach (Charge charge in DealEvaluator.Evaluate(deal).Charges)
            {
                yield return (only, charge);
            }

            yield break;
        }

        if (deal.Amendments.Count > 0)
        {
            throw new NotSupportedException(
                $"Deal {deal.Id}: multi-product deals with mid-term amendments are out of scope.");
        }

        foreach (Subscription sub in deal.Subscriptions)
        {
            Deal line = deal with { Subscriptions = [sub] };
            foreach (Charge charge in DealEvaluator.Evaluate(line).Charges)
            {
                yield return (sub.Product, charge);
            }
        }
    }

    private static Dictionary<Product, decimal> NewMap()
    {
        return PeriodReport.Reportable.ToDictionary(p => p, _ => 0m);
    }
}
