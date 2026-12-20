---
id: delivery-wiki-0066-a-withheld-key-match-is-said-where-its-marks-are-read
title: "Decision 0066: a withheld key match is a warning, leaves a note on its table, and a removal of the marks says so; a run may give the key match its own threshold"
type: decision
summary: "Why a withheld key match warns and leaves a note on its table, a removal of the marks reads it, and a removal's guard is not carried to the key match."
keywords:
  - key match threshold
  - matchKeysThresholdPercent
  - thresholdPercent
  - withheld marks
  - marks withheld
  - action skipped
  - SqlFlow_MatchKeysWithheld
  - removal of the marks alone
  - empty source read
  - allowEmptySource
  - bulk removal
  - guardPercent
updated: 2026-12-20
sourceRefs:
  - sqlflow/src/SqlFlow.SqlServer/Ingestion/IngestionFlowRunner.cs
  - sqlflow/src/SqlFlow.SqlServer/Schema/MatchKeyGenerator.cs
  - sqlflow/src/SqlFlow.Core/Ingestion/MatchKeyOutcome.cs
  - sqlflow/src/SqlFlow.Core/Runs/RunParameters.cs
  - sqlflow/src/SqlFlow.ControlPlane/Api/RunTriggerEndpoints.cs
  - osdu/src/SqlFlow.Delivery/Engine/Removals/RemovalRunner.cs
  - osdu/src/SqlFlow.Delivery/Engine/Removals/WithheldMarks.cs
  - osdu/src/SqlFlow.Delivery/Source/SqlServerIngestionSource.cs
referenceRefs:
  - flow-ing-match-keys-threshold
  - delivery-flow-removal-marks
  - delivery-flow-removal-guard
  - delivery-table-removal-run
related:
  - delivery-wiki-0022-removal-flows
  - delivery-wiki-0043-removal-marks-the-ingestion-table
  - delivery-wiki-0067-one-approval-lets-a-large-removal-through
---
# 0066: A withheld key match is said where its marks are read, and a run may give the key match its own threshold

Status: accepted. Documented in [the key match's threshold](../../../../sqlflow/docs/reference/flow/ing-match-keys-threshold.md),
[the ingestion table's marks](../../reference/flow/removal-marks.md#sqlflows-key-match-beside-a-removal) and
[the guard](../../reference/flow/removal-guard.md#a-removal-of-the-marks-alone). Builds on [0043](0043-removal-marks-the-ingestion-table.md).

> **Amended on 2026-12-20.** An empty source read is withheld whatever the threshold, the document's own included, which
> this decision had rejected ([below](#amended-an-empty-read-is-never-let-through-by-a-threshold)).

## Context

An operator bulk-removed reference records by deleting most of their files from a source folder: 22 of 25 keys left an
ingestion table at once. The ingestion flow's key match (`matchKeys.thresholdPercent: 20`) withheld its marks, as it should
for what is more often a broken read, and its run ended `succeeded` with no warning: the skip was logged at info level.
The removal flow read only that table's marks (no `keys`, no `removed`), found nothing, and said nothing about why, even
with its own guard raised to 75%. The only way through was to delete a few files at a time, staying under 20% each run.

A removal's guard could already be raised for one run (`guardPercent`), but for a removal of the marks alone the gate
that held was the key match's threshold, which no run could change.

## Decision

- **A withheld key match is a run warning.** The run still succeeds: the threshold worked. It counts in the run's
  warnings, so the run list, the flow's page and the MCP server's `list_runs` show it, and `run.json` keeps what the key
  match compared and withheld (`result.matchKeys`).
- **The table says it until a key match acts.** The key match leaves a note on its target, the extended property
  `SqlFlow_MatchKeysWithheld` (the flow, the run, the rows withheld of the rows held, the threshold), and the next key
  match that acts takes it off. It is SQLFlow's, generic: anything that reads the marks can ask the table.
- **A removal of the marks reads the note.** A removal that reads no current keys of its own reads the note through the
  delivery flow's source connection, the one it reads and writes the marks with, keeps it on its run
  (`MarksWithheld`, `KeyMatchNote` on `osdu.RemovalRun`), warns, and its outcome, the Removals tab, `sqlflow removal runs`
  and the MCP server's `delivery_removals` say which run withheld how many marks and what to do.
- **A run may give the key match its own threshold**, as a removal's run gives itself a guard:
  `matchKeysThresholdPercent` (0 to 100) on one ingestion flow's run, from the Trigger run dialog's Run settings (which
  show the flow's value), the API or `--match-keys-threshold`; schedules keep the document's. It is kept on the run beside
  who gave it, refused to an AI client, and an empty source read is still withheld whatever it allows.
- **A section or node run does not carry a removal's guard to the key match.** A group run takes no payload and no
  single-flow override, so it has no guard to carry; and a removal's guard and a key match's threshold weigh different
  rows (the keys a delivery ledger compares in a scope, against every row of an ingestion table), so one is no measure of
  the other. Each is given on its own flow's run, and the removal's message names the key match's run to give it to.

## Rejected

- **The removal finding the ingestion flow's last run in the catalog.** It would match the record table to a flow by
  lineage, which a node does not hold and which can lag the estate, and a removal run from the command line has no
  catalog run to find. The note is on the table the removal already reads, current whatever ran it.
- **Failing the ingestion run when the key match withholds.** The load succeeded and its rows are delivered; a failure
  would stop the chain behind it for a safety check that did its job.
- **Refusing an empty source read whatever the document's threshold**, because a document's 100 was read as the author
  letting a full wipe through. Taken up since ([below](#amended-an-empty-read-is-never-let-through-by-a-threshold)).
- **A note written on every key match.** It would change the table on every run and show in every schema snapshot; it is
  written only while marks are withheld.

## Amended: an empty read is never let through by a threshold

A document's threshold of 100 usually means "do not limit me", not "trust a read that returned nothing", and the two cannot
be told apart when the read comes back empty: every row within the filter was marked or deleted, and the run reported
success. A run's own threshold already refused that read, so the flow's document was the weaker guard of the two.

Every run now withholds the action when the source's key read lands no key, and says so as for any withheld key match. A
flow whose source may really be empty says it in so many words, `matchKeys.allowEmptySource: true`, and its threshold then
weighs the empty read like any other. No flow in the production estate's repository, and none in the samples, sets a threshold of 100, so
nothing changes for them.

## Consequences

- Writing and dropping the note needs `ALTER` on the target table; a target login without it gets a warning, and the
  table carries no note (or keeps an old one) until it is granted.
- A flow that stops running the key match leaves a note an earlier run wrote until it is dropped by hand.
- A removal with `keys` of its own finds what a withheld key match left unmarked through the keys, and reads no note.
- To bulk-remove by deleting source files: run the ingestion flow once with its own key match threshold, then the removal,
  with its own guard when what it finds is more than its guard allows.
