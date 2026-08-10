using Billing.Domain;

namespace RevenueReport.Tests;

/// <summary>
/// Real-money cases for the revenue report. Each test builds deals in code and checks the
/// figures that matter separately — cash expected, revenue recognised, committed, and at-risk —
/// so a wrong number in one never hides behind a right number in another.
/// </summary>
public class RevenueCasesTests
{
    private static Subscription Sub(Product product, int cores, decimal price)
        => new() { Product = product, Cores = cores, CapturedPricePerCorePerYear = price };

    private static Deal Deal(
        string id, int termMonths, ScheduleKind kind, bool renews, Subscription[] subs,
        int[]? instalmentMonths = null, Amendment[]? amendments = null)
        => new()
        {
            Id = id,
            Start = new DateOnly(2026, 1, 1),
            TermMonths = termMonths,
            Renews = renews,
            Schedule = new PaymentSchedule { Kind = kind, InstalmentMonths = instalmentMonths },
            Subscriptions = subs,
            Amendments = amendments ?? [],
        };

    private static Amendment AddCores(DateOnly effective, int cores)
        => new() { Effective = effective, Kind = AmendmentKind.AddCores, Cores = cores, Coterm = true };

    private static PeriodReport Report(string period, DateOnly today, params Deal[] deals)
        => PortfolioReporter.Build(deals, Period.Parse(period), today);

    private static readonly DateOnly Start = new(2026, 1, 1); // before all deals ⇒ all cash is "to collect"

    // ---------- a standard quarter includes only charges inside it ----------

    [Fact]
    public void Quarter_counts_only_charges_inside_it()
    {
        // Monthly deal bills all 12 months of 2026; Q3 must see exactly Jul+Aug+Sep.
        Deal monthly = Deal("M", 12, ScheduleKind.Monthly, true, [Sub(Product.Professional, 12, 1550m)]);
        PeriodReport r = Report("q3-2026", Start, monthly);

        Assert.Equal(4650m, r.CashPeriodTotal);   // 3 × $1,550, not the other 9 months
        Assert.Equal(4650m, r.CashByProduct[Product.Professional]);
        Assert.Equal(4650m, r.Committed);          // revenue earned Jul–Sep
        Assert.Equal(0m, r.AtRisk);
    }

    // ---------- a full fiscal year ----------

    [Fact]
    public void Fiscal_year_of_a_monthly_deal_collects_and_earns_the_whole_year()
    {
        Deal monthly = Deal("M", 12, ScheduleKind.Monthly, true, [Sub(Product.Professional, 12, 1550m)]);
        PeriodReport r = Report("fy-2026", Start, monthly);

        Assert.Equal(18600m, r.CashPeriodTotal);   // 12 × $1,550
        Assert.Equal(18600m, r.Committed);
        Assert.Equal(0m, r.AtRisk);
    }

    // ---------- any valid quarter, not just the briefed ones ----------

    [Fact]
    public void An_arbitrary_future_quarter_recognises_its_share_of_a_multiyear_term()
    {
        // 36-month term covers 2028; Q2-2028 earns 3 months, committed.
        Deal threeYear = Deal("D", 36, ScheduleKind.Upfront, true, [Sub(Product.Professional, 12, 1550m)]);
        PeriodReport r = Report("q2-2028", Start, threeYear);

        Assert.Equal(4650m, r.Committed);          // 3 × $1,550
        Assert.Equal(0m, r.AtRisk);
        Assert.Equal(0m, r.CashPeriodTotal);       // paid up front in 2026
    }

    // ---------- cash vs revenue: multi-year prepaid ----------

    [Theory]
    [InlineData("fy-2026", 55800, 18600)] // collects everything, earns one year
    [InlineData("fy-2027", 0, 18600)]     // collects nothing, still earns a year
    [InlineData("fy-2028", 0, 18600)]
    public void Multiyear_prepaid_collects_up_front_but_earns_over_the_term(string period, decimal cash, decimal committed)
    {
        Deal prepaid = Deal("D2", 36, ScheduleKind.Upfront, true, [Sub(Product.Professional, 12, 1550m)]);
        PeriodReport r = Report(period, Start, prepaid);

        Assert.Equal(cash, r.CashPeriodTotal);
        Assert.Equal(committed, r.Committed);
        Assert.Equal(0m, r.AtRisk);
    }

