---
id: delivery-wiki-0068-a-removal-osdu-refuses-is-left-in-osdu-by-a-person
title: "Decision 0068: a removal OSDU refuses stays refused, and a person leaves it in OSDU"
type: decision
summary: "Why a removal OSDU refuses with 403 is its own outcome, retried every run, and leaving it in OSDU a person's decision beside Release blocked."
keywords:
  - refused
  - leave in OSDU
  - "403"
  - acl.owners
  - removal rights
  - subset of a dataset
updated: 2026-12-17
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/OsduRecordProtocol.cs
  - osdu/src/SqlFlow.Delivery/Engine/FlowRuntime.SourceRemoval.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Removal.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Interventions.cs
  - osdu/gui/src/features/delivery/LeaveInOsdu.tsx
referenceRefs:
  - delivery-flow-removal-refused
  - delivery-flow-removal
  - delivery-guide-rows-deleted-in-the-source
  - delivery-concept-gui
related:
  - delivery-wiki-0067-one-approval-lets-a-large-removal-through
  - delivery-wiki-0022-removal-flows
  - delivery-wiki-0069-any-record-can-be-left-in-osdu
---

# Decision 0068: a removal OSDU refuses stays refused, and a person leaves it in OSDU

Status: accepted. Documented in [when OSDU refuses a removal](../../reference/flow/removal-refused.md) and
[rows deleted in the source](../../reference/guides/rows-deleted-in-the-source.md#when-you-may-maintain-only-part-of-a-dataset).
Builds on [0067](0067-one-approval-lets-a-large-removal-through.md).

## Context

An estate whose rights in OSDU were cut down to part of a dataset cut its source down to match. The removal flow then found
the rest removed, and OSDU's storage refused its credentials the removal of every one of those records (403, no owner of
the record). Each try came to `failed`, the deletion stayed pending, the records went back to held, and every run asked
again: nothing said these records were simply not this flow's to remove, and nothing let a person say so. Nor could the
approval of the key match that had first held the rows run its removal once a run of the ingestion flow had marked them:
it said nothing waited, while the removal had not yet read the marks and its own guard would hold them.

## Decision

- **A refusal of the record is an outcome of its own.** Storage answers 403 to the delete of one record whose owners are
  others; the protocol names that record on the failure, and the removal calls the try `refused`, counted on the run
  (`RemovalRun.Refused`) and on the flow (`removals.refused`). A 403 to a request about many records is the caller's (it
  lacks the service's group) and stays `failed`. A refused deletion is tried again every run, since the credentials may
  come to own the record.
- **Leaving it in OSDU is a person's decision.** **Leave in OSDU (N)** sits beside **Release blocked** on the flow's Delivery
  tab, and on its Deletions tab, as for every action on held work; the card only says it. It is shown the count, checked
  again against the ledger, refused to an AI client, recorded as an activity, and it holds the records as a removal does.
  It retires the record in the ledger (kept out of every delivery) and asks nothing of OSDU; records that name it keep their
  links, since it is still there. Deliver again undoes it.
- **Marks already written are approved through what follows alone.** When the latest key match marked the rows and a removal
  of the marks has not compared since, the approval runs that removal alone with a guard of the rows marked.

## Rejected

- **Leaving a refused record in OSDU on its own.** A credentials change or a group's membership lagging would then quietly
  stop every removal, and records that should go would stay with nothing to say so. A person decides which records are not
  this flow's.
- **Treating any 403 as the record's.** A refusal of the whole request says nothing of any record; offering to leave every
  record of it would hide a broken deployment.
- **Deleting the records from the ledger.** Forgetting a record would deliver it again on the next run that reads its row;
  retiring it keeps its key out, as every removal does.

## Consequences

- A flow keeps one `left` deletion per record it gave up, with who and when, so its history says why OSDU still holds it.
- Runs before migration `RemovalRunRefused` counted such refusals among `Failed`.
