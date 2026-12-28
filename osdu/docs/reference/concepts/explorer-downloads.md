---
id: delivery-concept-explorer-downloads
title: "Downloading files and curves from the explorer"
type: concept
summary: "How the explorer downloads the file of a dataset record by a signed link, and the curves a DDMS holds for a record version as Parquet."
keywords:
  - download from osdu
  - download a file from osdu
  - download curves
  - download las file
  - dataset file download
  - dataset--File.Generic
  - signed url
  - downloadURL
  - ddms download
  - parquet download
  - trajectory stations download
  - OSDU_WELLBORE_DDMS_ROOT
related:
  - delivery-concept-explorer
  - delivery-concept-user-rights
  - delivery-concept-partitions
  - delivery-concept-environment-variables
  - delivery-concept-api
  - delivery-flow-ddms
sourceRefs:
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryExplorerEndpoints.Downloads.cs
  - osdu/src/SqlFlow.Delivery/Engine/Operations/ExploreOperation.cs
  - osdu/src/SqlFlow.Delivery/Engine/Operations/OperationFiles.cs
  - osdu/src/SqlFlow.Delivery/Engine/Operations/PartitionConnection.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/FileDownloads.cs
  - osdu/src/SqlFlow.Delivery/Engine/Assertions/WellboreBulk.cs
  - osdu/src/SqlFlow.Delivery/Engine/Assertions/WellboreCurves.cs
  - osdu/src/SqlFlow.Delivery/Engine/Search/ExplorerDownloads.cs
  - osdu/src/SqlFlow.Delivery/Storage/ParquetJoin.cs
  - osdu/gui/src/features/delivery/explorer/RecordDownloads.tsx
  - osdu/gui/src/features/delivery/explorer/explorerDownloads.ts
  - osdu/specs/core/file/openapi.yaml
  - osdu/specs/wellbore-ddms/openapi.json
---

# Downloading files and curves

A record in [the explorer](explorer.md) describes data that is kept beside it: a dataset record its file, a well log its
curves. Both download from the record.

| What | Where the button is | What you get |
| --- | --- | --- |
| The file of a dataset (`dataset--File.Generic` and the other `dataset--File` types) | **Download the file**, beside every value that names one (a well log's `Datasets`), and **Download file** on the dataset's own record | The file as it was uploaded (a LAS, a DLIS, a PDF) |
| The curves of a `WellLog` or a `PPFGDataset` | **Download curves**, on the record | One Parquet file, a column per curve |
| The stations of a `WellboreTrajectory`, the measurements of a `WellPressureTestRawMeasurement` | **Download stations**, **Download measurements** | One Parquet file, a column per property |

The curves button shows only on a record that has curves in the Wellbore DDMS, which links the record to them at
`data.ExtensionProperties.wdms.bulkURI`. The curves are those of the version in view, so an older version picked
downloads the curves it had. The record itself still downloads as JSON.

## A dataset's file

The control plane asks the File service for a link (`GET /api/file/v2/files/{id}/downloadURL`) that reads the one file
for five minutes, and the browser opens it: the file comes straight from the platform's storage and never through the
control plane, so its size does not matter here. Whoever holds the link can read the file until it ends, so it is never
written to a log.

A browser lets a page open another only soon after a click. Where the link took longer, a message with **Download** opens
it instead. The platform's storage names the file.

A file collection (`dataset--FileCollection`, such as a SEG-Y split over several files) is many files, and has no one
link: the explorer offers no download for it.

## Curves

The Wellbore DDMS answers only to a token, which the browser has none of, so the curves come through the control plane.
It asks the DDMS how many rows and columns the version holds, then:

- up to 4 million values (rows times columns), it reads them at once and hands on the Parquet file the DDMS wrote,
  unchanged;
- above that, it reads ranges of rows, four at a time, and joins them into one file, each range a row group. Every value is
  kept exactly as read. A column of whole numbers that has a gap in one range and none in another becomes one column of
  decimals, since the DDMS gives such a range decimals; a value that does not fit is refused, never rounded.

The file is complete before the browser gets any of it, so a read that fails halfway is an error message and never a
file cut short.

| Limit | Value | Why |
| --- | --- | --- |
| Values in one download | 50 million | It is read while a person waits. The message says how many the record holds. |
| Columns in one download | 3,000 | What the DDMS answers in one read (500 before OSDU M26, which the DDMS then refuses itself). |
| Size in VS Code | 256 MB | What a page there can save ([OSDU Delivery in VS Code](../guides/vscode.md)). |

A platform that serves the Wellbore DDMS somewhere else than `/api/os-wellbore-ddms` names the path in
`OSDU_WELLBORE_DDMS_ROOT`, set as the partition's other values are
([how the explorer reaches OSDU](explorer.md#how-it-reaches-osdu)). It is a path under `OSDU_URL`, never another host.

## Who may download

Whoever may use the explorer: both routes need the `operate` scope. They read OSDU as the explorer's other reads do, with
the partition's client, or with [your own rights](user-rights.md) where the deployment reads OSDU that way, so there OSDU
gives you only the files and curves your entitlements allow.

The control plane's log says who was given which: `<person> was given a link to the file of <id>.` and `<person>
downloaded the curves of version <version> of <id>, <n> bytes.` The MCP server offers neither route.

## The API

| Route | Group | What it does |
| --- | --- | --- |
| `POST /api/v1/delivery/explorer/file` | operate | A link that downloads the file of the dataset record `targetId`: its `url` and when it ends (`expiresUtc`). |
| `GET /api/v1/delivery/explorer/curves?targetId=&version=` | operate | The curves of one `version` of a record, as `application/x-parquet`. |

Both take `?partition=`, as the explorer's other routes do, and are answered `Cache-Control: no-store`. A `targetId` of
another type, or curves asked with no `version`, answer 400. A file the File service does not hold, a version with no
curves, and curves past a limit answer 422 with why; OSDU refusing or not answering is 502 or 504.
