# Task 6 — A deal engine that prices anything

Reads a deal definition from a JSON file and prints the schedule of charges, what
happens at renewal, and a chronological timeline from signing through the end of the
first renewal period. Pure domain logic — no money moves, nothing is persisted.

- **.NET:** targets `net8.0`; built and run here with SDK **10.0.302** (any .NET 8+ SDK works).
- **Shared domain:** the model and evaluator live in `Billing.Domain`, which
  [Task 7](../task-7-revenue-report) reuses unchanged. That is deliberate — the two
  tasks share one domain, so the report is built on the same numbers this engine prints.

## Run it

```bash
# full output for one or more deals
dotnet run --project task-6-deal-engine/DealEngine -- task-6-deal-engine/deals/A.json

# several at once
dotnet run --project task-6-deal-engine/DealEngine -- task-6-deal-engine/deals/A.json task-6-deal-engine/deals/E.json task-6-deal-engine/deals/F.json

# one-line total per deal
dotnet run --project task-6-deal-engine/DealEngine -- task-6-deal-engine/deals/B.json --summary

# tests
dotnet test
```

## Input format

A deal is one JSON object. Enums are written by name, dates as ISO `yyyy-MM-dd`.
Unknown fields are ignored; comments and trailing commas are tolerated.

| Field | Type | Notes |
|---|---|---|
| `id` | string | Label used in output. |
| `soldBy` | string | Account executive. |
| `start` | date | All briefed deals start `2026-01-01`. |
| `termMonths` | int | Length of the commitment in months. |
| `renews` | bool | `true` auto-renews for another `termMonths`; `false` notifies an AE. |
| `schedule.kind` | enum | `Upfront` \| `Monthly` \| `Annual` \| `Instalments`. |
| `schedule.instalmentMonths` | int[] | Required only for `Instalments`, e.g. `[0, 8, 16]`. |
| `subscriptions[]` | array | One or more lines (below). |
| `amendments[]` | array | Optional mid-term changes (below). |

**Subscription** — `product` (`Community`/`Developer`/`Professional`/`Enterprise`/`Cloud`),
`cores` (int), `capturedPricePerCorePerYear` (decimal, frozen at sale).

