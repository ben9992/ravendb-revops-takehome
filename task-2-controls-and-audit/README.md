# Task 2 — Controls and audit for the billing engine

## Stance

Three layers, in order of strength. **Prevent by construction** — make the wrong state
unrepresentable, so no code path can produce it. **Detect by reconciliation** — where
prevention is impossible (three systems, money that leaves and comes back), compare and
gate. **Explain by ledger** — every cent traces to the event and the inputs that produced
it. "Naming a rule is not enforcing it": each control below is enforced by a uniqueness
constraint, a state machine, or a write-once field — never by a convention someone must
remember.

## The spine: one correlation id, one append-only ledger

Every money event — a charge, an invoice line, a payment, a refund, a chargeback, an
adjustment — is written once to an append-only `LedgerEntry` and carries a `CorrelationId`
that threads deal → subscription → billing run → invoice → processor transaction → ERP
journal. Nothing is updated or deleted; a correction is a new, opposite entry that
references the original. This single decision is what makes controls 4, 5, and 6 buildable
rather than aspirational — they are all queries over an immutable log keyed by one id.

## Controls

| # | Control (the failure it stops) | Mechanism that enforces it | Artefact it leaves | When it fires, a human… |
|---|---|---|---|---|
| 1 | **Frozen captured price** — a price-list change moves what an existing customer already agreed to pay | `Subscription.CapturedPricePerCorePerYear` + `PriceBookVersionId` are **write-once** at signing; no update path exists (amendments create new line items, never edits). The public `PriceBook` is versioned; billing reads the captured value, never the current book. | The subscription record showing captured price + price-book version + `SignedAt`. | Nothing, normally — a price-book publish cannot touch existing subscriptions. A nightly invariant (`captured == the book value at SignedAt`) is a backstop; a mismatch pages finance. |
| 2 | **Idempotent billing run** — a run executes twice over the same period | `BillingRun` has a unique `(PeriodId, Scope)`; invoice creation is guarded by unique `(SubscriptionId, PeriodId)`. A repeat run finds the existing rows and is a no-op that returns the first run's result. | `BillingRun` log (id, period, scope, timestamps, `InvoiceIds`); each invoice stores `OriginatingRunId`. | Sees the duplicate rejected and logged; confirms the first run completed. No invoices are re-issued. |
| 3 | **Closed-period lock** — a meter reading arrives for a period already invoiced | `Period` state machine `Open → Invoiced → Closed`. A charge asserts the period is `Open`. A late reading posts an `Adjustment` (credit/debit memo) into the current open period, referencing the original invoice; the closed invoice is never mutated. | Adjustment memo linked to the original invoice and both periods. | Reviews adjustments over a threshold before the next close; the closed invoice stays intact. |
| 4 | **Single-reversal guard** — customer is refunded by their bank (chargeback) *and* again by us | `Charge` state machine `Paid → Disputed → Reversed \| Refunded`; per-charge invariant `Σ reversals ≤ AmountPaid`; unique `(ChargeId, ExternalRef)`. A chargeback marks the charge `Reversed` with the Stripe dispute id; a manual refund first checks for an existing reversal and is blocked if already reversed. | Reversal ledger entry (`ChargeId`, type, `ExternalRef`, amount). | A refund attempt on a disputed/reversed charge is blocked at the point of action and alerts the agent. |
| 5 | **Three-way reconciliation** — our numbers, the processor's, and the ERP's are three different numbers | A daily/close job joins three sources on the correlation id — our ledger, the processor settlement report (Stripe balance transactions), the ERP GL — and emits a `ReconciliationBreak` per unmatched or variant item (missing, amount mismatch, fee). | Reconciliation report: matched / unmatched / variance, per source. | Clears each break; **month-end close is gated on zero unexplained breaks.** |
| 6 | **Append-only audit trail** — an auditor asks, three years later, why one card-statement line says what it says | The append-only ledger + correlation id. Given the line → payment → charge → invoice line → billing run → subscription (captured price, quantity, price-book version at sale) → deal (who sold it, when). Entries are immutable; retention ≥ 7 years. | The ledger itself; one query by correlation id returns the whole chain. | Runs one query. Nothing is reconstructed, because nothing was ever overwritten. |

