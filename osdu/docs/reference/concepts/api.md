---
id: delivery-concept-api
title: "The delivery API (/api/v1/delivery): every route, its scope, parameters and answer"
type: concept
summary: "Every HTTP route OSDU Delivery adds under /api/v1/delivery, by area: method, scope, query and body parameters, and what each answers or queues."
keywords:
  - api/v1/delivery
  - rest api
  - endpoints
  - routes
  - http api
  - scopes
  - x-osdu-partition
  - "?interface="
  - "?partition="
  - compute task
  - "202 accepted"
  - problem details
  - openapi
related:
  - delivery-concept-api-flow-kinds
  - concept-control-plane
  - delivery-concept-control-plane
  - delivery-concept-authentication-and-identity
  - delivery-concept-ledger
  - delivery-concept-explorer
  - delivery-cli-run
  - delivery-cli-records
  - delivery-concept-gui
sourceRefs:
  - osdu/src/SqlFlow.Delivery.ControlPlane/DeliveryControlPlaneModule.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Stats.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Records.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Submissions.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Activities.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Mappings.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Caches.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Interventions.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Direct.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Sync.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Removals.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DirectOperationRunner.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryInventoryEndpoints.Duplicates.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/WorkbenchPartition.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryArtifactEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryAssertionEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryCacheStreams.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryConfigEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryDimensionEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryExplorerEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryExplorerEndpoints.Dimension.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryExplorerEndpoints.Element.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryExplorerEndpoints.References.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryExplorerEndpoints.Validate.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryInventoryEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryDownloadEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryIssueEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryLedgerEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryPartitionEndpoints.cs
  - osdu/src/SqlFlow.Delivery/Catalog/ConfiguredPartitions.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryReversalEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliverySearchTermEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryTemplateEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryValueCheckEndpoints.cs
  - osdu/src/SqlFlow.Delivery/Engine/Operations/ExportValueIssuesOperation.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/RecordSearchContributor.cs
  - sqlflow/src/SqlFlow.ControlPlane/Hosting/ControlPlanePolicies.cs
  - sqlflow/src/SqlFlow.ControlPlane/Api/Contracts.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryOrderEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryCachePruneEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryDimensionViewEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryOrphanedLedgerEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryRemovalEndpoints.cs
---

# The delivery API: every route under /api/v1/delivery

OSDU Delivery adds one route group to SQLFlow's control plane, `/api/v1/delivery`. The GUI's OSDU pages, the OSDU verbs
of `sqlflow` that talk to a control plane, and the `delivery_*` tools of the MCP server all call it. Everything else the
control plane serves (runs, pipelines, repositories, schedules, lineage, search, users, nodes, the OpenAPI document at
`/openapi/v1.json`) is SQLFlow's API, documented in
[the control plane](../../../../sqlflow/docs/reference/concepts/control-plane.md). This page lists every route the
module registers, grouped by area, with the policy it is mapped under, its parameters and what it answers.

## How the routes behave

**Policies.** The module registers no policy of its own: it maps its routes into SQLFlow's policy groups, each of which
checks its scope on the token: `read` (every role), `operate` and `author` (an operator, an admin), `admin` (an admin) on
sixteen routes. A token without the scope a route needs is answered 403 `Scope required`, naming the scope
([authentication and identity](authentication-and-identity.md)). The Policy column says which group a route is in.

**Addressing.** A flow's routes take the catalog's pipeline id (`/flows/{pipelineId}/...`). A record's routes take the
ledger's flow id and the record's delivery key (`/records/{flowId}/{key}/...`), because the same row read by several
flows is one record per flow; the flow id is on every record a listing returns.

