namespace Billing.Domain;

/// <summary>A reporting window — a calendar quarter or a fiscal year. Half-open
/// [Start, EndExclusive) so month arithmetic never double-counts a boundary day.
/// Fiscal year is assumed to equal the calendar year (stated in the README).</summary>
public readonly record struct Period(DateOnly Start, DateOnly EndExclusive, string Label)
{
    public bool Contains(DateOnly date)
    {
        return date >= Start && date < EndExclusive;
    }

    /// <summary>Inclusive last day, for display only.</summary>
    public DateOnly LastDay => EndExclusive.AddDays(-1);

    /// <summary>Parses "q&lt;1-4&gt;-&lt;year&gt;" (e.g. q3-2026) or "fy-&lt;year&gt;" (e.g. fy-2027).
    /// Case-insensitive. Any quarter or fiscal year is accepted, not only the briefed two.</summary>
    public static Period Parse(string spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            throw new FormatException("Empty --period. Use q<1-4>-<year> or fy-<year>.");
        }

        string[] parts = spec.Trim().ToLowerInvariant().Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
        {
            throw new FormatException($"Unrecognised --period '{spec}'. Use q<1-4>-<year> or fy-<year>.");
        }

        int year = ParseYear(parts[1], spec);

        if (parts[0] == "fy")
        {
            var fyStart = new DateOnly(year, 1, 1);
            return new Period(fyStart, fyStart.AddYears(1), $"FY {year}");
        }

        if (parts[0].Length == 2 && parts[0][0] == 'q')
        {
            int quarter = parts[0][1] - '0';
            if (quarter is < 1 or > 4)
            {
                throw new FormatException($"Quarter must be 1–4 in '{spec}'.");
            }

            var qStart = new DateOnly(year, (quarter - 1) * 3 + 1, 1);
            return new Period(qStart, qStart.AddMonths(3), $"Q{quarter} {year}");
        }

        throw new FormatException($"Unrecognised --period '{spec}'. Use q<1-4>-<year> or fy-<year>.");
    }

    private static int ParseYear(string text, string spec)
    {
        if (!int.TryParse(text, out int year) || year is < 1 or > 9999)
        {
            throw new FormatException($"Bad year in --period '{spec}'.");
        }

        return year;
    }
}
