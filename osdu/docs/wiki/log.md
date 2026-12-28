# Wiki log

Append-only, chronological. Newest entries go at the bottom. Every entry starts with the same
prefix so the log stays greppable:

```
grep "^## \[" osdu/docs/wiki/log.md | tail -5
```

Entry format, enforced by SQLFlow's [lint_wiki.py](../../../sqlflow/docs/wiki/lint_wiki.py):

```
## [YYYY-MM-DD] <ingest|query|lint> | <short title>
```

## [2026-10-21] ingest | Wiki instantiated from SQLFlow's internals wiki

Source: SQLFlow's wiki (`sqlflow/docs/wiki/`: its index, its log, `lint_wiki.py`, and the "Internals Wiki"
section of `sqlflow/CLAUDE.md`).

Established the same three layers for OSDU Delivery: raw sources are the code under `osdu/` with the vendored
`sqlflow/` it builds on, the git history, the sample estate under `osdu/samples/`, and the production estate's
metadata repository; the wiki is `osdu/docs/wiki/`; the schema is the "OSDU Wiki" section of `CLAUDE.md`. Two
conventions differ from SQLFlow's, both because one MCP index holds both wikis: an id is `delivery-wiki-` plus the
filename stem, so no page collides with SQLFlow's `wiki-` pages, and `referenceRefs` and `related` may name
SQLFlow's pages as well as this corpus's. SQLFlow's `lint_wiki.py` lints this wiki through the options a product's
wiki takes (`--wiki`, `--root`, `--manifest`, `--id-prefix`, `--known`), so there is one linter, as there is one
manifest builder.

Moved the seventeen decision records from `osdu/docs/decisions/` into [decisions/](decisions/0001-delivery-grain.md),
keeping their numbered filenames, and folded their README's framing and open questions into
[index.md](index.md). The reference page ids each record listed moved from `related` to `referenceRefs`, `related`
names the records each one links to, and `updated` is the date of each record's last change. Moved the pattern
catalog from the reference guides into [maps/pattern-catalog.md](maps/pattern-catalog.md), where SQLFlow keeps its
own; its rows still point at reference pages until the patterns are ingested.

## [2026-10-21] ingest | Template folders, decision 0018

Source: the change that moves templates into repository template folders: the code under
`osdu/src/SqlFlow.Delivery/Templates/` (`TemplateFolders.cs`, `TemplateChain.cs`, `TemplateSource.cs`), the catalog side
(`osdu/src/SqlFlow.Delivery/Catalog/SyncedTemplates.cs`, `DeliveryCatalogSync.cs`), and the reference pages it rewrote
([templates](../reference/concepts/templates.md), [sqlflow template](../reference/cli/template.md),
[osdu.RepositoryTemplate](../reference/tables/repository-template.md)).

Wrote [0018](decisions/0018-template-folders.md): why a repository's template folders settle the template each document
fills (a working copy can be read and checked in VS Code, a template of one's own is used as committed, and each project
of a repository keeps its own versions), why the saved templates stay a library of their own that no repository document
reads, with each file's copy kept on its row instead, and why a template path in each document, or mirroring the
repositories' templates into the library, was not taken. Amended [0003](decisions/0003-rendering-location.md),
[0009](decisions/0009-searched-references.md), [0010](decisions/0010-assertion-flows-read-only.md),
[0011](decisions/0011-dimension-flows.md) and [0016](decisions/0016-osdu-order.md) with a note each saying what 0018
changes in them, since each named the saved template as what a document is read against. In the
[pattern catalog](maps/pattern-catalog.md), the rows on starting a mapping, on `template.version` and on lineage's
missing cache reads now name template folders, and two rows were added: two projects of one repository filling different
versions of one kind, and a kind of one's own. Indexed 0018.

## [2026-10-22] ingest | Templates read from repository files, decision 0018 rewritten

Source: the change that makes templates purely repository based: the catalog side
(`osdu/src/SqlFlow.Delivery/Catalog/RepositoryTemplates.cs`, `RepositoryFolders.cs`, `SyncedTemplates.cs`), the
template routes (`osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryTemplateEndpoints.cs`), the Templates page
(`osdu/gui/src/features/delivery/TemplatesPage.tsx`, `TemplatesBrowseTab.tsx`), the migration that drops the library and
the copies, and the reference pages it rewrote ([templates](../reference/concepts/templates.md),
[sqlflow template](../reference/cli/template.md), [osdu.RepositoryTemplate](../reference/tables/repository-template.md)).

Rewrote [0018](decisions/0018-template-folders.md): the repository is the only place a template lives, the sync keeps an
index of the files and no copy, and every reader (the GUI and the MCP tools included) reads the file from the folder the
repository was synced into. Recorded the library of saved templates, and the copy on each file's row, as an alternative
built and taken back before release, with why: a second path to the same template that could disagree with the
repository. Its consequences now name the upgrade (module schema 1.54.0 drops both), the command line's `template` verb
without a database, the gate calling a record `unverified` once no folder holds its version, and the builder proposing
the mapping alone. Updated the notes in [0003](decisions/0003-rendering-location.md) and
[0016](decisions/0016-osdu-order.md) that named the saved templates and the copies, the
[pattern catalog](maps/pattern-catalog.md) row on starting a mapping (download on Browse OSDU, then sync), and the index
line of 0018.

## [2026-10-22] ingest | Linked templates and $parent, decision 0019

