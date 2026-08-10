using Billing.Domain;

namespace DealEngine.Tests;

/// <summary>The scenarios A–F all divide evenly, so these cover the money edge the
/// scenarios do not: a schedule whose split does not divide evenly must still sum
/// back to the contract value to the cent, and malformed deals must fail loudly.</summary>
public class RoundingAndValidationTests
{
    private static Deal Monthly(int cores, int termMonths)
    {
        return new Deal
        {
            Id = "T",
            Start = new DateOnly(2026, 1, 1),
            TermMonths = termMonths,
            Renews = false,
            Schedule = new PaymentSchedule { Kind = ScheduleKind.Monthly },
            Subscriptions = [new Subscription
            {
                Product = Product.Professional,
                Cores = cores,
                CapturedPricePerCorePerYear = 1550m,
            }],
        };
    }

    [Fact]
    public void Multiple_subscriptions_are_summed_per_line_at_their_own_captured_price()
    {
        // A "reasonable variation" the engine claims to support. Two lines with DIFFERENT
        // captured prices must sum per line, not be treated as one price × total cores.
        var deal = new Deal
        {
            Id = "MULTI",
            Start = new DateOnly(2026, 1, 1),
            TermMonths = 12,
            Renews = false,
            Schedule = new PaymentSchedule { Kind = ScheduleKind.Upfront },
            Subscriptions =
            [
                new Subscription { Product = Product.Professional, Cores = 10, CapturedPricePerCorePerYear = 1550m },
                new Subscription { Product = Product.Enterprise, Cores = 2, CapturedPricePerCorePerYear = 1000m },
            ],
        };

        Charge only = Assert.Single(DealEvaluator.Evaluate(deal).Charges);
        Assert.Equal(10 * 1550m + 2 * 1000m, only.Amount); // 17,500 — proves it sums prices, not just cores
    }

    [Fact]
    public void Uneven_monthly_split_sums_back_to_the_contract_value_exactly()
    {
        // 1 core × $1,550 ÷ 12 = $129.1666… — cannot divide evenly.
        DealResult r = DealEvaluator.Evaluate(Monthly(cores: 1, termMonths: 12));

        Assert.Equal(1550m, r.Charges.Sum(c => c.Amount));
        Assert.All(r.Charges, c => Assert.Equal(c.Amount, Math.Round(c.Amount, 2))); // whole cents
        Assert.Equal(129.13m, r.Charges[0].Amount);  // first payment absorbs the remainder
        Assert.Equal(129.17m, r.Charges[1].Amount);
    }

    [Fact]
    public void Instalments_without_months_is_rejected()
    {
        Deal deal = Monthly(1, 12) with
        {
            Schedule = new PaymentSchedule { Kind = ScheduleKind.Instalments },
        };
        Assert.Throws<ArgumentException>(() => DealEvaluator.Evaluate(deal));
    }

    [Fact]
    public void Annual_schedule_on_a_partial_year_term_is_rejected()
    {
        Deal deal = Monthly(1, 13) with
        {
            Schedule = new PaymentSchedule { Kind = ScheduleKind.Annual },
        };
        Assert.Throws<ArgumentException>(() => DealEvaluator.Evaluate(deal));
    }

    [Fact]
    public void Non_cotermed_amendment_is_out_of_scope_and_rejected()
    {
        Deal deal = Monthly(3, 12) with
        {
            Amendments = [new Amendment
            {
                Effective = new DateOnly(2026, 5, 1),
                Kind = AmendmentKind.AddCores,
                Cores = 3,
                Coterm = false,
            }],
        };
        Assert.Throws<NotSupportedException>(() => DealEvaluator.Evaluate(deal));
    }
}