**Amendment** — `effective` (date), `kind` (`AddCores`), `cores` (int),
`coterm` (bool; `true` = share the deal's end date and renew with it).

The payment schedule is **independent of the term**: a 36-month term can be `Upfront`
(one payment) or `Annual` (three). That independence is scenarios C and D.

Example — scenario F (3 cores, +3 co-termed mid-term):

```json
{
  "id": "F",
  "soldBy": "Mara Ortiz",
  "start": "2026-01-01",
  "termMonths": 12,
  "renews": true,
  "schedule": { "kind": "Upfront" },
  "subscriptions": [
    { "product": "Professional", "cores": 3, "capturedPricePerCorePerYear": 1550 }
  ],
  "amendments": [
    { "effective": "2026-05-01", "kind": "AddCores", "cores": 3, "coterm": true }
  ]
}
```

## Rules (rounding, pro-rating, leap years)

- **Rounding.** Amounts are `decimal`, rounded to whole cents, half away from zero. The
  contract value is **rounded to cents first** (a term whose value isn't a whole number of
  cents — e.g. 5 cores over 7 months = $4,520.833… — must not leak a sub-cent). Payments then
  split that whole-cent total: each is the rounded share and the leftover cent lands on the
  **first** payment, so the payments always sum back to the contract value exactly. (A–F divide
  evenly; tests cover the uneven cases, e.g. 1 core over 12 months → `129.13 + 11 × 129.17 = 1,550.00`.)
- **Pro-rating** is by **whole months**: a mid-term addition active for _m_ of the term's
  months is charged `m / 12` of a year. This is what makes F's stub exactly `$3,100`
  (`3 × $1,550 × 8/12`); pro-rating by days would give `$3,121`.
- **Leap years never affect an amount.** All arithmetic adds months and pro-rates by
  months; no figure is ever derived from a day count, so 2028 being a leap year changes
  nothing.

## Expected output

A reviewer can diff the blocks below against the program. Figures are checkable against
the price book ($1,550/core/year) from the `=` basis line under each charge.

### Scenario A — 12 cores, 12 months, paid up front

```
=== Deal A — sold by Priya Raman ===
Professional · 12 cores · captured $1,550.00/core/year
Term: 12 months from 2026-01-01 · schedule: Upfront · renews: yes

Schedule of charges
  2026-01-01    $18,600.00  Term 1: paid up front
                          = 12 cores × $1,550.00/core/yr × 12/12
  Term 1 total:  $18,600.00
  2027-01-01    $18,600.00  Renewal: paid up front
                          = 12 cores × $1,550.00/core/yr × 12/12
  Renewal total: $18,600.00

Renewal
  Auto-renews on 2027-01-01 for a further 12 months at 12 cores.

Timeline (signing → end of first renewal period)
  2026-01-01                Deal signed — Professional 12 cores, 12-month term, Upfront
  2026-01-01    $18,600.00  Term 1: paid up front
  2026-12-31                Term ends
  2027-01-01    $18,600.00  Renewal: paid up front
  2027-12-31                End of first renewal period
```

### Scenario E — 12 cores, 24 months, three instalments at months 0/8/16 (no auto-renew)

```
=== Deal E — sold by Mara Ortiz ===
Professional · 12 cores · captured $1,550.00/core/year
Term: 24 months from 2026-01-01 · schedule: Instalments · renews: no

Schedule of charges
  2026-01-01    $12,400.00  Term 1: instalment 1/3
                          = (12 cores × $1,550.00/core/yr × 24/12) ÷ 3
  2026-09-01    $12,400.00  Term 1: instalment 2/3
                          = (12 cores × $1,550.00/core/yr × 24/12) ÷ 3
  2027-05-01    $12,400.00  Term 1: instalment 3/3
                          = (12 cores × $1,550.00/core/yr × 24/12) ÷ 3
  Term 1 total:  $37,200.00

Renewal
  Does not auto-renew. On 2027-12-31 an account executive is notified to renegotiate.

Timeline (signing → end of first renewal period)
  2026-01-01                Deal signed — Professional 12 cores, 24-month term, Instalments
  2026-01-01    $12,400.00  Term 1: instalment 1/3
  2026-09-01    $12,400.00  Term 1: instalment 2/3
  2027-05-01    $12,400.00  Term 1: instalment 3/3
  2027-12-31                Term ends
  2027-12-31                Account executive notified to renegotiate
```

### Scenario F — 3 cores, 12 months, +3 co-termed cores on 2026-05-01

```
=== Deal F — sold by Mara Ortiz ===
Professional · 3 cores · captured $1,550.00/core/year
Term: 12 months from 2026-01-01 · schedule: Upfront · renews: yes

Schedule of charges
  2026-01-01     $4,650.00  Term 1: paid up front
                          = 3 cores × $1,550.00/core/yr × 12/12
  2026-05-01     $3,100.00  Amendment: +3 cores co-termed
                          = 3 cores × $1,550.00/core/yr × 8/12
  Term 1 total:  $7,750.00
  2027-01-01     $9,300.00  Renewal: paid up front
                          = 6 cores × $1,550.00/core/yr × 12/12
  Renewal total: $9,300.00

Renewal
  Auto-renews on 2027-01-01 for a further 12 months at 6 cores.

Timeline (signing → end of first renewal period)
  2026-01-01                Deal signed — Professional 3 cores, 12-month term, Upfront
  2026-01-01     $4,650.00  Term 1: paid up front
  2026-05-01     $3,100.00  Amendment: +3 cores co-termed
  2026-12-31                Term ends
  2027-01-01     $9,300.00  Renewal: paid up front
  2027-12-31                End of first renewal period
```

### Scenarios B, C, D — total line

```
Deal B: Term 1 total $18,600.00 (12 charges)
Deal C: Term 1 total $55,800.00 (1 charge)
Deal D: Term 1 total $55,800.00 (3 charges)
```

### Edge-case deals (G–J) — the "reasonable variations"

Four more deals exercise corners A–F do not. Run any with the same command; each is also
covered by a test.

| # | What it exercises | Term 1 total | The point |
|---|---|---|---|
| G | 1 core, monthly | $1,550.00 | Uneven split: `$129.13 + 11 × $129.17` — the odd cent lands on payment one, sum is exact |
| H | 2 lines, different prices | $19,500.00 | `10 × $1,550 + 2 × $2,000`; the basis line renders per line so it still equals the amount |
| I | +4 cores co-termed at month 9 of a 24-month term | $26,350.00 | Pro-rate over **15 months** (`15/12` of a year = $7,750); renews at 10 cores = $31,000 |
| J | Community (free), price 0 | $0.00 | A free product prices at $0 without dividing by zero |

## Assumptions

- **F auto-renews.** Only E is stated not to renew. F is "paid yearly up front" like A,
  which renews, so F renews too. Its renewal covers the post-amendment quantity (6 cores)
  at the captured price → `$9,300`.
- **Renewal re-prices at the captured unit price**, never the current list price — a frozen
  price is the point of `capturedPricePerCorePerYear`.
- **Co-term = shared end date.** Added cores end `2026-12-31` with the original three and
  renew alongside them; the mid-term charge is pro-rated to the remaining months.
- **Amendments extend a single-subscription deal** at that subscription's captured price.
  A multi-product deal would need the amendment to name its target line; that is out of scope.
- **Instalments split equally** unless amounts are given (E divides evenly).
- **`Annual` terms are whole years**, and **amendments land on month boundaries** — both
  are validated and rejected loudly otherwise.

## Scope deliberately cut

No currency (USD assumed), no tax, no payment processing — printing what is owed is the
whole job. Non-co-termed amendments and mid-term quantity *reductions* are rejected rather
than half-modelled: the six scenarios need neither, and a wrong number here costs money.

## Tests

`dotnet test` (or `dotnet test task-6-deal-engine/DealEngine.Tests`) — 62 tests in
`DealEngine.Tests`, aimed at the parts where being wrong costs money, not at coverage. Two layers:

- **The sample deals A–J**, asserted against the committed files (not in-code copies): each
  scenario's charges checked individually, not only by total; every charge a whole number of
  cents; renewal behaviour and dates.
- **Reasonable variations** built in code (`VariationsTests`), proving the engine is not
  hard-coded to A–J: different core counts, captured prices, and term lengths; every schedule
  kind (upfront / monthly / annual / instalments) including non-January starts and arbitrary
  instalment months; multiple subscriptions at different prices; co-term additions on several
  month boundaries; renewing vs non-renewing deals; the rounding invariant on values that don't
  divide evenly (payments sum back to the rounded contract value exactly); and malformed deals
  (empty subscriptions, non-positive term, instalments without months, annual on a partial year,
  a non-co-termed amendment, and an amendment on a multi-subscription deal) rejected loudly. Each
  test checks individual charge dates and amounts, renewal behaviour, the total, and exact summation.
