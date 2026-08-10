using Billing.Domain;

namespace DealEngine.Tests;

/// <summary>
/// Proves the engine handles reasonable variations, not just the sample deals A–F.
/// Deals here are built in code across every dimension — quantity, price, term length,
/// every schedule kind and start date, multiple subscriptions, co-term boundaries, and
/// renew/no-renew — and each test checks individual charge dates and amounts, renewal
/// behaviour, the total contract value, and that payments sum back exactly after rounding.
/// </summary>
public class VariationsTests
{
    private static readonly DateOnly Jan2026 = new(2026, 1, 1);

    private static decimal Cents(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    private static Subscription Sub(Product product, int cores, decimal price)
        => new() { Product = product, Cores = cores, CapturedPricePerCorePerYear = price };

    private static Deal Deal(
        int termMonths, ScheduleKind kind, bool renews, Subscription[] subs,
        int[]? instalmentMonths = null, DateOnly? start = null, Amendment[]? amendments = null)
        => new()
        {
            Id = "V",
            Start = start ?? Jan2026,
            TermMonths = termMonths,
            Renews = renews,
            Schedule = new PaymentSchedule { Kind = kind, InstalmentMonths = instalmentMonths },
            Subscriptions = subs,
            Amendments = amendments ?? [],
        };

    private static Amendment AddCores(DateOnly effective, int cores, bool coterm = true)
        => new() { Effective = effective, Kind = AmendmentKind.AddCores, Cores = cores, Coterm = coterm };

    private static List<Charge> Term1(DealResult r)
        => r.Charges.Where(c => c.Date < r.Deal.Start.AddMonths(r.Deal.TermMonths)).ToList();

    private static List<Charge> RenewalCharges(DealResult r)
        => r.Charges.Where(c => c.Date >= r.Deal.Start.AddMonths(r.Deal.TermMonths)).ToList();

    /// <summary>Assert exact charge dates and amounts, in order.</summary>
    private static void AssertCharges(IEnumerable<Charge> actual, params (DateOnly date, decimal amount)[] expected)
    {
        List<Charge> list = actual.ToList();
        Assert.Equal(expected.Length, list.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i].date, list[i].Date);
            Assert.Equal(expected[i].amount, list[i].Amount);
        }
    }

    /// <summary>Every charge is whole cents and the set sums to the expected total exactly.</summary>
    private static void AssertWholeCentsSummingTo(IEnumerable<Charge> charges, decimal expectedTotal)
    {
        List<Charge> list = charges.ToList();
        Assert.All(list, c => Assert.Equal(c.Amount, Cents(c.Amount)));
        Assert.Equal(expectedTotal, list.Sum(c => c.Amount));
    }

    // ---------- quantity, price, term length ----------

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(50)]
    public void Upfront_scales_with_core_count(int cores)
    {
        DealResult r = DealEvaluator.Evaluate(Deal(12, ScheduleKind.Upfront, true, [Sub(Product.Professional, cores, 1550m)]));
        decimal expected = cores * 1550m;
        AssertCharges(Term1(r), (Jan2026, expected));
        AssertCharges(RenewalCharges(r), (new DateOnly(2027, 1, 1), expected));
        AssertWholeCentsSummingTo(Term1(r), expected);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1550)]
    [InlineData(2500)]
    public void Upfront_scales_with_captured_price(int price)
    {
        DealResult r = DealEvaluator.Evaluate(Deal(12, ScheduleKind.Upfront, false, [Sub(Product.Professional, 12, price)]));
        AssertCharges(Term1(r), (Jan2026, 12 * price));
    }

    [Theory]
    [InlineData(6, 9300)]
    [InlineData(18, 27900)]
    [InlineData(48, 74400)]
    public void Term_length_sets_the_contract_value_and_renewal_date(int termMonths, decimal expectedTotal)
    {
        DealResult r = DealEvaluator.Evaluate(Deal(termMonths, ScheduleKind.Upfront, true, [Sub(Product.Professional, 12, 1550m)]));
        AssertCharges(Term1(r), (Jan2026, expectedTotal));
        AssertCharges(RenewalCharges(r), (Jan2026.AddMonths(termMonths), expectedTotal));
    }

    // ---------- every schedule kind, varied dates ----------

    [Fact]
    public void Monthly_from_a_non_january_start_bills_on_the_start_day()
    {
        // Start on the 15th; monthly payments keep the 15th and roll forward.
        DealResult r = DealEvaluator.Evaluate(
            Deal(6, ScheduleKind.Monthly, true, [Sub(Product.Professional, 12, 1550m)], start: new DateOnly(2026, 3, 15)));

        AssertCharges(Term1(r),
            (new DateOnly(2026, 3, 15), 1550m),
            (new DateOnly(2026, 4, 15), 1550m),
            (new DateOnly(2026, 5, 15), 1550m),
            (new DateOnly(2026, 6, 15), 1550m),
            (new DateOnly(2026, 7, 15), 1550m),
            (new DateOnly(2026, 8, 15), 1550m));
        AssertWholeCentsSummingTo(Term1(r), 9300m);
        Assert.Equal(new DateOnly(2026, 9, 15), RenewalCharges(r).First().Date);
    }

    [Fact]
    public void Annual_bills_one_year_at_a_time_on_each_anniversary()
    {
        DealResult r = DealEvaluator.Evaluate(Deal(24, ScheduleKind.Annual, false, [Sub(Product.Professional, 12, 1550m)]));
        AssertCharges(Term1(r),
            (new DateOnly(2026, 1, 1), 18600m),
            (new DateOnly(2027, 1, 1), 18600m));
        AssertWholeCentsSummingTo(Term1(r), 37200m);
    }

    [Fact]
    public void Instalments_on_arbitrary_months_split_evenly_and_sum_exactly()
    {
        // 7 cores over 12 months, three instalments — does NOT divide evenly.
        DealResult r = DealEvaluator.Evaluate(
            Deal(12, ScheduleKind.Instalments, false, [Sub(Product.Professional, 7, 1550m)], instalmentMonths: [0, 5, 9]));

        AssertCharges(Term1(r),
            (new DateOnly(2026, 1, 1), 3616.66m),   // first absorbs the -0.01 remainder
            (new DateOnly(2026, 6, 1), 3616.67m),
            (new DateOnly(2026, 10, 1), 3616.67m));
        AssertWholeCentsSummingTo(Term1(r), 10850m); // 7 × 1550
    }

    // ---------- multiple subscriptions, different prices ----------

    [Fact]
    public void Two_subscriptions_are_summed_at_their_own_prices()
    {
        DealResult r = DealEvaluator.Evaluate(Deal(12, ScheduleKind.Upfront, true,
            [Sub(Product.Professional, 10, 1550m), Sub(Product.Enterprise, 2, 2000m)]));

        AssertCharges(Term1(r), (Jan2026, 19500m));            // 10×1550 + 2×2000
        AssertCharges(RenewalCharges(r), (new DateOnly(2027, 1, 1), 19500m));
    }

    // ---------- co-term additions on different month boundaries ----------

    [Theory]
    [InlineData(3, 2325)]   // added month 3 → 9 months remaining → 2 × 1550 × 9/12
    [InlineData(6, 1550)]   // added month 6 → 6 months remaining → 2 × 1550 × 6/12
    [InlineData(9, 775)]    // added month 9 → 3 months remaining → 2 × 1550 × 3/12
    public void Coterm_addition_prorates_by_the_months_remaining(int atMonth, decimal expectedStub)
    {
        DealResult r = DealEvaluator.Evaluate(Deal(12, ScheduleKind.Upfront, true,
            [Sub(Product.Professional, 4, 1550m)],
            amendments: [AddCores(Jan2026.AddMonths(atMonth), 2)]));

        Charge stub = Assert.Single(r.Charges, c => c.Date == Jan2026.AddMonths(atMonth));
        Assert.Equal(expectedStub, stub.Amount);

        // Renewal folds the added cores in: 6 cores × $1,550 = $9,300.
        Charge renewal = Assert.Single(RenewalCharges(r));
        Assert.Equal(9300m, renewal.Amount);
        Assert.Contains("6 cores", r.RenewalOutcome);
    }

    // ---------- renew vs no-renew ----------

    [Fact]
    public void A_renewing_deal_emits_a_renewal_period_and_says_so()
    {
        DealResult r = DealEvaluator.Evaluate(Deal(12, ScheduleKind.Upfront, true, [Sub(Product.Professional, 12, 1550m)]));
        Assert.NotEmpty(RenewalCharges(r));
        Assert.Contains("Auto-renews", r.RenewalOutcome);
    }

    [Fact]
    public void A_non_renewing_deal_stops_and_notifies_an_account_executive()
    {
        DealResult r = DealEvaluator.Evaluate(Deal(12, ScheduleKind.Upfront, false, [Sub(Product.Professional, 12, 1550m)]));
        Assert.Empty(RenewalCharges(r));
        Assert.Contains("account executive", r.RenewalOutcome, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- rounding integrity across uneven variations ----------

    [Theory]
    [InlineData(5, 7, ScheduleKind.Monthly, null)]
    [InlineData(11, 7, ScheduleKind.Monthly, null)]
    [InlineData(1, 12, ScheduleKind.Monthly, null)]
    [InlineData(7, 12, ScheduleKind.Instalments, new[] { 0, 5, 9 })]
    [InlineData(13, 18, ScheduleKind.Instalments, new[] { 0, 6, 12 })]
    public void Payments_sum_to_the_rounded_contract_value_exactly(int cores, int termMonths, ScheduleKind kind, int[]? months)
    {
        DealResult r = DealEvaluator.Evaluate(
            Deal(termMonths, kind, false, [Sub(Product.Professional, cores, 1550m)], instalmentMonths: months));

        decimal expected = Cents(cores * 1550m * termMonths / 12m);
        AssertWholeCentsSummingTo(Term1(r), expected);
    }

    // ---------- validation of unsupported / malformed deals ----------

    [Fact]
    public void Empty_subscriptions_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => DealEvaluator.Evaluate(Deal(12, ScheduleKind.Upfront, false, [])));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-6)]
    public void Non_positive_term_is_rejected(int termMonths)
    {
        Assert.Throws<ArgumentException>(() =>
            DealEvaluator.Evaluate(Deal(termMonths, ScheduleKind.Upfront, false, [Sub(Product.Professional, 12, 1550m)])));
    }

    [Fact]
    public void Instalments_without_months_is_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            DealEvaluator.Evaluate(Deal(12, ScheduleKind.Instalments, false, [Sub(Product.Professional, 12, 1550m)])));
    }

    [Fact]
    public void Annual_on_a_partial_year_term_is_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            DealEvaluator.Evaluate(Deal(13, ScheduleKind.Annual, false, [Sub(Product.Professional, 12, 1550m)])));
    }

    [Fact]
    public void Non_cotermed_amendment_is_rejected()
    {
        Assert.Throws<NotSupportedException>(() => DealEvaluator.Evaluate(Deal(12, ScheduleKind.Upfront, true,
            [Sub(Product.Professional, 4, 1550m)], amendments: [AddCores(Jan2026.AddMonths(3), 2, coterm: false)])));
    }

    [Fact]
    public void Amendment_on_a_multi_subscription_deal_is_rejected()
    {
        // The amendment is priced off one line, so a multi-line deal makes the target ambiguous.
        Deal deal = Deal(12, ScheduleKind.Upfront, true,
            [Sub(Product.Professional, 6, 1550m), Sub(Product.Enterprise, 4, 2000m)],
            amendments: [AddCores(Jan2026.AddMonths(3), 2)]);
        Assert.Throws<NotSupportedException>(() => DealEvaluator.Evaluate(deal));
    }
}
