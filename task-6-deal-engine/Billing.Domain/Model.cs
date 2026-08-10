namespace Billing.Domain;

/// <summary>What was sold. Community and Developer are free; Professional and
/// Enterprise are paid licences; Cloud is usage-billed. T6 only exercises the
/// paid licence products; the enum is here because T7 needs a product per subscription.</summary>
public enum Product
{
    Community,
    Developer,
    Professional,
    Enterprise,
    Cloud,
}

/// <summary>How the contract value is split into payments. The schedule is
/// deliberately independent of the term length: a 36-month term can be paid
/// once up front (Upfront) or once a year (Annual).</summary>
public enum ScheduleKind
{
    /// <summary>One payment of the whole contract value at the start.</summary>
    Upfront,
    /// <summary>One payment every month for the length of the term.</summary>
    Monthly,
    /// <summary>One payment of a year's value at the start of each year in the term.</summary>
    Annual,
    /// <summary>Equal payments at explicitly listed month offsets, e.g. [0, 8, 16].</summary>
    Instalments,
}

public enum AmendmentKind
{
    /// <summary>Add cores mid-term. Co-termed additions inherit the deal's end date.</summary>
    AddCores,
}

/// <summary>A single line of what the customer bought. Carries the price frozen at
/// the moment of sale, so a later change to the public price list cannot move it.</summary>
public record Subscription
{
    public Product Product { get; init; }
    public int Cores { get; init; }
    public decimal CapturedPricePerCorePerYear { get; init; }
}

public record PaymentSchedule
{
    public ScheduleKind Kind { get; init; }
    /// <summary>Month offsets from the deal start; required only when Kind == Instalments.</summary>
    public int[]? InstalmentMonths { get; init; }
}

/// <summary>A mid-term change to a deal. For T6 the only kind is adding cores.</summary>
public record Amendment
{
    public DateOnly Effective { get; init; }
    public AmendmentKind Kind { get; init; }
    public int Cores { get; init; }
    /// <summary>True: the added cores share the deal's end date and renew with it.</summary>
    public bool Coterm { get; init; }
}

/// <summary>The commercial wrapper around one or more subscriptions: who sold it,
/// the term, the payment schedule, and whether it renews.</summary>
public record Deal
{
    public string Id { get; init; } = "";
    public string SoldBy { get; init; } = "";
    public DateOnly Start { get; init; }
    public int TermMonths { get; init; }
    public bool Renews { get; init; }
    public PaymentSchedule Schedule { get; init; } = new();
    public IReadOnlyList<Subscription> Subscriptions { get; init; } = [];
    public IReadOnlyList<Amendment> Amendments { get; init; } = [];
}