Source: the change that links a custom template to its canonical kind and lets its records read their parent: the link
(`osdu/src/SqlFlow.Delivery/Templates/TemplateParent.cs`), the `$parent` node and its render
(`osdu/src/SqlFlow.Delivery/Documents/MappingMapper.Record.cs`, `osdu/src/SqlFlow.Delivery/Rendering/EntryValues.cs`), the
storage read of parents (`osdu/src/SqlFlow.Delivery/Engine/OsduRecordSearch.cs`), the ledger's columns and the landing
hook (`osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Parents.cs`), the end to end suite
(`osdu/tests/SqlFlow.Delivery.Tests/ParentDeliveryTests.cs`), and the reference pages it added and changed
([mapping $parent](../reference/flow/mapping-parent.md), [templates](../reference/concepts/templates.md#linked-templates)).

Added [0019](decisions/0019-linked-templates.md): why the link is the template's (OSDU's own key) while the mapping says
what to take, why the parent is the same minted id in the canonical namespace, why it is read from storage by id as the
record renders rather than searched for or copied from the canonical flow, why a missing parent holds the record, and
what a landing parent does to the records reading it. Added a [pattern catalog](maps/pattern-catalog.md) row for a custom
copy of a canonical kind that needs the canonical record's DDMS references. Indexed 0019.

## [2026-10-22] ingest | The explorer's own partition connection, decision 0020

Source: the change that has the explorer read a partition through the partition's own connection rather than a delivery
flow's: the connection (`osdu/src/SqlFlow.Delivery/Engine/Operations/PartitionConnection.cs`), the operation reading
through a target made from a partition or a flow (`osdu/src/SqlFlow.Delivery/Engine/Operations/ExploreOperation.cs`,
`osdu/src/SqlFlow.Delivery/Engine/Operations/TargetClients.cs`), the control plane settling the partition and its values
(`osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryExplorerEndpoints.cs`), the five values the deployment templates and
the local setup already write, and the reference pages it changed ([the explorer](../reference/concepts/explorer.md#how-it-reaches-osdu),
[partitions](../reference/concepts/partitions.md#configured-partitions)).

Added [0020](decisions/0020-explorer-partition-connection.md): why borrowing a flow's connection made a view of OSDU
depend on the catalog (no search before a flow exists, credentials that moved with the flows), why the partition's
configured platform and client are the way in, why a record page's check stays on the record's own flow, and why the
explorer has no connection setting of its own. Indexed 0020.

## [2026-10-22] ingest | Adopting a record OSDU already holds, decision 0021

Source: the change that lets an operator adopt the record OSDU already holds at the id a held record's business key makes:
the hold keeping the id and version (`osdu/src/SqlFlow.Delivery/Engine/Intake/SubmissionIntake.cs`), the adoption
(`osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Adoptions.cs`, migration `RecordOccupiedTargetId`), the storage route's
content hash on every write, its reading of skipped versions and its restore of a skipped soft-deleted record
(`osdu/src/SqlFlow.Delivery/Engine/Protocols/OsduRecordProtocol.cs`, `OwnedContent.cs`), and the reference pages it
changed ([record lifecycle](../reference/concepts/record-lifecycle.md#adopting-a-record-osdu-already-holds),
[routes](../reference/flow/routes.md#storage), [sqlflow records adopt](../reference/cli/records.md#records-adopt)).

Added [0021](decisions/0021-adopting-occupied-records.md): why the id an ingestion row makes is its business key whoever
renders it, why a record OSDU holds there was held with no way forward when the delivery itself had written it, why an
operator adopts it and the adoption claims the id at once, and what two instances linked to one record need of the
storage route. Indexed 0021.

## [2026-10-22] ingest | Adoption in a batch, taken over by the next run, decision 0021 revised

Source: the change that makes adoption a batch operation asked of a ledger's held records and carried out by the flow's
next run: the request (`osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Adoptions.cs`,
`osdu/src/SqlFlow.Delivery/Ledger/SqlServerLedgerBulk.Adoptions.cs`, migration `RecordAdoptRequested`), the one test of what
can be adopted, old holds included (`osdu/src/SqlFlow.Delivery/Ledger/OccupiedHolds.cs`), the intake taking asked records
over (`osdu/src/SqlFlow.Delivery/Engine/Intake/SubmissionIntake.cs`), the whole-source route
(`osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.cs`), and the reference pages it changed
([record lifecycle](../reference/concepts/record-lifecycle.md#adopting-a-record-osdu-already-holds),
[the GUI](../reference/concepts/gui.md), [the API](../reference/concepts/api.md),
[sqlflow records adopt](../reference/cli/records.md#records-adopt)). Discussed with the human: holds made before the hold
kept the id must be adoptable without rewriting stored records, and thousands of records cannot be adopted one by one.

Revised [0021](decisions/0021-adopting-occupied-records.md): adoption is asked of every record of a source at once and the
next run claims each id at the version OSDU holds then; claiming at the click moved to Rejected, with why (old holds carry
no id, the held version goes stale, the scale). Amended [0002](decisions/0002-client-supplied-ids.md) to match.
Re-indexed 0021.

## [2026-10-23] ingest | Removal flows, decision 0022

Source: the change that adds the removal flow kind: its document and loader (`osdu/src/SqlFlow.Delivery/Documents/RemovalFlowKind.cs`,
`RemovalDocumentMapper.cs`), the run (`osdu/src/SqlFlow.Delivery/Engine/Removals/RemovalRunner.cs`), the key read through
SQLFlow's readers (`RemovalKeySources.cs`), the comparison and the deletions table (`osdu/src/SqlFlow.Delivery/Ledger/SqlServerLedgerBulk.Removal.cs`,
migration `RemovalFlows`), the take-out through the delivery flow's removal path (`osdu/src/SqlFlow.Delivery/Engine/FlowRuntime.SourceRemoval.cs`),
the plan's skip of removed keys (`osdu/src/SqlFlow.Delivery/Engine/Planning/Planner.cs`), and the reference pages it adds
and changes ([removal flow](../reference/flow/removal.md), [sqlflow removal](../reference/cli/removal.md),
[removal and reversal](../reference/concepts/removal-and-reversal.md#records-the-source-no-longer-holds)). Discussed with the
human: a flow kind of its own on its own schedule, keys read from the source with a removed-keys list as a native part,
staging built in, a full key read with an incremental take-out, and the deletions a table of the delivery ledger written
whichever pipeline maintains the records.

Added [0022](decisions/0022-removal-flows.md): why a removal flow reads the source's keys whole, why `matchKeys`, an
operation of the delivery flow, the ingestion table, a per-run candidate table and a ledger of its own were rejected, and
what the guard and the lift are for. Indexed 0022.

## [2026-10-23] ingest | Child links and $child, decision 0023

Source: the change that lets a canonical record link the custom records of the templates linked to its kind: the
`$child` node and its render (`osdu/src/SqlFlow.Delivery/Documents/MappingMapper.Record.cs`,
`osdu/src/SqlFlow.Delivery/Rendering/EntryValues.cs`), the storage look-up of children beside parents
(`osdu/src/SqlFlow.Delivery/Engine/OsduRecordSearch.cs`), the ledger's `ChildLinkKey` and the landing hook
(`osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Children.cs`, migration `RecordChildLinks`), the end to end suite
(`osdu/tests/SqlFlow.Delivery.Tests/ChildDeliveryTests.cs`), and the reference pages it added and changed
([mapping $child](../reference/flow/mapping-child.md), [templates](../reference/concepts/templates.md#linked-templates)).
Discussed with the human: optional, written only where the template has room and the mapping says; the canonical schema
never changed, so the link goes in `ExtensionProperties` or a tag; links made as the record renders, before its hash, so
the first delivery has none and the delivery after the child lands carries it.

Added [0023](decisions/0023-child-links.md): why the mapping says where and the custom template's link says which kinds,
why the child is looked up in storage rather than assumed from the key, why `LineageAssertions`, `Artefacts`, a property
in the canonical template, a hold and a lineage edge were rejected, and why the ledger finds the records to plan again by
the unique segment they share with their children rather than by the child's `ParentId`. Added a
[pattern catalog](maps/pattern-catalog.md) row for linking a canonical record to its custom record. Indexed 0023.

## [2026-10-23] ingest | Linked canonical and custom records, the first pattern page

Source: the production estate's well log folder after the canonical WellLog mapping linked its custom records
(`$child` in a property of `ExtensionProperties`), which the human ran and confirmed linking both ways, and the guide
added beside it ([linked records](../reference/guides/linked-records.md)). Discussed with the human: the pattern has to be
findable by the MCP server, with the code each piece needs.

Added the wiki's first pattern page, [a custom record beside its canonical record, linked both ways](patterns/linked-canonical-and-custom-records.md):
the problem, the shape, why it is this shape, what to watch for, and the estate folder that runs it, described by what it
delivers. The guide carries the code (the custom template, both mappings, both flows, the checks, what each run does).
Pointed the pattern catalog's two rows, 0019 and 0023 at it, and the `$parent`, `$child`, templates and writing-a-mapping
pages at the guide. The MCP server's instructions name the guide beside the mapping tools, and its templates tool says a
template's detail lists its children. Indexed the page under a new Patterns heading.

## [2026-10-23] ingest | Several values of a scope parameter, decision 0024

Source: the change that lets a run give a scope parameter several values: SQLFlow's run values
(`sqlflow/src/SqlFlow.Core/Runs/RunValueList.cs`, `RunValuesJsonConverter.cs`, `RunParameters.cs`, the schedule's
`values` in `sqlflow/src/SqlFlow.Yaml/YamlRunValues.cs`, the GUI's `RunValue`), and the module's use of them: which
parameters take several (`osdu/src/SqlFlow.Delivery/Documents/MappingCatalog.cs`, `DeliveryRunPayload.cs`), the `IN` read
(`osdu/src/SqlFlow.Delivery/Source/IngestionSql.cs`), the watermark guard (`Engine/Intake/SubmissionIntake.cs`), the
removal's comparison (`Ledger/SqlServerLedgerBulk.Removal.cs`), the scope field
(`osdu/gui/src/features/delivery/ScopeParameterFields.tsx`), and the reference pages it changed ([several values of a
scope parameter](../reference/flow/delivery.md#several-values-of-a-scope-parameter), [removal](../reference/flow/removal.md#what-a-run-finds)).
Discussed with the human: of keeping one value per run, dropping the scope, and taking several values, the last, made in
SQLFlow as a general improvement and extended by the module.

Added [0024](decisions/0024-scope-value-lists.md): why the list travels as JSON array text in the map every kind reads,
why only a scope parameter takes one, why the set is one scope with one watermark and per-value watermarks were rejected,
why the work root joins the values and a payload root refuses them, why a removal compares by subset rather than by
equality or membership, and why `--set` repeated gives a list. Indexed 0024.

## [2026-10-23] ingest | Parallelism and default fan-out, decision 0025

Source: a delivery of about 5,000 records the human watched run on one worker of an autoscaled pool, the scale rule
(`osdu/deploy/terraform/modules/worker/main.tf`) and the replica target it reads (`sqlflow/src/SqlFlow.Catalog/ScaleTargetStore.cs`),
and the change that followed: the `parallelism` block (`osdu/src/SqlFlow.Delivery/Model/FlowDefinition.cs`,
`Documents/DeliveryDocumentLoader.cs`), the fan-out in `Engine/FlowRuntime.cs`, the rate share
(`Engine/DeliveryRunPayload.cs`, `Engine/TargetConnection.cs`, `Http/RateLimiter.cs`), the batch numbering of a share
planned again (`Engine/Intake/SubmissionIntake.cs`) and the check of a document read by its range
(`Engine/Worker/DeliveryWorker.cs`), with SQLFlow's fan-out cancel and rejoin (`sqlflow/src/SqlFlow.Catalog/RunQueueStore.cs`).
Discussed with the human: the block's name (fan-out is load balancing, not reliability), splitting it rather than
renaming it whole, and fan-out on by default.

Added [0025](decisions/0025-parallelism-and-default-fan-out.md): why parallelism is a block of its own and the old keys
are refused by name, why each kind takes only what it uses, why fan-out is on by default and bounded by the queued
batches, how a coordinating run stops members no node starts (at once for the drain, after a grace for the intake) and
why stopping single members was left to SQLFlow's group cancel, why the rate limit is shared, and the batch file rewrite
found on the way. Brought [0006](decisions/0006-work-batches.md) and the pattern catalog's spread-over-nodes row to the
new keys. Indexed 0025.

## [2026-10-23] ingest | A fan-out needs a work location every node reaches, decision 0025 amended

Source: the human's question whether the estate's flows would scale out unchanged, and the code it sent me to: how a
work location resolves (`osdu/src/SqlFlow.Delivery/Documents/MappingCatalog.cs`, `ResolvePath`), where a node puts the
copy of the repository it runs a flow from (`sqlflow/src/SqlFlow.Node/RunWorker.cs`, the version cache under the node's
temp folder), and the estate's flows, which write their work to `../.work`. Each worker has a disk of its own, so a
member on another node would miss the batches the coordinating run wrote.

Amended [0025](decisions/0025-parallelism-and-default-fan-out.md): a delivery fans out only when its `source.work` is a
storage URI or an absolute path, a relative one keeps it on one run and its trace says why, and rebasing relative work
folders onto a deployment's storage root is named as the way to let unchanged flows fan out, not done here.

## [2026-10-23] ingest | The work location names the deployment's storage, decision 0025 amended

Source: the human's dev pool, where one delivery ran on one of three workers because its `source.work` was
`../.work`, and the deployment's storage reference every run is handed (`LANDING_URL`, `osdu/deploy/terraform/variables.tf`,
`osdu/deploy/bicep/main.bicep`) with SQLFlow's rule for a location that names one
(`sqlflow/src/SqlFlow.Core/Engine/SourceLocations.cs`). The human's aim, in their words: start several nodes within
one execution, not run many pipelines.

Amended [0025](decisions/0025-parallelism-and-default-fan-out.md): `source.work` may open with a reference the run
resolves, so a flow writes its work batches to `${env:LANDING_URL}/.work/...` and fans out on every deployment
unchanged, in place of the rebasing it had named as the way.

## [2026-10-23] ingest | One database connection, decision 0026

Source: a colleague's deployment of three database connections, two of them to the one metadata database, and the code
the human sent me to: the module's database declaration (`osdu/src/SqlFlow.Delivery/Hosting/OsduModuleDatabase.cs`),
how each host resolved it (`DeliveryControlPlaneModule.cs`, `DeliveryCliModule.cs`, the local worker launcher), the
repository sync's two paths (`osdu/src/SqlFlow.Delivery/Catalog/DeliveryCatalogSync.cs`), SQLFlow's node, which has no
catalog connection (`sqlflow/src/SqlFlow.Catalog/Modules/ModuleDatabaseConnections.cs`), and the deployments' second
secret and variable (`osdu/deploy/terraform/main.tf`, `osdu/deploy/bicep/main.bicep`, the compose, Kubernetes and Radix
layouts). The human, in their words: there is just one catalog database, no need for duplicate connections, consolidate
every hard-coded lookup of it, and the control plane needs access to the osdu schema, which OSDU Delivery requires
though SQLFlow does not.

Added [0026](decisions/0026-one-database-connection.md): why the `osdu` schema lives in the catalog's database and every
host reaches it through the catalog's connection, a node through `SQLFLOW_CATALOG_DB`; why `SQLFLOW_OSDU_DB`,
`Osdu:Database:Connection` and `osdu_database_name` are refused rather than ignored; why the control plane owns the
schema; and why a database of the module's own was dropped. Brought the pattern catalog's nodes-in-a-customer-network
row to the variable. Indexed 0026.

## [2026-10-23] ingest | A fan-out is the flow queued once per share, decision 0025 amended

Source: the human's review of the two-stage fan-out and of the shared work folder built for it: one pipeline
execution is split into sub-executions of the same pipeline, each with its filter, and nothing passes between them.
Read with SQLFlow's run fan-out (`sqlflow/src/SqlFlow.Orchestration/IRunFanOut.cs`) and its export segments
(`sqlflow/src/SqlFlow.SqlServer/Export/ExportSegmentPlanner.cs`), which the human asked to reuse where they fit.

Amended [0025](decisions/0025-parallelism-and-default-fan-out.md): each run of a fan-out delivers its own share of the
key slices from its own node, on SQLFlow's run fan-out, in place of intake and drain members over a shared work folder;
the export's segment planner was looked at for the cut and not taken. [0006](decisions/0006-work-batches.md) says the
same.

## [2026-10-23] ingest | The local check names a retired module connection, decision 0026 amended

Source: the human's `dev.bat` run on their other computer after decision 0026 landed: the check said ready, the
migration failed with `SQLFLOW_OSDU_DB is no longer a setting`, and the control plane then stopped on the same refusal,
because their `.sqlflow/env` still named it. The check (`osdu/src/SqlFlow.Delivery.Setup/DevReadiness.cs`) had listed
the name among the file's extra settings and gone on.

Amended [0026](decisions/0026-one-database-connection.md): a retired setting in the file or the terminal is an error of
the check, so the launcher stops before it starts anything, with a fix that says whether the value names the catalog's
own database.

## [2026-10-23] ingest | A host ignores a retired module connection, decision 0026 amended

Source: the human, after the refusal stopped their `dev.bat`: an environment variable the application does not use
should do no harm, a deployed application's environment cannot always be changed, so it has to be handled
gracefully, and the old variable is to be ignored rather than used or expected to be gone. The code that read it:
the hosts' refusal (`osdu/src/SqlFlow.Delivery/Hosting/OsduModuleDatabase.cs`, called from
`DeliveryControlPlaneModule.cs` and `DeliveryCliModule.cs`), the local check's error
(`osdu/src/SqlFlow.Delivery.Setup/DevReadiness.cs`), and the deployments' `osdu_database_name` and `osduDatabaseName`.

Amended [0026](decisions/0026-one-database-connection.md): the retired settings are ignored, by the hosts, the local
check and the deployments; refusing them, and reading the old variable as a node's fallback, are recorded as rejected,
with what the refusal had guarded and where that case now sits.

## [2026-10-24] ingest | A node reads the old variable when it lacks the new one, decision 0026 amended

Source: the dev workers deployed from the fork, which crash-looped on the latest code: their settings, deployed by an
administrator, give `SQLFLOW_OSDU_DB` and not `SQLFLOW_CATALOG_DB`, and the human cannot change them. The human asked
for the worker to support both names, in the C# code alone, as a temporary workaround. The code:
`osdu/src/SqlFlow.Delivery/Hosting/OsduModuleDatabase.cs` (`CreateForNode`) and
`osdu/src/SqlFlow.Delivery.Cli/DeliveryCliModule.cs`.

Amended [0026](decisions/0026-one-database-connection.md): the node's fallback moved from the rejected alternatives
into the decision, with why it was first rejected and what changed.

## [2026-10-24] ingest | A delivery is spread over nodes, a part per node, decision 0025 amended

Source: the human's dev pool after the slice runs landed, where one delivery's nine runs shared three workers four to
a worker, and their direction in the conversation that followed: name each setting for what it is, take the rows to
process and the nodes the user wants, and compute the rest, with a division that loses no record. Read with SQLFlow's
dispatcher and replica target (`sqlflow/src/SqlFlow.Dispatch/DispatchState.cs`, `sqlflow/src/SqlFlow.Catalog/ScaleTargetStore.cs`)
and the module's key cut (`osdu/src/SqlFlow.Delivery/Source/KeySlices.cs`).

Amended [0025](decisions/0025-parallelism-and-default-fan-out.md): `parallelism.nodes` and a part per
`minRowsPerNode` rows, each part on a node of its own through a new SQLFlow extension point, the first run only
coordinating, the keys renamed for what they are, and why the split cannot lose a row.

## [2026-10-24] ingest | Every flow kind writes recordsAtOnce, decision 0025 amended

Source: the human's estate after the delivery's keys were renamed. Its assertion and dimension flows were written with
`parallelism.recordsAtOnce`, following the delivery's table, and `sqlflow validate` refused all 23 of them while their
delivery flows loaded; the human directed that the code be fixed, not the documents. Read with the loader of every kind
(`osdu/src/SqlFlow.Delivery/Documents/DeliveryDocumentLoader.cs`, `osdu/src/SqlFlow.Delivery/Documents/YamlModels.cs`).

Amended [0025](decisions/0025-parallelism-and-default-fan-out.md): every kind takes `parallelism.recordsAtOnce`, the
reasons the earlier choice of `concurrency` on the other kinds and a name per kind were rejected, and the consequences
restated in the delivery's keys. [0006](decisions/0006-work-batches.md) names the keys its decision rests on by their
names now.

## [2026-10-24] ingest | Duplicate records found on an inventory, decision 0027

Source: the human's request for a duplicate check (by any part of the document, attached to one type of record, ending in
a set of ids that can be deleted, the least complete copy deleted), their direction that it extend the inventory with an
interface as rich as the explorer's, and their point that the attribute count tells a copy with DDMS bulk data from one
without. Read with the code it became (`osdu/src/SqlFlow.Delivery/Engine/Inventories/InventoryRunner.Duplicates.cs`,
`osdu/src/SqlFlow.Delivery/Engine/Inventories/InventoryDuplicatePicker.cs`,
`osdu/src/SqlFlow.Delivery/Engine/Protocols/WellboreDdmsBulkLink.cs`).

Wrote [0027](decisions/0027-inventory-duplicate-checks.md): the key and the check as a run of the inventory flow, why the
fullest copy is kept and a ledger's copy never picked, the selection and the removal's check of the copy kept, and the
alternatives rejected (a live check in the explorer, the assertion's `unique`, reading the DDMS, keeping documents, fuzzy
matching, removing without an operator).

## [2026-10-24] lint | Inventory reference in pages of one topic

The inventory flow's reference page had grown past what the MCP index takes as one page, and the human asked for pages
small enough that a search lands on the part that answers it. The page now holds the document, its operations and their
payload, and a table of the pages of the flow: [inventory builds](../reference/flow/inventory-builds.md) (the findings,
what a build does, the tables), [selecting ids](../reference/flow/inventory-selections.md),
[inventory removals](../reference/flow/inventory-removals.md) (with repairing missing ids and removing gone ids) and
[finding duplicate records](../reference/flow/inventory-duplicates.md). Each run error moved to the page of its operation.
[0013](decisions/0013-inventory-flows.md), [0014](decisions/0014-inventory-removals.md),
[0015](decisions/0015-lost-records.md) and [0027](decisions/0027-inventory-duplicate-checks.md) name the page that holds
their topic in `referenceRefs`, and the [pattern catalog](maps/pattern-catalog.md) gained the duplicate check's row.

## [2026-10-24] ingest | The duplicate key picked in a record, decision 0027 amended

Source: the human's review of the Duplicates tab: picking the key a property at a time from a list does not fit OSDU
records of hundreds of properties, and the key should be built on the JSON document itself, by clicking the properties
wanted, with the same operations as before. Read with the code it became
(`osdu/gui/src/features/delivery/inventories/duplicates/DuplicateKeyBuilder.tsx`,
`osdu/gui/src/features/delivery/inventories/duplicates/duplicateDocument.ts`).

Amended [0027](decisions/0027-inventory-duplicate-checks.md): the key is picked in a record of the inventory, its
properties shown with the values the record holds there, and the list of the kind's properties is rejected as the way to
pick, kept for a property the record shown holds no value at.

## [2026-10-24] ingest | Duplicates downloaded and grouped in SQL, decision 0027 amended

Source: the human's review of a check against a real partition, whose search per copy for the records naming it was
answered 429, and their direction: extend the inventory's ids with the key's properties, find the duplicates on the SQL
side with the schema evolution the dimension module uses, combine that analysis with live reads of OSDU, and compare equal
values alone. Read with the code it became (`osdu/src/SqlFlow.Delivery/Ledger/InventoryDuplicateTable.cs`,
`osdu/src/SqlFlow.Delivery/Ledger/RunTimeTables.cs`, `osdu/src/SqlFlow.Delivery/Engine/Inventories/InventoryDuplicateReferences.cs`,
`osdu/src/SqlFlow.Delivery/Engine/Inventories/InventoryRunner.Duplicates.cs`).

Amended [0027](decisions/0027-inventory-duplicate-checks.md): a check downloads the key's properties into a table of its
own and groups them in SQL, any key of what it downloaded groups again at once, a pick reads the copies of the groups an
operator settles on with the records naming them counted a batch to a search, and keys compare equal values only; reading
OSDU per copy and comparisons per property are recorded as rejected.

## [2026-10-24] ingest | A renamed pipeline's ledger moved by the repository sync, decision 0028

Source: the human's report that renaming delivery pipelines lost their delivery records and held every record, their
judgement that a `ledger:` key and a deleted ledger were needless steps for a routine rename, and their direction that the
repository sync check whether a removed pipeline's file was renamed and move its records automatically; then their rule
that a document's hash says whether it is the same document, that a ledger is owned by the hash and its last known file
name, and that a file duplicated by mistake takes the ledger. Read with the
code it became (`osdu/src/SqlFlow.Delivery/Catalog/DeliveryInterfaceCatalog.cs`,
`osdu/src/SqlFlow.Delivery/Ledger/OsduLedger.Moves.cs`, `osdu/src/SqlFlow.Delivery/Ledger/SqlServerLedgerBulk.Moves.cs`)
and SQLFlow's sync (`sqlflow/src/SqlFlow.Catalog/CatalogSync.cs`), whose write phase is one serializable transaction.

Wrote [0028](decisions/0028-renamed-pipelines-move-their-ledger.md): a ledger owned by its document's hash and the name a
sync found last, moving the rows rather than aliasing the identity, the held records that give way with their history
kept, the sync asking and the move running in slices that the control plane or the owner's run makes, and the
alternatives rejected (`ledger:` alone, pairing by what two pipelines read, pairing by path, a claim button, a catalog
identity, moving in the sync's transaction).

## [2026-10-24] ingest | Orphaned ledgers taken over by hand, every kind follows its document, decision 0028 amended

Source: the human's live test of the rename (the sync moved nothing, since SQLFlow had deleted the old pipeline and no
hash of it existed), their direction that the re-shuffling belongs to the repository sync and not the pipeline, that every
kind keeping a ledger follows the same logic, that a file renamed and edited, or deleted and added back, cannot be linked
automatically, that automatic linking stays where it cannot be wrong with a fallback in the GUI, and that the GUI lists the
missing documents and lets a person pick the document that takes one over rather than matching records. Read with the
code it became (`osdu/src/SqlFlow.Delivery/Ledger/LedgerBindings.cs`, `osdu/src/SqlFlow.Delivery/Catalog/LedgerFlowCatalog.cs`,
`osdu/src/SqlFlow.Delivery/Catalog/DeliveryCatalogSync.cs`, `osdu/gui/src/features/delivery/OrphanedLedgersPage.tsx`) and
SQLFlow's sync (`sqlflow/src/SqlFlow.Catalog/CatalogSync.cs`), which deletes a pipeline that left and now calls its
extensions once it committed.

Amended [0028](decisions/0028-renamed-pipelines-move-their-ledger.md): the hash recorded for every kind, the sync making its
moves once it committed and reporting them, missing documents taken over by hand on the Orphaned ledgers page, and the
alternatives rejected (pairing a pre-hash rename by shared delivery keys, dropping the hash, matching records, runs that
move ledgers).

## [2026-10-25] ingest | Storage maintenance on one page, decision 0029, decision 0005 amended

Read the maintenance code of both sides (SQLFlow's `StorageArea`, `CatalogStorageContributor`, `MaintenanceRunner`,
`StorageReport`, `MaintenanceEndpoints`, `MaintenanceStore`, `RunTraceStore`; the module's `OsduStorageContributor` and
the ledger's count and prune methods), the reversal SQL that reads an attempt's result, the assertion report's reading of
a result's detail, and a measure of a development estate's tables. Wrote [0029](decisions/0029-storage-maintenance.md):
one page for the whole database through one contract, three verdicts, nothing removed until an admin sets a limit, the
ledger's prune split into three optional areas, the run trace's keep rule for statements and events, admin-only writes
and a cleanup log, with the alternatives rejected (a page of the module's own, a 90-day default, purge-all, clearing
assertion detail, a limit for every growing history, contributors storing their own limits). Amended
[0005](decisions/0005-ledger-retention.md): the route it proposed is gone and its cadence with it. The reference holds the
areas themselves ([What the osdu schema stores](../reference/concepts/storage-and-retention.md)).

## [2026-10-25] ingest | The safe purge as a panel of its own, decision 0029 amended

Read the Maintenance page as the owner used it without the admin role: no way to purge in sight, and a Preview whose
empty answer read as no answer. Ran the landed page against a control plane on the test catalog as an operator and as an
admin, which reproduced both and showed the cleanup log recording no actor. Amended [0029](decisions/0029-storage-maintenance.md):
Clean up is a panel of its own in the page's header, on each row and in each area's sheet; safe areas start ticked and
optional ones never are; counts show as soon as an age is chosen; cleaning up stays an admin's, said rather than hidden;
the log records the requester through `RequestActor`.

## [2026-10-25] lint | The wiki's conventions move from CLAUDE.md into the index

The human found CLAUDE.md too large to help and asked that what the wiki covers live in the wiki. The "OSDU Wiki"
section of `CLAUDE.md`, which was this wiki's schema, is now [How this wiki is kept](index.md#how-this-wiki-is-kept):
the same layers, page format, estate rule, operations, lint command and upkeep of the index, the log and the manifest,
with no convention changed. `CLAUDE.md` keeps the working rules and links the index; the reference corpus's README
points here too. No decision record was written for the vendored SQLFlow or the module's own schema: their rules are
documented ([docs/sqlflow-changes.md](../../../docs/sqlflow-changes.md), [the osdu schema](../reference/concepts/architecture.md#the-osdu-schema)),
but no source records why they were chosen, and a record would have to invent it.

## [2026-10-25] ingest | Dimension tables keyed by dimension, decision 0030

Read SQL Server's deadlock reports and cached plans for a flow of sixteen dimensions building four at once on a database
whose dimension tables were still small, where three builds of four failed a dimension as a deadlock victim: two writes of
different dimensions waited on each other's key locks, since every statement read the partition's whole clustered index,
which interleaved every dimension's rows. Filed [0030](decisions/0030-dimension-rows-one-range.md): the dimension tables
are keyed on partition, dimension and row, and every statement of the store names its dimension and forces its seek, which
a test checks against the plans SQL Server made. The owner's direction: a deadlock that recurs is a missing index or faulty
logic, not something to retry.

## [2026-10-25] ingest | A dimension's own table kept by partition, decision 0030 amended

Read how SQLFlow's schema evolution makes a dimension's own table (clustered on its id, and never an index after) and the
statements a build writes a partition's rows of it with, which the plans of two partitions' builds at once showed reading
each other's rows. Amended [0030](decisions/0030-dimension-rows-one-range.md): the build keeps a partition's rows together
(`IX_key` clustered on partition, key and id), lays out once a table made before, under the table's lock, and every
statement writing a partition's rows seeks it; the test of plans covers two partitions at once.

## [2026-10-26] ingest | Run parameters from the document, decision 0031

Read the change that gives every flow kind's run form the parameters its document declares (the SQLFlow run inputs and
the OSDU kinds' descriptions of them) and the human's choices behind it: every declared parameter shown with the
document's value and changeable for one run, a schedule fixed but shown, choices and lookups to pick from, several values
where a parameter takes several, one rule in place of the parallel ones, and nothing that worked before changed. Filed
[0031](decisions/0031-run-parameters-from-the-document.md): a kind describes its run inputs and `RunValueResolution`
resolves them for the run, the form and a schedule's preview; a lookup reads a column of a delivery's record table,
never a query; only a delivery's reading operations resolve its parameters; and `maxRecords` is a default, which the
human chose over a ceiling. Amended [0024](decisions/0024-scope-value-lists.md): the several-values field is SQLFlow's run
value picker, which replaced the module's own.

## [2026-10-26] ingest | Dimension builds stage in the database, decision 0032

Read the run of a wellbore dimension with nine attributes that failed with an `OutOfMemoryException` at 1 GB and again at
3 GB, and measured the build on the suites' stand-in search: about 6.8 KB held a key, growing with the dimension. With
the human, chose to rebuild the build to stage what it reads in the database, keeping every feature. Filed
[0032](decisions/0032-dimension-builds-stage-in-the-database.md): seven staging tables, labels read a bounded batch at a
time, the write copying the staging into its unchanged merge, a parity suite written on the old engine first, the
staging's cleanup, and the incremental load's caps; with the time and memory measured before and after.

## [2026-10-26] ingest | Dimension builds at scale, decision 0033

Read the trace of a production estate's well log dimension flow taking 30 minutes (16 in one wellbore dimension's labels,
read in 20,919 searches; 4.8 in its write; 7 in the view checks), the labeler, the view checks, the incremental write and
the staging behind it, and measured the build on the suites' stand-in search at the estate's size, where two dimensions'
builds deadlocked. With the human, who asked for large inserts into heaps and for the build to scale over nodes as a
delivery does, filed [0033](decisions/0033-dimension-builds-at-scale.md): label batches sized by what the keys before them
reached, one request budget per build, view checks kept when nothing they read changed, an incremental load writing only
the rows it read again, each build's staging in heaps of its own, and a build locking only its own rows. A split over
nodes and statements batched under 5,000 rows were built or tried and held back with the human. Amended
[0032](decisions/0032-dimension-builds-stage-in-the-database.md) (the staging's tables).

## [2026-10-27] ingest | The menu by task, decision 0034

Read the workbench's navigation model (SQLFlow's groups in `nav.ts`, the module's OSDU group and its four sections), the
side bar, activity bar and command palette that render it, and what each of the forty pages is for. The owner asked why
Subscribers sat under Workspace and for the whole menu to be built again with its groups. Found the menu grouped by who
added a page, and five more entries whose group did not say what they were for. Filed
[0034](decisions/0034-one-menu-by-task.md): the module lays out the whole menu (`GuiModule.menu`, every entry placed
once, a page left out refused at startup) in seven groups that each answer one question, and wrote
[the menu](../reference/concepts/menu.md) as its reference.

## [2026-10-27] ingest | Records built in steps, decision 0035

Read how a delivery renders, hashes and sends a record (the planner, the renderer, the render context, change
detection over child datasets, payload parts), the ledger's one writer per OSDU id, `$parent` and `$child`, and the
storage contract's patches. The owner asked to enhance a record the ledger holds over several steps without another
record, with one write for a small change once the record exists. After a SWOT of a flow kind of its own against a
block of the delivery document, filed [0035](decisions/0035-enrich-chains.md): `enrich:` steps rendering fragments
(`fragment: true`, `$base`) as one chain with the flow's mapping, the record sent once, a fragment only adding, and the
preflight refusing what could never render; and wrote [enrich](../reference/flow/enrich.md) and
[fragments](../reference/flow/mapping-enrichment.md) as their reference.

## [2026-10-28] ingest | A step's files, decision 0035

A step of `enrich:` registers the files its rows name as datasets of the record, under ids derived from the record's, as
parts of the record's own delivery; [0035](decisions/0035-enrich-chains.md) says why they are not sub-deliveries or File
service registrations, and [files a step registers](../reference/flow/enrich-records.md) documents them.

## [2026-10-28] ingest | A step set aside on its hold, decision 0035

A step with `onHold: step` that holds is set aside, the record going ahead with what the step added to its last
delivery; [0035](decisions/0035-enrich-chains.md) says why it is an option kept in the record's target state rather
than the default or a table of its own, and [a step set aside on its hold](../reference/flow/enrich-holds.md) documents
it.

## [2026-10-28] ingest | A step's bulk data and workflow, decision 0035

A step supplies the record's DDMS bulk data from its row, and runs an OSDU workflow over the record once it landed;
[0035](decisions/0035-enrich-chains.md) records how each stays inside the record's one delivery, and
[a step's bulk data](../reference/flow/enrich-bulk.md) and [a step's workflow](../reference/flow/enrich-workflow.md)
document them.

## [2026-10-28] ingest | A step's links in a preserved list and the cache steps, decision 0035

A step's files may be linked from a list the flow carries over from the record OSDU holds (`preserveDataKeys`), which
an update now merges, and a pipeline's cache steps take what every fragment reads and the datasets the steps register:
[0035](decisions/0035-enrich-chains.md) records why, and [files a step registers](../reference/flow/enrich-records.md)
documents both (Preserved keys, The cache).

## [2026-10-28] ingest | Enrichments in the mapping, decision 0036

What a record is enriched with moved from the delivery flow to its mapping: an `enrich:` block of the mapping, each
enrichment rendering an enrichment mapping (`enrichment: true`) that adds paths or records of any kind, linked with `$link`,
its rows and files bound by the flow under `source.datasets`, and every enrichment traced from the record in the ledger.
[0036](decisions/0036-enrich-in-the-mapping.md) records why, and [enrichments](../reference/flow/enrich.md),
[records an enrichment adds](../reference/flow/enrich-records.md) and
[enrichment mappings](../reference/flow/mapping-enrichment.md) document it.

## [2026-10-29] ingest | The correlation id every OSDU request carries, decision 0037

Every OSDU request now carries `correlation-id: osdu-delivery-<repository>-<operation>-<run id>`: the code of the
repository document (`osdu-delivery.yaml`, `documentType: repository`) nearest above the flow, the flow's
`telemetry.operation` or its kind's code, and the run's id; the product's own operations carry
`osdu-delivery-<operation>-<id>`. [0037](decisions/0037-request-correlation.md) records why, and
[request correlation](../reference/concepts/request-correlation.md) and
[the repository document](../reference/flow/repository.md) document it.

## [2026-10-29] ingest | The download flow, decision 0038

A new flow kind, `flowType: download`, writes every record of OSDU kinds in a partition to a folder, local or in Azure
Storage, a JSON file each named after its id (`:` written `~`, `%` written `=`, a name its case or length cannot carry
named by the id's hash), and keeps in its ledger the version each file holds, so a run writes only what is new or
changed. [0038](decisions/0038-download-flow.md) records why, and [the download flow](../reference/flow/download.md)
documents it; the [pattern catalog](maps/pattern-catalog.md) maps a record per file onto it.

## [2026-10-30] lint | How the editor checks the repository document

The lint's cross-reference check after decision 0037 found the repository document missing from the pages that say how a
document is checked: [request correlation](../reference/concepts/request-correlation.md) now says how the editor and
`validate_flow` check `telemetry` and `osdu-delivery.yaml` from the key census, and the
[pattern catalog](maps/pattern-catalog.md) cites the document's page among its references.

## [2026-10-30] ingest | A run found from an id in the platform's logs

[Request correlation](../reference/concepts/request-correlation.md#from-a-log-line-to-the-run) now says how a value in a
platform's log leads back to its run, in the search, the Runs page, `delivery_run` and the API, and the
[pattern catalog](maps/pattern-catalog.md) lists the problem it solves.

## [2026-10-30] ingest | The VS Code extension: an MCP client with browser single sign-on

Source: the human's request that the editor be the primary tool for YAML, with the MCP server built in and Microsoft
sign-in through the browser, and the audit of what a developer needs against the server's tools.

Added decision 0039 and the reference guide `delivery-guide-vscode`.

## [2026-11-01] ingest | A dry run of a mapping's staged records, and the Schema service's part in it

Source: the human's request for an easy way to see a mapping's staged records as documents before they are delivered, of any
kind and at any size, cross-matched with the Schema service; the Schema service's contract and its source at commit a857439.

Added decision 0040 and the reference page `delivery-concept-dry-run`.

## [2026-11-01] ingest | A mapping is a page of its own, and its render, YAML and shape one section

Source: the human's review of the dry run in the sheet: a search to select a mapping, a full page rather than a slide-in, the
required parameter defaulting to its first option, a draggable code area, the render, YAML and shape as sub tabs of one section.

Extended decision 0040 with why the page is laid out as it is, and why only this page fills in a first option.

## [2026-11-02] ingest | A removal flow extends the key match, and a delivery takes a filter

Source: the human's direction that rows marked deleted are never pushed, their records are deleted from OSDU with the
ledger saying so, a row that comes back is delivered as a new record, and a removal flow is SQLFlow's key match extended:
it uses the marks to remove, marks what it removes, and cross-matches with the ledger so nothing is removed twice.

Added decision 0043 and the reference pages `delivery-flow-removal-marks` and `delivery-flow-delivery-filter`; amended
decision 0022.

## [2026-11-02] ingest | An inventory's gone ids are restored in OSDU, and each action says where it acts

Source: the human's question about the gone tab's **Remove** (whether it removes from OSDU Delivery, and how a soft-deleted
record comes back), the storage contract's undelete (D3), and storage's source at the pinned commit and at 26d37685.

Extended decision 0014 with the restore: a run of its own kept with the removals, only for a flow that declares a
removal, leaving what a ledger knows, and restoring a removal's ids after they left the inventory.

## [2026-11-03] ingest | A finding says why, what to do, and proves it from the data

Source: the human's words on a mapping's dry run: the check's data was hard to understand and its messages vague; they asked
for "this attribute failed because X value is missing in this cache", a list of the business keys with wrong or missing
values, what to do, and a built-in proof query they can run to find the records themselves.

Added decision 0044 and the reference page `delivery-concept-value-proof`.

## [2026-11-04] ingest | The activity bar opens the pages worked in most

Source: the human's words that the activity bar's icons pointed to sections of the menu, which was pointless; that it
should link straight to the pages they use most (the Assistant, Delivery, Repos, Schedules, Mappings, the Explorer and the
Assertions) in a logical order, because reaching them took several clicks many times a day; and that the page a click
opens should be selected in the menu's tree.

Added decision 0045; amended decision 0034; updated the reference page `delivery-concept-menu`.

## [2026-11-04] ingest | The activity bar follows the owner's order, and Nodes sits under Operate

Source: the human's words that the Nodes entry could no longer be seen under Operate, and that the activity bar's order
should be the Assistant, Delivery, Repos, Schedules, the Explorer and Mappings; they first asked to remove Assertions,
then to keep it.

Amended decision 0045 (the order, and why the data's path was replaced) and decision 0034 (Nodes beside Runs rather than
under the folded Health section); updated the reference page `delivery-concept-menu`.

## [2026-11-05] ingest | The assistant under the EU AI Act

Source: the human's words asking whether OSDU Delivery is compatible with the EU AI Act, that the AI part probably needs
additions, and that the result belongs in the documentation; an inventory of every place the code calls a language model;
and the state of the law on the day (Regulation (EU) 2024/1689 as amended by the Digital Omnibus on AI, Regulation (EU)
2026/1744, and the final Code of Practice on AI-generated content).

Added decision 0046 (proposed) and the reference page `delivery-concept-ai-features`.

## [2026-11-05] ingest | The assistant made compatible with the EU AI Act

Source: the human's words asking to bridge the gaps decision 0046 found and make the product compatible, with a page
about its compatibility; the code of the disclosure and marks, the confirm endpoint's refusal, the retention areas,
`RecordContentView` and the model's deployment type, and their tests.

Accepted decision 0046 and rewrote it for what was built; added the reference page `delivery-concept-eu-ai-act`; updated
`delivery-concept-ai-features` and `delivery-guide-mcp`.

## [2026-11-06] ingest | Equinor's design beside SQLFlow's

Source: the human's words asking for Equinor's branding from the Equinor Design System's source and packages, in a
light and a dark mode picked from a design menu with SQLFlow's kept; turning down a deployment's setting because forks
would conflict with the main repository; making Equinor dark the default, loading the Equinor font from Equinor's
service, showing the Equinor logo in the title bar, leaving the look to judgement; then asking that the last theme be
remembered and that the sign-in page offer the choice. The code of the designs extension point, the Equinor stylesheet,
its tests and renders of both designs in both modes.

Added decision 0047 and the reference page `delivery-concept-gui-designs`; updated `delivery-concept-gui` and
`delivery-flow-assertion-sets`.

## [2026-11-07] ingest | Every admin page under Admin

Source: the human's words asking that Access restrictions move to the Admin menu and that every admin section be under
it; the menu layout in `osdu/gui/src/module.tsx`, the Admin group's admin-only scope, the partition picker's link to
Partitions, and the navigation spec.

Added decision 0048, which amends 0034; updated `delivery-concept-menu`, `delivery-concept-gui`,
`delivery-concept-partitions` and `delivery-concept-access-restriction`.

## [2026-11-08] ingest | Schedules as wide as their waves

Source: the human's report that a cache update ran on one node and their requirement that more work start more nodes;
the cache-osdu schedule's waves from `lineage`, the replica target (`ScaleTargetStore`), SQLFlow's default fire width,
and the 29 seconds the refresh took.

Added decision 0049, which refines 0016 and extends 0025; updated `delivery-guide-deployment`, `delivery-concept-lineage`
and `delivery-concept-osdu-order`.

## [2026-11-08] ingest | Dimension builds over nodes

Source: the human's report that a dimension build ran on one node and their wish to build many dimensions concurrently;
the full and incremental builds of an estate's metadata dimension flow kept in a local catalog (each build's time and
counters in `osdu.DimensionRun`), the dimension executor, and the delivery's split over nodes.

Added decision 0050, which extends 0025; added `delivery-flow-dimension-nodes`; updated `delivery-flow-dimension`,
`delivery-flow-dimension-build` and `delivery-cli-run`.

## [2026-11-09] ingest | Lookups on several fields

Source: the human's question whether a lookup joins on one column only and their wish to look a value up by several
columns while a table keeps one unique key; the mapping loader, the cache's matching, the render, the cache impact
analysis and the ledger's cache sets.

Added decision 0051; added `delivery-flow-mapping-lookups-composite`; updated `delivery-flow-mapping-lookups`,
`delivery-guide-lookup-table-cache`, `delivery-flow-cache`, `delivery-concept-partition-cache`,
`delivery-concept-search-terms`, `delivery-table-cache-set-entry` and the pattern catalog.

## [2026-11-11] ingest | Custom schemas registered by a command

Source: the human's question whether custom schemas should be registered with OSDU automatically, and their ask for a
robust way to bring OSDU in step with the latest custom schemas from an env file, finding every custom schema and giving
the developer the choice; the Schema service's own code at the commit the core integration notes pin (its upsert,
create, resolver, breaking-change check and authorization filter) and the indexer's schema-event handling; the
template folders, the partition connection and the Schema service reader.

Added decision 0052 and `delivery-cli-template-register`; updated decision 0019's consequence on registration, the
linked records pattern, `delivery-concept-templates` and `delivery-cli-template`.

## [2026-11-12] ingest | The render context keeps what records point at

Source: the owner's report that the catalog database reached 24.5 GB in four weeks from about 5 GB of source data, a
storage report of the production database (35,610 cache sets no record pointed at, 8.8 GB), and the code that reads a
set (a record's page, `CacheImpact.cs`, holding and releasing a record).

Added decision 0053; updated `delivery-concept-storage-and-retention`, `delivery-table-cache-set` and
`delivery-table-cache-set-entry`.

## [2026-11-12] ingest | Dimensions keep only their latest state

Source: the owner's report that the catalog database reached 24.5 GB in four weeks from about 5 GB of source data, a
storage report of the production database (the well log dimensions' 34,008 removed keys holding 5.5 million element
rows), and the owner's ruling that a dimension needs no versioning, only its latest state and a summary of what changed.

Added decision 0054; amended decision 0011; updated `delivery-flow-dimension`, `delivery-concept-dimension-tables`,
`delivery-concept-storage-and-retention`, `delivery-cli-dimensions` and the dimension table pages.

## [2026-11-13] ingest | Dimension tables kept where the flow's target says

Source: a storage report of the production database (9.1 GB of dimension storage: 7.2 GB the dimensions' record, 1.7 GB
the `dim_` tables), and the owner's direction that the materialized table may go to another database named with its
connection and database, as a second step after the dimension is built, the catalog when nothing is named.

Added decision 0055 and `delivery-flow-dimension-target`; updated `delivery-flow-dimension`,
`delivery-flow-dimension-views`, `delivery-flow-dimension-errors`, `delivery-concept-lineage`,
`delivery-concept-storage-and-retention`, `delivery-table-dimension` and `delivery-table-dimension-view`.

## [2026-11-13] ingest | The cache keeps its newest versions

Source: the owner's report that the Cache page still offered many versions after the cleanup of the render context, and
the direction that a cache keeps at most three versions by default, tunable in an admin section, the older ones removed
automatically.

Added decision 0056; updated `delivery-concept-partition-cache`, `delivery-flow-cache`, `delivery-cli-cache`,
`delivery-concept-api`, `delivery-concept-storage-and-retention`, `delivery-guide-reference-data-cache` and the
partition, cache version and cache definition table pages.

## [2026-11-14] ingest | Compute usage, measured on the node and charged by team

Source: the owner's request for a measure of how long compute runs, as a unit a licence policy could later use and a way
to divide one deployment's cost over the teams sharing it, modelled on a sibling product's wall-clock metering; and the
direction, while it was built, that a team be a tag in YAML written with the wall-clock time.

Added decision 0057, `delivery-concept-compute-usage` and the compute usage, compute usage day and repository team table
pages; updated `delivery-flow-repository`, `delivery-concept-request-correlation`, `delivery-concept-api`,
`delivery-concept-menu`, `delivery-concept-gui`, `delivery-concept-control-plane`, `delivery-concept-database` and
`delivery-concept-storage-and-retention`.

## [2026-11-14] ingest | Deleting what a missing document left behind

Source: the owner's report that the Orphaned ledgers page offered no way to remove an orphan, with a request for a full
check of the page, and the code of the takeover it extends (`LedgerBindings`, `LedgerMoves`, `OsduLedger.Moves`).

Amended decision 0028 with why a deletion refuses a ledger that is the only record of something in OSDU, and why it asks
nothing of OSDU; updated `delivery-concept-renaming-a-pipeline`, `delivery-concept-api`, `delivery-concept-gui-ledger`,
`delivery-concept-ledger`, `delivery-concept-control-plane`, `delivery-guide-operations-runbook` and the activity table
page.

## [2026-11-15] ingest | Dimension keys by their text, decision 0058

Source: a weekly full load of the well log estate's metadata dimensions that took 88 minutes, 81 of them the curves of
10,602 logs; a local reproduction of its shape that timed every statement of the write; and the owner's direction that a
dimension's key is an OSDU id, unique by its text, and that no binary hash of it be kept.

Added decision 0058; updated `delivery-flow-dimension-build`, `delivery-flow-dimension-staging`,
`delivery-flow-dimension-table`, `delivery-flow-dimension-views`, `delivery-flow-dimension-elements`,
`delivery-flow-dimension-nodes`, `delivery-flow-dimension`, `delivery-concept-dimension-tables`,
`delivery-concept-dimension-blueprint` and the dimension value, key record, record and collected text table pages.

## [2026-11-15] ingest | A dimension's own table clustered on its id, decision 0030 amended

Source: the owner's direction, on seeing a `dim_` table whose identity was not its clustered key, that every dimension
table be clustered on its identity, small and growing, with no composite clustered key, and the statements a build
writes such a table with (`DimensionTables.ApplySql`), which seek the partition through an index of their own.

Amended decision 0030 (a dimension's own table is clustered on `id`; `IX_key` a unique nonclustered index the writes
seek); updated `delivery-flow-dimension-table`.

## [2026-11-15] ingest | Cached values kept once, decision 0059

Source: the owner's question whether the cache could take the simplification the dimension tables took (an identity as
the clustered key, what a row is about held once), his direction that the cache may be rebuilt but must be changed
fail-safe since mappings read it, a measurement of a development catalog's render context (4,603 rows holding 373
distinct values), and the migration that clustered the cache's tables by partition (`ClusterCacheByPartition`).

Added decision 0059 and `delivery-table-cache-set-value`; updated decision 0053, `delivery-table-cache-set-entry`,
`delivery-table-cache-set`, `delivery-concept-storage-and-retention`, `delivery-concept-database`,
`delivery-concept-ledger` and `delivery-flow-mapping-lookups-composite`. The cache's own tables were left clustered by
partition, and the decision says why.

## [2026-11-16] ingest | The VS Code extension shows the GUI's own pages, decision 0060

Source: the owner's request for an extension that looks and works like the web GUI ("carefully and accuratly prot the rich
interfaces to vscode", "I dont want to use the native vscode tools and panels", the mapping's preview named as the
example, and a package fit for the Marketplace), a reading of a sister product's extension and of how its copied pages
had drifted from their originals, and the extension as rebuilt: the GUI's hosted build, the carrier, the drawn side bar
and the mapping preview that reads its file.

Added decision 0060; amended decision 0039 (what of it the pages replaced); updated `delivery-guide-vscode`.

## [2026-11-17] ingest | Signing in reaches the person's other tools, decision 0039 amended

Source: the owner's requests that the command line be available to Copilot and Claude sessions, that "after we have
authenticated, all tools should be available", and that the server tell an agent to use the command line and how; their
choice that signing in registers the server with Claude Code with no further step; and the extension, the server and
the command line as changed for it.

Amended decision 0039 (signing in reaches the person's other tools; `get_environment` in place of `get_cli`); updated
`delivery-guide-vscode` and `delivery-guide-mcp`.

## [2026-11-18] ingest | Environments are deployments of their own, decision 0061

Source: the owner's question whether partitions keep test and prod safely apart inside one deployment ("Is partition
implemented 100%? Can we safly introduce test to the same enviorment?", with agents searching named as the worry), a
reading of where the code scopes a request, a run and a credential by partition, and their choice of three deployments
switched from the title bar ("a simple url pointing").

Added decision 0061; updated `delivery-concept-partitions` (partitions or environments), `delivery-guide-deployment`
and `delivery-concept-gui`; SQLFlow's `concept-environments` documents the setting and the menu.

## [2026-11-18] ingest | A mistake in the environments never stops a deployment, decision 0061 amended

Source: the owner's request, with environments deployed, that the setting be fail-safe ("we have deployed and i dont
want to break"), and the control plane, the GUI and the templates as changed for it.

Amended decision 0061 (a mistake is left out and logged, never refused at start; Radix carries the list as a comment);
updated `delivery-guide-deployment`; SQLFlow's `concept-environments` documents what each mistake leaves out.

## [2026-11-18] ingest | Restricted until complete is an access axis, not a status, decision 0062

Source: the owner's request for a restricted mode a missing required value puts a record in, which it leaves by itself
once the value arrives, without the ledger losing its other triggers ("required attribute, but okay for restricted"), and
the renderer, the worker, the ledger and the registry as changed for it.

Added decision 0062 and a pattern catalog row; `delivery-flow-mapping-restricted-access` documents the keys, the ledger's
columns and where what is missing is shown.

## [2026-12-05] ingest | A person's reads of OSDU with their own rights, decision 0063

Source: the owner's request that the explorer read with each person's own rights rather than the service user, only for
reads, and whether the Azure sign-in could be reused while the registration cannot change yet; Microsoft's ADME samples
on the shared `https://energy.azure.com` audience and its `access_as_user` scope; and the code as built for it.

Added decision 0063 (amends 0020) and the reference page `delivery-concept-user-rights`; updated
`delivery-concept-explorer`, `delivery-concept-authentication-and-identity`, `delivery-concept-control-plane`,
`delivery-guide-deployment` and `delivery-guide-vscode`; SQLFlow's `concept-authentication-and-identity` documents the
token a GUI module asks for.

## [2026-12-11] ingest | A removal run's own guard, decision 0022 amended

Amended decision 0022 with why a removal flow's run may give itself a guard (`guardPercent`, `guardRecords`) as a run
setting, why such a run releases what earlier runs held when everything fits, and the rejected `{parameter}` token in
`guard.maxPercent`. The reference page `delivery-flow-removal-guard` now holds the guard, its approval and a run's own
guard, split from `delivery-flow-removal`.

## [2026-12-11] ingest | Each role reaches what its scopes allow

The control plane now checks the read, operate and author scopes, and an Entra user's role is the app role Entra assigns
them. Updated [the pattern catalog](maps/pattern-catalog.md): the explorer is an operator's or an admin's, no longer
any signed-in user's. What each role may do on the delivery routes is in `delivery-concept-authentication-and-identity`.

## [2026-12-11] ingest | An AI client and removals, decision 0064; the Azure estate's hardening defaults, decision 0065

Sources: the human's word that removing records on a schedule is a general operation for every developer; the questions
put to the human on the estate's defaults (purge protection, private networking, image signing) while the threat model's
fixes were planned; the commits that built them (`f122ccca`, `ab6f0dec`, `3ec6b1e0`, `3e16499b`, `4f6a1cb6`, `fdd9cdfa`,
`b477b836`) and the code as built.

Added decision 0064, what the delivery module marks destructive and why a scheduled removal still fires for an AI
client, beside SQLFlow's `wiki-ai-clients-start-nothing-destructive`; and decision 0065, the Azure estate's hardening
defaults. Decision 0022 lists 0064 as related, and 0026 lists 0065, whose server audit covers the ledger 0026 places in
the catalog's database. What was built is documented in `delivery-guide-mcp`, `delivery-flow-removal-guard`,
`delivery-guide-estate-security` and `delivery-guide-deployment`.

## [2026-12-11] ingest | A withheld key match is said where its marks are read, decision 0066

Source: an operator's bulk removal of reference records by deleting their files (22 of 25 keys at once), which the
ingestion flow's key match withheld above its 20% threshold while its run ended succeeded with no warning, and which the
removal of the marks alone then found nothing of; the code as built for it.

Added decision 0066 and SQLFlow's reference page `flow-ing-match-keys-threshold`; updated `delivery-flow-removal-marks`,
`delivery-flow-removal-guard`, `delivery-table-removal-run`, `delivery-concept-gui`, `delivery-cli-removal` and
`delivery-guide-rows-deleted-in-the-source`.

## [2026-12-16] ingest | One approval lets a large removal through every gate, decision 0067

Source: the operator's account that removing 80% of a dataset meant knowing two gates, their run settings and their order,
with nothing on the Delivery page saying a removal waited; that some estates have only the key match; and the code as built
for it.

Added decision 0067; updated SQLFlow's `flow-ing-match-keys-threshold`, `flow-ing-load`, `concept-upsert-and-change-detection`,
`concept-run-inputs` and `concept-control-plane`, and `delivery-flow-removal-marks`, `delivery-flow-removal-guard`,
`delivery-guide-rows-deleted-in-the-source`, `delivery-concept-gui` and `delivery-concept-api`.

## [2026-12-16] ingest | An ingestion run keeps its key match, and removals are approved on the flow's tabs

Source: the operator's report that Approve on a delivery flow's card failed for every ingestion run (the catalog kept no
result for SQLFlow's own kinds, so the approval found no key match), that the flow's Delivery and Deletions tabs said
nothing of what the card said, and that a card should say and the flow's tabs act, as for held records.

Updated decision 0067; SQLFlow's `flow-ing-match-keys-threshold`; and `delivery-flow-removal-marks`,
`delivery-flow-removal-guard`, `delivery-concept-gui`, `delivery-concept-gui-ledger`,
`delivery-guide-rows-deleted-in-the-source` and `delivery-guide-operations-runbook`.

## [2026-12-17] ingest | A removal OSDU refuses is left in OSDU by a person, decision 0068

Source: the operator's account that an estate's rights were cut down to part of a dataset, that the removal of the rest
was refused by OSDU and the records went back to held, that the approval said nothing waited once the rows were marked,
and that a refusal for want of rights should be settled in the ledger without removing anything from OSDU.

Added decision 0068 and `delivery-flow-removal-refused`; updated decision 0067, SQLFlow's `flow-ing-match-keys-threshold`,
and `delivery-flow-removal`, `delivery-flow-removal-marks`, `delivery-cli-records`, `delivery-concept-api`,
`delivery-concept-api-flow-kinds`, `delivery-concept-gui`, `delivery-concept-gui-ledger`, `delivery-concept-ledger`,
`delivery-table-activity`, `delivery-table-removal-run`, `delivery-table-removed-key` and
`delivery-guide-rows-deleted-in-the-source`.

## [2026-12-17] ingest | Any record, and a whole ledger, can be left in OSDU, decision 0069

Source: the operator's account that a record whose removal was approved stayed, that its page still said its next run took
it out, that the record-level Remove had no choice that asked nothing of OSDU, and that a record added by mistake which the
estate has no rights to update or remove goes round for ever unless the ledger can forget it without touching OSDU; and
that deleting a ledger should be able to leave OSDU as it is.

Added decision 0069; updated decision 0068's page `delivery-flow-removal-refused`, and `delivery-concept-removal-and-reversal`,
`delivery-concept-record-lifecycle`, `delivery-concept-gui-ledger`, `delivery-concept-api`, `delivery-concept-api-flow-kinds`,
`delivery-concept-ledger`, `delivery-cli-records`, `delivery-cli-run`, `delivery-flow-delivery`, `delivery-table-activity` and
`delivery-guide-rows-deleted-in-the-source`.

## [2026-12-20] ingest | Several names the reference data holds, delivered as one record

Source: the guide `delivery-guide-consolidating-aliases`, and the redirect it sets up (`Snapshots/ReferenceRedirects.cs`,
`Snapshots/ReferenceEntries.cs`, `Rendering/EntryValues.Cache.cs`).

Added a row to [the pattern catalog](maps/pattern-catalog.md) for names the reference data holds a record for each of and
a delivery should read as one: the rule kept on the reference record, followed by `$redirect` with `$entry` and `$to`.

## [2026-12-20] ingest | A key match never acts on an empty source read

Source: a review of the engine's loads, which found that a flow's own `matchKeys.thresholdPercent: 100` let a source read
that landed no key mark or delete every row, and the human's word to look at it; the flows of the estate, none of which sets
100; and SQLFlow's key match as built.

Amended decision 0066, which had rejected refusing that read. What the key match does now is documented in SQLFlow's
`flow-ing-match-keys-threshold`.

## [2026-12-25] ingest | A flow's lifecycle decides which environments take it, decision 0070

Source: the human's word that dev, test and prod work from one code base, that a flow in development must be ignored in
prod, that a flow which names no lifecycle is development, and that the GUI lists the ignored ones under the repository;
the lifecycle key and the repository sync as they were.

Added decision 0070 and a row to [the pattern catalog](maps/pattern-catalog.md); amended decision 0061; updated
`delivery-flow-overview`, `delivery-guide-notifications`, `delivery-guide-deployment` and `delivery-concept-partitions`. What
an environment takes is documented in SQLFlow's `concept-environments`.

## [2026-12-28] ingest | The explorer downloads files and curves, decision 0071

Source: the human's question whether the explorer can offer a download of the DDMS and dataset files a record names, and
their word to build what was proposed; the File service's and the Wellbore DDMS's pinned contracts; the explorer as it was.

Added decision 0071 and the reference page `delivery-concept-explorer-downloads`; updated `delivery-concept-explorer`, which
had said the explorer never reads a DDMS, `delivery-concept-api`, `delivery-concept-user-rights`,
`delivery-concept-partitions` and `delivery-concept-environment-variables`.