**Interfaces and partitions.** A route under `/flows/{pipelineId}` works on one interface of the flow. A flow in the single
form, or a source of one interface, needs no name; for a source of several, `?interface=<name>` names it, and without it
the answer is 400 `Interface required`, listing the interfaces (a name the flow does not declare is 404
`No such interface`). A flow that names its partitions keeps a ledger per partition, so the same routes take
`?partition=<name>`: 400 `Partition required` without it for a flow of several partitions, 400 `No such partition` for one
it does not name. The counts (`stats`) and the interface listing cover every partition when none is named. Reads across
flows (the record lookup, the audit trail, the boards) read the partition the request names, else the one the GUI sends
in the `X-Osdu-Partition` header (the title bar's partition), else every partition.

**What runs where.** Reads are answered from the ledger in the `osdu` schema. What a person asks of OSDU or the source and
waits on (a probe, a read-back, a source read, a preview, a scope's values, every explorer read) runs in the control
plane, with the flow's own credentials (an explorer read with the partition's own connection), and answers in the
response; a failure is a problem saying which side failed: 502
(OSDU or the ingestion tables refused or failed), 504 (no answer in time) or 422 (the flow cannot serve the request),
every resolved secret redacted. A value check is a compute task for a node: 202 with `/api/v1/compute/tasks/{taskId}` to
poll. A redelivery, a sync, a verify, a removal, a reversal and a ledger deletion are runs: 202 with `/api/v1/runs/{runId}`
to follow. The control plane never delivers.

**AI clients.** A call the MCP server marks as its own (`X-SqlFlow-Surface`, on every call it makes), or one made with
an assistant run's token, is refused with 403 `Not available to an AI client` on the routes that destroy or reverse
what earlier runs wrote: removing, deleting or purging records, reversing a run, deleting a ledger or what a missing
document left, an inventory's removals and restores, approving held removals, lifting a removal, leaving records in
OSDU, pruning a cache's history and removing a dimension (`DeliveryAssistantAccess.Destructive`). A person's own call
is unchanged ([what an AI client cannot start](../guides/mcp.md#what-an-ai-client-cannot-start)).

**Paging.** `page`/`pageSize` lists use the platform's pages (50 by default, at most 200). Cursor lists take `after` and
`limit` and answer `next`, the value to pass as `after`.

## Flows and records

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `GET /flows/{pipelineId}/stats` | read | `interface`, `partition` | Record counts by custody state, drift, the records restricted (`accessRestricted`, either way and each once, counted under their status too; `restricted` by an operator; `restrictedUntilComplete`), the last 24 hours and the last submission; every interface (and partition) added up unless one is named. `removals`: what the flow's removals wait on ([approving](../flow/removal-marks.md#approving-the-rows-a-key-match-held)). Counted from the ledger. |
| `GET /flows/stats` | read | `partition` | Every delivery flow's counts in one answer, in the catalog's order: each flow's `pipelineId`; `stats`, the flow as a whole as `GET /flows/{pipelineId}/stats` answers it with no partition; `inPartition`, its counts in `partition` when the flow names it among other partitions; and `problem` (`status`, `title`, `detail`) for a flow that cannot be counted (its document does not parse, say), whose `stats` is null. One flow's problem never fails the answer. What the Delivery page and the home page poll, one call in place of one or two per flow. |
| `GET /flows/{pipelineId}/interfaces` | read | `partition` | The flow's interfaces in document order: ledger identity, route and why, mapping and kind, the synced mapping's id (`mappingId`, which a check of the rows reads; null while the repository's last sync holds none), record table, `after`, the order a run takes them in, parameters with the scope column each binds, key columns, counts. |
| `GET /flows/{pipelineId}/records` | read | `search`, `mode` (`contains`; prefix otherwise), `status`, `submissionId`, `deliveredBy`, `runId`, `drifted`, `issue`, `finding`, `stepHeld`, `restricted`, `incomplete`, `missing`, `accessRestricted`, `trigger`, `page`, `pageSize`, `interface`, `partition` | A filtered page of the interface's records, each with the values `search` matched (`matched`); `finding=<id>` keeps the records the last check of whose documents found one issue of the flow's findings, whatever their state (a value that is not sixteen hexadecimal characters is 400); `trigger=<kind>` with `deliveredBy` or `runId` keeps the records it delivered for that cause ([delivery reasons](delivery-reasons.md); an unknown kind, or one with neither, is 400); `stepHeld=true` keeps the records whose last render set an enrichment aside on its hold, `restricted=true` those restricted by an operator, `incomplete=true` those OSDU holds [restricted until complete](../flow/mapping-restricted-access.md), `accessRestricted=true` those restricted either way, each once, and `missing=<group>` those restricted for one set of missing values (a record's `incompleteGroup`; a value that is not one is 400). `runId` keeps the records an attempt of the run names, and of each part it split its delivery into ([Many nodes](submissions.md#many-nodes)), read from the platform's runs. `status` is one of `pending`, `delivering`, `delivered`, `held`, `failed`, `deleted`, `reverted`, `waiting`. A page past the listing's count limit is 400 rather than a scan. |
| `GET /flows/{pipelineId}/records/export` | read | as `GET /flows/{pipelineId}/records`, without `page` and `pageSize` | Every record the filter matches as an Excel workbook (`application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`), sent as `<flow>[-<interface>][-<partition>]-records[-<status>].xlsx`: the file `sqlflow records export` writes ([records export](../cli/records.md#records-export)). At most 25,000 records; a filter matching more, or one the listing refuses, is 400 with a problem rather than a file. |
| `GET /records` | read | `search`, `mode` (`contains`; prefix otherwise), `status`, `pipelineId`, `flowId`, `drifted`, `stepHeld`, `restricted`, `incomplete`, `missing`, `accessRestricted`, `partition`, `page`, `pageSize` | The record lookup across every flow, or every interface of the delivery flow `pipelineId` names (404 for a pipeline the catalog does not hold, 409 for one that is not a delivery flow), or the one ledger `flowId` names: a delivery key, or the start of an OSDU id, source key, label, identity value or ingestion file name; with `mode=contains`, the term anywhere in the source key, label, OSDU id or ingestion file name, refused as too broad when the rest of the lookup leaves more records than the listing's scan limit. `drifted`, `stepHeld`, `restricted`, `incomplete`, `missing` and `accessRestricted` narrow it as they narrow a flow's listing. Each hit names its flow, interface, partition, the values that matched, the file and row it came from, its last error, and its access (`restricted`, `restrictedUntilComplete`, `incompleteMissing`). Without `search`, the newest records. |
| `GET /records/export` | read | as `GET /records`, without `page` and `pageSize` | Every record the lookup of `GET /records` reaches (at most 1,000) as a workbook of the same columns, each record with its flow, interface and partition and, for a search, the values the term matched. Its About sheet says when more records match than a lookup reaches. |
| `GET /records/flows` | read | `partition` | The ledger identities the lookup can be narrowed to (`flowId` for `GET /records`), one per interface that holds a record. |
| `GET /flows/{pipelineId}/target` | read | `interface`, `partition` | Where the records live: endpoint as written, data partition, route, auth type, the path each removal scope calls, and on a DDMS route the collection serving the mapping's kind. No header other than the partition is reported. |
| `GET /flows/{pipelineId}/submissions` | read | `max` (100, at most 1,000), `interface`, `partition` | The interface's submissions, newest first. |
| `GET /flows/{pipelineId}/retrievals` | read | `max` (100, at most 1,000) | A retrieval flow's runs, newest first; 409 for another kind. |
| `GET /records/{flowId}/{key}` | read | | One record: custody state, OSDU id and version, hashes, source key and label, last error, its pipeline, interface and partition, the record it waits for and those waiting for it. A record deleted from the ledger is 404 `Deleted from the ledger`, naming who deleted it and when. |
| `GET /records/{flowId}/{key}/attempts` | read | `max` (100, at most 500) | Every delivery attempt with its outcome, steps and error; a delivered one with `reason`, why it was sent (`recorded`, `action`, `summary`, `triggers`, `paths`), or `{"recorded": false, "summary": "reason not recorded"}` for one delivered before the ledger kept reasons ([delivery reasons](delivery-reasons.md)). |
| `GET /records/{flowId}/{key}/activities` | read | `max` (100, at most 500) | The interventions and runs that named the record. |
| `GET /records/{flowId}/{key}/chain` | read | | The record's row through its ingestion table: when it arrived and every recorded change, each with the ingestion run and the landing of its file. |
| `GET /records/{flowId}/{key}/cache` | read | | What the record read out of the partition cache when it was rendered. |
| `GET /records/{flowId}/{key}/artifacts` | read | `max` (200, at most 1,000) | What deliveries of the record created in OSDU, with each artifact's state and undo. Answers for a record deleted from the ledger too; 404 for a key the ledger never held. |
| `GET /records/{flowId}/{key}/enrichments` | read | | The record's enrichments in the order they render, each with what it adds, the enrichment mapping that rendered it, whether its last render set it aside on its hold, where its rows came from, and every record it added with the writes made of it ([what the ledger keeps](../flow/enrich.md#what-the-ledger-keeps)). 404 for a key the ledger holds no record of. |
| `GET /flows/{pipelineId}/undos` | read | `page`, `pageSize`, `interface`, `partition` | Open undos counted for the source and each interface, with a page of the records that hold artifacts an undo may still take. |

## Submissions and the audit trail

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `GET /runs/lookup` | read | `id`: a run id, a correlation id, or a log line holding one | The run, every run of its execution (the coordinating run, then the parts), the plans it registered, and `deliveredBy`: the records the execution delivered, counted by what sent them ([delivery reasons](delivery-reasons.md)). `run` is null and `reason` says why when no run has the id; 400 when `id` holds none ([from a log line to the run](request-correlation.md#from-a-log-line-to-the-run)). |
| `GET /submissions/{submissionId}` | read | | One submission with its counts and the runs that worked on it, and `deliveredBy`: its delivered records counted by what sent them (`delivered`, `notRecorded`, and `triggers`, each a `kind` and its `records`; [delivery reasons](delivery-reasons.md)). |
| `GET /submissions/{submissionId}/attempts` | read | `max` (500, at most 5,000) | The submission's attempts. |
| `GET /submissions/{submissionId}/batches` | read | `status`, `page`, `pageSize` | Its work batches. |
| `GET /activities` | read | `pipelineId` or `flowId` (not both), `submissionId`, `runId`, `kind`, `actor`, `outcome`, `idle`, `since`, `until`, `page`, `pageSize`, `interface`, `partition` | The audit trail, newest first. `idle=false` leaves out runs that changed nothing, `idle=true` lists only them. |
| `GET /activities/flows` | read | `partition` | The ledger identities the trail can be narrowed to, including ledgers whose flow is no longer synced. |
| `GET /activities/{activityId}` | read | | One activity with its captured log, and the pipeline, interface and partition it is reached by. |

## Interventions

An intervention is recorded in the ledger under the caller's name: what the control plane marks itself (a release, the records a redelivery names) as `user:<subject>`, and what a queued run does under the run's requester.

A release, a redelivery, bringing records up to date and deleting from the ledger act on every record of a flow only when
the body says `all: true`. A body that names no records (no `keys`, no `filter`, no `all`) is refused with 400, so a
missing body or a client that dropped its selection acts on nothing; one that names them more than one way is refused too.
A sync, which sends nothing, still reads every record when it names none, and an adoption of every record is confirmed by
the partition typed back instead.

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `POST /flows/{pipelineId}/release` | operate | body `keys` or `all`, `run` (false), `pool`; `interface`, `partition` | Releases the interface's blocked records: those `keys` names (at most 25,000), or every one with `all: true`. 200 with the count, or 202 with a deliver run under the last submission's parameter values when `run` is true; 400 for a body that names neither, or both. |
| `POST /records/{flowId}/{key}/release` | operate | body `run` (false), `pool` | The same for one record. |
| `POST /flows/{pipelineId}/issues/{issue}/release` | operate | body `run` (false), `pool`; `interface`, `partition` | Releases every record one issue keeps blocked, recorded with the issue and its pattern. |
| `POST /flows/{pipelineId}/adopt` | operate | body `confirm` (the partition the ledgers are kept in, typed back), `keys` or `filter` with `expected` (neither: every record held for an id OSDU holds), `run` (false), `pool`; `interface`, `partition` | Asks records held because OSDU already holds a record at the id each one's key makes to adopt it; the flow's next run takes each over at the version OSDU holds then ([Adopting a record OSDU already holds](record-lifecycle.md#adopting-a-record-osdu-already-holds)). Naming no record and no interface asks every such record of every interface of the source, and its run is the whole source's. 200 with `selected` and `asked`, or 202 with a deliver run when `run` is true and a record was asked; 400 without `confirm` or with another partition, 409 when the ledger keeps no records in a partition yet. |
| `POST /records/{flowId}/{key}/adopt` | operate | body `run` (false), `pool` | The same for one record, without `confirm`. 200 with `selected` and `asked`, or 202 with a deliver run scoped to the record when `run` is true; 409 when the record is not held for such an id, claims an id, is held by a delivery or is asked already, saying which. |
| `POST /flows/{pipelineId}/issues/{issue}/adopt` | operate | body `confirm` (the partition the ledger is kept in, typed back), `run` (false), `pool`; `interface`, `partition` | Asks every record one issue keeps held for an id OSDU holds to adopt it, recorded with the issue and its pattern. 200 with `asked`, or 202 with a deliver run; 400 without `confirm` or with another partition, 404 for an issue that keeps no record blocked. |
| `POST /flows/{pipelineId}/redeliver` | operate | body `scope` (the part: `all`, `record`, `files`, `bulk`, `workflow` as the route sends them), `keys`, `filter` with `expected`, or `all`, `run` (true), `pool`; `interface`, `partition` | Sends records again whatever their hashes say: the named ones are marked here; with `all: true`, every delivered record (marked by the run itself). 202 with the run, or 200 with the count when `run` is false; 400 for a body that names no records. |
| `POST /records/{flowId}/{key}/redeliver` | operate | body `scope`, `run` (true), `pool` | The same for one record. |
| `POST /flows/{pipelineId}/rerender` | operate | body `keys`, `filter` with `expected`, or `all`, `run` (true), `pool`; `interface`, `partition` | Brings records up to date: rendered again under today's rules and sent only where a hash moved; with `all: true`, every delivered record. 400 for a body that names no records. |
| `POST /flows/{pipelineId}/rerender/preview` | operate | as `rerender` | 202 with a `plan` run that says what bringing the selection up to date would send, sending nothing. |
| `POST /flows/{pipelineId}/sync` | operate | body `keys` or `filter` with `expected` (neither: every record); `interface`, `partition` | 202 with a sync run that reconciles the ledger with the ingestion tables. Sends nothing to OSDU. |
| `POST /records/{flowId}/{key}/sync` | operate | | The same for one record. |
| `POST /records/{flowId}/{key}/verify` | operate | | 202 with a verify run that compares what OSDU holds with the ledger and records drift. |
| `POST /cache/tags/decide` | operate | body `tagIds`, `approve` | Approves or rejects cache changes. An approved change is carried to its records by the rollout ([the control plane](control-plane.md)). |
| `POST /flows/{pipelineId}/lift-removal` | operate | body `keys` (1 to 1,000), `run` (false), `pool`; `interface`, `partition` | Lifts the deletions a [removal flow](../flow/removal.md) found of the records named ([how](../flow/removal.md#delivering-a-record-again)): 200 with `lifted` and `marksKept`, or 202 with a deliver run when `run` is true. 400 for no key or too many. |
| `POST /flows/{pipelineId}/leave-in-osdu` | operate | body `expected`; `interface`, `partition` | Leaves in OSDU the removals OSDU refused ([how](../flow/removal-refused.md)): 200 with `left`, `passed`; 400 without `expected`, 409 for another count. |
| `POST /records/{flowId}/{key}/lift-removal` | operate | body `run` (false), `pool` | The same for one record, its deliver run scoped to it. 409 when the ledger keeps its key out for no removal. |

A `filter` is the record listing's filter (`status`, `search`, `mode`, `submissionId`, `runId`, `drifted`,
`deliveredBy`, `issue`, `stepHeld`, `restricted`, `incomplete`, `missing`). `expected` is the count the operator was shown; when the filter no longer resolves to it the
request is refused with 409, so a set that changed underneath is never acted on.

## Reading OSDU and the source

Each runs in the control plane with the flow's credentials and answers JSON; nothing is written.

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `POST /flows/{pipelineId}/access-check` | operate | `interface`, `partition` | Whether the flow could restrict its records under each access restriction registered for its partition and lift it again: the flow's identity, and each restriction by name with `usable` and why not, asked of Entitlements under the flow's own credentials (`delivery-access-check`); none, asking nothing, for a partition that registers none ([Checked before it is queued](access-restriction.md#checked-before-it-is-queued)). |
| `POST /flows/{pipelineId}/probe` | operate | `interface`, `partition` | Whether the target answers under the flow's credentials: reachable, status, the path asked. A refusal is an answer. Recorded as a `probe` activity under the caller and counted on the probe metric; 422 `The probe could not be recorded` for a flow whose ledger cannot be placed, which is then not probed. |
| `POST /records/{flowId}/{key}/read` | operate | body `version` | The OSDU record the ledger's record claimed, at its latest or at `version`, with its version list; a record that never queued a document has none to read. |
| `POST /flows/{pipelineId}/osdu/read` | operate | body `targetId`, `version`; `interface`, `partition` | Any OSDU record by id through the flow's route, at its latest version or at `version`. |
| `POST /flows/{pipelineId}/osdu/validate` | operate | body `targetId`, `version`, `schema` (`osdu` or `template`), `templateVersion`, `mapping`; `interface`, `partition` | One record checked against the schema of its kind, and against the assertions of the flow's own mapping, or of the synced mapping whose id `mapping` names. 409 for a route that keeps no record in storage (`dspdm`, `etp`). |
| `POST /records/{flowId}/{key}/source` | operate | | The record's rows as the ingestion tables hold them now: the record row with its system columns, child datasets, origin file and row. |
| `POST /records/{flowId}/{key}/preview` | operate | | The record rendered now from its current row, in the scope it was last planned under. |
| `POST /flows/{pipelineId}/preview` | operate | body `key`, `values`, `schemaCheck`, `workingCopy`; `interface`, `partition` | One record rendered as a delivery would render it: the scope's first, or the one `key` names. A key that names no row is an answer (`found` false). `workingCopy` (`reference`, the mapping as the flow pins it `Name@version`, and `yaml`, the text an editor holds) renders with that text in place of the mapping's synced file, the rest of the estate as synced; VS Code's mapping page sends it. A document [restricted until complete](../flow/mapping-restricted-access.md) carries `restriction` (`id`, `name`, `missing`). |
| `POST /flows/{pipelineId}/scope-values` | operate | `interface`, `partition` | The values each scope parameter can take, read from the record table. A run form looks one parameter's values up, narrowed to what is typed, through SQLFlow's `POST /pipelines/{id}/parameters/{name}/values`, which the module answers with the same read ([parameters](../flow/parameters.md#lookups)). |

## Removing records and deleting the ledger

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `POST /flows/{pipelineId}/records/remove/preview` | operate | body as `remove`; `interface`, `partition` | What a removal would take away, and from which target. |
| `POST /flows/{pipelineId}/records/remove` | operate | body `scope` (`record`, `previous`, `history`, `everything`, `restrict`, `unrestrict`), `keys` or `filter` with `expected`, `purgeLedger`, `restriction` (with `restrict`), `pool`; `interface`, `partition` | 202 with `runId`, `status`, `scope`, `records`, `purgeLedger` and `restriction`: the `remove` run of the flow that removes the records from OSDU, or restricts or gives back their access ([Restricting access](access-restriction.md)). `purgeLedger` (with `record` or `everything` only) also deletes from the ledger each record OSDU answered for. A `restriction` is refused with 400 as [Restricting access](access-restriction.md) says. |
| `POST /records/{flowId}/{key}/delete` | operate | body `scope`, `purgeLedger`, `pool` | The same removal for one record. |
| `POST /flows/{pipelineId}/records/purge` | operate | body `keys`, `filter` with `expected`, or `all` (every record the ledger marks deleted); `interface`, `partition` | Deletes records the ledger marks removed from the ledger, asking nothing of OSDU; any other is counted as left. 400 for a body that names no records. |
| `POST /records/{flowId}/{key}/purge` | operate | | The same for one record; 409 for a record OSDU may still hold. |
| `POST /flows/{pipelineId}/records/leave-in-osdu` | operate | body `keys` or `filter` with `expected`, `purgeLedger`; `interface`, `partition` | Leaves the records in OSDU, asking nothing of it ([how](../flow/removal-refused.md#leaving-any-record-in-osdu)): 200 with `left`, `alreadyRemoved`, `passed`, `purged`; 400 without records. |
| `POST /flows/{pipelineId}/ledger/delete` | operate | body `confirm` (the partition the ledger is kept in), `leaveInOsdu`, `pool`; `partition` | 202 with the run that removes every record of every interface from OSDU, or with `leaveInOsdu` leaves them there, then deletes each ledger. 400 without a matching `confirm`; 409 when no ledger exists or a deletion is already queued or running. |

See [removal and reversal](removal-and-reversal.md) for what each scope does.

## Missing documents

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `GET /ledgers/orphaned` | read | `partition` (else the workbench's, else every partition) | The missing documents: each flow no repository declares any more whose ledgers hold anything, with `kind`, `flowName`, `relativePath` and `leftUtc` (where and when a sync last found it), `rows` and `claimed` (what it left behind), `ledgers` (one per interface and partition) and `candidates` (the declared flows that can take it over, the likeliest first, each with what it `shares`, how many ledgers it `takes`, and whether it is `suggested`). |
| `POST /ledgers/orphaned/takeover` | operate | body `kind`, `from` (the missing flow), `to` (the declared flow), `partition` (else the workbench's, else every partition) | 200 with each ledger's move (`outcome`: `completed`, `running` for one that waits for work in flight, `failed`, or `skipped` for one the flow keeps no counterpart of, which stays orphaned) and how many ended each way. 400 without `kind`, `from` or `to`; 409 when the document is not missing, or no repository (or more than one) declares the flow. |
| `POST /ledgers/orphaned/delete/preview` | operate | body `kind`, `flow` (the missing flow), `partition` (else the workbench's) | 200 with each of its orphaned ledgers in the partition (`ledger`, `interface`, `ledgerName`, `rows`, `claimed`, and when it cannot be deleted now, why: `refusal` in full, `refusedFor` in a few words), `deletable` and `refused`. Nothing is written. 400 without `kind`, `flow` or a partition; 409 when the document left no orphaned ledger there. |
| `POST /ledgers/orphaned/delete` | operate | the same, and `confirm` naming the partition | 200 with each ledger's deletion (`outcome`: `completed`, `running` for one that waits for work in flight or that another process is deleting, or `failed` with why, a refused ledger's `activityId` 0) and how many ended each way. 400 without `kind`, `flow` or a partition, or when `confirm` is missing or names another partition; 409 when the document left no orphaned ledger there. |

A takeover moves each ledger as the caller, as [Renaming a pipeline](renaming-a-pipeline.md#missing-documents-and-taking-them-over) describes;
a deletion deletes each ledger as the caller, and refuses one that knows something of OSDU nothing else does
([Deleting what a missing document left behind](renaming-a-pipeline.md#deleting-what-a-missing-document-left-behind)).

## Issues and reversals

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `GET /flows/{pipelineId}/issues` | read | `max` (100, at most 500), `interface`, `partition` | What keeps the interface's records blocked, grouped by issue, the most records first. |
| `GET /flows/{pipelineId}/issues/{issue}` | read | `samples` (5, at most 20), `interface`, `partition` | One issue with the files its records came from and samples spread across it. 400 for an id that is not sixteen hexadecimal characters. |
| `GET /flows/{pipelineId}/findings` | read | `max` (100, at most 500), `interface`, `partition` | What the last check of the interface's records found wrong with them, whether or not it held them ([Findings](record-lifecycle.md#findings)): `findings`, each with `finding`, `kind` (`invalid` or `assertion`), `property`, `rule`, `pattern`, `shared`, `shape`, `values`, `records`, `firstFoundUtc`, `lastFoundUtc`, `example` and `exampleMessage`, the most records first; `totalFindings`, `totalRecords` (each record once), `unsorted` (records checked before the ledger kept findings, still to be read); and `restricted`, the records restricted until complete grouped by what they miss (`missing`, `records`, `example`), with `totalRestricted`. |
| `GET /flows/{pipelineId}/findings/{finding}` | read | `samples` (5, at most 20), `interface`, `partition` | One issue of the findings with samples spread across its records, each with its `message` and the `values` it names. 400 for an id that is not sixteen hexadecimal characters, 404 for one no record was last found with. |
| `GET /flows/{pipelineId}/reversible` | read | `runId` or `submissionId`, `interface`, `partition` | Whether the run or submission has anything to reverse now, and why not. |
| `GET /flows/{pipelineId}/reversals` | read | `max` (50, at most 200), `runId`, `submissionId`, `interface`, `partition` | The interface's reversals, newest first; with a run or submission, that source's reversal, counted. |
| `GET /reversals/{reversalId}` | read | | One reversal, counted, with its pipeline, submissions and runs. |
| `GET /reversals/{reversalId}/records` | read | `outcome` (`pending` for unsettled), `after`, `limit` (100, at most 1,000) | A page of its records in key order. |
| `POST /flows/{pipelineId}/reverse/preview` | operate | body `runId` or `submissionId`; `interface`, `partition` | What reversing it would reach, deciding a sample as the run would; nothing is written. |
| `POST /flows/{pipelineId}/reverse` | operate | body `runId` or `submissionId`, `expected`, `pool`; `interface`, `partition` | 202 with the reverse run. Asking again resumes a reversal that stopped. |

## Mappings, templates and the mapping builder

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `GET /mappings` | read | `repoId`, `status` | The mapping documents the repositories hold, as the last sync read them, each with the template version it fills (`templateVersion`) and the template folder file it was settled from (`templatePath`, empty when no folder on its path holds it). |
| `GET /mappings/{mappingId}` | read | | One mapping with its YAML. |
| `GET /mappings/{mappingId}/flows` | read | | The interfaces of delivery flows that render with the mapping, in every partition. |
| `GET /flows/{pipelineId}/source-tables` | read | `interface`, `partition` | The tables an interface reads, record table first: each table's name, its node in lineage (`objectKey`), its key, how a child table joins its record, and the columns the catalog holds of it through the flow's connection, without SQLFlow's system columns. No table is read ([a mapping's overview](mapping-overview.md#the-outline)). |
| `GET /flows/{pipelineId}/column-types` | read | `interface`, `partition`, `column` | The type each column the flow's mapping reads should have: per column, its table (`dataset` null for the record table), its type as the catalog holds it, the type the pre-ingestion flow upstream declares and the one its last run detected (`declaredIn`, `declaredInFlow`), the properties it reaches with their template types, and the advice (`recommended`, `verdict`: `fits`, `parsed`, `approximate`, `refused` or `unknown`, `reason`, and `profileCount`, the count of a value profile that must cover every value), with `profile`, the raw table where its values can be profiled. No row is read ([column types](column-types.md)). |
| `POST /flows/{pipelineId}/staged-rows` | operate | body `values`, `search`, `after`, `limit` (200, at most 500); `interface`, `partition` | A page of the rows staged in the scope, nothing of them rendered: each row's name, label, file and row, what its child tables hold of it and the status of its record (`ledgerStatus`, null while it is only staged; `ledgerRead` is false on a host without the ledger), in the order a read pages in. Read in the control plane ([a dry run](dry-run.md#the-list-of-staged-rows)). |
| `POST /flows/{pipelineId}/table-rows` | operate | body `values`, `dataset` (a child dataset; none for the record table), `limit` (100, at most 200), `search` (one line of at most 200 characters); `interface`, `partition` | The first rows a delivery reads of one table, every column but SQLFlow's system columns: `columns` (each with its SQL type, and `cut` when a value was longer than `maxCharacters`), `rows` as arrays in that order, and `counted` up to 100,000 (`countCapped` past it). The scope's rows, those marked deleted left out, in the order a read pages in; with a `search`, the rows and the count are of those one of whose values holds it, as the rows show it ([searching the rows](mapping-overview.md#searching-the-rows)). The table's `filter` and lookup tables apply as they do to a delivery's read. `sql` is the T-SQL that reads the same rows in SSMS, each value whole ([the SQL of a table's rows](mapping-overview-sql.md)). Read in the control plane ([a mapping's overview](mapping-overview.md#looking-at-a-tables-rows)). |
| `POST /flows/{pipelineId}/source-sql` | operate | body `target` (a template path; none for every entry of the mapping), `values`, `maxRows` (0 for every row), `keys` (records to narrow to, each a JSON array of its key parts); `interface`, `partition` | The T-SQL that shows what the attribute reads as the flow's tables hold it now: `flow`, `interface`, `mapping`, `target`, `entries` (how many entries of the mapping reach it), `reads` (each `column` and its `table`), `missing` (columns the tables do not hold), `sql` (absent when no source column is read) and `keys`. Written in the control plane from the tables' shape, which is read with the flow's own connection reference; no row is read and nothing is run ([the Mappings page](gui-build.md#mappings)). |
| `POST /flows/{pipelineId}/value-proof` | operate | body `target`, `values`, `cause` (a finding's first cause as the check answered it), `sourceValues`, `looked`, `cacheVersion`, `mapping`, `run` (`values`, `records` or `cache`; none runs nothing), `limit` (200, at most 1,000); `interface`, `partition` | The proof of one finding: `steps`, each a read-only statement the control plane writes from the flow and the mapping (`step`, `title`, `proves`, `runsOn`, `where`, `language`, `statement`, `runnable`), the one `run` names with its `result` (`columns`, `rows`, `more`), and `notes`. Run in the control plane, on the flow's source with its own connection reference or on the catalog's cache; nothing is written ([why an attribute fails](value-proof.md)). |
| `POST /flows/{pipelineId}/check-values` | operate | body `targets` (template paths, at most 200), `values`, `maxRows` (10,000; 0 for the whole scope), `samples` (20), `skipSamples`, `mapping`, `dryRun` ([a dry run](dry-run.md), which names no `targets`); `interface`, `partition` | 202 with a compute task that finds the rows whose values the mapping's template will not take. |
| `POST /flows/{pipelineId}/check-values/export` | operate | the same; the GUI names one attribute in `targets` | 202 with a compute task that runs the same check and writes the rows failing the attributes named to an Excel workbook, each with the source columns they read, its result `flow`, `interface`, `rowsChecked`, `issues`, `listed` (fewer than `issues` when they do not fit, which the file says), `checkedUtc` and `workbook`, the file as Base64. |
| `GET /templates` | read | | Every file of every synced repository's template folders, as its last sync recorded it: `repoId`, `repository`, `path`, `folder`, the `kind` and `version` it holds or the `problem` why it holds none, `seenUtc`, and the kind its template is linked to as its `parent`, when it is ([what the sync records](templates.md#what-the-sync-records), [linked templates](templates.md#linked-templates)). |
| `GET /templates/detail` | read | `repoId`, `path`, `scope` | The template one repository's file holds, read from the file and laid out variable by variable, with the file it was read from (`file`), the kind it is linked to (`parent`), and the kinds of the repository's templates linked to it, which a mapping of it can link as children with `$child` (`children`, [mapping $child](../flow/mapping-child.md)); with `scope`, the cached types each variable can read. 404 for a file the sync did not record; 422 for one that holds no template, has changed since the sync, or whose repository's folder cannot be had on this host. |
| `GET /templates/schema` | read | `repoId`, `path` | The template one repository's file holds, as a template file to save under the file's own name ([a template as a file](templates.md#a-template-as-a-file)); 404 and 422 as for `detail`. |
| `GET /templates/resolve` | read | `repoId`, `path`, `kind`, `version` | The template a document at `path` in a synced repository reads for `kind` (exactly `version` when given), as the template folders on its path held them at the last sync ([template folders](templates.md#template-folders)): `found`, `kind`, `version`, the file (`file`) or why there is none (`problem`), and `suggestedPath`, where the nearest folder would keep the template's file. |
| `POST /templates/preview` | read | body `kind`, `schema`, `scope`, `release` | A schema laid out without keeping it, bundled with the shared schemas it refers to from `release`. |
| `GET /templates/osdu/releases` | read | | The releases of the OSDU data definitions, newest first, and which are in the local copy. |
| `GET /templates/osdu/schemas` | read | `release` (newest when left out) | Every record kind a release publishes. |
| `GET /templates/osdu/schema` | read | `release`, `kind` | One kind's schema from a release, bundled, with the template version its file holds. |
| `GET /templates/osdu/file` | read | `release`, `kind` | One kind's schema from a release as the template file a template folder keeps, bundled and naming its kind, to save under the kind's file name ([the OSDU data definitions](templates.md#the-osdu-data-definitions)). |
| `GET /templates/osdu/compare` | read | `fromRelease`, `fromKind`, `toRelease`, `toKind` | Two versions of one kind compared: breaking, additive and wording changes, variable by variable, each weighed against what the synced mappings of the kind write ([weighing a change](template-versions.md#weighing-a-change)). |
| `GET /templates/osdu/compare/report` | read | `fromRelease`, `fromKind`, `toRelease`, `toKind`, `format` (`html`, `md`, or `json` when left out) | The report on moving from one version to the other, as a file to save, read against the synced mappings of the kind: which changes are significant, what each mapping has to change, and every change with what it asks of a mapping ([the report](template-versions.md#the-report)). |
| `POST /templates/osdu/sync` | operate | body `release` | Reads the release list again and downloads the release when it is not on disk. |
| `GET /mapping-builder/repos` | read | | The repositories a mapping can be written for, with their delivery flows and the parameters each renders with. |
| `GET /mapping-builder/caches` | read | | Every partition cache, its flows, current version and types. |
| `POST /mapping-builder/draft` | read | body `scope`, `repoId`, `templatePath`, `name`, `mappingVersion`, `system` | A new mapping draft for the template a synced repository's file holds. |
| `POST /mapping-builder/compose` | read | body `scope`, `draft`, `parameters`, `repoId`, `path` | The draft as YAML, its issues, and whether it loads and passes the preflight. |
| `POST /mapping-builder/parse` | read | body `yaml`, `path`, `repoId` | A mapping document as a draft the builder edits. |
| `POST /mapping-builder/shape` | read | body `yaml`, `path`, `parameters`, `repoId` | The shape of the records the mapping renders, drawn against its template without a row or a cache. |
| `POST /mapping-builder/coverage` | read | body `yaml`, `path`, `repoId` | What the mapping fills of its template and what it leaves required and empty. |
| `POST /mapping-builder/outline` | read | body `yaml`, `path`, `repoId` | What the mapping does, laid out for a person to read: what it reads, how each property of the record is filled and the lines that write it, how many template properties it leaves unfilled, and its issues. Nothing is rendered and no data is read ([a mapping's overview](mapping-overview.md#the-outline)). |

With `repoId`, a document of that synced repository reads its template from the template folders on its `path`, as the
last sync recorded them, each read from its file in the repository's synced folder; without it, from the templates every
synced repository holds: the version it names, or for a kind named alone the one the repository synced most recently
holds. A document that does not load, or whose template cannot be read, is an answer with its issue on `shape` and
`coverage`, not an HTTP error. See [templates](templates.md) and [preflight](preflight.md).

## Caches

Every cache route but `GET /caches` names one partition's cache with `scope` (or `partition` on `/cache/streams`).

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `GET /caches` | read | `repoId` | Every partition cache: the cache flows filling it (each with the `retentionDays` it declares), the types they declare, the current version, the partition's `retentionDays`, and how many versions it keeps (`versionsKept`). |
| `GET /cache/streams` | read | `partition` (required) | Where each cached type comes from (the flows upstream of its cache flow), which delivery flows read it, and its state. |
| `GET /cache/items` | read | `scope`, `type`, `search`, `version`, `page`, `pageSize` | The cached records of one version (the current one by default). |
| `GET /cache/items/sql` | read | `scope`, `type`, `search`, `version`, `pageSize` | The T-SQL that reads in SSMS on the catalog database the first page `GET /cache/items` lists of the type with the same values, a column per field: `scope`, `version`, `typeName`, `sql` ([the SQL of a table's rows](mapping-overview-sql.md)). Nothing is run. |
| `GET /cache/versions` | read | `scope` | The versions, newest first, with the flow and run that wrote each, and `prunedUtc` once the retention pruned a version's records. |
| `GET /cache/history` | read | `scope`, `type` | Each version with how many records it changed, added and removed, and `beforePruned` when the version before it is pruned. |
| `GET /cache/diff` | read | `scope`, `from`, `to`, `type`, `change`, `search`, `page`, `pageSize` | What changed between two versions (`to` defaults to the current one). |
| `GET /cache/tags` | read | `status` (`pending`, `approved`, `rolling`, `delivering`, `rejected`, `applied`), `scope`, `page`, `pageSize` | The cache changes delivered records were built from, and what each reaches. An AI client (a call the MCP server marked, an assistant run) gets `oldValue` and `newValue` null and a `summary` without the values. |
| `GET /cache/gaps` | read | `scope`, `type`, `empty`, `page`, `pageSize` | What delivered records were built without, most records first. |
| `POST /cache/prune/preview` | operate | body `scope`, `keepDays`, `versionsKept` | What purging the cache's history, keeping `keepDays` (0 to 36500) and at most `versionsKept` versions (2 to 1000), each the partition's own when left out, would prune: `keepDays`, `versionsKept`, `kept`, `pruned`, `rows`, `summary`. Changes nothing. |
| `POST /cache/prune` | admin | body `scope`, `keepDays`, `versionsKept` | Purges the cache's history as the preview says, and records the admin and the time on every version it prunes. |
| `PUT /cache/retention` | admin | body `scope`, `versionsKept` | Sets how many versions of the partition's cache keep their records (2 to 1000, the current one counted) and applies it at once, answering what it pruned as a purge does, its `summary` starting `The cache of partition '<p>' keeps <n> versions from now on.` ([How many versions are kept](partition-cache.md#how-many-versions-are-kept)). |

A version whose records the partition's [retention](partition-cache.md#retention) pruned stays listed by
`/cache/versions` and `/cache/history`, its counts unchanged. `GET /cache/items` naming it, and `GET /cache/diff` naming
it on either side, answer `410 Gone` (`Version <v> of the cache of partition '<p>' was pruned at <time> by the cache's
retention: ...`), which a client tells apart from `404` for a version the cache never held. A purge answers `400` for days
or versions out of range and `404` for a partition whose cache holds no version; `PUT /cache/retention` answers `400` for
a number out of range (`A partition's cache keeps from 2 to 1000 versions, the current one counted, not <n>: ...`) and
`404` for a partition that is not registered.

See [the partition cache](partition-cache.md).

## The OSDU order

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `GET /order/releases` | read | | The built releases of OSDU's lineage, newest built first, each with its commit, who built it and when, its kinds and relationships, and the kinds it could not read. |
| `POST /order/releases` | operate | body `release` | Builds the release (the newest when null) from the OSDU data definitions, downloading it when the control plane does not have it, and replaces an earlier build of it. `404` for a release the data definitions do not have, `502` when they cannot be reached. |
| `GET /order/releases/{release}/entities` | read | | Every entity type of a built release with its kinds and how many types it refers to and is referred to by. `404` for a release not built. |
| `GET /order/releases/{release}/graph` | read | `entity` (required), `depth` (1 to 4), `direction` (`both`, `out`, `in`) | The part of the release around the entity type: the types and the references between them, with the properties behind each, cut at 150 types (`truncated`). |
| `GET /order/partitions` | read | | Each partition's order with every repository's deliveries: levels, deliveries, references kept and cut, warnings, and what the order could not read. |
| `GET /order/schedules` | read | | Every schedule running a delivery, the schedules it runs best after with the timing (`chained`, `firesFirst`, `firesAfter`, `notFiring`, `unknown`) and the reasons, the deliveries it refers to that no schedule runs, and the schedules that refer to each other in a circle. |

See [the OSDU order](osdu-order.md).

## Partitions and the central configuration

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `GET /partitions` | read | | Every registered partition, and every partition something is still kept under, each with `configured`: true for one the control plane's configuration names. |
| `POST /partitions` | admin | body `name`, `description`, `isDefault` | 201 with the partition; the first one registered becomes the default. 409 `Set by configuration` for `isDefault` while a configured partition is the default. |
| `PUT /partitions/{name}` | admin | body `description` | Sets what a partition is for. 409 `Set by configuration` for a configured partition. |
| `POST /partitions/{name}/default` | admin | | Makes it the partition a run that names none runs in. 409 `Set by configuration` while a configured partition is the default. |
| `DELETE /partitions/{name}` | admin | | 204; nothing kept under it is deleted. The default is refused while others are registered, and a configured partition with 409 `Set by configuration`. |
| `GET /config` | read | `repoId`, `partition` | Every property of every scope, values shown (a property never holds a secret), ordered by name, repository and partition, each with `configured`: true for a value the control plane's configuration sets; `repoId` narrows it to one repository's, `partition` to one partition's, both to that repository's in that partition. 400 for a `partition` that is not a data-partition-id. |
| `PUT /config/{name}` | admin | body `value`, `description`; `repoId`, `partition` | Sets a property for the control plane, a repository or a partition, through the store checks `sqlflow config set` makes (value and description trimmed). 400 `Configuration property refused` on a refusal, 404 `Repository not found` for a `repoId` the catalog does not hold, 409 `Set by configuration` for a value the configuration sets. |
| `DELETE /config/{name}` | admin | `repoId`, `partition` | 204, or 404 when it was not set there; 409 `Set by configuration` for a value the configuration sets. The repository is not looked up, so a deleted repository's properties can be removed. |
| `GET /config/effective/{repoId}` | read | `partition` | What a run of the repository's flows is given, flattened. |

The control plane's configuration names the partitions and their values (`Osdu:Partitions`), and registers them when it
starts. What it sets is changed only there: each `409 Set by configuration` carries a message naming the setting to
change, for example
`Partition 'dev' is set by the control plane's configuration, which describes it: change Osdu:Partitions:dev:Description there.`

See [partitions](partitions.md), [configured partitions](partitions.md#configured-partitions),
[sqlflow partition](../cli/partition.md) and [sqlflow config](../cli/config.md).

## Compute usage

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `GET /compute-usage` | admin | `from`, `to` | The compute usage of the UTC days `from` to `to` (`yyyy-MM-dd`, both included; the last 30 days when left out, at most 1,100 days): `totals`, each day that has usage, each flow's share under its team with the largest first, and `workKeptFromUtc`, when the oldest piece of work still listed one by one ended. 400 `Compute usage request refused` for a day not written `yyyy-MM-dd` or a period that ends before it starts. |
| `GET /compute-usage/work` | admin | `from`, `to`, `team`, `repo`, `project`, `flow`, `after`, `take` | The pieces of work of the period, newest first, with every value their compute units were worked out from: `take` a page (1 to 500, 100 when left out), `next` naming the page that follows as `after`. A filter left out is not applied; an empty one asks for the work that names none. |
| `GET /compute-usage/teams` | admin | | Every folder of a synced repository that names a team, by repository then folder. |

See [compute usage](compute-usage.md).

## The explorer and search terms

The explorer reads OSDU through the partition's own connection, the platform and client its configuration names, and
needs no flow ([how it reaches OSDU](explorer.md#how-it-reaches-osdu)); the GUI names the partition with `partition` or
the workbench header.

| Route | Policy | Parameters | Answers |
| --- | --- | --- | --- |
| `GET /explorer/connection` | read | `partition` | Whether the partition's connection can be made: `partition`, `available`, the `endpoint` it reaches, or the `reason` it cannot be. |
| `POST /explorer/types` | operate | body as `search`; `partition` | The kinds a search finds, each with its count. |
| `POST /explorer/search` | operate | body `text`, `lucene`, `mentions`, `kind`, `filters`, `sort` (`relevance`, `modified`, `created`), `offset`, `limit` (100), `facet`, `columns`; `partition` | One page of the records a search finds. |
| `POST /explorer/fields` | operate | body `kind`; `partition` | The properties a kind's records hold. |
| `POST /explorer/read` | operate | body `targetId`, `version`; `partition` | One record from the storage service, with its version list. |
| `POST /explorer/validate` | operate | body `targetId`, `version`, `schema`, `templateVersion`, `mapping`; `partition` | One record checked against its kind's schema, and with `mapping` (a synced mapping's id, as `GET /mappings` lists it) against that mapping's record-stage assertions, under the verdict's `assertions`. |
| `POST /explorer/validate-list` | operate | body `search`, `max` (1 to 1,000), `schema`, `mapping`; `partition` | The records a search finds checked and counted by the rules they break, and with `mapping` by the assertions they fail (`mapping`, `asserted`, `failingAssertions`, `assertions`, and each record's `assertionFailures`). |
| `POST /explorer/element-queries` | operate | body `kind`, `path`, `section`, `value`, `values` | The Lucene query finding records that hold an element, from the template of the kind a synced repository holds alone. |
| `POST /explorer/referenced-by` | operate | body `type`, `refresh`; `partition` | The types whose records name records of a type, from the partition's schemas. |
| `GET /explorer/dimension/candidates` | operate | `kind` | The keys the template of a kind a synced repository holds suggests for a dimension. |
| `POST /explorer/dimension/keys` | operate | body `kind`, `query`, `path`; `partition` | The commonest keys of a drafted dimension's path. |
| `POST /explorer/dimension/compose` | operate | body `draft`, `example`; `partition` | A drafted dimension as YAML, checked; nothing is saved. |
| `POST /explorer/dimension/preview` | operate | body `draft`; `partition` | The commonest keys of a drafted dimension made into the rows a build would make; nothing is saved. |
| `POST /explorer/cache/compose` | operate | body `draft` | A drafted cached type as YAML, checked, with the cache flows caching the type already; nothing is saved. |
| `POST /explorer/cache/preview` | operate | body `draft`; `partition` | The first records of a drafted cached type as a refresh would cache them; nothing is saved. |
| `GET /search-terms` | read | `entityType`, `kind`, `orphans` | The search terms of an entity type, or of every one. |
| `GET /search-terms/entity-types` | read | | The entity types with how many terms each has. |
| `GET /search-terms/{termId}` | read | `entityType` | One term; 404 when unknown. |
| `PUT /search-terms/{termId}` | author | `entityType`; body `name`, `excluded`, `route`, `note` | Refines a term. |
| `DELETE /search-terms/{termId}/refinement` | author | | Removes what people made of the term. |
| `POST /search-terms/delete` | author | body `terms`, `entityType` | Deletes terms from the search in one save. |
| `POST /search-terms/restore` | author | body `terms`, `entityType` | Offers deleted terms again. |

See [the explorer](explorer.md) and [search terms](search-terms.md).

## The other flow kinds' routes

The routes of assertions, dimensions, inventories, removal flows, downloads and retention are on a page of their own:
[the delivery API for the other flow kinds](api-flow-kinds.md).

## Running an OSDU flow, and search

There is no delivery route for starting a run: an OSDU flow is run with SQLFlow's `POST /api/v1/runs`, whose body carries
`operation`, `values` and `payload` as the kind defines them ([running an OSDU flow](../cli/run.md)). The module also adds
a `records` category to SQLFlow's `GET /api/v1/search/all`, answered from the same ledger lookup as `GET /records`.

## See also

- [The control plane: what OSDU Delivery adds](control-plane.md)
- [Authentication and identity](authentication-and-identity.md)
- [The ledger](ledger.md)
- [SQLFlow's control plane](../../../../sqlflow/docs/reference/concepts/control-plane.md)
