---
id: delivery-flow-removal-marks
title: "The ingestion table's marks: a removal flow reads the rows marked deleted as removed keys, and marks and unmarks them"
type: flow-reference
summary: "How a removal flow extends SQLFlow's matchKeys: rows marked deleted are removed keys, the rows it takes out are marked, and a key that comes back is unmarked."
keywords:
  - DeletedDate_DW
  - deleted mark
  - soft delete mark
  - mark rows deleted
  - unmark
  - tag deleted rows
  - matchKeys results
  - key match
  - removal from the ingestion table
  - marked
  - removal reads no source
  - row comes back
  - data comes back
  - re-emerged record
  - delivered again as a new record
  - Marked
  - Unmarked
  - approve
  - bulk removal
  - large removal
  - key match approval
yamlPath: "removals[] (flowType: removal)"
related:
  - delivery-flow-removal
  - delivery-flow-delivery-filter
  - delivery-flow-delivery
  - delivery-concept-removal-and-reversal
  - delivery-concept-change-detection
  - delivery-table-removed-key
  - delivery-table-removal-key
  - delivery-table-removal-run
  - delivery-wiki-0022-removal-flows
  - delivery-wiki-0043-removal-marks-the-ingestion-table
  - delivery-wiki-0066-a-withheld-key-match-is-said-where-its-marks-are-read
  - flow-ing-load
  - flow-ing-match-keys-threshold
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Engine/Removals/RemovalRunner.cs
  - osdu/src/SqlFlow.Delivery/Engine/Removals/WithheldMarks.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/RemovalKeyMatchFollowers.cs
  - osdu/gui/src/features/delivery/RemovalApprove.tsx
  - osdu/src/SqlFlow.Delivery/Ledger/SqlServerLedgerBulk.Removal.cs
  - osdu/src/SqlFlow.Delivery/Ledger/SourceRemovals.cs
  - osdu/src/SqlFlow.Delivery/Source/IngestionSql.cs
  - osdu/src/SqlFlow.Delivery/Source/SqlServerIngestionSource.cs
  - osdu/src/SqlFlow.Delivery/Engine/FlowRuntime.SourceRemoval.cs
  - osdu/src/SqlFlow.Delivery/Engine/Planning/Planner.cs
  - osdu/src/SqlFlow.Delivery/Documents/RemovalDocumentMapper.cs
  - sqlflow/src/SqlFlow.SqlServer/Schema/MatchKeyGenerator.cs
---

# The ingestion table's marks

