---
id: delivery-flow-overview
title: "Anatomy of the OSDU documents: eight flow kinds, mappings, dictionaries and the repository document"
type: flow-reference
summary: "The documents OSDU Delivery adds to SQLFlow (eight flow kinds, mappings, dictionaries, the repository document), how they chain, and how to lay them out."
keywords:
  - flowtype
  - documenttype
  - document kinds
  - osdu flow kinds
  - delivery flow
  - cache flow
  - mapping document
  - dictionary document
  - repository layout
  - flow naming
  - mappings folder
  - strict keys
  - operations
  - telemetry
  - repository document
  - lifecycle
  - ignored delivery flow
yamlPath: "flowType, documentType"
related:
  - flow-overview
  - concept-environments
  - delivery-flow-delivery
  - delivery-flow-mapping
  - delivery-flow-cache
  - delivery-concept-overview
  - delivery-cli-validate
  - delivery-cli-run
  - cli-validate
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Documents/DeliveryFlowKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/RetrievalFlowKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/CacheFlowKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/AssertionFlowKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/DimensionFlowKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/InventoryFlowKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/DownloadFlowKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/DictionaryDocumentKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/RepositoryDocumentKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/DeliveryDocumentLoader.cs
  - osdu/src/SqlFlow.Delivery/Documents/YamlModels.cs
  - osdu/src/SqlFlow.Delivery/Documents/DeliveryLayout.cs
  - osdu/src/SqlFlow.Delivery/Documents/MappingCatalog.cs
  - osdu/src/SqlFlow.Delivery/Documents/DictionaryCatalog.cs
  - osdu/src/SqlFlow.Delivery/Engine/DeliveryServices.cs
  - osdu/src/SqlFlow.Delivery/Engine/DeliveryRunPayload.cs
  - osdu/src/SqlFlow.Delivery/Engine/RunArtifacts.cs
  - osdu/src/SqlFlow.Delivery/Model/FlowDefinition.cs
  - sqlflow/src/SqlFlow.Yaml/YamlDocumentLoader.cs
  - sqlflow/src/SqlFlow.Yaml/FlowDocumentKinds.cs
  - sqlflow/src/SqlFlow.Cli/Program.cs
---

# Anatomy of the OSDU documents: eight flow kinds, mappings, dictionaries and the repository document

