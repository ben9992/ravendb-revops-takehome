# RavenDB Revenue Operations — take-home submission

Four tasks: two code, two design.

| # | Task | Type | Where |
|---|---|---|---|
| **6** | A deal engine that prices anything | Code | [`task-6-deal-engine/`](task-6-deal-engine/README.md) |
| **7** | How much money next quarter? (revenue report) | Code | [`task-7-revenue-report/`](task-7-revenue-report/README.md) |
| **2** | Controls and audit for a billing engine | Design | [`task-2-controls-and-audit/`](task-2-controls-and-audit/README.md) |
| **4** | From exercise to production (covers Task 6) | Design | [`task-4-from-exercise-to-production/`](task-4-from-exercise-to-production/README.md) |

Tasks 6 and 7 share one domain library (`Billing.Domain`), so the revenue report is built on
the exact numbers the deal engine prints. Each task folder has its own README with the full
detail; this page is the map.

## Stack

- **C# on .NET 8** (`net8.0`). Built and tested here with SDK **10.0.302**; any .NET 8+ SDK works.
- The two executables set `RollForward=Major`, so the same binary runs on a machine that only
  has a newer (9/10) runtime installed.
- No database, no network, no persistence, no UI — in-memory throughout, per the brief.

## Build and test everything

```bash
dotnet build          # all 5 projects
dotnet test           # 108 tests (62 for T6, 46 for T7)
```

## Run the code tasks

**Task 6 — deal engine.** Prints the schedule of charges, renewal, and a timeline for a deal.

```bash
dotnet run --project task-6-deal-engine/DealEngine -- task-6-deal-engine/deals/A.json task-6-deal-engine/deals/E.json task-6-deal-engine/deals/F.json
```

```bash
dotnet run --project task-6-deal-engine/DealEngine -- task-6-deal-engine/deals/B.json --summary
```

Sample deals `A`–`J` live in `task-6-deal-engine/deals/`. A–F are the briefed scenarios; G–J
are edge cases (uneven rounding, multi-price, a long co-term, a free product).

**Task 7 — revenue report.** Answers, for any quarter or fiscal year as of a given day: cash to
collect, revenue to recognise, committed, and at-risk.

```bash
dotnet run --project task-7-revenue-report/RevenueReport -- --today 2026-08-15 --period q3-2026
```

```bash
dotnet run --project task-7-revenue-report/RevenueReport -- --today 2026-08-15 --period fy-2027
```

`--period` accepts any `qN-YYYY` or `fy-YYYY`. The bundled portfolio is in
`task-7-revenue-report/deals/`; override with `--deals <dir>`.

## Read the design tasks

- **Task 2** — [controls and audit](task-2-controls-and-audit/README.md): six controls (one per
  named failure mode) with the mechanism, artefact, and human action for each.
- **Task 4** — [from exercise to production](task-4-from-exercise-to-production/README.md):
  what it takes to run Task 6 (the deal engine) for real — where the money actually moves —
  specific to the code, with an architecture diagram and an advisory AI pre-bill guard.

## Key assumptions

Each task README states its own in full; the load-bearing ones:

- **USD only, no tax, no FX, no payment processing** — printing/ projecting what is owed is the
  job (per the brief).
- **All Task 6 deals start 2026-01-01** (per the brief). Prices are the captured price frozen on
  the subscription at sale; a later price-list change never moves an existing deal.
- **Pro-rating is by whole months**, and the contract value is rounded to cents before it is
  split — payments always sum back to the total exactly. Leap years never affect a figure.
- **Co-term = shared end date**: cores added mid-term inherit the deal's end date and fold into
  the renewal (Task 6, scenario F).
- **Task 7 recognition** is straight-line over the term for licences and point-in-time for Cloud;
  **fiscal year = calendar year**.
- **"At risk"** (Task 7) = revenue that depends on a future renewal (even an auto-renewal can be
  cancelled) or on uncommitted Cloud usage; **committed** = revenue inside the current signed
  term. Defended in the Task 7 README.

## Scope deliberately cut

In-memory only; no persistence, network, auth, or UI. Non-co-termed amendments and mid-term
quantity reductions are rejected loudly rather than half-modelled. Multi-product deals are
supported; a deal with more than one subscription line that *also* has a mid-term amendment
(the amendment is priced off one line, so the target would be ambiguous), and Cloud mixed with a
licence in one deal, are rejected. Tests target the parts where being wrong costs money, not
coverage.
