# Task 7 — How much money next quarter?

A revenue projection over the same deal definitions as [Task 6](../task-6-deal-engine),
for any quarter or fiscal year, as of a given day. It answers the four questions a CFO
asks of signed deals: cash to collect, revenue to recognise, how much is committed, and
how much is at risk.

- **.NET:** `net8.0`, built with SDK **10.0.302** (any .NET 8+ SDK works). `RollForward=Major`.
- **Shared domain:** reuses `Billing.Domain` from Task 6 unchanged — the same `DealEvaluator`
  that produced Task 6's checked charges. T7 adds `Period`, `RevenueRecognizer`, and
  `PortfolioReporter` to that library.

## Run it

```bash
dotnet run --project task-7-revenue-report/RevenueReport -- --today 2026-08-15 --period q3-2026
dotnet run --project task-7-revenue-report/RevenueReport -- --today 2026-08-15 --period fy-2027
```

- `--period` accepts **any** quarter (`q1-2026` … `q4-2030`) or fiscal year (`fy-2027`), not
  only the two above.
- `--today` is the vantage point: only deals signed on or before it are counted, and cash is
  split into already-collected (before today) vs still-to-collect (on/after today).
- The bundled portfolio in `deals/` is loaded by default; override with `--deals <dir>`.

## Cash vs revenue — the distinction the report exists for

- **Cash** is *when money arrives* — the payment dates from the deal's schedule.
- **Revenue recognised** is *when it is earned* — spread across the service it pays for.

They are not the same number in the same period. The clearest case in the portfolio is **D2**
(3-year deal paid in full up front): in FY 2027 it collects **$0** but recognises **$18,600**.
A report that showed only one of these would mislead the CFO.

## How each figure is computed

**Cash to collect (period).** Every payment from `DealEvaluator` whose date falls in the
period, split at `--today` into already-collected and still-to-collect, broken down by product.

**Revenue recognised (period).**
- **Professional / Enterprise** are term licences, recognised **straight-line over the term**:
  `contractValue × monthsInPeriod / termMonths`, rounded once (no month-by-month drift). These
  are term-bound and renew, so revenue is earned across the term — not at delivery. (A pure
  perpetual licence would recognise at delivery; that is the wrong model for a renewing term.)
- **Cloud** is usage billed in arrears, recognised **point-in-time when billed** (revenue = cash),
  because usage isn't earned until it happens. With no usage feed we project Cloud at the
  run-rate carried on the subscription.

**Committed vs at risk (revenue).** This is the judgement the brief asks for — defined here and
defended below.

## "At risk" — the definition, and why

> **Committed** revenue is revenue recognised **within a deal's current, signed term** — the
> customer is contractually obligated to it. **At-risk** revenue is revenue that depends on
> something not yet secured: a **future renewal** (an auto-renewal can still be cancelled), or
> **Cloud usage** (uncommitted by nature).

Together they partition the period's projected revenue: `committed + at-risk = total recognised`.

**Why this line and not another.** The tempting alternative is to treat auto-renewing deals as
committed. I rejected it: "committed" should mean *money we are contractually owed*, and any
renewal — automatic or not — can be cancelled before it begins, so counting it as committed
overstates the floor a CFO can bank on. The conservative split makes "committed" a number the
CFO can take to the board as the worst case, and "at risk" the upside that depends on retention.
The cost of this choice: it treats a healthy, reliably-renewing book as more fragile than it
is — so the two numbers should be read together, not the committed figure alone.

## The portfolio (`deals/`)

Four single-product deals, all starting 2026-01-01, chosen to make cash and revenue diverge:

| Deal | Product | Config | Point it illustrates |
|---|---|---|---|
| D1 | Professional 12c | 12mo, monthly, renews | Renewal revenue is at-risk in 2027 |
| D2 | Professional 12c | 36mo, upfront, renews | Collects $0 in 2027, earns $18,600 |
| E1 | Enterprise 10c @ $2,000 | 24mo, annual, no renew | Committed through end of term, no renewal |
| C1 | Cloud 12c @ $1,000 | monthly, renews | Usage → always at-risk |

