using Billing.Domain;

namespace RevenueReport.Tests;

/// <summary>The money that matters in T7: revenue recognised (earned) vs cash (collected),
/// and the committed-vs-at-risk split. Each figure here is one a CFO would act on.</summary>
public class RevenueTests
{
    private static readonly string PortfolioDir = Path.Combine(AppContext.BaseDirectory, "deals");
    private static readonly DateOnly Today = new(2026, 8, 15);

    private static Deal Term(Product product, int cores, decimal price, int termMonths, ScheduleKind kind, bool renews)
    {
        return new Deal
        {
            Id = "T",
            Start = new DateOnly(2026, 1, 1),
            TermMonths = termMonths,
            Renews = renews,
            Schedule = new PaymentSchedule { Kind = kind },
            Subscriptions = [new Subscription
            {
                Product = product,
                Cores = cores,
                CapturedPricePerCorePerYear = price,
            }],
        };
    }

    private static decimal Recognized(Deal deal, string period, RiskClass? risk = null)
    {
        IEnumerable<RecognitionSlice> slices = RevenueRecognizer.Recognize(deal, Period.Parse(period));
        if (risk is not null)
        {
            slices = slices.Where(s => s.Risk == risk);
        }

        return slices.Sum(s => s.Amount);
    }

    // ---- recognition (earning), computed straight-line over the term ----

    [Fact]
    public void Current_term_revenue_is_committed_and_prorated_by_month()
    {
        // 12 cores × $1,550 = $18,600/yr → $1,550/month. Q3 = 3 months = $4,650.
        Deal deal = Term(Product.Professional, 12, 1550m, 12, ScheduleKind.Upfront, renews: false);
        Assert.Equal(4650m, Recognized(deal, "q3-2026", RiskClass.Committed));
        Assert.Equal(0m, Recognized(deal, "q3-2026", RiskClass.AtRisk));
    }

    [Fact]
    public void Revenue_that_falls_in_a_renewal_is_at_risk_not_committed()
    {
        // 12-month term ends 2026-12-31; all of FY2027 revenue depends on the renewal.
        Deal deal = Term(Product.Professional, 12, 1550m, 12, ScheduleKind.Upfront, renews: true);
        Assert.Equal(0m, Recognized(deal, "fy-2027", RiskClass.Committed));
        Assert.Equal(18600m, Recognized(deal, "fy-2027", RiskClass.AtRisk));
    }

    [Fact]
    public void A_multiyear_term_covers_the_future_year_as_committed()
    {
        // 36-month term covers all of 2027 within the signed term.
        Deal deal = Term(Product.Professional, 12, 1550m, 36, ScheduleKind.Upfront, renews: true);
        Assert.Equal(18600m, Recognized(deal, "fy-2027", RiskClass.Committed));
        Assert.Equal(0m, Recognized(deal, "fy-2027", RiskClass.AtRisk));
    }

    [Fact]
    public void Cloud_is_recognised_when_billed_and_always_at_risk()
    {
        // Cloud billed monthly; Q3 = 3 × ($12,000/12) = $3,000, all uncommitted.
        Deal deal = Term(Product.Cloud, 12, 1000m, 12, ScheduleKind.Monthly, renews: true);
        Assert.Equal(3000m, Recognized(deal, "q3-2026", RiskClass.AtRisk));
        Assert.Equal(0m, Recognized(deal, "q3-2026", RiskClass.Committed));
    }

    // ---- the cash-vs-revenue distinction, on one deal ----

    [Fact]
    public void Upfront_multiyear_earns_revenue_in_a_year_it_collects_no_cash()
    {
        // D2: paid in full 2026-01-01. In FY2027 it collects $0 but still EARNS $18,600.
        Deal d2 = Term(Product.Professional, 12, 1550m, 36, ScheduleKind.Upfront, renews: true);
        Period fy2027 = Period.Parse("fy-2027");

        decimal cash2027 = DealEvaluator.Evaluate(d2).Charges
            .Where(c => fy2027.Contains(c.Date)).Sum(c => c.Amount);

        Assert.Equal(0m, cash2027);
        Assert.Equal(18600m, Recognized(d2, "fy-2027", RiskClass.Committed));
    }

    // ---- guards ----