OSDU Delivery is SQLFlow with a module installed, so every SQLFlow document still works exactly as
[SQLFlow's flow overview](../../../../sqlflow/docs/reference/flow/overview.md) describes it: file flows, `ing`, `exp`,
`sp`, `batch` and the rest. The module adds eleven document kinds of its own: eight flow kinds, selected by `flowType` like
SQLFlow's, and three companion documents, selected by `documentType`, that flows read but that never run. This page is the
map of those eleven: what each is for, how SQLFlow dispatches them, what they share, how they chain after SQLFlow's own
flows, and how a repository lays them out. Each kind's keys are on its own page.

## Where the OSDU documents sit in a chain

Data reaches OSDU through SQLFlow's flows first. A file flow lands the source files into a `pre` table and refreshes its
typed view, an `ing` flow upserts that view into a keyed ingestion table, and only then does an OSDU flow read the table.
The module adds no reader of its own for source files.

```text
source files --file flow--> pre.Wellbore + pre.v_Wellbore --ing flow--> silver.Wellbore --delivery flow--> OSDU
                                                                                         \--> the ledger (osdu schema)
```

| Step | Document | Documented by |
| --- | --- | --- |
| Land the files | A file flow (no `flowType`) | SQLFlow: [source](../../../../sqlflow/docs/reference/flow/source.md), [pre-ingestion views](../../../../sqlflow/docs/reference/concepts/pre-ingestion-transform.md) |
| Key the rows | `flowType: ing` | SQLFlow: [ingestion flows](../../../../sqlflow/docs/reference/flow/ing.md) |
| Render and deliver | `flowType: delivery`, pinning a `documentType: mapping` | This corpus: [delivery flow](delivery.md), [mapping](mapping.md) |
| Everything after delivery | `cache`, `retrieval`, `assertion`, `dimension`, `inventory`, `removal`, `download` | This corpus, one page per kind |

SQLFlow's lineage orders all of them in waves, so a delivery runs after the `ing` flow that loads its table, and an
assertion after the delivery that writes the type it tests ([lineage](../concepts/lineage.md)).

## The document kinds

| Discriminator | Kind | What it does | Default operation | Page |
| --- | --- | --- | --- | --- |
| `flowType: delivery` | Delivery flow | Reads the rows an ingestion table changed, renders each through its pinned mapping and delivers it to OSDU, recording everything in the ledger | `deliver` | [delivery](delivery.md) |
| `flowType: cache` | Cache flow | Captures OSDU reference data, ingestion tables, dictionaries and dimensions into one versioned cache per partition, which mappings render against | `refresh` | [cache](cache.md) |
| `flowType: retrieval` | Retrieval flow | Pages OSDU's search index into JSON Lines files on the lake, with a manifest per run | `retrieve` | [retrieval](retrieval.md) |
| `flowType: assertion` | Assertion flow | Runs tests of what a partition holds (counts, values, references, schema conformance, bulk data) and keeps each run's report | `test` | [assertion](assertion.md) |
| `flowType: dimension` | Dimension flow | Reads every distinct value of an attribute of OSDU records, cleans each into a value a person picks, and keeps both with the search filter they stand for | `build` | [dimension](dimension.md) |
| `flowType: inventory` | Inventory flow | Keeps every id and version a kind holds in a partition and compares them with the ledgers: orphans, missing records, ids a ledger forgot | `build` | [inventory](inventory.md) |
| `flowType: removal` | Removal flow | Reads the keys a source holds now, whole, and the keys it lists as removed, compares them with a delivery flow's ledger, and takes out of OSDU, once, the records the source no longer holds | `remove` | [removal](removal.md) |
| `flowType: download` | Download flow | Writes every record of OSDU kinds in a partition to a folder, a JSON file each named after its id, writing again only what is new or changed, and keeps the version each file holds | `download` | [download](download.md) |
| `documentType: mapping` | Mapping | How one row of an ingestion table becomes one OSDU record of one kind, pinned by `Name@version`, and what its `enrich:` adds to the record; with `enrichment: true`, what an enrichment renders | (never runs) | [mapping](mapping.md), [enrichments](enrich.md), [enrichment mappings](mapping-enrichment.md) |
| `documentType: dictionary` | Dictionary | A small lookup table kept in the repository, held in a partition's cache by a cache flow | (never runs) | [dictionary](dictionary.md) |
| `documentType: repository` | Repository document | The code of the repository, `osdu-delivery.yaml` at its root, which every run of its flows carries in the correlation id of its OSDU requests | (never runs) | [repository](repository.md) |

The OSDU verbs of the `sqlflow` command line (`check`, `preview`, `values`, `records`, `cache`, `template`,
`assertions`, `dimensions`, `inventory`, `removal`, `config`, `partition`) work with these documents and what their runs record.
Running one is SQLFlow's `sqlflow run` or `sqlflow trigger` with the kind's operation
([running an OSDU flow](../cli/run.md)).

## How SQLFlow dispatches them

The module registers each flow kind with SQLFlow's document loader (`IFlowDocumentKind`) and each companion document as
an `ICompanionDocumentKind`, in every host: the control plane, a worker node, the CLI. SQLFlow's loader probes the root
`flowType`, finds no built-in kind of that name, and hands the document to the registered kind. A `flowType` nothing knows
fails with SQLFlow's menu, followed by the registered kinds:

```text
ERROR  flows/x.yaml: unknown flowType 'deliver'. Use 'ing' for a table-to-table ingestion flow, ... or omit flowType
for a file flow. Registered kinds: 'assertion' for run qualified tests of what an OSDU partition holds ..., 'cache' for
capture OSDU reference data, dictionaries and ingestion tables into a versioned cache ..., 'delivery' for deliver records
from ingestion tables into OSDU, 'dimension' for ..., 'download' for ..., 'inventory' for ..., 'removal' for ...,
'retrieval' for ....
```

A document with a `documentType` is a companion: `sqlflow validate` and the repository sync read it under its own type
and never treat it as a file flow. An unknown one fails the same way:

```text
ERROR  b.yaml: unknown documentType 'mappings'. Registered document types: 'dictionary' for a lookup table a cache flow
holds in the partition's cache, 'mapping' for how a delivery flow renders the rows of an ingestion table into records of
one OSDU kind, 'repository' for the code a repository's runs carry in the correlation id of their OSDU requests.
```

One registration owns both the delivery flows and the mappings they pin, and each says what it is in its own words: the
mapping's description in that list is what a mapping is, not what a delivery flow does.

## What every OSDU document shares

### Unknown and repeated keys are errors

SQLFlow's own loaders ignore a key they do not know. The module's loaders do not: every OSDU document is read strictly,
so a misspelled key and a key written twice in one map both fail the load with the line and column.

```text
ERROR  flows/welldb-wellbore-03-delivery.yaml: invalid YAML at line 14, column 3 - Property 'wrok' not found on type 'SqlFlow.Delivery.Documents.FlowSourceYaml'.
ERROR  flows/welldb-wellbore-03-delivery.yaml: invalid YAML at line 4, column 1 - Encountered duplicate key batch
```

The type named in the first message tells you which block the key was in (`FlowSourceYaml` is `source:`).

### The platform envelope

`name`, `batch`, `description`, `schedule`, `mode` and `lifecycle` are SQLFlow's envelope keys: the platform reads them
for every kind, built in or registered, and the OSDU loaders let them pass. A schedule, a membership such as
`schedule: welldb-hourly`, `mode: manual` and `lifecycle: development` behave exactly as SQLFlow documents them
([schedule](../../../../sqlflow/docs/reference/flow/schedule.md), [flow overview](../../../../sqlflow/docs/reference/flow/overview.md)).
`name` is required on every flow kind, and the flow's identity derives from it as for any SQLFlow flow.

`lifecycle` says how far a flow has come (`development`, which a flow that does not say is, `test` or `production`), and
decides which of the estate's environments take it: with dev, test and prod reading one repository, a flow of lifecycle
`development` is ignored in test and prod, and the repository's page there lists it under **Ignored pipelines**
([which flows an environment takes](../../../../sqlflow/docs/reference/concepts/environments.md#which-flows-an-environment-takes)).
For the OSDU flows that means:

- **A chain is promoted together.** The pre-ingestion, ingestion and OSDU flow each say `lifecycle` for themselves. A delivery
  flow taken without the ingestion flow in front of it finds no table to read, or one nothing refreshes.
- **A cache flow is promoted no later than the flows that render with it.** One that was never taken caches nothing in that
  environment, and one ignored later keeps the records it cached and is not refreshed.
- **A mapping has no lifecycle.** Mappings, dictionaries and templates reach every environment with the commit, whichever
  flows use them. While a mapping's next version is built, give it a file of its own (`WellLog@1.1.0`) and pin that
  version in the `development` flow; the production flow keeps the one it pins.
- **The ledger stays.** A delivery flow lowered from `production` stops delivering in prod and keeps its ledger there: its
  records and their history are shown as before, and can still be verified or removed. Raised again, it goes on from
  that ledger, so nothing is sent twice.

A schedule fire of an OSDU flow can name the operation and the values it runs with (`schedule.operation`,
`schedule.values`), since a fire supplies nothing else.

### Secrets are references

Every credential an OSDU document holds (`target.auth` or `source.auth` secrets, the token URL, the ingestion connection)
is a `${env:NAME}` or `${keyvault:vault/secret}` reference, resolved on the host that runs the flow. Each kind reports
its credential references to SQLFlow's secret-hygiene check, so a literal secret is flagged the way SQLFlow flags one in
any flow ([connections and secrets](../../../../sqlflow/docs/reference/concepts/connections-and-secrets.md)).

### Parameters and partitions

Every flow kind may declare `parameters`: named run values a run supplies with `--set name=value` (or a schedule with
`values`), used as `{name}` tokens where the kind allows them. A parameter may list its `choices`, and a delivery flow's
may look its values up in a column of its record table; the run form offers them, and one rule decides what a run takes
([parameters](parameters.md)). The OSDU partition a run acts in is not a parameter but a
run value of its own, `partition`. Every kind except retrieval may list its partitions under `partitions`; a flow that
names none and has no `data-partition-id` header serves every partition registered with the catalog
([partitions](../concepts/partitions.md)).

### Operations

A run of an OSDU flow performs one operation of its kind, named with `--operation` (the default when left out is the
first one listed):

| Kind | Operations |
| --- | --- |
| delivery | `deliver`, `plan`, `intake`, `drain`, `verify`, `replan`, `sync`, `reverse`, `undo`, `remove`, `delete-ledger` |
| cache | `refresh`, `plan` |
| retrieval | `retrieve`, `plan` |
| assertion | `test`, `plan` |
| dimension | `build`, `plan` |
| inventory | `build`, `reconcile`, `plan`, `remove`, `restore`, `match`, `duplicates` |
| removal | `remove`, `plan` |
| download | `download`, `plan` |

`plan` writes nothing to OSDU on every kind. Each kind also accepts a JSON payload (`--payload`) of its own and refuses
what does not belong to it: a cache run names `types`, a retrieval run takes only `force`, an assertion run names `tests` or `tags`, a dimension run `dimensions`, an inventory run `inventories`, a removal
run `entries`, a download run `downloads` and `force`. What each
operation and payload does is on [running an OSDU flow](../cli/run.md).

### Run artifacts

A run writes the same artifacts as any SQLFlow run, under `.sqlflow/runs/<flow>/` beside the flow file: `run.json` (the
kind's outcome), `run.log` and `trace.sql`. The `flowKind` recorded is the `flowType` value (`delivery`, `cache`, ...).
`sqlflow run` echoes the run log live and ends with SQLFlow's line for a registered kind:

```text
OK  delivery 'welldb-wellbore-03-delivery' completed in 4.2186943s
  run log: .../flows/.sqlflow/runs/welldb-wellbore-03-delivery/...
```

`--json` prints the kind's outcome instead ([run artifacts](../../../../sqlflow/docs/reference/concepts/run-artifacts.md)).

### The correlation id of a run's requests

Every OSDU request a run sends carries `correlation-id: osdu-delivery-<repository>-<operation>-<run id>`, so the run
can be followed into the platform's own logs: the `code` of the [repository document](repository.md) nearest above the
flow's file, the flow's operation code, and the run's id. Every kind may name its operation code under `telemetry`; left
out, a run carries its kind's (`dlv`, `cache`, `ret`, `ast`, `dim`, `inv`, `rmv`, `dwn`). The run log's first lines say what the
requests carry, and no `headers` block may set the header itself ([request correlation](../concepts/request-correlation.md)).

```yaml
telemetry:
  operation: whdr
```

### Which kinds need the repository

A node runs a flow from a snapshot of its one file unless the flow needs files beside it, and otherwise from a checkout
of its repository at the run's commit. Every OSDU flow kind needs the checkout: each run reads the
[repository document](repository.md) above its flow for the code its requests carry. Beyond that, a delivery flow reads
its mappings there; dimension and assertion flows read the templates of the kinds they read from the
[template folders](../concepts/templates.md#what-a-document-reads) on their path (and a dimension's cleaning step reads
its dictionary's file); a cache flow reads the dictionaries it holds; and a removal flow opens the delivery flows it names
and reads their mappings.

## The shape of each kind

One document of each kind, from the example estate used throughout this corpus (a well database exported as files,
`welldb`): the whole file where it is short, else its top, with `# ...` where lines are left out and a first line that
names the file. Each kind's page shows the whole file and has the full key reference.

### flowType: delivery

```yaml
# flows/welldb-wellbore-03-delivery.yaml: its top, the comments and the run settings left out
flowType: delivery
name: welldb-wellbore-03-delivery
batch: welldb

partitions:
  - name: dev

source:
  connection: ${env:OSDU_DATA_DB}
  record:
    object: OsduData.silver.Wellbore
    key: [wellbore_name]
    primaryKey: RecId
  lastModified: update_date
  work: ../.work/wellbore

render:
  mapping: Wellbore@1.3.0

change:
  detect: renderedHash
  onUnchanged: skip

target:
  endpoint: ${env:OSDU_URL}
  auth:
    type: oauth2ClientCredentials
    secondarySecretRef: ${env:OSDU_CLIENT_ID}
    secretRef: ${env:OSDU_CLIENT_SECRET}
    token:
      url: ${env:OSDU_TOKEN_URL}
      body:
        scope: ${env:OSDU_SCOPE}
  protocol: storage

# ... reliability, parallelism, schedule, verify
```

`render.mapping` is pinned as `Name@version`; a floating reference fails with
`render.mapping 'Wellbore' must be pinned as 'Name@version'; floating references are not allowed.` A source that
delivers several kinds declares `interfaces` instead of one record table and mapping ([interfaces](interfaces.md)).

### documentType: mapping

```yaml
# mappings/Wellbore@1.3.0.yaml: the whole file, its comments left out
documentType: mapping
name: Wellbore
version: 1.3.0
template:
  kind: osdu:wks:master-data--Wellbore:1.3.0
  version: 58d6bdbd9d066a06
description: The well database's wellbores (one record per wellbore), each naming its well.

dataset:
  system: welldb
  key: [wellbore_name]
  label: "{wellbore_name} ({well_name})"
  identity: [wellbore_name, well_name]

parameters:
  dataPartition:
    required: true
    description: The OSDU data partition record ids and references are minted in.
  aclOwner:
    required: true
    description: The entitlements group that owns every record this mapping renders (acl.owners).
  aclViewer:
    required: true
    description: The entitlements group that may read every record this mapping renders (acl.viewers).
  legalTag:
    required: true
    description: The legal tag every record this mapping renders carries (legal.legaltags).

searches:
  Well:
    kind: "osdu:wks:master-data--Well:*"
    schema:
      kind: osdu:wks:master-data--Well:1.2.0
      version: d61b5c4745d024fc
    description: The partition's wells, found by name.

record:
  acl:
    owners: ["{$param.aclOwner}"]
    viewers: ["{$param.aclViewer}"]
  legal:
    legaltags: ["{$param.legalTag}"]
    otherRelevantDataCountries: [US]
  tags:
    DeliveredBy: osdu-delivery

  data:
    FacilityName:
      $from: wellbore_name
      $modifiers: [trim]
    WellID:
      $search: Well
      $findBy:
        - data.FacilityName = well_name
```

`template.version` is the 16-character version of the template, which a template folder on the mapping's path holds
([template folders](../concepts/templates.md#template-folders)); left out, the mapping fills the one version of the kind
the nearest folder holding it holds.
With no `dataset.idFrom`, each record's OSDU id ends in its delivery key, a UUIDv5 over `dataset.system` and the key's
values, so the same wellbore always gets the same id; `idFrom: key` makes it from the key itself
([the OSDU id](mapping.md#the-osdu-id)). The well it names is found on the platform by `searches`, here by name.

A mapping may add to each record it renders with `enrich:`: paths of the record, records of their own the record links
(a LAS file's dataset, a record of a custom kind) and its bulk data, each rendered by an enrichment mapping
(`enrichment: true`) from rows of its own that the flow binds under `source.datasets`; the record is sent once with every
enrichment in it, and the ledger keeps them under it ([enrichments](enrich.md), [enrichment mappings](mapping-enrichment.md)).

### flowType: cache

```yaml
# cache/welldb-lookups-00-cache.yaml: the whole file, its comments left out
flowType: cache
name: welldb-lookups-00-cache
batch: welldb

partitions: [dev]

source:
  connection: ${env:OSDU_DATA_DB}

types:
  - table: OsduData.silver.UnitAlias
    name: UnitAlias
    key: source_unit
    fields: [osdu_unit]
  - table: OsduData.silver.DepthUnitAlias
    name: DepthUnitAlias
    key: source_unit
    fields: [osdu_unit]
  - table: OsduData.silver.CurveDictionary
    name: CurveDictionary
    key: mnemonic
    fields: [log_curve_type_id, log_curve_main_family_id, log_curve_family_id, unit_quantity_id, unit]

schedule: welldb-cache
```

A type has one origin: `kind` (searched on OSDU, which needs `source.endpoint`), `table` (an ingestion table, which needs
`source.connection`), `dictionary`, or `dimension`.

### documentType: dictionary

```yaml
# dictionaries/curve-aliases.yaml: the whole file, its comments left out
documentType: dictionary
name: curve-aliases
description: Curve mnemonics the well database files under another curve, by the mnemonic they are filed under.
entries:
  GRC: GR
```

The file is `dictionaries/curve-aliases.yaml`, and its `name` must match the file name. The dimension flow groups the
curve mnemonics it reads through it.

### documentType: repository

```yaml
documentType: repository
code: wl
description: The well log flows.
```

The welldb sample keeps no repository document; this is its shape. The file is `osdu-delivery.yaml` at the repository's root, found by that name from each flow's folder, and every run of a
flow under it carries `wl` in the correlation id of its OSDU requests ([repository document](repository.md)).

### flowType: retrieval

```yaml
# flows/welldb-wellbore-04-retrieval.yaml: the whole file, its comments left out
flowType: retrieval
name: welldb-wellbore-04-retrieval
batch: welldb
mode: manual
description: The wellbores the well database delivered, read back from OSDU's storage into the lake.

parameters:
  deliveredBy:
    default: osdu-delivery
    description: The DeliveredBy tag of the records to retrieve, the one the sample's mappings write.

source:
  endpoint: ${env:OSDU_URL}
  # ... auth as on the delivery flow
  headers:
    data-partition-id: dev
  kinds:
    - osdu:wks:master-data--Wellbore:1.*.*
  query: 'tags.DeliveredBy:"{deliveredBy}"'
  incremental:
    field: modifyTime
    since: 2026-01-01T00:00:00Z
    lagMinutes: 5
  fetchRecords: true

target:
  location: abfss://lake@welldbstorage.dfs.core.windows.net/osdu/wellbores/{date}
  format: jsonl
  compression: gzip
  manifest: manifest.json
```

### flowType: assertion

```yaml
# flows/welldb-welllog-04-header-assertion.yaml: its top and first test (the whole file is on the assertion flow page)
flowType: assertion
name: welldb-welllog-04-header-assertion
batch: welldb

partitions: [dev]

parameters:
  logSource:
    default: COMPOSITE
    description: The well database's log source whose logs are tested, as the delivery flow's logSource names it.

source:
  endpoint: ${env:OSDU_URL}
  # ... auth as on the delivery flow
  ddmsRoot: /api/os-wellbore-ddms

# ... defaults, failRunOn, reliability, parallelism

schedule: welldb-welllog

tests:
  - name: logs-delivered
    description: Every log the delivery flow holds as delivered in this partition is in the search index, indexed cleanly.
    tags: [smoke, ledger]
    kind: osdu:wks:work-product-component--WellLog:1.4.0
    query: 'tags.DeliveredBy:"osdu-delivery" AND data.Name:"{logSource}"'
    read: index
    assert:
      - count: { atLeast: 1 }
      - delivered: welldb-welllog-03-header-delivery
      - indexed: true
  # ... three more tests
```

### flowType: dimension

```yaml
# flows/welldb-welllog-05-dimensions.yaml: its top and first dimension (the whole file is on the dimension flow page)
flowType: dimension
name: welldb-welllog-05-dimensions
description: The well logs, their wellbores and their curve mnemonics, as OSDU holds them, ready for a search panel.
batch: welldb
partitions: [dev]

parameters:
  deliveredBy:
    default: osdu-delivery
    description: The DeliveredBy tag of the records to read, the one the sample's mappings write.

source:
  endpoint: ${env:OSDU_URL}
  # ... auth as on the delivery flow
target:
  connection: ${env:SQLFLOW_CATALOG_DB}

dimensions:
  - name: WelldbWellLog
    description: Every well log the well database's flows delivered, by its name, with the wellbore it belongs to.
    kind: osdu:wks:work-product-component--WellLog:1.4.0
    query: 'tags.DeliveredBy:"{deliveredBy}"'
    path: id
    label: data.Name
    columns: { key: WellLogID, value: LogName }
    attributes:
      WellboreID: { path: data.WellboreID, keep: key }
  # ... two more dimensions

schedule: welldb-dimensions
# ... parallelism, views
```

### flowType: inventory

```yaml
# flows/welldb-osdu-06-inventory.yaml: the whole file, its comments left out
flowType: inventory
name: welldb-osdu-06-inventory
description: What OSDU holds of the well database's kinds, held against every ledger of the partition.
batch: welldb
partitions: [dev]

source:
  endpoint: ${env:OSDU_URL}
  # ... auth as on the delivery flow
inventories:
  - name: WelldbWells
    kind: "*:*:master-data--Well:*"
  - name: WelldbWellbores
    kind: "*:*:master-data--Wellbore:*"
  - name: WelldbWellLogs
    kind: "*:*:work-product-component--WellLog:*"
    versions: all

removal:
  findings: [orphan, stale]

schedule: welldb-inventory
```

### flowType: removal

```yaml
# flows/welldb-wellbore-05-removal.yaml: the whole file, its comments left out
flowType: removal
name: welldb-wellbore-05-removal
description: The wellbores the well database no longer holds, taken out of OSDU.
batch: welldb
partitions: [dev]

guard:
  maxPercent: 20

removals:
  - flow: welldb-wellbore-03-delivery
    keys:
      type: csv
      location: ../data/wellbore
      options:
        delimiter: ","
        header: true
        srcFile: "*.csv"

schedule: welldb-removal
```

### flowType: download

```yaml
# flows/welldb-osdu-07-download.yaml: the whole file, its comments left out
flowType: download
name: welldb-osdu-07-download
batch: welldb
mode: manual
description: Every well and wellbore record OSDU holds, written to the lake a JSON file each, named after its id.
partitions: [dev]

source:
  endpoint: ${env:OSDU_URL}
  # ... auth as on the delivery flow
target:
  location: abfss://lake@welldbstorage.dfs.core.windows.net/osdu/records

downloads:
  - name: Wells
    description: Every well record, whatever its authority, source and schema version.
    kind: "*:*:master-data--Well:*"
  - name: Wellbores
    description: Every wellbore record, whatever its authority, source and schema version.
    kind: "*:*:master-data--Wellbore:*"
```

## Laying out a repository

An OSDU flow lives in a git repository the control plane syncs, next to what it renders with and the flows that feed
it. The product only reads the repository. The usual layout is one folder per source, which the catalog and the GUI call
a project:

```text
repo/
  .sqlflow/env                                    local development values (git-ignored), see SQLFlow's environment variables
  osdu-delivery.yaml                              documentType: repository, the code every run's requests carry
  welldb/
    schedules.yaml                                the schedules the flows join
    data/wellbore/                                where the pre flow's files are dropped, a folder per source table
    flows/welldb-wellbore-01-pre.yaml             file flow: lands the files into pre.Wellbore
    flows/welldb-wellbore-02-ing.yaml             flowType: ing: keys them into silver.Wellbore
    flows/welldb-wellbore-03-delivery.yaml        flowType: delivery
    flows/welldb-wellbore-04-retrieval.yaml       flowType: retrieval
    flows/welldb-wellbore-05-removal.yaml         flowType: removal
    flows/welldb-welllog-01-curves-pre.yaml
    flows/welldb-welllog-01-header-pre.yaml
    flows/welldb-welllog-02-curves-ing.yaml
    flows/welldb-welllog-02-header-ing.yaml
    flows/welldb-welllog-03-header-delivery.yaml
    flows/welldb-welllog-04-header-assertion.yaml flowType: assertion
    flows/welldb-welllog-05-dimensions.yaml       flowType: dimension
    flows/welldb-osdu-06-inventory.yaml           flowType: inventory
    flows/welldb-osdu-07-download.yaml            flowType: download
    flows/...                                     the well, survey and marker set chains, numbered the same way
    mappings/Wellbore@1.3.0.yaml                  documentType: mapping
    mappings/WellLog@1.4.0.yaml
    mappings/...                                  one per kind the sample delivers, its reference data included
    cache/welldb-lookups-00-cache.yaml            flowType: cache over the lookup tables
    cache/osdu-reference-00-cache.yaml            flowType: cache over the partition's reference data
    cache/...                                     the pre and ing flows that land and key the lookup tables, and their files
    dictionaries/curve-aliases.yaml               documentType: dictionary, which the dimension flow maps through
    reference/                                    the reference data the sample delivers: its pre, ing and delivery flows
    templates/                                    the template folder the mappings fill
```

How a flow finds what it reads:

| Document | Where it is found |
| --- | --- |
| A mapping a delivery flow pins | `render.mappings` (relative to the flow file) when set; otherwise the nearest `mappings/` folder walking up from the flow file, at most 16 levels. The file is `<Name>@<version>.yaml` (or `.yml`), or `<Name>/<version>.yaml`. |
| A dictionary a cache or dimension flow names | The nearest `dictionaries/` folder walking up from the flow file. The file is `<name>.yaml` or `<name>.yml`. |
| The repository document every run reads | The nearest `osdu-delivery.yaml` (or `.yml`) walking up from the flow file, at most to the folder holding `.git` and at most 16 levels. None found, the runs carry no repository code. |
| The template a mapping fills | The [template folders](../concepts/templates.md#template-folders) on the mapping's path, folders named `templates`, nearest first. |
| A partition's cache | Not in the repository: written into the module's database by the runs of cache flows ([partition cache](../concepts/partition-cache.md)). |

A mapping or dictionary file must declare the name (and, for a mapping, the version) it is filed under, so a reference
always reaches the reviewed file:

```text
ERROR  flows/welldb-wellbore-03-delivery.yaml: render.mapping: ../mappings/Wellbore@1.2.0.yaml: declares 'Wellbore@1.3.0' but is filed as 'Wellbore@1.2.0'. The file name and the document must agree.
```

A reference carrying a path (`/`, `\` or `..`) is refused before any file is read. The delivery flow's own
`source.work` (where the intake writes its work batches) is also resolved against the flow file; keep it out of git.

### Naming flows so the folder reads in order

Nothing in the code enforces a flow name beyond SQLFlow's rules, but a name of the form `<source>-<entity>-<nn>-<stage>`
makes a sorted folder read in the order the chain runs: every `01` lands files, every `02` keys them, `03` delivers,
and later numbers read what was delivered. An entity loaded from several tables puts the area between the number and
the stage, so `welldb-welllog-01-curves-pre` and `welldb-welllog-01-header-pre` sit together. Cache flows that every delivery depends
on take `00`. SQLFlow orders runs by lineage, not by name; the numbers are for people.

## Validating the documents

`sqlflow validate` reads OSDU documents through the same loaders a run uses, offline: no catalog, no OSDU. Over a
folder it prints a line per document, naming its kind and name. For the sample, its 23 reference-data documents under
`reference/` aside (53 of the 76 lines):

```text
$ sqlflow validate welldb
OK      cache\osdu-reference-00-cache.yaml  (cache 'osdu-reference-00-cache')
OK      cache\welldb-curvedictionary-01-pre.yaml  (file 'welldb-curvedictionary-01-pre')
OK      cache\welldb-curvedictionary-02-ing.yaml  (ing 'welldb-curvedictionary-02-ing')
OK      cache\welldb-depthunitalias-01-pre.yaml  (file 'welldb-depthunitalias-01-pre')
OK      cache\welldb-depthunitalias-02-ing.yaml  (ing 'welldb-depthunitalias-02-ing')
OK      cache\welldb-lookups-00-cache.yaml  (cache 'welldb-lookups-00-cache')
OK      cache\welldb-unitalias-01-pre.yaml  (file 'welldb-unitalias-01-pre')
OK      cache\welldb-unitalias-02-ing.yaml  (ing 'welldb-unitalias-02-ing')
OK      dictionaries\curve-aliases.yaml  (dictionary 'curve-aliases (1 entry, key key)')
OK      flows\welldb-markerset-01-header-pre.yaml  (file 'welldb-markerset-01-header-pre')
OK      flows\welldb-markerset-01-markers-pre.yaml  (file 'welldb-markerset-01-markers-pre')
OK      flows\welldb-markerset-02-header-ing.yaml  (ing 'welldb-markerset-02-header-ing')
OK      flows\welldb-markerset-02-markers-ing.yaml  (ing 'welldb-markerset-02-markers-ing')
OK      flows\welldb-osdu-06-inventory.yaml  (inventory 'welldb-osdu-06-inventory')
OK      flows\welldb-osdu-07-download.yaml  (download 'welldb-osdu-07-download')
OK      flows\welldb-survey-01-header-pre.yaml  (file 'welldb-survey-01-header-pre')
OK      flows\welldb-survey-01-properties-pre.yaml  (file 'welldb-survey-01-properties-pre')
OK      flows\welldb-survey-02-header-ing.yaml  (ing 'welldb-survey-02-header-ing')
OK      flows\welldb-survey-02-properties-ing.yaml  (ing 'welldb-survey-02-properties-ing')
OK      flows\welldb-survey-03-delivery.yaml  (delivery 'welldb-survey-03-delivery')
OK      flows\welldb-well-01-pre.yaml  (file 'welldb-well-01-pre')
OK      flows\welldb-well-02-ing.yaml  (ing 'welldb-well-02-ing')
OK      flows\welldb-well-03-delivery.yaml  (delivery 'welldb-well-03-delivery')
OK      flows\welldb-well-04-assertion.yaml  (assertion 'welldb-well-04-assertion')
OK      flows\welldb-wellbore-01-pre.yaml  (file 'welldb-wellbore-01-pre')
OK      flows\welldb-wellbore-02-ing.yaml  (ing 'welldb-wellbore-02-ing')
OK      flows\welldb-wellbore-03-delivery.yaml  (delivery 'welldb-wellbore-03-delivery')
OK      flows\welldb-wellbore-04-retrieval.yaml  (retrieval 'welldb-wellbore-04-retrieval')
OK      flows\welldb-wellbore-05-removal.yaml  (removal 'welldb-wellbore-05-removal')
OK      flows\welldb-welllog-01-curves-pre.yaml  (file 'welldb-welllog-01-curves-pre')
OK      flows\welldb-welllog-01-header-pre.yaml  (file 'welldb-welllog-01-header-pre')
OK      flows\welldb-welllog-02-curves-ing.yaml  (ing 'welldb-welllog-02-curves-ing')
OK      flows\welldb-welllog-02-header-ing.yaml  (ing 'welldb-welllog-02-header-ing')
OK      flows\welldb-welllog-03-header-delivery.yaml  (delivery 'welldb-welllog-03-header-delivery')
OK      flows\welldb-welllog-04-header-assertion.yaml  (assertion 'welldb-welllog-04-header-assertion')
OK      flows\welldb-welllog-05-dimensions.yaml  (dimension 'welldb-welllog-05-dimensions')
OK      mappings\LogCurveBusinessValue@1.0.0.yaml  (mapping 'LogCurveBusinessValue@1.0.0 -> osdu:wks:reference-data--LogCurveBusinessValue:1.0.0')
OK      mappings\LogCurveFamily@1.1.0.yaml  (mapping 'LogCurveFamily@1.1.0 -> osdu:wks:reference-data--LogCurveFamily:1.1.0')
OK      mappings\LogCurveMainFamily@1.0.0.yaml  (mapping 'LogCurveMainFamily@1.0.0 -> osdu:wks:reference-data--LogCurveMainFamily:1.0.0')
OK      mappings\LogCurveType@1.1.0.yaml  (mapping 'LogCurveType@1.1.0 -> osdu:wks:reference-data--LogCurveType:1.1.0')
OK      mappings\LogType@1.0.0.yaml  (mapping 'LogType@1.0.0 -> osdu:wks:reference-data--LogType:1.0.0')
OK      mappings\TechnicalAssuranceType@1.0.0.yaml  (mapping 'TechnicalAssuranceType@1.0.0 -> osdu:wks:reference-data--TechnicalAssuranceType:1.0.0')
OK      mappings\TrajectoryStationPropertyType@1.0.0.yaml  (mapping 'TrajectoryStationPropertyType@1.0.0 -> osdu:wks:reference-data--TrajectoryStationPropertyType:1.0.0')
OK      mappings\UnitOfMeasure@1.0.0.yaml  (mapping 'UnitOfMeasure@1.0.0 -> osdu:wks:reference-data--UnitOfMeasure:1.0.0')
OK      mappings\UnitQuantity@1.0.0.yaml  (mapping 'UnitQuantity@1.0.0 -> osdu:wks:reference-data--UnitQuantity:1.0.0')
OK      mappings\VerticalMeasurementType@1.0.3.yaml  (mapping 'VerticalMeasurementType@1.0.3 -> osdu:wks:reference-data--VerticalMeasurementType:1.0.3')
OK      mappings\Well@1.2.0.yaml  (mapping 'Well@1.2.0 -> osdu:wks:master-data--Well:1.2.0')
OK      mappings\Wellbore@1.3.0.yaml  (mapping 'Wellbore@1.3.0 -> osdu:wks:master-data--Wellbore:1.3.0')
OK      mappings\WellboreMarkerSet@1.2.1.yaml  (mapping 'WellboreMarkerSet@1.2.1 -> osdu:wks:work-product-component--WellboreMarkerSet:1.2.1')
OK      mappings\WellboreTrajectory@1.3.0.yaml  (mapping 'WellboreTrajectory@1.3.0 -> osdu:wks:work-product-component--WellboreTrajectory:1.3.0')
OK      mappings\WellLog@1.4.0.yaml  (mapping 'WellLog@1.4.0 -> osdu:wks:work-product-component--WellLog:1.4.0')
OK      mappings\WellLogSamplingDomainType@1.0.0.yaml  (mapping 'WellLogSamplingDomainType@1.0.0 -> osdu:wks:reference-data--WellLogSamplingDomainType:1.0.0')
OK      schedules.yaml  (schedules 'welldb-reference, welldb-cache, welldb-master, welldb-welllog, welldb-dimensions, welldb-inventory, welldb-removal')
76 valid, 0 broken of 76 document(s) under <folder>.
```

One file prints one line in SQLFlow's single-file form, which names what the document reads and writes:

```text
OK  'welldb-wellbore-03-delivery' is valid (delivery: OsduData.silver.Wellbore -> ${env:OSDU_URL}).
OK  'Wellbore@1.3.0 -> osdu:wks:master-data--Wellbore:1.3.0' is valid (mapping).
```

Validation also reads the files a flow names beside it, from disk and the way a run finds them: the mapping a delivery
flow pins, and the dictionaries a cache or dimension flow names. A flow pinning a mapping that is not there is refused:

```text
ERROR  flows/welldb-wellbore-03-delivery.yaml: render.mapping: Mapping 'Wellbore@9.9.9' was not found under '../mappings'. Expected one of: Wellbore@9.9.9.yaml, Wellbore@9.9.9.yml, 9.9.9.yaml, 9.9.9.yml.
```

It does not read the template the mapping fills (a file of the template folders on its path) or the cache it reads (in
the module's database):
`sqlflow check` is the preflight that reads all of them together ([check](../cli/check.md),
[what validate checks](../cli/validate.md)).

## See also

- [SQLFlow's flow overview](../../../../sqlflow/docs/reference/flow/overview.md): the built-in kinds and the envelope.
- [What OSDU Delivery is](../concepts/overview.md) and [its architecture](../concepts/architecture.md).
- [Delivery flow](delivery.md), [mapping](mapping.md), [cache flow](cache.md), [dictionary](dictionary.md).
- [Your first delivery, end to end](../guides/getting-started.md).
- [Running an OSDU flow](../cli/run.md) and [what validate checks](../cli/validate.md).
