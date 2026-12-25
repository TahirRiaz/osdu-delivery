---
id: delivery-flow-removal-guard
title: "The guard: when a removal flow's run waits for an approval, and the guard a run gives itself"
type: flow-reference
summary: "What a removal flow's guard holds, approving the count it held, and a run's own guard (guardPercent, guardRecords) that lets a large removal through."
keywords:
  - guard
  - removal guard
  - maxPercent
  - maxRecords
  - guardPercent
  - guardRecords
  - removal cap
  - raise the removal cap
  - large removal
  - mass removal
  - 20 percent
  - tolerance
  - awaiting approval
  - approve removals
  - held removals
  - guarded
  - run settings
  - run's own guard
yamlPath: "guard (flowType: removal)"
related:
  - delivery-flow-removal
  - delivery-flow-removal-marks
  - delivery-flow-parameters
  - delivery-cli-run
  - delivery-cli-removal
  - delivery-table-removal-run
  - delivery-table-removed-key
  - delivery-concept-removal-and-reversal
  - delivery-wiki-0022-removal-flows
  - delivery-wiki-0066-a-withheld-key-match-is-said-where-its-marks-are-read
  - flow-ing-load
  - flow-ing-match-keys-threshold
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Model/RemovalFlowDefinition.cs
  - osdu/src/SqlFlow.Delivery/Documents/RemovalDocumentMapper.cs
  - osdu/src/SqlFlow.Delivery/Documents/RemovalFlowKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/KindRunInputs.cs
  - osdu/src/SqlFlow.Delivery/Engine/DeliveryRunPayload.cs
  - osdu/src/SqlFlow.Delivery/Engine/RemovalExecutor.cs
  - osdu/src/SqlFlow.Delivery/Engine/Removals/RemovalRunner.cs
  - osdu/src/SqlFlow.Delivery/Ledger/SourceRemovals.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Removal.cs
  - osdu/src/SqlFlow.Delivery/Ledger/SqlServerLedgerBulk.Removal.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryRemovalEndpoints.cs
  - osdu/gui/src/features/delivery/removals/RemovalDialogs.tsx
  - osdu/gui/src/features/delivery/removals/RemovalTriggerFields.tsx
  - sqlflow/gui/src/features/runs/RunSettingFields.tsx
---

# The guard: when a removal flow's run waits for an approval, and the guard a run gives itself

A source that suddenly holds far fewer keys is more often a broken read (a truncated export, a wrong folder, an expired
share) than a real mass removal. So a [removal flow](removal.md) takes nothing out of what a run finds beyond its guard
until an operator says so: by approving the count the run held, or by starting a run with a guard of its own that lets the
removal through.

```yaml
guard:
  maxPercent: 20      # the share of the compared keys a run may take out without an approval (the default)
  maxRecords: 5000    # and at most this many keys, whatever their share (no bound when left out)
```

## What the guard holds

The guard holds what a run finds when:

