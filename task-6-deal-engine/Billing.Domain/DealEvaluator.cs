namespace Billing.Domain;

/// <summary>
/// Turns a <see cref="Deal"/> into its schedule of charges, a chronological
/// timeline, and a renewal outcome. Pure function of its input — no I/O, no clock.
///
/// Two rules underpin every figure:
///  * Money is split so payments sum back to the contract value exactly
///    (see <see cref="SplitEqually"/>).
///  * Time is measured in whole months and pro-rated by months, never by days,
///    which is why leap years never affect an amount.
/// </summary>
public static class DealEvaluator
{
    public static DealResult Evaluate(Deal deal)
    {
        Validate(deal);

        decimal baseAnnual = deal.Subscriptions.Sum(s => s.Cores * s.CapturedPricePerCorePerYear);
        int baseCores = deal.Subscriptions.Sum(s => s.Cores);
        string baseAnnualBasis = AnnualBasis(deal.Subscriptions);

        // Term 1: the schedule was set at signing for the quantity sold then.
        // A later amendment adds its own charge; it does NOT re-open this schedule.
        var charges = new List<Charge>(
            ScheduleCharges(deal.Schedule, deal.Start, deal.TermMonths, baseAnnual, baseAnnualBasis, "Term 1"));

        // Amendments: a co-termed core addition is charged once, pro-rated over the
        // months it is active before the shared end date, and folds into the renewal.
        decimal unitPrice = deal.Subscriptions[0].CapturedPricePerCorePerYear;
        int cotermedCores = 0;
        foreach (Amendment a in deal.Amendments)
        {
            int monthsElapsed = MonthsBetween(deal.Start, a.Effective);
            int remainingMonths = deal.TermMonths - monthsElapsed;
            decimal stub = Cents(a.Cores * unitPrice * remainingMonths / 12m);
            charges.Add(new Charge(a.Effective, stub,
                $"Amendment: +{a.Cores} cores co-termed",
                $"{a.Cores} cores × {Money.Usd(unitPrice)}/core/yr × {remainingMonths}/12"));
            cotermedCores += a.Cores;
        }

        int renewalCores = baseCores + cotermedCores;
        decimal renewalAnnual = baseAnnual + cotermedCores * unitPrice;

        // The renewal basis must equal the renewal amount. A single-priced deal renders as
        // one line (total cores × price); a multi-priced deal must render per line, or the
        // basis would contradict the figure it is meant to justify.
        bool singlePrice = deal.Subscriptions.Select(s => s.CapturedPricePerCorePerYear).Distinct().Count() == 1;
        string renewalBasis = singlePrice
            ? $"{renewalCores} cores × {Money.Usd(unitPrice)}/core/yr"
            : AnnualBasis(deal.Subscriptions);

        DateOnly termEndExclusive = deal.Start.AddMonths(deal.TermMonths);
        DateOnly termLastDay = termEndExclusive.AddDays(-1);

        // Renewal (if any) is the first renewal period only.
        string renewalOutcome;
        var renewalCharges = new List<Charge>();
        if (deal.Renews)
        {
            renewalCharges.AddRange(
                ScheduleCharges(deal.Schedule, termEndExclusive, deal.TermMonths, renewalAnnual, renewalBasis, "Renewal"));
            renewalOutcome =
                $"Auto-renews on {termEndExclusive:yyyy-MM-dd} for a further {deal.TermMonths} months " +
                $"at {renewalCores} cores.";
            charges.AddRange(renewalCharges);
        }
        else
        {
            renewalOutcome =
                $"Does not auto-renew. On {termLastDay:yyyy-MM-dd} an account executive is " +
                "notified to renegotiate.";
        }

        List<TimelineEvent> timeline =
            BuildTimeline(deal, charges, termLastDay, termEndExclusive, renewalCharges.Count > 0);

        return new DealResult
        {
            Deal = deal,
            Charges = charges,
            Timeline = timeline,
            RenewalOutcome = renewalOutcome,
        };
    }

    /// <summary>Split a contract value into payments per the schedule. Amounts are
    /// rounded to cents; any leftover cent goes on the first payment so the payments
    /// sum to the contract value exactly.</summary>
    private static List<Charge> ScheduleCharges(
        PaymentSchedule schedule, DateOnly start, int termMonths,
        decimal annualValue, string annualBasis, string label)
    {
        // Round to whole cents BEFORE splitting. A term whose value is not a whole number
        // of cents (e.g. 5 cores over 7 months) would otherwise leave a sub-cent remainder
        // on the first payment. The customer owes whole cents, and the payments must sum to
        // that whole-cent total.
        decimal contractValue = Cents(annualValue * termMonths / 12m);
        var charges = new List<Charge>();

        switch (schedule.Kind)
        {
            case ScheduleKind.Upfront:
                charges.Add(new Charge(start, contractValue,
                    $"{label}: paid up front",
                    $"{annualBasis} × {termMonths}/12"));
                break;

            case ScheduleKind.Monthly:
                decimal[] monthly = SplitEqually(contractValue, termMonths);
                for (int i = 0; i < termMonths; i++)
                {
                    charges.Add(new Charge(start.AddMonths(i), monthly[i],
                        $"{label}: monthly payment {i + 1}/{termMonths}",
                        $"({annualBasis} × {termMonths}/12) ÷ {termMonths}"));
                }
                break;

            case ScheduleKind.Annual:
                int years = termMonths / 12;
                decimal annualPayment = Cents(annualValue);
                for (int y = 0; y < years; y++)
                {
                    charges.Add(new Charge(start.AddMonths(y * 12), annualPayment,
                        $"{label}: annual payment {y + 1}/{years}",
                        annualBasis));
                }
                break;

            case ScheduleKind.Instalments:
                int[] months = schedule.InstalmentMonths!;
                decimal[] parts = SplitEqually(contractValue, months.Length);
                for (int i = 0; i < months.Length; i++)
                {
                    charges.Add(new Charge(start.AddMonths(months[i]), parts[i],
                        $"{label}: instalment {i + 1}/{months.Length}",
                        $"({annualBasis} × {termMonths}/12) ÷ {months.Length}"));
                }
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(schedule));
        }

