namespace Billing.Domain;

/// <summary>The CFO-facing answer for one period: cash split by collected-vs-outstanding,
/// revenue recognised, and the committed-vs-at-risk split — each broken down by product.</summary>
public record PeriodReport
{
    public required Period Period { get; init; }
    public required DateOnly Today { get; init; }
    public int DealCount { get; init; }

    // Cash — when money actually lands.
    public decimal CashAlreadyCollected { get; init; }
    public decimal CashToCollect { get; init; }
    public IReadOnlyDictionary<Product, decimal> CashByProduct { get; init; } = Empty();

    // Revenue — when it is earned, regardless of cash timing.
    public IReadOnlyDictionary<Product, decimal> RevenueByProduct { get; init; } = Empty();
    public decimal Committed { get; init; }
    public decimal AtRisk { get; init; }

    public decimal CashPeriodTotal => CashAlreadyCollected + CashToCollect;
    public decimal RevenueTotal => Committed + AtRisk;

    /// <summary>Products in a fixed display order, so output is stable.</summary>
    public static readonly IReadOnlyList<Product> Reportable =
        [Product.Professional, Product.Enterprise, Product.Cloud];

    private static Dictionary<Product, decimal> Empty()
    {
        return Reportable.ToDictionary(p => p, _ => 0m);
    }
}
