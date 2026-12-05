---
id: delivery-concept-content-verification
title: "Content verification: reading back what a delivery sent, the record and the data beside it, and naming what differs"
type: concept
summary: "A verify with content reads back each record and its DDMS data (bulk, objects, files, tables) and compares them with what was sent."
keywords:
  - content verification
  - content check
  - read back
  - verify content
  - bulk digest
  - table digest
  - xml digest
  - lastverifydetail
  - drifted
  - content differs
  - wellbore ddms bulk
  - rafs content
  - seismic store objects
  - etp arrays
  - download-connection-string
related:
  - delivery-concept-protocols
  - delivery-flow-delivery
  - delivery-flow-routes
  - delivery-flow-ddms
  - delivery-flow-ddms-services
  - delivery-cli-run
  - delivery-cli-records
  - delivery-concept-ledger
  - delivery-concept-change-detection
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Protocols/ContentCheck.cs
  - osdu/src/SqlFlow.Delivery/Protocols/IDeliveryProtocol.cs
  - osdu/src/SqlFlow.Delivery/Engine/Verify/Verifier.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/HeldDocument.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/OwnedContent.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/OsduRecordProtocol.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/OsduDdmsProtocol.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/Ddms/IDdmsShape.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/Ddms/WellboreDdmsV3Shape.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/Ddms/RafsShape.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/Ddms/SeismicStoreShape.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/Ddms/SeismicObjectStores.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/OsduEtpProtocol.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/Etp/EtpContent.cs
  - osdu/src/SqlFlow.Delivery/Hashing/TableDigest.cs
  - osdu/src/SqlFlow.Delivery/Hashing/XmlDigest.cs
  - osdu/src/SqlFlow.Delivery/Storage/TableDigests.cs
  - osdu/src/SqlFlow.Delivery/Planning/RenderPaths.cs
  - osdu/src/SqlFlow.Delivery/Engine/DeliveryRunPayload.cs
  - osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Verify.cs
  - osdu/src/SqlFlow.Delivery.Data/DeliveryEntities.Records.cs
---

# Content verification: reading back what a delivery sent