- it is more than `guard.maxPercent` of the compared keys (0 to 100, default 20, SQLFlow's own `matchKeys` default),
- it is more than `guard.maxRecords` keys, when set, or
- `keys` was read and held no key at all, while the comparison found keys removed. No guard lets this through.

Held deletions are written `awaiting-approval`: nothing is done with them, and no row of them is kept out, until they are
approved. The run is closed `guarded` and ends failed, naming the removal, so the run-failed notification goes out when the
flow says [`lifecycle: production`](../guides/notifications.md#only-a-production-flow-alerts); the deletions already
pending, found within the guard or approved earlier, it takes out as any run does. Its result, the removal run's page and
`sqlflow removal runs` say why:

```text
640 key(s) found removed wait for an operator's approval, since the guard allows at most 20% of the 2450 compared; nothing of them was taken out or kept out. Approve them on the removal flow's page, run the removal with a guard of its own that allows them (the run form's Run settings), or correct the source.
```

A later run does not find held keys again: they wait until an approval or a run's own guard releases them, or until the
source holds their keys again, which lifts them ([What a run finds](removal.md#what-a-run-finds)).

## Approving what a guard held

An approval is given on the Removals page (or the removal flow's Removals tab) for the count shown there, with the partition
typed back. It queues a `remove` run of the removal alone whose payload carries the approval:

```json
{ "entries": ["wellbores"], "approve": { "expected": 640 }, "confirm": "dev" }
```

The control plane refuses it with 409 while a run of the flow is queued or running, or when another number waits than the
operator was shown; the run checks the count again on the node, in a serializable transaction, and approves nothing when it
changed. Approved deletions become `pending` under the approver's name (`ApprovedBy`, `ApprovedUtc`), and the same run reads
the sources again and takes them out with the rest. What it finds besides meets the guard on its own.

## A run's own guard

A run may give itself a guard, for that run alone, in place of the document's: the **Run settings** of the Trigger run dialog
on the `remove` or `plan` operation, or the run payload's `guardPercent` and `guardRecords`. Each field shows the flow's own
value; one left empty keeps it. A schedule's runs, and a run given none, are held to the document's guard.

| Payload property | Run setting | Takes | Stands in for |
| --- | --- | --- | --- |
| `guardPercent` | Guard, % of compared keys | a whole number from 0 to 100 | `guard.maxPercent` |
| `guardRecords` | Guard, keys at most | a whole number of 0 or more | `guard.maxRecords` |

Plan first, then remove with the same guard:

```bash
sqlflow run flows/welldb-wellbore-05-removal.yaml --set partition=dev --operation plan --payload '{"guardPercent":100}'
sqlflow run flows/welldb-wellbore-05-removal.yaml --set partition=dev --payload '{"guardPercent":100}'
```

A run given a guard of its own:

- weighs, for each removal, the keys earlier runs hold for approval with the keys it finds. When all of them fit under its
  guard, it approves the held keys under the name of whoever started it and takes them out with the rest; when they do not,
  it holds what it finds as well, and its message names what earlier runs held;
- writes what it finds within its guard `pending`, approved under that name (`ApprovedBy`, `ApprovedUtc` of
  [`osdu.RemovedKey`](../tables/removed-key.md)), and keeps on its [removal run](../tables/removal-run.md) the guard it was
  held to (`GuardPercent`, `GuardRecords`) and who gave it (`ApprovedBy`);
- still holds a read of `keys` that held no key at all, whatever its guard allows.

A `plan` given a guard says whether that guard would hold what it finds (`wouldHold`) and how many held keys it would approve
(`Approved` in its tally), and writes nothing. A run being repeated opens with the guard it was given in its Run settings, for
the operator to keep or reset.

## A removal of the marks alone

A removal that declares neither `keys` nor `removed` takes its removed keys from the record table's deleted marks
([the ingestion table's marks](removal-marks.md#a-removal-of-the-marks-alone)), which the ingestion flow's key match writes.
That key match has a guard of its own, `matchKeys.thresholdPercent`, and it holds first: when more of the table would be
marked than it allows, it marks nothing, so the removal finds nothing to guard, whatever its own guard allows. The removal
says so, naming the key match's run ([When the key match withheld its marks](removal-marks.md#when-the-key-match-withheld-its-marks)).

A large removal of the marks alone goes through both with one approval: **Approve removals** on the delivery flow's
Delivery or Deletions tab (or **Approve** on the removal's page or the ingestion run's page) runs the ingestion flow again
letting through exactly the rows shown, then this removal with a guard of those rows plus the keys it already holds
([approving the rows a key match held](removal-marks.md#approving-the-rows-a-key-match-held)). A schedule's runs keep both
documents' values.

Keys a guard held on its own (a removal with `keys`, or marks the key match let through) show on the delivery flow's card
too, as `N removals held for approval`, which leads to the flow: its **Approve removals (N)**, beside **Release blocked**,
opens this removal's approval.

## Validation errors

| Message | Cause |
| --- | --- |
| `<file>: guard.maxPercent is <n>; it is the share of the keys a removal compares that it may take out without an approval, from 0 to 100.` | The document's share outside 0 to 100. |
| `<file>: guard.maxRecords is <n>; it is how many keys one removal may take out without an approval, 0 or more.` | A negative count in the document. |
| `payload guardPercent is <value>; it is the share of the keys a removal compares that the run may take out without an approval, a whole number from 0 to 100.` | A run's share that is not a whole number from 0 to 100. |
| `payload guardRecords is <value>; it is how many keys one removal of the run may take out without an approval, a whole number of 0 or more.` | A run's count that is not a whole number of 0 or more. |
| `payload guardPercent does not apply to a <kind> flow: only a removal flow's runs give themselves a guard of their own; ...` | A run's guard on a flow of another kind. |