SQLFlow's key match marks an ingestion table's row deleted when its key leaves the source: it stamps the soft-delete
column (`DeletedDate_DW`, and `RowStatus_DW` `'D'` when the table carries it), and takes the mark off when the key
reappears, stamping `UpdatedDate_DW` as it stamps a row it updates
([SQLFlow's matchKeys](../../../../sqlflow/docs/reference/flow/ing-load.md)). A removal flow extends it to OSDU.
On the delivery flow's record table, when the table carries the soft-delete column (`source.systemColumns.deleted`,
`DeletedDate_DW` unless the delivery flow names another or opts out with `~`), a removal:

1. **reads the marks as removed keys**: a row marked deleted is a key the source removed, as of the moment of its mark,
   whoever marked it;
2. **marks the rows it removes**: a row whose key holds a `pending` or `removed` deletion and carries no mark is marked,
   before anything is taken out of OSDU;
3. **unmarks a row that came back**, and stamps its update column, so the delivery flow's next incremental read meets it.

The marks and the ledger's deletions then say the same thing, so a delivery flow can leave marked rows out of every read
with a [filter](delivery-filter.md), `filter: AND DeletedDate_DW IS NULL`, and never read, hold or send a deleted row.

## A removal of the marks alone

`keys` and `removed` are optional. A removal that declares neither takes its removed keys from the marks, which suits an
ingestion flow that runs SQLFlow's key match itself:

```yaml
flowType: removal
name: welldb-welllog-05-removal
partitions: [dev]

removals:
  - flow: welldb-welllog-03-header-delivery
    values: { logSource: WIRELINE }
```

A delivery flow whose record table carries no soft-delete column gives such a removal nothing to read, and the removal
fails before it compares anything:
`removals[0] declares neither keys nor removed, so the record table's deleted marks are its only source of removed keys, and <table> carries no soft-delete column (source.systemColumns.deleted of '<flow>'). Declare the keys the source holds now (keys), the keys it lists as removed (removed), or mark the table's rows deleted with SQLFlow's key match (matchKeys in its ingestion flow).`

## A mark as a removed key

The removal reads the record table whole in its scope, whatever the delivery flow's filter keeps, each row with when it
last changed and when it was marked. A marked row is found removed (reason `marked`, its deletion's file the record table)
as of its mark, unless:

- `keys` is read after the mark and holds the key (the source holds it again), or
- the row was loaded again after its mark (it came back, counted as such).

A removed list and the current keys say first: a key `removed` lists is `listed`, one `keys` lacks is `absent`, and only
a key neither says is gone is `marked`. A key the ledger already holds a deletion of is not found again, and one taken out
is never asked of OSDU again ([What a run finds](removal.md#what-a-run-finds)): the run cross-matches the marks with the
ledger, so marks written by many runs of the key match are each taken out once. The [guard](removal-guard.md) counts
what the marks found with the rest.

## Marking and unmarking

A `remove` run, once it has compared and before it takes anything out, pages through the rows whose mark disagrees with
the ledger's deletions, 5,000 a statement, and writes only those:

| The row | What the run writes |
| --- | --- |
| Not marked, and its key holds a `pending` or `removed` deletion | `DeletedDate_DW` set to the database's UTC clock, as the key match stamps it; a row-status column is left as it is |
| Marked, its key holds no deletion, and the key is back: `keys` read after the mark holds it, or the row was loaded after its mark | `DeletedDate_DW` cleared and `UpdatedDate_DW` stamped |
| Anything else | Nothing |

A deletion waiting for approval marks nothing until it is approved. A mark no deletion explains and nothing says is back
(the key match marked a key the removal's sources do not read) is left as it is. A `plan` run marks nothing. The run counts
what it marked and unmarked (`Marked`, `Unmarked` on [the removal run](../tables/removal-run.md)), shown under **Marks** on
the Removals page and by `sqlflow removal runs` ([removal runs](../cli/removal.md#removal-runs)).

The marks are written through the delivery flow's own source connection, which then needs `UPDATE` on the record table. A
write the database refuses fails the removal before anything is taken out, naming the table and the SQL error; the
deletions it found stay `pending` for the next run.

## A key that comes back

A deletion is lifted, its key no longer kept out and a record taken out of OSDU asked to be planned again, when:

- the source holds the key again (`keys`, read after the deletion's moment);
- the record table's row was loaded again after the deletion's moment and has not been marked since;
- the deletion was found from a mark, and the table no longer marks the row (the key match took the mark off);
- the record was delivered again since the deletion was made; or
- an operator lifts it (**Deliver again**), which also unmarks the row ([Delivering a record again](removal.md#delivering-a-record-again)).
  When the record table cannot be reached or written from where the lift runs (the control plane, for **Deliver again**), the lift stands and its answer says the rows keep their mark and why (`marksKept`), as its activity does: the delivery flow's filter then leaves the row out, and the removal flow's next run finds the mark and takes the record out again.

The same run unmarks a row still marked and stamps it, so the delivery flow's filter lets it through, and its next run
reads it by key. A row SQLFlow's key match took the mark off is back for the delivery flow before any removal run: the
key match stamps the row too, so the delivery flow's next run reads it, finds it newer than its deletion's moment and
delivers it again, and the removal flow's next run lifts the deletion the record outlived. In the order lineage runs
them (the ingestion flow, the delivery, the removal), a key the key match finds back is delivered again in the same run
of the chain, and a key the removal finds back (its `keys`, or a row loaded again while still marked) by the delivery's
run after it.

Either way the record keeps its delivery key and its OSDU id, since both come from the business key, and its history
runs on: delivered, `deleted` by the removal (attempt `source-removed`), then delivered again. The removal forgot what OSDU held
of it, so the row is sent whole, as a new record under the same id, as a record removed at the record scope is when its
row is delivered again ([removal and reversal](../concepts/removal-and-reversal.md)).

A delivery flow without a filter reads a marked row and holds it, unless the row was loaded again after its mark: a row
loaded after its mark is back, and is decided as any other ([change detection](../concepts/change-detection.md#what-is-decided-for-each-record-read)).

## Checking that a record is gone

A verify run of the delivery flow checks each record taken out to be gone from OSDU (`gone`, or **still in OSDU** when OSDU
holds a record at its id), and a removed record's **OSDU** tab asks OSDU for its id
([Check that OSDU no longer holds a record](../guides/rows-deleted-in-the-source.md#check-that-osdu-no-longer-holds-a-record)).

## SQLFlow's key match beside a removal

Both write the same column, and they agree as long as their sources do: a key the ingestion flow's source lacks is one
the removal's sources lack. Where they disagree, the last to run wins until the other runs again: a removal whose `keys`
holds a key unmarks the row the key match marked, and the key match marks it again. Give a record table one source of
truth: the removal's `keys`, the ingestion flow's key match read by a removal of the marks alone, or both reading the same
source.

### When the key match withheld its marks

The key match marks nothing when more of the rows it weighs would be marked than its `matchKeys.thresholdPercent` allows
(20% by default; the rows not marked yet, so earlier marks never dilute the share), since a mass disappearance is more often
a broken read, and never when the source's key read came back empty; its run succeeds with a warning and leaves a note on the table, `SqlFlow_MatchKeysWithheld`, until a key
match marks again
([the key match's threshold](../../../../sqlflow/docs/reference/flow/ing-match-keys-threshold.md)). A removal of the marks
alone then finds none of those rows removed: they carry no mark. So a removal that reads no `keys` reads the note
through the delivery flow's source connection, and when the table carries one:

- its run warns, and its outcome, the Removals tab (beside the removal's last run), `sqlflow removal runs` and the MCP
  server's `delivery_removals` say which run withheld how many marks:
  `the key match of welllogtemplate-02-ing run 01a2628c-... at 2026-12-11 00:25 UTC withheld 21 of 24 marks (87.5%) above its 20% threshold, so this removal read no mark of them: if the source did lose them, approve them (Approve removals, on the delivery flow's Delivery tab, this removal's page or run 01a2628c-... of welllogtemplate-02-ing), which runs welllogtemplate-02-ing again letting through exactly these rows and this removal after it; or raise matchKeys.thresholdPercent of welllogtemplate-02-ing`;
- the removal run keeps it (`MarksWithheld` and `KeyMatchNote` on [the removal run](../tables/removal-run.md));
- the delivery flow's card on the Delivery page says it, and so do its Delivery tab and its Deletions tab, where the removal
  run's **Found** reads its marks withheld;
- a plan says it the same way.

A removal with `keys` of its own finds the keys the source lost through them, whatever the marks say, and reads no note. A
note that does not read (edited by hand) is a warning, and the removal goes on.

## Approving the rows a key match held

A large removal of source rows meets two gates: the key match's threshold, which leaves the rows unmarked, and the removal's
[guard](removal-guard.md), which holds what it finds. One approval lets it through both. The delivery flow's card on the
Delivery page says `640 rows left the source, held for approval` and leads to the flow, where it is approved as held records
are released:

- the flow's **Delivery** tab: `640 removals held` beside its held records, and **Approve removals (640)** beside
  **Release blocked**;
- its **Deletions** tab: the same line first, with **Approve removals (640)**; the removal run that found nothing says
  `640` marks withheld under **Found**;
- the removal's page (its Removals tab, and the Removals page): `The key match of <flow> withheld 640 of 800 marks`, with
  **Approve** beside **Open its run**;
- the ingestion run's own page, with **Approve** under the run's details.

The count is the rows held plus the keys the removal's guard already holds, which the same approval takes out. Each opens
the same dialog, which says what the key match held and why, then what approving runs, in order:

1. the ingestion flow again, its key match letting through at most the rows shown (a threshold of 100% and a bound of
   exactly those rows); if the source has lost more by then, it marks none and holds them all for you to look at again;
2. each removal flow with a removal of the marks alone (no `keys`, no `removed`) whose delivery flow reads that table, in
   its partition: it takes the records of the rows marked out of OSDU, with a guard of the rows approved plus the keys its
   earlier runs hold for approval, under your name, so the keys it already held go with them.

Type the partition to confirm, and both run as one group, the removal only once the ingestion run has succeeded; the run it
starts opens. Nothing beyond what was shown is let through: the removal holds anything it finds over its guard for
approval again. The count approved is always that of the ingestion flow's latest key match: opened from an
earlier run (a note a removal read before the flow ran again), the dialog shows the later run's count and says so.

When that latest key match already marked the rows (a run given its own bound, say) and a removal of the marks alone has not
read them since (no remove run of it compared after the marks were written), approving runs that removal alone, with a guard
of exactly the rows marked plus the keys it already holds: the dialog says the key match marked them and lists one step. Once
a remove run has compared since, what it held for its own guard is approved on its own ([the guard](removal-guard.md)), and the
key match is done with. Approving is refused while either flow is queued or running, when the latest key match acted and
nothing that follows waits on it, and to an AI client; a key match that read no key at all cannot be approved
([approving what it held](../../../../sqlflow/docs/reference/flow/ing-match-keys-threshold.md#approving-what-it-held)). When a
removal flow that reads the marks removes in several partitions, the approval is refused and says so, naming it: give the
ingestion flow's run its own threshold (Run settings), then approve the removal's keys on its page, partition by partition.
A key match that deletes rows leaves no marks, so nothing follows it.

The card and the tabs read this from the flow's counts (`GET /api/v1/delivery/flows/stats`, `GET /flows/{pipelineId}/stats`) as
`removals`: `awaiting`, the deletions a guard holds for approval, and `held`, the removal holding them (`pipelineId`,
`flow`, `entry`, `partition`, `awaiting`); `keyMatch`, the note of a key match that withheld the marks a removal reads,
whose `runId` is the run to approve (`POST /api/v1/runs/{runId}/key-match-approval`), and `keyMatchRemoval`, the removal
that read it; `refused`, the deletions OSDU refused the flow's credentials, as no owner of the records
([when OSDU refuses a removal](removal-refused.md)). It is absent when nothing waits.
