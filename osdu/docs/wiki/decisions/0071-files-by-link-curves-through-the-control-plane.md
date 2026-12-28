---
id: delivery-wiki-0071-files-by-link-curves-through-the-control-plane
title: "Decision 0071: the explorer downloads a dataset's file by a signed link and a record's curves through the control plane"
type: decision
summary: "Why a dataset's file is opened from a link OSDU signs while curves pass through the control plane, why curves are always of a version, and what bounds them."
keywords:
  - download files
  - download curves
  - signed link
  - explorer reads a ddms
  - file service or dataset service
  - curves as parquet
  - download limit
updated: 2026-12-28
sourceRefs:
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryExplorerEndpoints.Downloads.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/FileDownloads.cs
  - osdu/src/SqlFlow.Delivery/Engine/Assertions/WellboreCurves.cs
  - osdu/src/SqlFlow.Delivery/Storage/ParquetJoin.cs
referenceRefs:
  - delivery-concept-explorer-downloads
  - delivery-concept-explorer
  - delivery-concept-user-rights
related:
  - delivery-wiki-pattern-catalog
---
# 0071: The explorer downloads a dataset's file by a signed link, and a record's curves through the control plane

Status: accepted. Documented in [downloading files and curves](../../reference/concepts/explorer-downloads.md).

The human's words: "OSDU explorer does not give an option to download the curve files. It only gives url. Can you check if
we can provide a download link to ddms files as wells as dataset files?"

## The problem

The explorer showed a well log's datasets as ids and its curves not at all: it read search, storage and schema, and by its
own page never a DDMS. The data a person looks a record up for was one step out of reach.

## The decision

- **A file by link, curves by relay.** OSDU signs a link to a dataset's file that a browser can open with no token, so the
  file goes from the platform's storage to the person, whatever its size, and the control plane carries none of it. The
  Wellbore DDMS signs nothing: its curves are read with a token, which the browser is not given, so they pass through.
- **The File service signs, for either service's records.** By the pinned contract it reads a dataset record's file place
  and its name, where the Dataset service's retrieval instructions differ by provider. Its link lasts an hour unless told
  otherwise; five minutes is enough to open it.
- **Curves of a version, never of the latest.** A download is of what the person is looking at. A version's curves never
  change either, so ranges read one after another are of the same curves.
- **Parquet as the DDMS wrote it.** One read is handed on byte for byte. Ranges are joined with every value kept exactly,
  or the download fails and names the column: a file a person takes away has nothing beside it to say it was altered.
- **Whole before it is sent.** The file is finished on the control plane's disk first, so a refusal halfway is a message.
  That is also why there is a bound on values: a person waits, and so does every proxy on the way.
- **Open to whoever may use the explorer.** That was the proposal the human answered by asking for the change. The log names
  each download by person and record id, and never holds the link.

## What was rejected

- **Sending files through the control plane as well,** for one mechanism instead of two: a file has no bound on its size,
  and OSDU offers the link.
- **CSV beside Parquet.** Nobody has asked for it, and it loses the columns' types.
- **File collections, seismic and the other DDMSs.** Each has another protocol and many files to a record; they are left
  for when somebody needs one.
