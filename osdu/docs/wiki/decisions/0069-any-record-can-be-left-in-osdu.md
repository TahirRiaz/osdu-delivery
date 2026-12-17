---
id: delivery-wiki-0069-any-record-can-be-left-in-osdu
title: "Decision 0069: any record, and a whole ledger, can be left in OSDU, and nothing then sends it again"
type: decision
summary: "Why Remove offers Leave in OSDU for any record, why a record left there never asks for its row again, and why Delete ledger can leave OSDU as it is."
keywords:
  - leave in OSDU
  - remove from the ledger only
  - endless loop
  - held again
  - leaveInOsdu
  - delete ledger
updated: 2026-12-17
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Removal.cs
  - osdu/src/SqlFlow.Delivery/Ledger/SqlServerLedgerBulk.Purges.cs
  - osdu/src/SqlFlow.Delivery/Engine/FlowRuntime.SourceRemoval.cs
  - osdu/src/SqlFlow.Delivery/Engine/FlowRuntime.LedgerDeletion.cs
  - osdu/gui/src/features/delivery/RemovalDialog.tsx
  - osdu/gui/src/features/delivery/DeleteLedgerDialog.tsx
referenceRefs:
  - delivery-flow-removal-refused
  - delivery-concept-removal-and-reversal
  - delivery-guide-rows-deleted-in-the-source
related:
  - delivery-wiki-0068-a-removal-osdu-refuses-is-left-in-osdu-by-a-person
  - delivery-wiki-0022-removal-flows
---

# Decision 0069: any record, and a whole ledger, can be left in OSDU, and nothing then sends it again

Status: accepted. Documented in [leaving any record in OSDU](../../reference/flow/removal-refused.md#leaving-any-record-in-osdu)
and [deleting the ledger and leaving OSDU as it is](../../reference/concepts/removal-and-reversal.md#deleting-the-ledger-and-leaving-osdu-as-it-is).
Builds on [0068](0068-a-removal-osdu-refuses-is-left-in-osdu-by-a-person.md).

## Context

0068 let a person leave in OSDU the removals OSDU refused, from the flow's tabs. A record whose removal was approved still
came back: its page said its next run took it out of OSDU while every run was refused, and the record-level **Remove** had
no choice that asked nothing of OSDU, since **Leave as it is** was offered only for records removed already and deleting
from the ledger refused any record OSDU still held. A record added by mistake that others own in OSDU went round for ever:
held, released, refused again. Forgetting it was no way out either, since deleting a record from the ledger asked for its
row to be read again, and the next run sent it straight back. The same held for a whole ledger: deleting it removed every
record from OSDU first, and one refusal kept the ledger whole.

## Decision

- **Leave in OSDU is a removal choice for any record.** It takes the place of **Leave as it is** under "In OSDU": nothing is
  asked of OSDU, the ledger retires the record (marked removed, its queued work and any request to plan it again or adopt it
  dropped), and a deletion a removal flow found for its key is done as `left`, waiting for its run or for an approval. Both
  leavings are one ledger path; the refused ones are the same leaving of the keys OSDU refused. It is done at once, as
  deleting from the ledger is, recorded as one `leave-in-osdu` activity, and refused to an AI client.
- **A record left in OSDU never asks for its row again.** Its last word begins with the words every leaving writes, and the
  deletion from the ledger reads them, whichever way it is asked, so its line asks for nothing. The record comes back only
  when its row changes, or when a person redelivers it.
- **A left record is not blocked.** Blocking it would put it under **Release blocked**, and releasing every blocked record
  would start the loop again.
- **Delete ledger can leave OSDU as it is.** `leaveInOsdu` makes the same checks, asks nothing of OSDU and deletes the ledger
  whole; the next run writes every row under the same OSDU id, so nothing is duplicated. It still refuses while something
  unfinished deliveries left is to be undone, since the ledger is the one place that names it.
- **The record's page says what a removal's last try came to.** A refused one offers **Leave in OSDU** there.

## Rejected

- **A flag column for a left record.** Every later change of the record would have to clear it; its last word changes with
  the record by itself, as the hold of an occupied id is told by its words (`OccupiedHolds`).
- **Keeping every left record out by its key.** Only a removal flow's deletion says the source lacks the key; a record left
  while its row is in the source follows that row again when it changes.

## Consequences

- A record left and then deleted from the ledger keeps one line, which asks for nothing; a full read of the source, or a
  changed row, delivers it again as a new record, which OSDU holds for adoption where the id comes from its key.
- Ledgers left before this change carry the same words, so their records are treated alike.
