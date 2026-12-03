---
id: delivery-table-record-finding
title: "osdu.RecordFinding: what the last check of a record's document found wrong with it, one row per issue"
type: table
summary: "One row per issue the last check of a record's document found: a schema rule broken or a mapping assertion failed, held or not. A flow's Findings."
keywords:
  - osdu.RecordFinding
  - record finding table
  - findings
  - delivered with an invalid value
  - validation report mode
  - assertion reported
  - issues tab findings
related:
  - delivery-concept-database
  - delivery-concept-ledger
  - delivery-concept-record-lifecycle
  - delivery-table-record
  - delivery-table-record-event
sourceRefs:
  - osdu/src/SqlFlow.Delivery.Data/DeliveryEntities.cs
  - osdu/src/SqlFlow.Delivery.Data/DeliveryModel.Ledger.cs
  - osdu/src/SqlFlow.Delivery.Data/DeliveryEntities.Records.cs
  - osdu/src/SqlFlow.Delivery/Ledger/VerdictFindings.cs
  - osdu/src/SqlFlow.Delivery/Ledger/SqlServerLedgerBulk.cs
  - osdu/src/SqlFlow.Delivery/Ledger/SqlServerLedgerBulk.Findings.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Findings.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Background/RecordFindingBackfillService.cs
---

# osdu.RecordFinding: what the last check of a record's document found wrong with it, one row per issue

One row per issue the last check of a record's document found ([Findings](../concepts/record-lifecycle.md#findings)): a
rule of its schema the document breaks (a type, format, pattern, allowed value, length or range, a record it refers to
that is not found), or an assertion of its mapping a value of it fails, whether or not that held the record. A delivery in
the default `report` mode sends a document that breaks its schema, so this is where the ledger says what is wrong with a
record it delivered; a flow's Issues tab lists it under **Findings**.

A finding is named by its issue: what it says (where, the rule, and the message) with every part that names the record
replaced, hashed as a blocked record's issue is made from its error ([Issues](../concepts/record-lifecycle.md#issues)),
so records wrong in the same way share it whatever values they hold. A record keeps one row per issue, at most 200, and
its own message for each. The rows are replaced whenever a check of the record's document is applied: an issue found
again keeps its row and when it was first found, one no longer found is deleted, and one new is added. They are deleted
with the record, and moved with its ledger. The table holds one row per issue per record checked, and does not grow with
activity.

## Columns

| Column | Type | Null | What it holds |
| --- | --- | --- | --- |
| `PartitionId` | `smallint` | no | The partition the row belongs to, as [`osdu.LedgerPartition`](ledger-partition.md) numbers it: the first column of the key. |
| `FindingId` | `bigint` identity | no | The row's number within its partition, ever increasing: a check appends the findings the record does not hold already. |
| `FlowId` | `uniqueidentifier` | no | The ledger identity of the record's flow. |
| `DeliveryKey` | `uniqueidentifier` | no | The record's delivery key ([`osdu.Record`](record.md)). |
| `FindingHash` | `bigint` | no | The issue: the first eight bytes of the SHA-256 of what the finding says with every part that names the record replaced, written as 16 hexadecimal characters wherever it appears (the `finding` of the API, the GUI and `sqlflow records findings`). |
| `Kind` | `nvarchar(16)` | no | What found it: `invalid` for a rule of the schema, `assertion` for an assertion of the mapping ([Mapping assertions](../flow/mapping-assertions.md)). |
| `Property` | `nvarchar(1000)` | no | The property every record shares (`data.Curves[].CurveUnit`); empty for the document as a whole. |
| `Rule` | `nvarchar(200)` | no | The rule broken (a JSON Schema keyword, `reference`, `relationship`) or the assertion failed. |
| `Message` | `nvarchar(2000)` | no | What is wrong, as this record says it, redacted as a stored error is. |
| `FoundUtc` | `datetime2` | no | When the check that first found it on this record was made. |

## Keys and indexes

| Index | Columns | Kind | Filter | Includes | What it serves |
| --- | --- | --- | --- | --- | --- |
| `PK_RecordFinding` | `PartitionId`, `FindingId` | primary key | none | none | The rows in the order they were found, a partition's together: a check only appends. |
| `IX_RecordFinding_Record` | `PartitionId`, `FlowId`, `DeliveryKey`, `FindingHash` | unique | none | none | A record's findings, each issue once: what applying a check replaces them by, what deleting the record deletes, and each sample's own words. |
| `IX_RecordFinding_Issue` | `PartitionId`, `FlowId`, `FindingHash`, `FoundUtc`, `DeliveryKey` | index | none | none | A flow's findings by issue: counted with their records and when they were first and last found, an issue's records read in the order they were found (its samples, a Records listing narrowed to it). |

## Written and read by

- **Written** by the lease applying what a worker appended ([`osdu.RecordEvent`](record-event.md)): a completion of a try
  that checked its document carries what the check found (`FindingsJson`), and the same transaction that settles the
  record replaces its findings (`SqlServerLedgerBulk.cs`). The record keeps how many it has as
  [`osdu.Record.FindingCount`](record.md).
- **Written** by the control plane's backfill for a record checked before the ledger kept findings: it reads what the check
  found from the attempt that made it, in the background, a page of 500 a quarter of a second apart
  (`RecordFindingBackfillService.cs`, `OsduLedger.Findings.cs`).
- **Read** by a flow's Issues tab (**Findings**), `GET /api/v1/delivery/flows/{pipelineId}/findings`, a Records listing
  narrowed to one finding (`?finding=`), `sqlflow records findings` and the MCP server's `delivery_flow_issues`
  (`findings=true`).
- **Deleted** with the record (`SqlServerLedgerBulk.Purges.cs`), and **rewritten** by a ledger move
  (`OsduLedger.Moves.cs`), which puts the rows of an old ledger under the identity of the flow that replaced it or took it
  over ([Renaming a pipeline](../concepts/renaming-a-pipeline.md)).
