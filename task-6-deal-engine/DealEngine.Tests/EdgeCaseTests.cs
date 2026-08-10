using Billing.Domain;

namespace DealEngine.Tests;

/// <summary>The "reasonable variations" beyond A–F: uneven rounding shown end to end, a
/// multi-priced deal, a co-term that runs longer than a year, and a free product. Each is a
/// corner where a wrong number (or a divide-by-zero) would cost money or crash.</summary>
public class EdgeCaseTests
{
    private static readonly string DealsDir = Path.Combine(AppContext.BaseDirectory, "deals");

    private static DealResult Evaluate(string id)
    {
        return DealEvaluator.Evaluate(DealLoader.Load(Path.Combine(DealsDir, $"{id}.json")));
    }

    [Fact]
    public void G_uneven_monthly_first_payment_absorbs_the_cent()
    {
        DealResult r = Evaluate("G");
        List<Charge> term1 = r.Charges.Where(c => c.Date.Year == 2026).ToList();

        Assert.Equal(12, term1.Count);
        Assert.Equal(129.13m, term1[0].Amount);
        Assert.All(term1.Skip(1), c => Assert.Equal(129.17m, c.Amount));
        Assert.Equal(1550m, term1.Sum(c => c.Amount)); // still exactly a year's value
    }

    [Fact]
    public void H_multi_priced_deal_sums_each_line_at_its_own_price()
    {
        DealResult r = Evaluate("H");

        Charge term1 = Assert.Single(r.Charges, c => c.Date == new DateOnly(2026, 1, 1));
        Assert.Equal(19500m, term1.Amount); // 10×1,550 + 2×2,000

        Charge renewal = Assert.Single(r.Charges, c => c.Date == new DateOnly(2027, 1, 1));
        Assert.Equal(19500m, renewal.Amount);
        // The basis must justify the amount, not contradict it (the bug the edge case caught).
        Assert.Contains("2 cores × $2,000.00/core/yr", renewal.Basis);
    }

    [Fact]
    public void I_coterm_prorates_over_fifteen_months_and_renews_at_ten_cores()
    {
        DealResult r = Evaluate("I");

        Charge stub = Assert.Single(r.Charges, c => c.Date == new DateOnly(2026, 10, 1));
        Assert.Equal(7750m, stub.Amount); // 4 cores × $1,550 × 15/12 (active 15 months to term end)

        Charge renewal = Assert.Single(r.Charges, c => c.Date == new DateOnly(2028, 1, 1));
        Assert.Equal(31000m, renewal.Amount); // 10 cores × $1,550 × 24/12
        Assert.Contains("10 cores", r.RenewalOutcome);
    }

    [Fact]
    public void J_free_product_prices_at_zero_without_crashing()
    {
        DealResult r = Evaluate("J");
        Assert.All(r.Charges, c => Assert.Equal(0m, c.Amount));
    }
}
