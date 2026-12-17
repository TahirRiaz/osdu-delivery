---
id: delivery-wiki-0067-one-approval-lets-a-large-removal-through
title: "Decision 0067: one approval lets a large removal of source rows through every gate, given where the held rows show"
type: decision
summary: "Why a withheld key match is approved by count, the removals reading its marks follow it, the flow card says it and the flow's Delivery tab approves it."
keywords:
  - bulk removal
  - large removal
  - approve
  - key match approval
  - matchKeysThresholdRows
  - IKeyMatchApprovalFollowers
  - removal guard
  - withheld marks
  - flow card
  - Approve removals
updated: 2026-12-16
sourceRefs:
  - sqlflow/src/SqlFlow.SqlServer/Schema/MatchKeyGenerator.cs
  - sqlflow/src/SqlFlow.SqlServer/Ingestion/IngestionFlowRunner.cs
  - sqlflow/src/SqlFlow.Core/Runs/RunParameters.cs
  - sqlflow/src/SqlFlow.ControlPlane/Api/KeyMatchApprovalEndpoints.cs
  - sqlflow/src/SqlFlow.Catalog/CatalogProjection.cs
  - sqlflow/gui/src/features/runs/KeyMatchApprovalDialog.tsx
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/RemovalKeyMatchFollowers.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Stats.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Removal.cs
  - osdu/gui/src/features/delivery/FlowCard.tsx
  - osdu/gui/src/features/delivery/DeliveryFlowPanel.tsx
  - osdu/gui/src/features/delivery/RemovalApprove.tsx
referenceRefs:
  - flow-ing-match-keys-threshold
  - delivery-flow-removal-marks
  - delivery-flow-removal-guard
  - delivery-guide-rows-deleted-in-the-source
  - delivery-concept-gui
related:
  - delivery-wiki-0068-a-removal-osdu-refuses-is-left-in-osdu-by-a-person
  - delivery-wiki-0066-a-withheld-key-match-is-said-where-its-marks-are-read
  - delivery-wiki-0022-removal-flows
  - delivery-wiki-0043-removal-marks-the-ingestion-table
---
# 0067: One approval lets a large removal of source rows through every gate

Status: accepted. Documented in [the key match's threshold](../../../../sqlflow/docs/reference/flow/ing-match-keys-threshold.md#approving-what-it-held),
[the ingestion table's marks](../../reference/flow/removal-marks.md#approving-the-rows-a-key-match-held),
[the guard](../../reference/flow/removal-guard.md#a-removal-of-the-marks-alone) and
[rows deleted in the source](../../reference/guides/rows-deleted-in-the-source.md#a-large-removal). Builds on [0066](0066-a-withheld-key-match-is-said-where-its-marks-are-read.md).

## Context

After 0066, removing 80% of a dataset on purpose still meant knowing two gates and their order: run the ingestion flow
once with a key match threshold of its own (its run settings), then the removal flow with a guard of its own (its run
settings) or its approval on the Removals page. The two gates weigh different rows (every row of the ingestion table
against the live records in a removal's scope), so one share did not tell the other, and nothing on the Delivery page said a
removal was waiting: the flow's card read "All 800 delivered. Nothing waits on anyone." Some estates have only the first
gate (an ingestion flow whose marks a delivery's filter reads, and no removal flow), so an approval has to stand on the
ingestion side alone. And the key match weighed its share against every row of the table, marked ones included: after a
large removal, a broken read of everything left was a small share of the table, and passed.

## Decision

- **The key match is approved on its run, by count.** An approval runs the ingestion flow again with a threshold of 100%
  and a bound of exactly the rows the person was shown (`matchKeysThresholdRows`, a new run parameter, kept on the run
  beside who gave it). A source that lost more in between is held again, with a note naming the new count; one that lost
  fewer goes through. An empty read is never approved.
- **What follows is the module's, in the same run group.** SQLFlow's approval asks every registered
  `IKeyMatchApprovalFollowers` what to run after the flow; OSDU Delivery answers with each removal of the marks alone whose
  delivery flow reads that table, in its partition, with a guard of the rows approved plus the keys it already holds. The
  approval is one run group (mode `approval`): the removal runs only once the ingestion run has succeeded, under the same
  person's name. A follower that cannot say what follows stops the approval rather than letting it go without it.
- **The run keeps its key match.** An ingestion run's whole result is not kept on its row (its SQL trace alone is over
  the row's bound, and SQLFlow's own kinds are counted from typed columns), so the catalog keeps the key match's outcome in
  a column of its own, on every path a run is recorded by (the queue's completion and a repository sync). The approval, the
  run's page and `sqlflow runs show` read it there.
- **The latest key match stands.** Whichever run the approval is opened on (a removal's note can name one the flow has run
  again since), the plan is the flow's latest key match, names that run, and approves its count.
- **Said on the card, approved like held records.** The delivery flow's card says what the flow's removals wait on (from the
  ledger, by index) in its verdict, or under a worse verdict, and leads to the flow, as every verdict does. The flow's
  Delivery tab counts them beside its held records and approves them with **Approve removals (N)** beside
  **Release blocked**; its Deletions tab says it first, with the same button, and a removal run that found nothing reads its
  marks withheld. The run's page and the removal's page open the same dialog over the same endpoint, which says what runs
  before anything is queued.
- **The key match weighs only the rows it could still mark.** The share's denominator is the target's unmarked rows within
  its filter and window, the population its candidates are drawn from.

## Rejected

- **The removal recognising marks an approved key match wrote.** Marks carry only a moment, and `DeletedDate_DW` is
  `datetime`, so matching rows to an approval by time is fragile; matching by count needs a ledger of consumed approvals.
  Running both in one group, the removal given a guard of what was approved, says the same thing with what exists.
- **Dropping the removal's guard for a removal of the marks alone.** The guard weighs a removal's scope, which can lose all
  of its records while the table loses a small share; it still catches that.
- **A threshold of 100 alone as the approval.** A share lets through more rows than were shown when the table grows while
  the source loses more; only a bound on rows lets through what the person saw.
- **Several partitions in one approval.** A run group runs a flow once; an estate's target is one partition. A removal flow
  that removes in several makes the approval refuse, naming it.

## Consequences

- A key match on a table with many old marks now withholds sooner: the same lost rows are a larger share of the live ones.
  That is the intent, and it is named under Changed.
- `matchKeysThresholdRows` is offered in every key match flow's run settings and on the command line
  (`--match-keys-threshold-rows`), so a person can give the same bound without the dialog.
- An approval group is not re-run: a later withheld key match is approved as the one that stands.
- A run recorded before the catalog kept its key match has nothing to approve: its plan says so until the flow runs again,
  and then leads to that run.
- Rows a run of the ingestion flow already marked are approved through the removal alone, while it has not read them; what
  OSDU then refuses the flow's credentials is left in OSDU by a person
  ([0068](0068-a-removal-osdu-refuses-is-left-in-osdu-by-a-person.md)).