    [Fact]
    public void Cloud_mixed_with_a_licence_in_one_deal_is_rejected()
    {
        var deal = Term(Product.Professional, 12, 1550m, 12, ScheduleKind.Upfront, false) with
        {
            Subscriptions =
            [
                new Subscription { Product = Product.Professional, Cores = 6, CapturedPricePerCorePerYear = 1550m },
                new Subscription { Product = Product.Cloud, Cores = 6, CapturedPricePerCorePerYear = 1000m },
            ],
        };
        Assert.Throws<NotSupportedException>(() => RevenueRecognizer.Recognize(deal, Period.Parse("q3-2026")));
    }

    [Fact]
    public void Multi_product_deal_with_an_amendment_is_rejected()
    {
        var deal = Term(Product.Professional, 12, 1550m, 12, ScheduleKind.Upfront, true) with
        {
            Subscriptions =
            [
                new Subscription { Product = Product.Professional, Cores = 6, CapturedPricePerCorePerYear = 1550m },
                new Subscription { Product = Product.Enterprise, Cores = 6, CapturedPricePerCorePerYear = 2000m },
            ],
            Amendments = [new Amendment { Effective = new DateOnly(2026, 5, 1), Kind = AmendmentKind.AddCores, Cores = 2, Coterm = true }],
        };
        Assert.Throws<NotSupportedException>(() => RevenueRecognizer.Recognize(deal, Period.Parse("q3-2026")));
    }

    [Fact]
    public void Multi_subscription_deal_with_an_amendment_is_rejected_even_at_one_product()
    {
        // Two lines of the SAME product at different prices, plus an amendment. The amendment is
        // priced off the first line, so the target is ambiguous — and the deal engine already
        // rejects this. The recogniser must reject exactly the same shape, or the two disagree
        // about which deals are representable.
        var deal = Term(Product.Professional, 12, 1550m, 12, ScheduleKind.Upfront, true) with
        {
            Subscriptions =
            [
                new Subscription { Product = Product.Professional, Cores = 6, CapturedPricePerCorePerYear = 1550m },
                new Subscription { Product = Product.Professional, Cores = 4, CapturedPricePerCorePerYear = 1200m },
            ],
            Amendments = [new Amendment { Effective = new DateOnly(2026, 5, 1), Kind = AmendmentKind.AddCores, Cores = 2, Coterm = true }],
        };

        Assert.Throws<NotSupportedException>(() => RevenueRecognizer.Recognize(deal, Period.Parse("q3-2026")));
        Assert.Throws<NotSupportedException>(() => DealEvaluator.Evaluate(deal));
    }

    // ---- portfolio aggregation against the committed sample files ----

    private static PeriodReport Report(string period)
    {
        List<Deal> deals = Directory.EnumerateFiles(PortfolioDir, "*.json").Select(DealLoader.Load).ToList();
        return PortfolioReporter.Build(deals, Period.Parse(period), Today);
    }

    [Fact]
    public void Portfolio_Q3_2026_matches_the_oracle()
    {
        PeriodReport r = Report("q3-2026");
        Assert.Equal(4, r.DealCount);
        Assert.Equal(5100m, r.CashAlreadyCollected);
        Assert.Equal(2550m, r.CashToCollect);
        Assert.Equal(7650m, r.CashPeriodTotal);
        Assert.Equal(17300m, r.RevenueTotal);
        Assert.Equal(14300m, r.Committed);
        Assert.Equal(3000m, r.AtRisk);
    }

    [Fact]
    public void Portfolio_FY_2027_splits_committed_from_at_risk()
    {
        PeriodReport r = Report("fy-2027");
        Assert.Equal(0m, r.CashAlreadyCollected);      // whole year is after "today"
        Assert.Equal(50600m, r.CashToCollect);
        Assert.Equal(38600m, r.Committed);             // D2 + E1, both in current term
        Assert.Equal(30600m, r.AtRisk);                // D1 renewal + Cloud
        Assert.Equal(69200m, r.RevenueTotal);
        Assert.Equal(37200m, r.RevenueByProduct[Product.Professional]);
        Assert.Equal(20000m, r.RevenueByProduct[Product.Enterprise]);
        Assert.Equal(12000m, r.RevenueByProduct[Product.Cloud]);
    }
}
