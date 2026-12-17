---
id: delivery-flow-removal-refused
title: "When OSDU refuses a removal: records the flow's credentials do not own, and leaving them in OSDU"
type: flow-reference
summary: "A removal OSDU refuses with 403 (the flow's credentials are no owner of the record) stays refused, counted and retried; Leave in OSDU settles it in the ledger without asking OSDU."
keywords:
  - refused
  - refused by OSDU
  - "403"
  - no owner
  - acl.owners
  - not authorized to perform delete
  - leave in OSDU
  - leave-in-osdu
  - left
  - removal rights
  - subset of a dataset
  - records owned by others
  - held records after a removal
yamlPath: "removals (flowType: removal)"
related:
  - delivery-flow-removal
  - delivery-flow-removal-guard
  - delivery-flow-removal-marks
  - delivery-cli-records
  - delivery-table-removed-key
  - delivery-table-removal-run
  - delivery-guide-rows-deleted-in-the-source
  - delivery-concept-gui
  - delivery-wiki-0068-a-removal-osdu-refuses-is-left-in-osdu-by-a-person
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/OsduRecordProtocol.cs
  - osdu/src/SqlFlow.Delivery/Engine/FlowRuntime.SourceRemoval.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Removal.cs
  - osdu/src/SqlFlow.Delivery/Ledger/SourceRemovals.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Interventions.cs
  - osdu/src/SqlFlow.Delivery.Cli/DeliveryRemovalVerbs.cs
  - osdu/gui/src/features/delivery/LeaveInOsdu.tsx
---

# When OSDU refuses a removal

A removal flow takes out of OSDU the records of the keys its source no longer holds ([removal flows](removal.md)). OSDU's
storage removes a record only for credentials that own it (its `acl.owners`); for any other it answers 403, "The user is not
authorized to perform delete record" (osdu/specs/core/INTEGRATION.md, D1 and D2). That happens when the flow's credentials
were never, or are no longer, an owner of the records: a source cut down to the part of a dataset an estate may maintain
leaves the rest owned by others.

## What a run does with it

A record OSDU refuses so comes to the outcome `refused`: a verdict on that record, not on the run. Its deletion stays
`pending`, with OSDU's answer and what to do in its detail, and the record stays as the ledger knew it. Every removal run
tries it again, since once the credentials own it the next run takes it out. The run counts it
([`osdu.RemovalRun.Refused`](../tables/removal-run.md)) among what it left for the next run.

A 403 to the whole bulk request (the credentials lack the storage service's group, say) is the caller's, not the records':
every record of it fails the try as `failed`, and nothing is offered to be left.

## What it shows

| Where | Says |
| --- | --- |
| The delivery flow's card on the Delivery page | `N removals OSDU refused`, when nothing held for approval comes first; it leads to the flow's Delivery tab. |
| The flow's **Delivery** tab | `N refused by OSDU` beside its held records (opening the removal runs), and **Leave in OSDU (N)** beside **Release blocked**. |
| The flow's **Deletions** tab | The same line first, with **Leave in OSDU**; each deletion's outcome is **Refused by OSDU**, with OSDU's answer. |
| A removal run | `refused by OSDU` in its counts, on its page, in `sqlflow removal runs` and in its log line. |
| The flow's counts | `removals.refused` (`GET /api/v1/delivery/flows/{pipelineId}/stats`). |

## Leaving them in OSDU

When the records' owners keep them, a person leaves them in OSDU: **Leave in OSDU (N)** on the flow's Delivery or Deletions
tab, `POST /api/v1/delivery/flows/{pipelineId}/leave-in-osdu` with `{ "expected": N }` (and `?interface=` for a source of
several interfaces, `?partition=` as every flow route takes it), or `sqlflow records leave-in-osdu <flow.yaml> --expected N`.
Its dialog reads the count of the ledger in view and says what leaving does before anything is done.

Leaving every pending deletion of the ledger whose last try OSDU refused:

- marks the deletion done (outcome `left`, its detail saying who left it, when and why), and retires its record in the
  ledger: it is kept out of every delivery, so it is no longer held or sent, with an attempt of phase `source-removed` in its
  history;
- asks nothing of OSDU: the record stays there for its owners, and the records that name it keep their links;
- holds the records as a removal holds them, so a worker sending one or a removal taking one out is never raced: such a
  record is passed over, counted in the answer (`passed`), and taken by leaving again once it ends;
- is recorded as one `leave-in-osdu` activity on the ledger's audit trail, naming every record left.

`expected` is the count the person was shown; another count is refused with 409 `Count changed` and nothing is left. A
request without it is refused with 400, and an AI client with 403: a person decides which records are not this flow's to
remove. A deletion taken out since (the credentials came to own the record) or lifted is not touched.

**Deliver again** on the Deletions tab (or `sqlflow records lift-removal`) undoes it for a record, as for any removal: its key
is no longer kept out, and the flow's next run delivers it, which OSDU refuses again while the credentials do not own it.

If the flow should remove the records, do not leave them: make its credentials an owner of them in OSDU, and the next removal
run takes them out.