## Three points that need an argument

**Prevent, don't validate.** The two controls that matter most (1 and 6) are not checks —
they are shapes of data. A write-once captured price and an append-only ledger make the
failure *unrepresentable*: there is no UPDATE that can move a signed price or rewrite
history, so there is nothing to remember to check. Validation can be skipped, disabled, or
raced; a missing write path cannot. Where I still use a check — the nightly captured-price
invariant — it is a backstop that catches a bug elsewhere, not the control itself.

**Idempotency is the billing-run contract, not a hope.** "Don't run billing twice" is not a
control; a unique `(PeriodId, Scope)` key is. Every money-moving job *will* be retried — a
timeout, a redeploy, an operator who clicked twice — so the second run must return the first
run's result rather than a second set of invoices. This turns an entire class of incident
(double-charging a whole book) into a no-op, and it is enforced by the database, not by
operational discipline.

**You cannot prevent divergence, so gate on it.** Three systems will disagree: processor
fees settle a day late, an ERP sync lags, a refund is in flight at the cutoff. Reconciliation
is a *detective* control — it cannot stop divergence, so its job is to surface every break and
to **block month-end close until each one is explained**. Prevention earns trust by making
errors impossible; reconciliation earns it by making unexplained differences impossible to
ignore. The close gate is what gives the published number its authority.

## An AI layer — advisory only, on top of the deterministic controls

The controls above are the system of record and stay deterministic. AI is a **force-multiplier
for the humans in the *detect* and *explain* tiers — never a control, never an actor on money.**
Two uses fit:

- **Reconciliation triage.** The deterministic job still produces the breaks; an agent reads each
  break and its ledger slice, ranks it by likely cause, and **drafts** a resolution ("Stripe fee,
  expected" vs "possible duplicate — investigate"). A human clears it. The close gate is unchanged.
- **Audit explanation.** For control 6, "why does this card line say $X?" — the agent walks the
  correlation-id chain and returns the trace in prose. It is a **read-only explainer** over the
  append-only ledger.

Guardrails that keep this safe: no write access; every side-effect is human-gated; the agent's
outputs are themselves logged with the ledger inputs they cite; and it is evaluated on
precision/recall against labelled historical breaks. The AI is only trustworthy here *because* the
ledger is append-only and the numbers are deterministic — the determinism is what makes it safe.

## Type definitions *(excluded from the word count)*

```
LedgerEntry      { Id; CorrelationId; Timestamp; Actor; SourceEventId;
                   Type: Charge|Payment|Refund|Chargeback|Adjustment;
                   Amount; SubscriptionId?; InvoiceId?; ExternalRef? }        // append-only
CorrelationId    // one id per commercial event, threaded across all systems

Subscription     { …; CapturedPricePerCorePerYear; PriceBookVersionId; SignedAt } // captured fields write-once
PriceBook        { VersionId; PublishedAt; Prices[] }                        // append-only versions

BillingRun       { Id; PeriodId; Scope; StartedAt; CompletedAt?; InvoiceIds[] }   unique(PeriodId, Scope)
Invoice          { Id; PeriodId; SubscriptionId; Lines[]; OriginatingRunId; Status } unique(SubscriptionId, PeriodId)
Period           { Id; Range; State: Open|Invoiced|Closed }

Charge           { Id; InvoiceLineId; AmountPaid; State: Paid|Disputed|Reversed|Refunded }
Reversal         { Id; ChargeId; Type: Refund|Chargeback; Amount; ExternalRef }   unique(ChargeId, ExternalRef)
                 // invariant: Σ Reversal.Amount ≤ Charge.AmountPaid

Adjustment       { Id; OriginalInvoiceId; FromPeriodId; ToPeriodId; Amount; Reason }
ReconciliationBreak { Id; CorrelationId; Source: Us|Processor|ERP;
                      Kind: Missing|AmountMismatch|Fee; Ours; Theirs }
```