    // ---------- non-renewing deal stops at term end ----------

    [Fact]
    public void Non_renewing_deal_earns_inside_its_term()
    {
        Deal e = Deal("E", 24, ScheduleKind.Annual, false, [Sub(Product.Professional, 12, 1550m)]);
        PeriodReport r = Report("fy-2027", Start, e); // term runs through 2027-12-31
        Assert.Equal(18600m, r.Committed);
        Assert.Equal(0m, r.AtRisk);
        Assert.Equal(18600m, r.CashPeriodTotal);      // second annual payment 2027-01-01
    }

    [Fact]
    public void Non_renewing_deal_produces_nothing_after_its_term()
    {
        Deal e = Deal("E", 24, ScheduleKind.Annual, false, [Sub(Product.Professional, 12, 1550m)]);
        PeriodReport r = Report("fy-2028", Start, e); // term already ended
        Assert.Equal(0m, r.CashPeriodTotal);
        Assert.Equal(0m, r.Committed);
        Assert.Equal(0m, r.AtRisk);
    }

    // ---------- co-termed amendment (scenario F): cash, revenue, renewal ----------

    private static Deal F()
        => Deal("F", 12, ScheduleKind.Upfront, true, [Sub(Product.Professional, 3, 1550m)],
            amendments: [AddCores(new DateOnly(2026, 5, 1), 3)]);

    [Fact]
    public void Coterm_the_quarter_of_the_addition_bills_the_stub_and_earns_a_partial_month()
    {
        // Q2-2026: cash is the $3,100 stub (May 1); revenue is base 3 months + added 2 months.
        PeriodReport r = Report("q2-2026", Start, F());
        Assert.Equal(3100m, r.CashPeriodTotal);
        Assert.Equal(1937.50m, r.Committed);   // 3×387.50 + 2×387.50
        Assert.Equal(0m, r.AtRisk);
    }

    [Fact]
    public void Coterm_first_year_earns_everything_it_bills()
    {
        PeriodReport r = Report("fy-2026", Start, F());
        Assert.Equal(7750m, r.CashPeriodTotal);   // $4,650 up front + $3,100 stub
        Assert.Equal(7750m, r.Committed);          // base 12mo + added 8mo, all earned in 2026
        Assert.Equal(0m, r.AtRisk);
    }

    [Fact]
    public void Coterm_renewal_folds_the_added_cores_in_and_is_at_risk()
    {
        PeriodReport r = Report("fy-2027", Start, F());
        Assert.Equal(9300m, r.CashPeriodTotal);   // renewal of all 6 cores
        Assert.Equal(9300m, r.AtRisk);             // base renewal + added renewal
        Assert.Equal(0m, r.Committed);
    }

    // ---------- multiple subscriptions, different products and prices ----------

    private static Deal MultiProduct()
        => Deal("H", 12, ScheduleKind.Upfront, true,
            [Sub(Product.Professional, 10, 1550m), Sub(Product.Enterprise, 2, 2000m)]);

    [Fact]
    public void Multi_product_cash_lands_on_each_product()
    {
        PeriodReport r = Report("fy-2026", Start, MultiProduct());
        Assert.Equal(15500m, r.CashByProduct[Product.Professional]); // 10 × $1,550
        Assert.Equal(4000m, r.CashByProduct[Product.Enterprise]);    // 2 × $2,000
        Assert.Equal(19500m, r.CashPeriodTotal);
    }