        return charges;
    }

    private static List<TimelineEvent> BuildTimeline(
        Deal deal, List<Charge> charges, DateOnly termLastDay, DateOnly termEndExclusive, bool renews)
    {
        int totalCores = deal.Subscriptions.Sum(s => s.Cores);
        List<Product> distinctProducts = deal.Subscriptions.Select(s => s.Product).Distinct().ToList();
        string signedWhat = distinctProducts.Count == 1
            ? $"{distinctProducts[0]} {totalCores} cores"
            : $"{totalCores} cores across {deal.Subscriptions.Count} subscriptions";

        var events = new List<TimelineEvent>
        {
            new(deal.Start, $"Deal signed — {signedWhat}, {deal.TermMonths}-month term, {deal.Schedule.Kind}"),
        };

        events.AddRange(charges.Select(c => new TimelineEvent(c.Date, c.Description, c.Amount)));
        events.Add(new TimelineEvent(termLastDay, "Term ends"));

        if (renews)
        {
            DateOnly renewalEndExclusive = termEndExclusive.AddMonths(deal.TermMonths);
            events.Add(new TimelineEvent(renewalEndExclusive.AddDays(-1), "End of first renewal period"));
        }
        else
        {
            events.Add(new TimelineEvent(termLastDay, "Account executive notified to renegotiate"));
        }

        // OrderBy is stable, so same-date events keep insertion order:
        // "signed" precedes the first charge; "term ends" precedes the renewal note.
        return events.OrderBy(e => e.Date).ToList();
    }

    /// <summary>Human-readable derivation of a year's value, one term per subscription.</summary>
    private static string AnnualBasis(IReadOnlyList<Subscription> subscriptions)
    {
        return string.Join(" + ", subscriptions.Select(
            s => $"{s.Cores} cores × {Money.Usd(s.CapturedPricePerCorePerYear)}/core/yr"));
    }

    /// <summary>Whole months between two month-boundary dates.</summary>
    private static int MonthsBetween(DateOnly a, DateOnly b)
    {
        return (b.Year - a.Year) * 12 + (b.Month - a.Month);
    }

    /// <summary>Round to whole cents, half away from zero — the everyday invoice rounding.</summary>
    private static decimal Cents(decimal amount)
    {
        return Math.Round(amount, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Split a whole-cent total into <paramref name="count"/> payments that sum back
    /// to it exactly. Each is the rounded share; the leftover cent lands on the first payment.
    /// Requires <paramref name="total"/> already in whole cents (see <see cref="Cents"/>).</summary>
    private static decimal[] SplitEqually(decimal total, int count)
    {
        decimal each = Cents(total / count);
        var parts = new decimal[count];
        Array.Fill(parts, each);
        parts[0] += total - each * count; // absorb the rounding remainder on the first payment
        return parts;
    }

    private static void Validate(Deal deal)
    {
        if (deal.Subscriptions.Count == 0)
        {
            throw new ArgumentException($"Deal {deal.Id} has no subscriptions.");
        }

        if (deal.TermMonths <= 0)
        {
            throw new ArgumentException($"Deal {deal.Id} has a non-positive term.");
        }

        if (deal.Schedule.Kind == ScheduleKind.Instalments &&
            (deal.Schedule.InstalmentMonths is null || deal.Schedule.InstalmentMonths.Length == 0))
        {
            throw new ArgumentException($"Deal {deal.Id} uses Instalments but lists no months.");
        }

        if (deal.Schedule.Kind == ScheduleKind.Annual && deal.TermMonths % 12 != 0)
        {
            throw new ArgumentException($"Deal {deal.Id} pays annually but its term is not whole years.");
        }

        if (deal.Amendments.Any(a => !a.Coterm))
        {
            throw new NotSupportedException(
                $"Deal {deal.Id}: only co-termed amendments are modelled in T6.");
        }

        // Amendments are priced off a single subscription line, so a multi-line deal would make
        // the target — and the renewal basis — ambiguous. Enforce the documented assumption.
        if (deal.Amendments.Count > 0 && deal.Subscriptions.Count > 1)
        {
            throw new NotSupportedException(
                $"Deal {deal.Id}: amendments are only modelled on a single-subscription deal.");
        }
    }
}