## Expected output

Diff these against the program.

### `--today 2026-08-15 --period q3-2026`

```
RavenDB revenue projection
As of 2026-08-15 · Period Q3 2026 (2026-07-01 → 2026-09-30) · 4 deals signed

CASH
  Already collected            $5,100.00
  Still to collect             $2,550.00
  Period total                 $7,650.00
    Professional               $4,650.00
    Enterprise                     $0.00
    Cloud                      $3,000.00

REVENUE RECOGNISED
  Period total                $17,300.00
    Professional               $9,300.00
    Enterprise                 $5,000.00
    Cloud                      $3,000.00

COMMITTED vs AT RISK (revenue)
  Committed                   $14,300.00
  At risk                      $3,000.00
```

### `--today 2026-08-15 --period fy-2027`

```
RavenDB revenue projection
As of 2026-08-15 · Period FY 2027 (2027-01-01 → 2027-12-31) · 4 deals signed

CASH
  Already collected                $0.00
  Still to collect            $50,600.00
  Period total                $50,600.00
    Professional              $18,600.00
    Enterprise                $20,000.00
    Cloud                     $12,000.00

REVENUE RECOGNISED
  Period total                $69,200.00
    Professional              $37,200.00
    Enterprise                $20,000.00
    Cloud                     $12,000.00

COMMITTED vs AT RISK (revenue)
  Committed                   $38,600.00
  At risk                     $30,600.00
```

### Where each FY 2027 number comes from

- **Committed $38,600** = D2 ($18,600, within its 36-month term) + E1 ($20,000, within its 24-month term).
- **At risk $30,600** = D1 renewal ($18,600) + C1 Cloud ($12,000).
- **Cash $50,600** = D1 renewal (12 × $1,550) + E1 annual payment ($20,000) + C1 (12 × $1,000).
  D2 contributes $0 — it was paid in full in 2026.

## Rules and assumptions

- **Fiscal year = calendar year.** No evidence of a non-calendar FY; stated so it can be changed
  in one place if wrong.
- **Recognition is straight-line by whole months.** Each subscription — and each co-termed
  addition — earns a fixed amount per month over the months it is live, rounded once per stream.
  Same months-not-days rule as Task 6, so leap years never move a figure.
- **Co-termed amendments are recognised** (scenario F): the added cores earn from their effective
  date to the shared end date (Committed while inside the term), and fold into the renewal
  (At-risk) alongside the base cores.
- **Multiple products in one deal are recognised and billed per product** (scenario H): each line
  earns and collects on its own product. The one exclusion is a deal with more than one
  subscription line that *also* has a mid-term amendment — rejected loudly, because the amendment
  is priced off a single line, so its target would be ambiguous. The recogniser uses the **same
  predicate** as `DealEvaluator.Validate`, so the two cannot drift apart about which deals are
  representable.
- **Cloud is never mixed with a licence in one deal** — rejected loudly.
- **Only the first renewal is projected** (consistent with Task 6). A period beyond the first
  renewal shows no further renewal revenue.
- **`--today` gates signed deals and splits cash**; it does not prorate a partial first period.

## Tests

46 tests in `RevenueReport.Tests` (run `dotnet test task-7-revenue-report/RevenueReport.Tests`),
each checking cash / revenue / committed / at-risk separately: period parsing (any quarter or FY; `q5-2026`, malformed dates, and bad specs rejected);
a standard quarter including only charges inside it; a full fiscal year; monthly deals spread across
the term; multi-year prepaid (cash up front, revenue over several years); non-renewing deals stopping
at term end; co-termed amendments and their effect on future cash, revenue, and renewal; multiple
products at different prices billed and recognised per product; date-boundary charges on the first day
of a period; the collected-vs-still-to-collect split at `--today`; a period with no matching deals;
and the full-portfolio Q3-2026 and FY-2027 figures asserted against the committed deal files.