    [Fact]
    public void Multi_product_revenue_is_recognised_per_product()
    {
        PeriodReport r = Report("fy-2026", Start, MultiProduct());
        Assert.Equal(15500m, r.RevenueByProduct[Product.Professional]);
        Assert.Equal(4000m, r.RevenueByProduct[Product.Enterprise]);
        Assert.Equal(19500m, r.Committed);
        Assert.Equal(0m, r.AtRisk);
    }

    [Fact]
    public void Multi_product_renewal_is_at_risk_per_product()
    {
        PeriodReport r = Report("fy-2027", Start, MultiProduct());
        Assert.Equal(19500m, r.AtRisk);
        Assert.Equal(0m, r.Committed);
        Assert.Equal(19500m, r.CashPeriodTotal);
    }

    // ---------- date-boundary: a charge on the first day of a period belongs to it ----------

    [Fact]
    public void Charge_on_the_first_day_of_a_quarter_falls_in_that_quarter_not_the_previous_one()
    {
        // Single instalment at month 6 → charge on 2026-07-01 (first day of Q3).
        Deal onJul1 = Deal("B", 12, ScheduleKind.Instalments, false,
            [Sub(Product.Professional, 12, 1550m)], instalmentMonths: [6]);

        Assert.Equal(18600m, Report("q3-2026", Start, onJul1).CashPeriodTotal); // included
        Assert.Equal(0m, Report("q2-2026", Start, onJul1).CashPeriodTotal);     // excluded (Q2 ends Jun 30)
    }

    // ---------- deals started before today: only future cash is "to collect" ----------

    [Fact]
    public void Cash_is_split_at_today_into_collected_and_still_to_collect()
    {
        Deal monthly = Deal("M", 12, ScheduleKind.Monthly, true, [Sub(Product.Professional, 12, 1550m)]);
        PeriodReport r = Report("q3-2026", new DateOnly(2026, 8, 15), monthly);

        Assert.Equal(3100m, r.CashAlreadyCollected); // Jul 1 + Aug 1, before Aug 15
        Assert.Equal(1550m, r.CashToCollect);        // Sep 1, on/after Aug 15
        Assert.Equal(4650m, r.CashPeriodTotal);
    }

    // ---------- a reporting period with no matching deals ----------

    [Fact]
    public void A_period_with_no_activity_reports_zeros()
    {
        Deal monthly = Deal("M", 12, ScheduleKind.Monthly, true, [Sub(Product.Professional, 12, 1550m)]);
        PeriodReport r = Report("fy-2040", new DateOnly(2026, 8, 15), monthly);

        Assert.Equal(1, r.DealCount);          // the deal is signed, it just has no activity here
        Assert.Equal(0m, r.CashPeriodTotal);
        Assert.Equal(0m, r.RevenueTotal);
        Assert.Equal(0m, r.Committed);
        Assert.Equal(0m, r.AtRisk);
    }

    // ---------- cloud is recognised when billed and always at-risk ----------

    [Fact]
    public void Cloud_revenue_is_at_risk_never_committed()
    {
        Deal cloud = Deal("C", 12, ScheduleKind.Monthly, true, [Sub(Product.Cloud, 12, 1000m)]);
        PeriodReport r = Report("q3-2026", Start, cloud);
        Assert.Equal(3000m, r.AtRisk);       // 3 × $1,000 billed
        Assert.Equal(0m, r.Committed);
        Assert.Equal(3000m, r.RevenueByProduct[Product.Cloud]);
    }

    // ---------- invalid inputs ----------

    [Theory]
    [InlineData("q5-2026")]
    [InlineData("q0-2026")]
    [InlineData("fy-")]
    [InlineData("2026-q3")]
    public void Invalid_period_specs_are_rejected(string spec)
    {
        Assert.Throws<FormatException>(() => Period.Parse(spec));
    }

    [Theory]
    [InlineData("2026-13-01")] // month 13
    [InlineData("2026-02-30")] // no such day
    [InlineData("15-08-2026")] // wrong order
    public void Malformed_today_dates_are_rejected(string date)
    {
        Assert.Throws<FormatException>(() =>
            DateOnly.ParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }
}
