namespace Billing.Domain;

/// <summary>One dated amount the customer owes, with a human-readable reason and the
/// arithmetic that produced it. <see cref="Basis"/> is what makes a printed figure
/// checkable against the price book without reading the code.</summary>
public record Charge(DateOnly Date, decimal Amount, string Description, string Basis);

/// <summary>A dated thing that happens to the deal (signing, amendment, term end,
/// renewal). Money events carry an <see cref="Amount"/>; milestones leave it null.</summary>
public record TimelineEvent(DateOnly Date, string Description, decimal? Amount = null);

public record DealResult
{
    public required Deal Deal { get; init; }
    public IReadOnlyList<Charge> Charges { get; init; } = [];
    public IReadOnlyList<TimelineEvent> Timeline { get; init; } = [];
    /// <summary>What happens when the first term ends, in one line.</summary>
    public string RenewalOutcome { get; init; } = "";
}
