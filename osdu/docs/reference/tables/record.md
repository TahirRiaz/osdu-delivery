---
id: delivery-table-record
title: "osdu.Record: the current state of one deliverable of one flow, and the work waiting to be sent"
type: table
summary: "One row per record a flow delivers: what OSDU holds of it, where it came from, the work queued for it, its status and why it is blocked."
keywords:
  - osdu.Record
  - record table
  - delivery ledger
  - record state
  - delivery key
  - OSDU id
  - record status
  - pending work
  - blocked records
related:
  - delivery-concept-database
  - delivery-concept-ledger
  - delivery-concept-record-lifecycle
  - delivery-concept-change-detection
  - delivery-table-attempt
  - delivery-table-record-identity
  - delivery-table-submission
  - delivery-table-lease
  - delivery-table-access-restriction
  - delivery-concept-access-restriction
sourceRefs:
  - osdu/src/SqlFlow.Delivery.Data/DeliveryEntities.cs
  - osdu/src/SqlFlow.Delivery.Data/DeliveryModel.Ledger.cs
  - osdu/src/SqlFlow.Delivery.Data/DeliveryEntities.Records.cs
  - osdu/src/SqlFlow.Delivery/Ledger/ILedger.cs
  - osdu/src/SqlFlow.Delivery/Ledger/LedgerRows.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Records.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Intake.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Leases.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Adoptions.cs
  - osdu/src/SqlFlow.Delivery/Ledger/SqlServerLedgerBulk.Adoptions.cs
  - osdu/src/SqlFlow.Delivery/Ledger/SqlServerLedgerBulk.cs
  - osdu/src/SqlFlow.Delivery/Identity/DeliveryKey.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/RenderContext.cs
  - osdu/src/SqlFlow.Delivery/Engine/Intake/SubmissionIntake.cs
  - osdu/src/SqlFlow.Delivery/Ledger/RecordEnrichments.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Restrictions.cs
---

# osdu.Record: the current state of one deliverable of one flow, and the work waiting to be sent

