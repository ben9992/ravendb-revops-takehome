using Billing.Domain;

namespace DealEngine.Tests;

/// <summary>Checks the six briefed scenarios by evaluating the committed deal files.
/// These are the figures a reviewer verifies against the price book, so they are the
/// figures worth a test.</summary>
public class ScenarioTests
{
    private static readonly string DealsDir = Path.Combine(AppContext.BaseDirectory, "deals");

    private static DealResult Evaluate(string id)
    {
        return DealEvaluator.Evaluate(DealLoader.Load(Path.Combine(DealsDir, $"{id}.json")));
    }

    private static decimal Term1Total(DealResult r)
    {
        DateOnly renewalStart = r.Deal.Start.AddMonths(r.Deal.TermMonths);
        return r.Charges.Where(c => c.Date < renewalStart).Sum(c => c.Amount);
    }

    [Theory]
    [InlineData("A", 18600)]
    [InlineData("B", 18600)]
    [InlineData("C", 55800)]
    [InlineData("D", 55800)]
    [InlineData("E", 37200)]
    [InlineData("F", 7750)]
    [InlineData("G", 1550)]   // 1 core, monthly, uneven split
    [InlineData("H", 19500)]  // two lines, different prices
    [InlineData("I", 26350)]  // +4 cores co-termed at month 9 of a 24-month term
    [InlineData("J", 0)]      // free product
    public void Term1_total_matches_the_price_book(string id, decimal expected)
    {
        Assert.Equal(expected, Term1Total(Evaluate(id)));
    }

    [Fact]
    public void G_monthly_odd_cent_lands_on_the_first_payment_and_sums_exactly()
    {
        List<Charge> term1 = Evaluate("G").Charges.Where(c => c.Date.Year == 2026).ToList();
        Assert.Equal(12, term1.Count);
        Assert.Equal(129.13m, term1[0].Amount);
        Assert.All(term1.Skip(1), c => Assert.Equal(129.17m, c.Amount));
        Assert.Equal(1550m, term1.Sum(c => c.Amount));
    }

    [Fact]
    public void I_coterm_at_month_9_prorates_over_15_months_and_renews_at_ten_cores()
    {
        DealResult r = Evaluate("I");
        Charge stub = Assert.Single(r.Charges, c => c.Date == new DateOnly(2026, 10, 1));
        Assert.Equal(7750m, stub.Amount);   // 4 cores × $1,550 × 15/12

        Charge renewal = Assert.Single(r.Charges, c => c.Date == new DateOnly(2028, 1, 1));
        Assert.Equal(31000m, renewal.Amount); // 10 cores × $1,550 × 24/12
        Assert.Contains("10 cores", r.RenewalOutcome);
    }

    [Fact]
    public void A_renews_at_the_same_captured_price()
    {
        DealResult r = Evaluate("A");
        Charge renewal = Assert.Single(r.Charges, c => c.Date == new DateOnly(2027, 1, 1));
        Assert.Equal(18600m, renewal.Amount);
    }

    [Fact]
    public void B_is_twelve_equal_monthly_payments()
    {
        DealResult r = Evaluate("B");
        List<Charge> term1 = r.Charges.Where(c => c.Date.Year == 2026).ToList();
        Assert.Equal(12, term1.Count);
        Assert.All(term1, c => Assert.Equal(1550m, c.Amount));
        Assert.Equal(new DateOnly(2026, 1, 1), term1.First().Date);
        Assert.Equal(new DateOnly(2026, 12, 1), term1.Last().Date);
    }

    [Fact]
    public void E_does_not_renew_and_notifies_an_account_executive()
    {
        DealResult r = Evaluate("E");
        Assert.Equal(3, r.Charges.Count);
        Assert.All(r.Charges, c => Assert.Equal(12400m, c.Amount));
        Assert.Contains("account executive", r.RenewalOutcome, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new DateOnly(2027, 5, 1), r.Charges.Last().Date); // month 16
    }

    [Fact]
    public void F_coterm_prorates_the_addition_and_folds_it_into_renewal()
    {
        DealResult r = Evaluate("F");

        Charge amendment = Assert.Single(r.Charges, c => c.Date == new DateOnly(2026, 5, 1));
        Assert.Equal(3100m, amendment.Amount); // 3 cores × $1,550 × 8/12

        Charge renewal = Assert.Single(r.Charges, c => c.Date == new DateOnly(2027, 1, 1));
        Assert.Equal(9300m, renewal.Amount);   // 6 cores × $1,550, one year
        Assert.Contains("6 cores", r.RenewalOutcome);
    }

    [Fact]
    public void D_is_three_equal_annual_payments_on_the_anniversaries()
    {
        // The A–F total test would pass even if $55,800 were split into three UNEQUAL
        // payments. This pins the individual amounts and their dates — a wrong split here
        // is a wrong invoice, even though the total is right.
        DealResult r = Evaluate("D");
        List<Charge> term1 = r.Charges.Where(c => c.Date < new DateOnly(2029, 1, 1)).ToList();

        Assert.Equal(3, term1.Count);
        Assert.All(term1, c => Assert.Equal(18600m, c.Amount));
        Assert.Equal(
            new[] { new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1), new DateOnly(2028, 1, 1) },
            term1.Select(c => c.Date));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    [InlineData("C")]
    [InlineData("D")]
    [InlineData("E")]
    [InlineData("F")]
    public void Every_charge_is_a_whole_number_of_cents(string id)
    {
        // No charge may carry a sub-cent fraction, on any scenario.
        DealResult r = Evaluate(id);
        Assert.All(r.Charges, c => Assert.Equal(c.Amount, Math.Round(c.Amount, 2, MidpointRounding.AwayFromZero)));
    }
}
