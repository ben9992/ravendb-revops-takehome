# Task 4 — From exercise to production

**Covers Task 6 — the deal engine.**

## The reframe that drives every decision

The deal engine computes what a customer **owes**: the schedule of charges, the renewal, the
timeline. In the exercise that output is *printed*. In production it stops being text and becomes
**real invoices and real payment attempts** — so money moves. The failures that matter are no
longer "a wrong number on a screen"; they are **over- or under-charging a real customer,
double-billing, a renewal firing on the wrong day, and a charge no one can explain later.**

The useful way to see it: **what I built is the engine's dry-run / preview mode.** It prints what
is owed and touches nothing. Production wraps the *same pure evaluator* in a persisted,
**idempotent, processor-integrated commit path**. The calculator doesn't change; everything that
moves money is new, and sits around it.

## What is wrong in my code, and what replaces it

| My code (Task 6) | Why it's wrong for production | What replaces it | What fails / what happens to the money |
|---|---|---|---|
| `DealLoader.Load` reads `deals/*.json`, and the engine trusts the price in the file | Files aren't a system of record, and a mutable price field is a liability | Deals come from the **signing event / deal store**; the captured price is **frozen at signing** and immutable | A hand-edited file or a moved price re-prices a signed deal. The customer is billed an amount they never agreed to |
| `DealEvaluator` recomputes the whole schedule in-memory every run | A charge is a durable record, not something you recompute and hope matches | The **pure evaluator stays** (the calculator); a separate step **persists** each charge as an invoice/ledger entry once | Recompute drift, or a charge that exists in one run and not the next. Amounts that don't reconcile |
| Nothing stops the engine running twice for the same deal/period | A money-moving generator *will* be retried | **Idempotent charge generation**: unique `(DealId, PeriodId)`; a repeat run is a no-op | A retry, redeploy, or double-click **double-bills the whole book** |
| `DealPrinter` writes charges to stdout | Printing isn't billing | Charges post to a **ledger** and become **payment attempts via Stripe**; each step is logged and reconciled | A charge posts but the payment call times out (or vice versa) → customer charged with no record, or recorded but never charged |
| Renewal is computed **eagerly, inline** with term 1 | A renewal happens in the future, at its own date | A renewal is a **scheduled event**: on the renewal date a job issues the invoice at the captured price | Fires early, late, or twice → billed on the wrong day or duplicated |
| An amendment (co-term) is applied in one shot | Mid-term change must be atomic across charge *and* future quantity | An amendment is an **event** that atomically charges the pro-rated stub **and** updates the subscription for the renewal | Stub charged but quantity update lost → the renewal bills the wrong number of cores |
| Throws on the first malformed deal | One bad deal must not stop everyone's billing | **Per-deal isolation**: quarantine the bad deal, bill the rest, flag the exception | A single bad file → no billing run at all |
| **USD, pre-tax** | Real invoices carry tax and currency | **Tax** (VAT / sales tax) and **currency** on top of the engine's figure | An invoice missing tax is a compliance problem, not just a wrong number |

## Architecture

```mermaid
flowchart LR
  STORE["Deal store<br/>(price frozen at signing)"] --> ENG
  SCHED["Scheduler<br/>(renewals, amendments)"] --> ENG
  ENG["Deal evaluator<br/>= today's Billing.Domain (unchanged, pure)"] --> PROP["Proposed charges<br/>(dry-run output)"]
  PROP --> GUARD["AI pre-bill guard<br/>(anomaly triage, advisory)"]
  GUARD -->|anomalies| HUMAN["Human approval queue"]
  GUARD -->|clean| POST
  HUMAN --> POST["Idempotent poster<br/>unique(DealId, PeriodId)"]
  POST --> LEDGER[("Ledger")]
  POST --> STRIPE["Stripe payment attempt"]
```

## The arguments

**The pure engine is the commit-safe core; the money lives in the poster.** The evaluator touches
no money, so it deploys freely — and because it's a deterministic pure function, the **A–J oracle
becomes the CI regression gate**: a change that moves a charge for a known deal fails the build
*before* it can mis-bill a real customer. Everything dangerous is concentrated in a small,
idempotent poster that changes rarely. That split is what lets the team deploy on a Tuesday
without holding their breath.

**Idempotency is the anti-double-bill contract.** "Don't run the engine twice" is a hope; a unique
`(DealId, PeriodId)` is a control. A money-moving generator is retried by timeouts, redeploys, and
nervous operators, so the second run must be a no-op — turning "double-billed the whole book" into
nothing. This is the single most important thing production adds.

**Renewals and amendments are events, not eager computation.** The toy computes the renewal in the
same breath as term 1, and applies an amendment in one shot. Production schedules the renewal as a
future event at the captured price, and treats an amendment as an atomic *(charge + quantity
update)*. Get this wrong and you bill the wrong amount on the wrong day.

**AI where it fits — a pre-bill guard, advisory only.** Before charges commit, an agent diffs the
proposed charges against the customer's own history and flags anomalies — "this renewal is 4× last
term", "this co-term stub looks off" — into a human queue. It **never commits and never moves
money**; a human approves. It is safe *precisely because* the charges are deterministic and the
commit is idempotent and human-gated: AI sits in the detect/explain layer, augmenting the operator,
never holding authority over the money. And because the engine is a pure function, the guard has a
stable baseline to compare against.

## What does *not* change

The core is already right: the pure evaluator, captured prices frozen at sale, the co-term and
schedule math, money in `decimal`, time in whole months. Production wraps that calculator in a
source of truth, a scheduler, an idempotent commit path, and a human-gated guard — it does not
rewrite it.