One row per deliverable of one flow in one partition: the same source row read by two flows is two records, and so is
one flow delivering it to two partitions, under the same delivery key. A record holds what OSDU holds of it (its id,
version and hashes), where that version came from, the work queued to be sent (`Pending*`), and its custody state
([Record lifecycle](../concepts/record-lifecycle.md#record-states)). Its history is its attempts in
[`osdu.Attempt`](attempt.md), and the values it can be found by are in [`osdu.RecordIdentity`](record-identity.md). The
rendered document itself is never stored in the database: `PendingDocumentRef` points into a work batch file.

Never pruned: a record leaves only when an operator deletes it from the ledger after removing it from OSDU, or deletes
the whole ledger, and one line of it stays in [`osdu.PurgedRecord`](purged-record.md)
([What the osdu schema stores](../concepts/storage-and-retention.md)). A flow's counts are counted from
this table through its status indexes on every call; nothing keeps a running total beside it.

## Columns

| Column | Type | Null | What it holds |
| --- | --- | --- | --- |
| `PartitionId` | `smallint` | no | The partition the row belongs to, as [`osdu.LedgerPartition`](ledger-partition.md) numbers it: the first column of the key. |
| `FlowId` | `uniqueidentifier` | no | The ledger identity of the flow or interface that delivers the record ([`osdu.Ledger`](ledger.md)). |
| `DeliveryKey` | `uniqueidentifier` | no | The record's deterministic key: derived from the source system's name and the ordered natural-key values, never assigned by a run. The OSDU id and the idempotency token derive from it. |
| `SourceKey` | `nvarchar(400)` | no | The source key as text, at most 400 characters. |
| `SourceKeyJson` | `nvarchar(2000)` | yes | The key tuple as a JSON array of strings, in the flow's `source.record.key` order: what a key-scoped read uses. |
| `Label` | `nvarchar(400)` | yes | The mapping's `dataset.label` rendered for the row, at most 400 characters: for search and display only. |
| `MappingName` | `nvarchar(200)` | no | The mapping the record is rendered with. |
| `RenderContext` | `nvarchar(max)` | yes | The render context of the delivered document, as canonical JSON (see [`osdu.Submission`](submission.md)). |
| `RenderCommit` | `nvarchar(64)` | yes | The estate commit the run that planned `RenderContext` executed, when it was pinned to one: what a delivery's reason quotes beside the mapping fingerprint the record's document was rendered with ([Why a record was delivered](../concepts/delivery-reasons.md)). Written with the render context (a delivery that lands, a render found identical to what OSDU holds) and cleared with it; null when that run knew no commit, and for a context written before the ledger kept it. Added by migration `DeliveryReasons` (module version 1.77.0). |
| `RenderPaths` | `varbinary(max)` | yes | The paths of the document OSDU holds of the record, each with a 64-bit hash of its value and never the value itself: what the next delivery compares its render with to name the paths it changes. Compact binary (a format byte, the count, then for each path in ordinal order the bytes it shares with the one before it, the rest of its UTF-8 and the hash), about 25 bytes a path; an array is one path, so a document of a few dozen properties keeps about 1 KB. Written when a try that sends the document lands, and when a plan finds a record whose paths were never kept rendering exactly what OSDU holds; cleared when OSDU no longer holds that version (a removal, a reversal, a step back). Null for a record delivered before the ledger kept them. Added by migration `DeliveryReasons` (module version 1.77.0). |
| `SourceFingerprint` | `nvarchar(200)` | yes | The ingestion fingerprint of the rows the delivered document was built from. |
| `SourceModifiedUtc` | `datetime2` | yes | The business version of the row the delivered document was built from: the flow's `source.lastModified`. |
| `SourceFileName` | `nvarchar(800)` | yes | The ingestion file the version OSDU holds came from (the row's `FileName_DW`, at most 800 characters). |
| `SourceRowNumber` | `bigint` | yes | The row of that file (`RowNumber_DW`). |
| `SourceUpdatedUtc` | `datetime2` | yes | When the ingestion table last updated that row (`UpdatedDate_DW`). |
| `SourceInsertedUtc` | `datetime2` | yes | When the ingestion table first inserted the record's row (`InsertedDate_DW`), as the last plan that read it saw it: the row's arrival, which later changes never move. Null when the table does not carry it. |
| `MetadataHash` | `nvarchar(64)` | yes | The hash of the record document OSDU holds: a change gate for the next plan ([Change detection](../concepts/change-detection.md)). |
| `PayloadHash` | `nvarchar(64)` | yes | The hash of the payload OSDU holds. |
| `BulkNames` | `nvarchar(max)` | yes | The curves the bulk data OSDU holds was sent with under another name than its files give them, as a JSON object from the old name to the new one (`{"AMP":"CBL"}`): the names a redirect gave them ([Curves a redirect renames](../guides/bulk-data.md#curves-a-redirect-renames)). Null when every column kept its name. Added by migration `RecordBulkNames` (module version 1.78.0). |
| `PayloadModifiedUtc` | `datetime2` | yes | The newest modified time among the payload files the delivered payload was sent from. |
| `TargetId` | `nvarchar(500)` | yes | The OSDU id the record is delivered under. |
| `ClaimedTargetId` | `nvarchar(500)` | yes | Collation `Latin1_General_100_BIN2`. The OSDU id the record claimed for its flow when it first queued a document, or when a run took over the record OSDU held there as an operator asked, kept for good afterwards; null for a record that was only ever held. Unique across the ledger: one OSDU record belongs to one record of one flow. |
| `TargetIdAssignedUtc` | `datetime2` | yes | When an operator gave the record a new OSDU id because OSDU lost the one it claimed; from then on the record is written under `ClaimedTargetId` rather than the id its mapping makes. Null for a record whose id is its mapping's. Added by migration `RecordAssignedTargetId` (module version 1.45.0). |
| `OccupiedTargetId` | `nvarchar(500)` | yes | Collation `Latin1_General_100_BIN2`. While the record is held because OSDU already holds a record at the OSDU id its mapping makes from its key, and no record of any ledger claimed that id: the id, which an adoption makes the record claim ([Adopting a record OSDU already holds](../concepts/record-lifecycle.md#adopting-a-record-osdu-already-holds)). Null for any other record, and cleared when the record claims an id or is held for another reason. Added by migration `RecordOccupiedTargetId` (module version 1.56.0). |
| `OccupiedTargetVersion` | `bigint` | yes | The version OSDU held at `OccupiedTargetId` when the record was held for it; null with it. An adoption takes the version OSDU holds when the run takes the record over, not this one. Added by migration `RecordOccupiedTargetId` (module version 1.56.0). |
| `AdoptRequestedUtc` | `datetime2` | yes | When an operator asked the record, held for an id OSDU holds, to adopt the record OSDU holds there: the flow's next run takes it over ([Adopting a record OSDU already holds](../concepts/record-lifecycle.md#adopting-a-record-osdu-already-holds)). Null for a record not asked, and cleared when a run writes the record; kept while a run holds the record for another reason, so the run after a release takes it over. Added by migration `RecordAdoptRequested` (module version 1.57.0). |
| `TargetVersion` | `bigint` | yes | The last OSDU version the ledger knows of. |
| `Status` | `nvarchar(16)` | no | The custody state: `pending`, `delivering`, `delivered`, `held`, `failed`, `waiting`, `deleted` or `reverted` ([Record lifecycle](../concepts/record-lifecycle.md#record-states)). |
| `LastDeliveredUtc` | `datetime2` | yes | When a try last delivered the record. |
| `LastVerifiedUtc` | `datetime2` | yes | When a verify run last compared the record with what OSDU holds, or checked a removed record to be gone from it. |
| `LastVerifyOutcome` | `nvarchar(16)` | yes | That comparison's outcome: `match`, `drifted`, `missing` or `error`; for a record removed from OSDU, `gone` (OSDU holds no record at its id) or `served` (it still holds one), or `error`. |
| `LastVerifyDetail` | `nvarchar(2000)` | yes | What that comparison found beyond its outcome, at most 2,000 characters: the version OSDU holds when it drifted, or, for a verify that read the content back, what it compared and each path of the document or part of the content that differs from what was sent, never a value ([Content verification](../concepts/content-verification.md)); null when it found nothing to say. Added by migration `RecordVerifyDetail`. |
| `LeaseOwner` | `nvarchar(200)` | yes | The token of the lease the record is being delivered under ([`osdu.Lease`](lease.md)), set when a worker claims it and cleared when the lease applies its outcome or hands it back. The lease holds the expiry. |
| `LastSubmissionId` | `uniqueidentifier` | yes | The submission that last staged work for the record ([`osdu.Submission`](submission.md)). |
| `AttemptCount` | `int` | no | The tries made for the pending work; reset when new work is queued. |
| `NextAttemptUtc` | `datetime2` | yes | When the pending work is next due. |
| `LastError` | `nvarchar(2000)` | yes | The redacted message of the last failure or the hold reason, at most 2,000 characters. |
| `PendingDocumentRef` | `nvarchar(64)` | yes | Where the pending rendered document sits in the submission's work batches, as `batch:offset:length`. |
| `WorkBatch` | `int` | yes | The work batch the pending document was written in ([`osdu.WorkBatch`](work-batch.md)). |
| `TargetStateJson` | `nvarchar(max)` | yes | Every identifier the target returned for what it holds now (record id and version, dataset ids, file sources, a workflow run id), as a JSON object merged step by step; for an enrichment of its mapping, where its rows came from and each record it added, with its row, hash and the version that landed ([What the ledger keeps](../flow/enrich.md#what-the-ledger-keeps)). |
| `PendingStepJson` | `nvarchar(max)` | yes | The steps of the pending delivery that already completed and what they returned, keyed by step, so a retry resumes after them. |
| `CacheSetId` | `bigint` | yes | The cached values the delivered document was built from, as the id of the set it shares with every record that read the same values ([`osdu.CacheSet`](cache-set.md)). |
| `HeldCacheSetId` | `bigint` | yes | While the record is held: what its held render read out of the cache and did not find, as a set id. A cache version that brings in one of those ids releases the record to be planned again ([The partition cache](../concepts/partition-cache.md)). |
| `HeldRulesHash` | `nvarchar(64)` | yes | The rules the record's last hold at its render was rendered under: the SHA-256 of its render context without the cache version (the mapping, its fingerprint, the template, the parameters, the enrichments and the pinned system properties), as 64 lower-case hexadecimal characters. A plan that reads the record's row under other rules renders it again while it is held keeping no document ([A record held at its render](../concepts/record-lifecycle.md#a-record-held-at-its-render)). Null for a record never held at its render, and for one held before the ledger kept it, whose rules are not known and which the next plan that reads its row renders again; not read once the record is no longer held at its render. Added by migration `RecordHeldRules` (module version 1.75.0). |
| `ParentId` | `nvarchar(500)` | yes | Collation `Latin1_General_100_BIN2`. The record's parent: the OSDU id, without a version, of the record of the kind its template is linked to whose sections its render reads, or would have read had OSDU held it; null for a record whose mapping reads no parent. Written when work is queued or the record is held, so the parent landing plans the record again ([Parent records](../flow/mapping-parent.md)). Added by migration `LinkedTemplateParents` (module version 1.55.0). |
| `ParentVersion` | `bigint` | yes | The version of the parent the document OSDU holds was rendered from; null when it read none. |
| `PendingParentVersion` | `bigint` | yes | The version of the parent the pending work was rendered from; null when it read none. |
| `ChildLinkKey` | `nvarchar(500)` | yes | Collation `Latin1_General_100_BIN2`. For a record whose render looked for its children: the unique segment their OSDU ids share with the id the record's key gives, everything after the entity type; null for a record whose mapping links none. Written as the render is recorded (work queued, a hold, a render that sent nothing), so a child landing plans the record again ([Child records](../flow/mapping-child.md#what-the-ledger-keeps)). Added by migration `RecordChildLinks` (module version 1.59.0). |
| `HeldSteps` | `nvarchar(600)` | yes | The enrichments of the record's mapping that held and were set aside on the record's last render (`onHold: step`), comma-separated in the order they render: the record went ahead with what each added to its last delivery. Null when none was. Written as the render is recorded (work queued, a hold, a render that sent nothing), and cleared when the record is removed ([An enrichment set aside on its hold](../flow/enrich-holds.md#what-the-ledger-keeps)). Added by migration `RecordHeldSteps` (module version 1.64.0). |
| `RestrictionId` | `int` | yes | The registered access restriction ([`osdu.AccessRestriction`](access-restriction.md)) whose groups replaced the record's ACL in OSDU, or null for a record whose access is its own ([Restricting access](../concepts/access-restriction.md)). Set before the ACL is patched, so a restriction whose answer was lost still keeps the record out: while it is set, no run delivers the record, no release sends it, a removal's extra step and deleting the ledger never forget it, and a step back or a reversal passes it over, until the restriction is lifted. A removal keeps it, so a restricted record taken out of OSDU is not delivered again. Added by migration `RecordAccessRestrictions` (module version 1.65.0). |
| `RestrictedUtc` | `datetime2` | yes | When OSDU confirmed the record's ACL was replaced with the restriction's groups; null while the restriction is asked and OSDU's answer is not known (asking again, or lifting it, settles it), and for a record not restricted. Added by migration `RecordAccessRestrictions` (module version 1.65.0). |
| `RestrictedFromAcl` | `nvarchar(max)` | yes | The ACL OSDU held for the record before it was restricted, as `{"viewers":[...],"owners":[...]}`, and for each record beside it the restriction reached (the records the mapping's enrichments add) under `beside`, in groups of ids, each with the `viewers` and `owners` it had when they were not the record's: what lifting the restriction writes back ([What a restriction reaches](../concepts/access-restriction.md#what-a-restriction-reaches)). Kept from the first time the restriction was asked, whatever OSDU answered then, and cleared with the restriction. Unbounded, since a record's ACL lists every group its mapping's lookups find (a well log's field and country groups among them). Added by migration `RecordAccessRestrictions` (module version 1.65.0) as `nvarchar(4000)`, unbounded since `RestrictedFromAclUnbounded` (module version 1.66.0). |
| `IncompleteRestrictionId` | `int` | yes | The registered access restriction ([`osdu.AccessRestriction`](access-restriction.md)) whose groups OSDU holds the record under, restricted until complete, because values its mapping marks `$restrictWhenMissing` were missing from the document OSDU holds ([Restricted until complete](../flow/mapping-restricted-access.md)); null while OSDU holds it with the access its mapping gives. Written when a try that sent the document lands (`osdu.RecordEvent.AccessSent`), and only then. Unlike `RestrictionId` it holds nothing off: every run plans the record, and the delivery that finds every marked value gives it its own access back. Added by migration `RecordRestrictedUntilComplete` (module version 1.76.0). |
| `IncompleteSinceUtc` | `datetime2` | yes | When OSDU first held the record restricted until complete, kept through the deliveries that keep it so; null while it is not. Added by migration `RecordRestrictedUntilComplete`. |
| `IncompleteMissing` | `nvarchar(2000)` | yes | What the document OSDU holds goes without, a value to a line, each as a hold would say it without its required clause (`osdu.tags['dra.securityClassification']: dataset.Lra_securityClassification is empty`); values past 2,000 characters are counted on a last line. Null while the record is not restricted until complete. Added by migration `RecordRestrictedUntilComplete`. |
| `IncompleteHash` | `bigint` | yes | The group of missing values: the issue signature of `IncompleteMissing`, made as `ProblemHash` is made of an error, so records restricted for the same values share it whatever row each read; a listing narrows to it with `missing=`. Null while the record is not restricted until complete. Added by migration `RecordRestrictedUntilComplete`. |
| `PendingRenderContext` | `nvarchar(max)` | yes | The render context of the pending work. |
| `PendingSourceFingerprint` | `nvarchar(200)` | yes | The ingestion fingerprint of the pending work, or of the state a held, failed or deleted record was left in. |
| `PendingSourceModifiedUtc` | `datetime2` | yes | The business version of the pending work, or of the state a held, failed or deleted record was left in. |
| `PendingSourceFileName` | `nvarchar(800)` | yes | The ingestion file the queued version came from, or the one a held record was left at. |
| `PendingSourceRowNumber` | `bigint` | yes | The row of that file. |
| `PendingSourceUpdatedUtc` | `datetime2` | yes | When the ingestion table last updated that row. |
| `PendingMetadataHash` | `nvarchar(64)` | yes | The hash the pending record document will establish. |
| `PendingPayloadHash` | `nvarchar(64)` | yes | The hash the pending payload will establish. |
| `PendingBulkNames` | `nvarchar(max)` | yes | The curves the pending payload is sent with under another name, as `BulkNames` keeps them: what a retry, a resumed run and a redelivery rename. Null when none, or when no payload is pending. Added by migration `RecordBulkNames` (module version 1.78.0). |
| `PendingPayloadModifiedUtc` | `datetime2` | yes | The payload watermark of the pending work, when it carries a payload. |
| `PendingPayloadLocation` | `nvarchar(2000)` | yes | Where the pending payload's files are listed from (folder and pattern); null when no payload is pending. |
| `PendingMetadata` | `bit` | no | Whether the pending work sends the record document. |
| `PendingPayload` | `bit` | no | Whether the pending work sends the payload. |
| `PendingReferences` | `nvarchar(max)` | yes | The OSDU ids the pending document refers to through the properties its template declares relationships for, each with the property that holds it, as a JSON array. Written and cleared with the pending document ([Interfaces](../flow/interfaces.md)). |
| `Blocked` | `bit` | no | Set when the record was held, failed, deleted or reverted and not released since: it is planned again only when its source changes or an operator releases it. |
| `ProblemHash` | `bigint` | yes | While the record is blocked, held or failed: the problem that keeps it so, as the hash of its last error with every part naming the record replaced, which every record refused for the same reason shares. Null for any other record ([Record lifecycle](../concepts/record-lifecycle.md#issues)). |
| `ValidationOutcome` | `nvarchar(16)` | yes | What the last check of its document against the template came to: `valid`, `invalid` or `unverified`; null until a document was checked ([Preflight](../concepts/preflight.md)). |
| `ValidationProblems` | `bigint` | yes | How many problems that check found. |
| `ValidatedUtc` | `datetime2` | yes | When that check was made. |
| `AssertionFailures` | `bigint` | yes | How many judgements of the mapping's assertions failed on the document that check read; `0` when every one was met, null when the mapping states none or no check has reached the record; a try that sends the payload alone keeps the last count. Added by migration `RecordAssertions` (module version 1.39.0), with the same column on [`osdu.RecordEvent`](record-event.md) ([Mapping assertions](../flow/mapping-assertions.md#what-the-ledger-keeps)). |
| `FindingCount` | `int` | yes | How many findings that check left the record ([`osdu.RecordFinding`](record-finding.md)): one per issue a rule of its schema broken or an assertion of its mapping failed names; `0` for a check that found nothing wrong. Null until a check has reached the record, and for a check made before the ledger kept findings, which the control plane's backfill reads from the attempt that made it ([Findings](../concepts/record-lifecycle.md#findings)). Added by migration `RecordFindings`. |
| `AcceptedMetadataHash` | `nvarchar(64)` | yes | The metadata hash of the pending document an operator's release accepted as it is: that document is sent whatever its verdict, and one rendered differently is judged again. |
| `WaitingFor` | `nvarchar(500)` | yes | Collation `Latin1_General_100_BIN2`. While the record is `waiting`: the OSDU id of the record it waits for, which another record of the ledger holds and has not delivered. |
| `PlanRequestedUtc` | `datetime2` | yes | When the ledger asked for the record to be planned again (a redelivery, a release, a cache rollout); null once a plan took it. |
| `CreatedUtc` | `datetime2` | no | When the row was created. |
| `UpdatedUtc` | `datetime2` | no | When the row last changed. |

## Keys and indexes

| Index | Columns | Kind | Filter | Includes | What it serves |
| --- | --- | --- | --- | --- | --- |
| `PK_Record` | `PartitionId`, `FlowId`, `DeliveryKey` | primary key | none | none | One record; a flow's key-ordered walks within the partition (a removal's key list, a key-scoped plan, deleting a ledger). |
| `IX_Record_PartitionId_FlowId_Status_NextAttemptUtc` | `PartitionId`, `FlowId`, `Status`, `NextAttemptUtc` | index | none | `LastSubmissionId`, `UpdatedUtc`, `PendingDocumentRef` | The worker's claim and what is due next, for a flow, answered from the index alone. |
| `IX_Record_PartitionId_FlowId_LastSubmissionId_Status_NextAttemptUtc` | `PartitionId`, `FlowId`, `LastSubmissionId`, `Status`, `NextAttemptUtc` | index | none | `UpdatedUtc` | The same reads for one submission of the flow, and the settled submissions with due work. |
| `IX_Record_CacheSetId_DeliveryKey_FlowId` | `CacheSetId`, `DeliveryKey`, `FlowId` | index | `[CacheSetId] IS NOT NULL` | none | A cache rollout walking one set's records in key order, then flow order; the filter keeps untagged records out. |
| `IX_Record_HeldCacheSetId_Status` | `HeldCacheSetId`, `Status` | index | `[HeldCacheSetId] IS NOT NULL` | none | The held records a new cache version releases, found by the set their held render read. |
| `IX_Record_PartitionId_ParentId` | `PartitionId`, `ParentId` | index | `[ParentId] IS NOT NULL` | none | The records of a partition, of every flow, that read a parent that just landed, which are planned again ([Parent records](../flow/mapping-parent.md#when-the-parent-changes)). |
| `IX_Record_PartitionId_ChildLinkKey` | `PartitionId`, `ChildLinkKey` | index | `[ChildLinkKey] IS NOT NULL` | none | The records of a partition, of every flow, that link a child that just landed, found by the unique segment of its id, which are planned again ([Child records](../flow/mapping-child.md#when-a-child-lands)). |
| `IX_Record_PartitionId_FlowId_HeldSteps` | `PartitionId`, `FlowId` | index | `[HeldSteps] IS NOT NULL` | `HeldSteps` | The records of a flow an enrichment was set aside on, and no others: a flow's Records tab's and the Records page's **Step held**, which take the records whose keys it holds (a range of the partition when no flow is picked), and the flow's `stepsHeld` count ([An enrichment set aside on its hold](../flow/enrich-holds.md#what-the-ledger-keeps)). |
| `IX_Record_PartitionId_FlowId_Restricted` | `PartitionId`, `FlowId` | index | `[RestrictionId] IS NOT NULL` | `RestrictionId` | The records of a flow an operator restricted in OSDU, and no others: the Records tab's and the Records page's **Access** filter (**restricted by an operator**, and with the next index **restricted** either way), which take the records whose keys it holds, and the flow's `restricted` and `accessRestricted` counts ([Restricting access](../concepts/access-restriction.md)). |
| `IX_Record_RestrictionId` | `RestrictionId` | index | `[RestrictionId] IS NOT NULL` | none | A registered restriction's records, counted on the Access restrictions page and in the transaction that refuses removing a restriction while any record carries it. |
| `IX_Record_PartitionId_FlowId_Incomplete` | `PartitionId`, `FlowId`, `IncompleteHash` | index | `[IncompleteRestrictionId] IS NOT NULL` | `IncompleteRestrictionId` | The records of a flow OSDU holds restricted until complete, by what they go without, and no others: the **Access** filter (**restricted until complete**, and with the previous index **restricted** either way), which takes the records whose keys it holds, the flow's `restrictedUntilComplete` and `accessRestricted` counts, and the records of one group of missing values. |
| `IX_Record_IncompleteRestrictionId` | `IncompleteRestrictionId` | index | `[IncompleteRestrictionId] IS NOT NULL` | none | A registered restriction's records restricted until complete, counted on the Access restrictions page and in the transaction that refuses removing the restriction while any is left. |
| `IX_Record_ClaimedTargetId` | `ClaimedTargetId` | unique | `[ClaimedTargetId] IS NOT NULL` | none | One OSDU record, one flow: the database refuses a second claim on an id, whatever races the intakes run. An id names its partition, so it stays unique across every partition. |
| `IX_Record_LastSubmissionId_WorkBatch` | `LastSubmissionId`, `WorkBatch` | index | none | none | A work batch's claim marking the batch's due records, a slice at a time however large the batch. |
| `IX_Record_LeaseOwner` | `LeaseOwner` | index | none | none | The records a lease holds: the ones a checkpoint or a close hands back, and the ones a submission waits on. |
| `IX_Record_PartitionId_FlowId_LastSubmissionId_UpdatedUtc` | `PartitionId`, `FlowId`, `LastSubmissionId`, `UpdatedUtc` | index | none | none | A submission's records, most recent first, read in index order however many it holds. |
| `IX_Record_PartitionId_FlowId_LastVerifiedUtc` | `PartitionId`, `FlowId`, `LastVerifiedUtc` | index | none | none | A flow's records by when they were last verified. |
| `IX_Record_PartitionId_FlowId_Label` | `PartitionId`, `FlowId`, `Label` | index | none | none | Prefix search by label within a flow, one interface or each of them. |
| `IX_Record_PartitionId_FlowId_SourceKey` | `PartitionId`, `FlowId`, `SourceKey` | index | none | none | Prefix search by source key within a flow. |
| `IX_Record_PartitionId_FlowId_TargetId` | `PartitionId`, `FlowId`, `TargetId` | index | none | none | Prefix search by OSDU id within a flow. |
| `IX_Record_PartitionId_FlowId_UpdatedUtc` | `PartitionId`, `FlowId`, `UpdatedUtc` | index | none | none | A flow's records, most recently updated first. |
| `IX_Record_PartitionId_FlowId_Status_UpdatedUtc` | `PartitionId`, `FlowId`, `Status`, `UpdatedUtc` | index | none | none | A flow's records of one status, most recently updated first. |
| `IX_Record_Parked` | `PartitionId`, `FlowId`, `Blocked`, `Status` | index | `[Status] IN (N'held', N'failed', N'deleted', N'reverted')` | `PlanRequestedUtc`, `PendingDocumentRef` | The parked records (held, failed, deleted or reverted) by whether they are blocked: what a flow's statistics count as blocked, and as held with nothing to move them, each a seek of a range that holds the parked records alone. |
| `IX_Record_PartitionId_FlowId_LastDeliveredUtc` | `PartitionId`, `FlowId`, `LastDeliveredUtc` | index | none | none | A flow's records by when they were last delivered. |
| `IX_Record_PartitionId_FlowId_LastVerifyOutcome` | `PartitionId`, `FlowId`, `LastVerifyOutcome` | index | none | none | A flow's records by their last verify outcome: the drifted, missing and still-served counts, and **Drifted only** on a flow's Records tab and the Records page. |
| `IX_Record_PartitionId_DeliveryKey` | `PartitionId`, `DeliveryKey` | index | none | none | The lookup across the flows of a partition by delivery key: every flow's record of one source row. |
| `IX_Record_PartitionId_TargetId` | `PartitionId`, `TargetId` | index | none | none | The lookup across the flows of a partition by OSDU id. |
| `IX_Record_PartitionId_SourceKey` | `PartitionId`, `SourceKey` | index | none | none | The lookup across the flows of a partition by source key. |
| `IX_Record_PartitionId_Label` | `PartitionId`, `Label` | index | none | none | The lookup across the flows of a partition by label prefix. |
| `IX_Record_PartitionId_SourceFileName` | `PartitionId`, `SourceFileName` | index | none | none | The lookup across the flows of a partition by ingestion file name. |
| `IX_Record_PartitionId_UpdatedUtc` | `PartitionId`, `UpdatedUtc` | index | none | none | The Records page with nothing typed: the most recently updated records of a partition, read from the end of the index. |
| `IX_Record_PartitionId_Status_UpdatedUtc` | `PartitionId`, `Status`, `UpdatedUtc` | index | none | none | The most recent records of one status across the flows of a partition. |
| `IX_Record_PartitionId_FlowId_SourceFileName_SourceRowNumber` | `PartitionId`, `FlowId`, `SourceFileName`, `SourceRowNumber` | index | none | none | Which records of a flow came from one file, in milliseconds. |
| `IX_Record_PartitionId_FlowId_PlanRequestedUtc` | `PartitionId`, `FlowId`, `PlanRequestedUtc` | index | `[PlanRequestedUtc] IS NOT NULL` | none | The records the ledger asked to be planned again, which the planner pages every run; the filter keeps the index as small as the backlog. |
| `IX_Record_PartitionId_WaitingFor` | `PartitionId`, `WaitingFor` | index | `[WaitingFor] IS NOT NULL` | none | The waiting records released when the record holding the id they wait for lands; the filter keeps the index as small as what is waiting, so the release every settle runs is a seek. |
| `IX_Record_PartitionId_FlowId_ProblemHash_UpdatedUtc` | `PartitionId`, `FlowId`, `ProblemHash`, `UpdatedUtc` | index | `[ProblemHash] IS NOT NULL` | `Status`, `PendingSourceFileName` | The blocked records by the problem that keeps them so: a flow's issues counted with their records, newest and oldest and files, and an issue's records listed newest first and released. |
| `IX_Record_Unsorted` | `PartitionId`, `FlowId` | index | `[ProblemHash] IS NULL AND [Blocked]=(1) AND ([Status] IN (N'held', N'failed'))` | none | The blocked records not sorted into a problem yet, which the control plane's backfill reads; empty but for that backlog. A query reaches it only by repeating its filter. |
| `IX_Record_PartitionId_FlowId_ValidationOutcome_UpdatedUtc` | `PartitionId`, `FlowId`, `ValidationOutcome`, `UpdatedUtc` | index | `[ValidationOutcome] IS NOT NULL` | none | A flow's records by what the last check of their documents came to, counted for the flow's page; the invalid and unverified ones listed. |
| `IX_Record_PartitionId_FlowId_AssertionFailures_UpdatedUtc` | `PartitionId`, `FlowId`, `AssertionFailures`, `UpdatedUtc` | index | `[AssertionFailures]>(0)` | none | A flow's records whose last checked document failed an assertion of its mapping, counted and listed. |
| `IX_Record_FindingsUnsorted` | `PartitionId`, `FlowId` | index | `[FindingCount] IS NULL AND [ValidationOutcome] IS NOT NULL` | `ValidationOutcome`, `ValidatedUtc`, `AssertionFailures` | The records checked before the ledger kept findings, which the control plane's backfill reads; empty but for that backlog. A query reaches it only by repeating its filter. |

## Written and read by

- **Written** by the intake, which stages and queues records a slice of at most 1,000 at a time, and by the lease
  applying what a worker appended ([`osdu.RecordEvent`](record-event.md)): a worker does not write this table while it
  delivers. Releases, adoptions, redeliveries, removals, restrictions, reversals, syncs, cache rollouts, and parents and children that land write it
  through the ledger (`OsduLedger.cs`, `OsduLedger.Adoptions.cs`, `OsduLedger.Restrictions.cs`, `OsduLedger.Parents.cs`, `OsduLedger.Children.cs`, `SqlServerLedgerBulk.cs`,
  `SqlServerLedgerBulk.Adoptions.cs`), each
  writing an attempt or an activity beside the change.
- **Read** by the worker's claims, every plan's change gates, a flow's statistics and Records and Issues tabs, the record
  search across flows, a record's page, `sqlflow records` and the delivery API's record routes
  ([The delivery ledger](../concepts/ledger.md#finding-records)).
- **Rewritten** by a ledger move (`OsduLedger.Moves.cs`), which puts the rows of an old ledger under the
  identity of the flow that replaced it or took it over, a slice at a time ([Renaming a pipeline](../concepts/renaming-a-pipeline.md)).