A verify compares the version OSDU holds of each delivered record with the version the ledger recorded
([verify](../flow/delivery.md#verify)). That finds a record someone else wrote after the delivery, or one that is gone. It
cannot find a record the target holds at the version the delivery made but not as it was sent: a property the service
dropped or rewrote on the way in, bulk data that landed short or with other values, an object or a file that changed in
the store behind the record. A **content check** reads all of it back and compares it with what was sent.

## Asking for it

| How | What it checks |
| --- | --- |
| `sqlflow run <flow.yaml> --operation verify --payload '{"content":true}'` | Every delivered record the verify reads (5,000 a run, those not verified in the last 24 hours unless `force`). |
| `--payload '{"content":true,"recordKeys":[...],"force":true}'` | The records named. |
| **Verify** on a record's page (`POST /records/{flowId}/{key}/verify`) | That one record, always with its content. |
| A schedule whose run payload carries `content` | What a scheduled verify reads, with its content. |

`content` is taken by the `verify` operation alone; any other run refuses it
(`payload content does not apply to the deliver operation: only a verify reads content back; ...`). A content check runs
for a record whose version matched: one that drifted or is missing is reported so already.

## What is compared

Every check has two halves: the record's **document**, and the **content beside it** the route delivered.

**The document.** The record OSDU holds is read as a client writes it (the envelope, the legal tags and countries,
`data`; what Storage adds, the version, the create and modify stamps and the legal status, left out) and compared path by
path with the paths the ledger keeps of the document the last delivery sent (`osdu.Record.RenderPaths`: each path with a
hash of its value, never the value). Not a difference:

- the paths the target or the route writes itself: the data keys a flow carries forward (`preserveDataKeys`, and those
  External Data Services writes), a DDMS's own keys (below);
- an optional block (`ancestry`, `meta`, `tags`) that holds nothing, which a client may send and a store may drop;
- a path the target added. A writer after the delivery shows in the version; what a service adds as it stores a record is
  its own.

A path sent and not held, or held with another value, is a difference.

**The content beside it**, by route:

| Route | Read back | Compared with | Left out of the document |
| --- | --- | --- | --- |
| `storage` | the record | its document | the keys carried forward |
| `ddms`, Wellbore DDMS | the record, and on a bulk collection the bulk data (`GET {collection}/{id}/data`, as parquet) | the digest of the chunks the delivery sent (`bulk.digest`) | `data.ExtensionProperties.wdms`, `data.DDMSDatasets` |
| `ddms`, RAFS | the record, and each content table (`GET .../data/{type}/{content id}`, the content id its URN gave the delivery, `content.<type>.contentId`, in the form it was sent in) | the digest of each table sent (`content.<type>.digest`), on the columns sent | `data.DDMSDatasets` |
| `ddms`, Seismic Store | the record; the dataset as Seismic Store describes it; its objects, downloaded with the service's read credential (`download-connection-string`) | the size, object count and MD5 the upload recorded (`seismicStore.size`, `.objects`, `.md5`) | `DatasetProperties.FileCollectionPath`, `DatasetProperties.FileSourceInfos` |
| `etp` | the object (`GetDataObjects`) and each array (`GetDataArrays`, or `GetDataSubarrays` in slices along the first dimension when one message would not hold it) | the digest of the XML sent (`etp.digest`) and of each array's values (`etp.arrays`) | the record has no OSDU document: the object is its XML |
| `fileAndDdms`, `manifestAndDdms` | as the DDMS | as the DDMS | as the DDMS; the files registered beside the record are not read back, and the check says so |

Every other route (`file`, `dataset`, `manifest`, `workflow`, `dspdm`) reads nothing back, and its check says
`content not checked: the <route> route does not read its content back`; so does a DDMS of the Well Delivery, historian
or Reservoir Management shape (`... does not read back the content a DDMS of the wellDeliveryV1 shape keeps`), whose
services add or rewrite keys a reading cannot tell from a change. Never a match.

## The digests

A delivery records, in the record's target state, a digest of the content it sent, so a check needs neither the source
files (which may be cleaned up by then) nor a copy kept in the ledger:

- **A table** (Wellbore DDMS bulk data, a RAFS table, an ETP array): for each column its name, its row count and a 64-bit
  XXH3 hash of its values in row order, each value hashed as what it is (a number as the double it is, a text as its
  UTF-8, a time as its UTC ticks, nothing as nothing). The same values digest the same whether they come as parquet,
  pandas' split JSON or a JSON array of rows, and in whatever column order. A number a target widens (an int32 kept as an
  int64) is the same value; one it narrows or rounds (a float64 kept as a float32) is not. About thirty bytes a column.
- **An XML object**: the SHA-256 of what it says, not how its text is laid out. Element and attribute names by their
  namespace, attributes in any order, prefixes and line ends and indentation left out; the Reservoir DDMS hands an object
  back with its own line ends.
- **A Seismic Store file**: its MD5 and size, recorded by the upload for a dataset of one file. A dataset of several files
  is compared by its objects and their total size, and says its bytes were not compared.

A record delivered before its route recorded digests is compared by its document alone until its next delivery; the
check names each part it could not compare and why (`bulk: the record's delivery recorded no digest of the bulk data it
sent (...)`).

## What the ledger keeps

| Found | Outcome | `LastVerifyDetail` |
| --- | --- | --- |
| Everything compared holds as sent | `match` | `content as sent (document, bulk)` |
| Something differs | `drifted` | `content differs from what was sent: document: data.Name held with another value than sent; bulk: column GR: its 1200 value(s) differ from those sent` |
| Nothing could be compared | `match` (the version matched) | `content not checked: it could not be read back (HTTP 503 ...)` |

The detail names paths, columns, arrays, objects and byte counts, never a value, so a restricted record's content does
not leak through the ledger ([`osdu.Record`](../tables/record.md)); at most twenty differences are listed and the rest
counted. A `drifted` record is reconciled like any other with `verify.reconcile`: its next deliver run sends it again. A
verify without `content` clears the detail its last check left. The run's result counts the records whose content it
compared (`contentCompared`), those that differ (`contentDiffers`, among `drifted`) and those it could not compare
(`contentNotCompared`). `sqlflow records show` prints the detail on its `verified` line, `--json` as `lastVerifyDetail`,
and the GUI on the verify badge and on the record's journey.

## What it costs

A content check downloads what it compares: a log's whole bulk data, every table, every object of a dataset, every
array. Each read is capped by the flow's response ceiling (`reliability.maxResponseBytes`), and a part larger than that
is reported not compared, with the reason. So ask for it by record (`recordKeys`), by a small `maxRecords`, or on a
schedule sized to what the target can serve. A read the target refuses, or one that fails, leaves the record's version
match standing and says its content was not compared.

## See also

- [Delivery flow: verify](../flow/delivery.md#verify)
- [How a delivery runs on any route](protocols.md)
- [DDMSs a delivery reaches](../flow/ddms.md) and [DDMS shapes and services](../flow/ddms-services.md)
- [sqlflow run](../cli/run.md) and [sqlflow records](../cli/records.md)
- [The ledger](ledger.md)
