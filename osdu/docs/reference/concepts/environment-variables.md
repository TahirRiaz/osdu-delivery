---
id: delivery-concept-environment-variables
title: "Environment variables OSDU Delivery adds or reads (SQLFLOW_CATALOG_DB on a node, SQLFLOW_DELIVERY_*, Osdu__Partitions__*, OSDU_TELEMETRY_*) and which tier reads each"
type: concept
summary: "Every environment variable and secret reference OSDU Delivery adds to SQLFlow's, which tier reads it, and where a flow's references resolve from."
keywords:
  - environment variables
  - sqlflow_osdu_db
  - osdu__partitions
  - osdu_data_db
  - sqlflow_catalog_db on a node
  - sqlflow_delivery_private_networks
  - sqlflow_delivery_allow_loopback
  - sqlflow_delivery_allow_insecure_tls
  - osdu_telemetry_exporter
  - osdu_data_partition
  - osdu_legal_tag
  - osdu_acl_owner
  - secret reference
  - "${env:"
  - "${keyvault:"
  - central configuration
  - which tier
  - osdu_data_partition default
related:
  - concept-environment-variables
  - concept-connections-and-secrets
  - delivery-concept-control-plane
  - delivery-cli-config
  - delivery-cli-worker
  - delivery-guide-deployment
  - delivery-concept-run-trace-and-metrics
  - guide-github-app
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Hosting/OsduModuleDatabase.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/DeliveryControlPlaneModule.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Configuration/DeliveryModuleOptions.cs
  - osdu/src/SqlFlow.Delivery.Cli/DeliveryCliModule.cs
  - osdu/src/SqlFlow.Delivery/Http/NetworkPolicy.cs
  - osdu/src/SqlFlow.Delivery/Http/HttpClientBuilder.cs
  - osdu/src/SqlFlow.Delivery/Engine/FlowRuntime.cs
  - osdu/src/SqlFlow.Delivery/Engine/EngineContext.cs
  - osdu/src/SqlFlow.Delivery/Engine/DeliveryServices.cs
  - osdu/src/SqlFlow.Delivery/Model/DeliveryDestination.cs
  - osdu/src/SqlFlow.Delivery/Documents/DeliveryDocumentLoader.cs
  - osdu/src/SqlFlow.Delivery/Catalog/DeliveryConfigStore.cs
  - osdu/src/SqlFlow.Delivery/Catalog/ConfiguredPartitions.cs
  - osdu/src/SqlFlow.Delivery.Telemetry/TelemetryOptions.cs
  - osdu/src/SqlFlow.Delivery/Catalog/CacheWarmupService.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/ManagedWorkers/RadixWorkerLauncher.cs
  - osdu/deploy/compose/docker-compose.yml
  - osdu/deploy/k8s/worker-pool.yaml
  - osdu/deploy/k8s/controlplane.yaml
  - osdu/deploy/terraform/main.tf
  - sqlflow/src/SqlFlow.Cli/Program.cs
  - sqlflow/src/SqlFlow.Core/Secrets/EnvSecretProvider.cs
---

# Environment variables and secret references OSDU Delivery adds

A flow, a mapping and a cache document carry secret references (`${env:NAME}`, `${keyvault:vault/secret}`), never
values; the values arrive through each process's environment. That contract, SQLFlow's own variables
(`SQLFLOW_CATALOG_DB`, `SQLFLOW_URL`, `SQLFLOW_TOKEN`, `SQLFLOW_GIT_TOKEN`, `SQLFLOW_GIT_CREDENTIAL_HOSTS`, `SQLFLOW_GITHUB_APP_*`, `SQLFLOW_AZURE_AUTH`,
`SQLFLOW_CONN_<NAME>`, `SQLFLOW_WORKER_*`) and the `.sqlflow/env` file are documented in
[SQLFlow's environment variables page](../../../../sqlflow/docs/reference/concepts/environment-variables.md) and
[connections and secrets](../../../../sqlflow/docs/reference/concepts/connections-and-secrets.md). This page lists only what
OSDU Delivery adds, and which tier reads each.

The three tiers read different things on purpose. A node delivers, so it holds the module database connection and the
credentials its pool's flows use. The control plane never delivers, but it answers the reads a person waits on (a probe,
a record read back, a preview, a source read) with the flow's own credentials, so it is given the same flow references as
a node; the explorer reads each partition with the platform and client its configuration names, `OSDU_URL`,
`OSDU_TOKEN_URL`, `OSDU_SCOPE`, `OSDU_CLIENT_ID` and `OSDU_CLIENT_SECRET`, which the control plane's environment gives
where its configuration does not ([the explorer](explorer.md#how-it-reaches-osdu)), and for a download of curves the
optional `OSDU_WELLBORE_DDMS_ROOT` ([where the DDMS is served](explorer-downloads.md#curves)). The CLI reads what a local
run needs.

## Variables the module reads

| Variable | Read by | Meaning |
| --- | --- | --- |
| `SQLFLOW_CATALOG_DB` | node (always), CLI and control plane (SQLFlow's own variable) | The catalog database's connection string. The `osdu` schema lives in that database: the ledger, mappings, the index of the repositories' templates, caches, partitions and central configuration. SQLFlow gives a node no catalog connection, so on a node the module reads it as the reference `${env:SQLFLOW_CATALOG_DB}` itself, and always needs it; the control plane and the CLI open the `osdu` schema on the catalog connection they already have. A node's login needs rights on schema `osdu` alone; whatever runs `sqlflow db migrate` (or the control plane's bootstrap) needs the rights to create it. |
| `SQLFLOW_OSDU_DB` | node, only without `SQLFLOW_CATALOG_DB` (retired) | No longer a connection of the module's own. A node whose settings give it and not `SQLFLOW_CATALOG_DB` reads the catalog's connection from it, with a warning as it starts ([worker](../cli/worker.md#the-module-database-sqlflow_catalog_db)); every other host, and a node given both, ignores it. |
| `SQLFLOW_DELIVERY_PRIVATE_NETWORKS` | every process that reaches OSDU: node, control plane, CLI | The private ranges a flow may reach, as CIDR ranges or single addresses separated by commas, semicolons or white space (`10.20.0.0/16,fd12:3456::/48`): the ranges an OSDU, a storage account or a proxy behind a private endpoint resolves to. Empty by default, which reaches public addresses only. Checked against the address a URL names and every address a host name resolves to, on every redirect. Link-local and cloud metadata addresses and the Azure wireserver are never reachable, whatever it lists. The deployment templates give SQLFlow's `SQLFLOW_ACQUIRE_PRIVATE_NETWORKS` the same ranges, which hold the HTTP requests of the estate's SQLFlow flows (api, translation, a `dataverse` source) to the same rules ([SQLFlow's acquisition network settings](../../../../sqlflow/docs/reference/concepts/environment-variables.md#acquisition-network-settings)). |
| `SQLFLOW_DELIVERY_ALLOW_LOOPBACK` | node, control plane, CLI | `true` lets a flow target a loopback address (a local OSDU stub, the tests). Off by default. |
| `SQLFLOW_DELIVERY_ALLOW_INSECURE_TLS` | node, control plane, CLI | `true` lets a flow that declares `reliability.verifyTls: false` run in this process. Off by default: a repository document cannot take a process off TLS on its own. Trusting the issuing authority on that host is the better fix. |
| `OSDU_CACHE_WARMUP`, `OSDU_CACHE_WARMUP_SECONDS` | node only | Whether a node reads the current version of every partition's cache ahead of its runs (`true` by default; `false` for a pool that runs no delivery), and how often it looks for a newer one (`60` seconds by default, 5 to 3600). The control plane takes the same settings from `Osdu:CacheWarmup` ([worker](../cli/worker.md#cache-warm-up)). |
| `RADIX_GIT_COMMIT_HASH` | control plane, with managed workers on the `radix` launcher | Set by Radix in every component, never by a deployment: the commit Radix built and deployed the application from. Every managed worker's name carries a tag made from it (four hex digits), so a control plane deployed from a new commit replaces the old commit's workers ([managed workers](../guides/managed-workers.md#on-radix)); without it the tag is made from the control plane's own assemblies. |
| `OSDU_TELEMETRY_EXPORTER`, `OSDU_TELEMETRY_OTLP_ENDPOINT`, `_OTLP_PROTOCOL`, `_OTLP_HEADERS`, `_AZURE_MONITOR_CONNECTION`, `_EXPORT_SECONDS`, `_SERVICE_NAME`, `_SERVICE_INSTANCE` | node only | Where a node sends the module's metrics; the control plane takes the same settings from `Osdu:Telemetry` ([run trace and metrics](run-trace-and-metrics.md#where-the-metrics-go)). `_OTLP_HEADERS` and `_AZURE_MONITOR_CONNECTION` hold a `${env:...}` or `${keyvault:...}` reference, never the value. A one-shot CLI command exports nothing. |

What happens when one is wrong:

- A node started without `SQLFLOW_CATALOG_DB` refuses to start: `ERROR  the worker refuses to start:` followed by
  `Environment variable 'SQLFLOW_CATALOG_DB' is not set.` It also refuses a module database that is missing, behind or
  ahead of its build.
- A host with no module database answers any operation that needs one with
  `This host has no osdu database connection; the delivery ledger and caches are unavailable. ...`, ending with what to
  start it with: the catalog's connection.
- A flow asking for `verifyTls: false` without the switch is refused:
  `This flow declares reliability.verifyTls: false, and this deployment verifies every certificate. A deployment that has to reach a target with a self-signed or enterprise-internal certificate sets SQLFLOW_DELIVERY_ALLOW_INSECURE_TLS=true on the nodes that reach it; the honest fix is to trust the issuing authority on those nodes instead.`
- A loopback target without its switch is refused as `a loopback address, which only a process with SQLFLOW_DELIVERY_ALLOW_LOOPBACK reaches`.
- An entry of `SQLFLOW_DELIVERY_PRIVATE_NETWORKS` that is neither a range nor an address is refused:
  `SQLFLOW_DELIVERY_PRIVATE_NETWORKS lists '<entry>', which is not a CIDR range such as 10.20.0.0/16 or fd12:3456::/48, nor an address.`

## References the delivery kind supplies

Where a record goes and under whose access and legal terms belongs to the delivery kind. A mapping declares the
parameters it fills; when the flow does not set one under `render.parameters`, the kind supplies a reference:

| Parameter | Reference supplied | Fills |
| --- | --- | --- |
| `dataPartition` | the partition the flow is bound to: the run's partition for a flow that works in partitions, its `data-partition-id` header (as written, a literal or a reference) for one that names its partition there; `${env:OSDU_DATA_PARTITION}` only for a flow bound to no partition | The partition every record id is minted in, and whose cache the render reads. |
| `aclOwner` | `${env:OSDU_ACL_OWNER}` | `acl.owners` |
| `aclViewer` | `${env:OSDU_ACL_VIEWER}` | `acl.viewers` |
| `legalTag` | `${env:OSDU_LEGAL_TAG}` | `legal.legaltags` |

A value the flow sets wins. A flow that names its partitions (`partitions:`) is given `dataPartition` as the partition each
run is bound to, written literally, never reads `OSDU_DATA_PARTITION`, and may not set `dataPartition` itself. A flow
whose `target.headers.data-partition-id` names its partition mints its ids in that partition, never in
`OSDU_DATA_PARTITION`.

## References a flow names

Everything else is a name the flow documents choose; no code reads it. Every reference a pool's flows use has to resolve
on every node of that pool and on the control plane: either the control plane's configuration sets it for every run
(`Osdu:Properties:<NAME>`, [configured partitions](partitions.md#configured-partitions)) and the run carries it to its
node, which is how the Bicep and Terraform deployments give them, or each tier has it in its own environment, as the
compose and Kubernetes layouts do. A source connection is resolved on the control plane from its own environment either
way ([a flow's source connection](#a-flows-source-connection)). The examples in this documentation use these names:

| Reference | Points at |
| --- | --- |
| `${env:OSDU_DATA_DB}` | The data database (`OsduData`): the pre flows land the source files there, the ingestion flows load the keyed tables, and the delivery flow's `source.connection` reads them, each in a schema of its own. The shipped deployment assets give it under this name to every run (Bicep, Terraform) or to the control plane and the nodes (compose, Kubernetes). The Bicep and Terraform deployments give the control plane no variable of this name, which its reads of a flow's ingestion tables need ([a flow's source connection](#a-flows-source-connection)). |
| `${env:SQLFLOW_CATALOG_DB}` | The metadata database (`OsduDelivery`), for a flow that reads the `osdu` schema's dimension views (`OsduDelivery.osdu.v_dim_<view>`). The control plane has it as SQLFlow's catalog, a node as the connection the module reads the ledger through, and the Bicep and Terraform deployments give it to the runs as well. |
| `${env:LANDING_URL}` | The landing storage the Bicep and Terraform deployments create or adopt (`abfss://<container>@<account>.dfs.core.windows.net`), for a flow whose source location names it (`${env:LANDING_URL}/<folder>`), and for a delivery flow's work location when it names one (`${env:LANDING_URL}/.work/<flow>`). |
| `${env:OSDU_URL}` | The OSDU endpoint (`target.endpoint`). |
| `${env:OSDU_TOKEN_URL}`, `${env:OSDU_CLIENT_ID}`, `${env:OSDU_CLIENT_SECRET}`, `${env:OSDU_SCOPE}` | The OAuth2 client-credentials exchange (`target.auth`). |

The flows name both databases in three-part names (`OsduData.silver.Wellbore`), so a deployment keeps the names
`OsduDelivery` and `OsduData`. A run bound to a partition takes the OSDU references from that partition's values, which
the control plane's configuration gives ([configured partitions](partitions.md#configured-partitions)), so a deployment
needs no variable for them on any tier: the shipped templates give a node no `OSDU_URL`, `OSDU_TOKEN_URL`, `OSDU_SCOPE`,
`OSDU_CLIENT_ID`, ACLs or legal tag, and no `OSDU_DATA_PARTITION`. A flow bound by its `data-partition-id` header is
bound to no partition and reads them from the values set for no partition or the environment, as a workstation's
command line does from `.sqlflow/env`.

The wellbore flow, `flows/welldb-wellbore-03-delivery.yaml`, names them all:

```yaml
flowType: delivery
name: welldb-wellbore-03-delivery
batch: welldb

partitions: [dev]

source:
  connection: ${env:OSDU_DATA_DB}
  record:
    object: OsduData.silver.Wellbore
    key: [wellbore_id]
    primaryKey: RecId
  lastModified: update_date
  work: ../.work/wellbore

render:
  mapping: Wellbore@1.0.0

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
```

A flow may also set a parameter of the kind itself, and name a secret in a key vault rather than the environment. Written
so, the same file's `render` and `target.auth` read:

```yaml
render:
  mapping: Wellbore@1.0.0
  parameters:
    legalTag: ${env:WELLDB_LEGAL_TAG}   # set by the flow; aclOwner and aclViewer come from the kind's references

target:
  auth:
    secretRef: ${keyvault:welldb-vault/osdu-client-secret}
```

## Where a reference resolves from

A reference does not have to be a variable on every node. The control plane keeps a central configuration in the `osdu`
schema and attaches it to every delivery, retrieval, cache, assertion, dimension, inventory, removal and download run it queues
([the control plane](control-plane.md#the-central-configuration-on-every-run)).
A run bound to a partition resolves `${env:NAME}` in this order:

1. the repository's value for that partition;
2. the control plane's value for that partition;
3. the repository's value for no partition;
4. the control plane's value for no partition;
5. the environment of the process running it.

A run's trace names, for each `${env:NAME}` it resolves, whether the central configuration or the node's environment gave
the value, never the value itself ([the run trace](run-trace-and-metrics.md#the-steps-of-a-runs-trace)). A
`${keyvault:...}` reference is always the node's and is not named.

A property holds a value or a `${env:...}` / `${keyvault:...}` reference, which travels unresolved and is resolved where
the run executes. A literal secret in a property is a defect: the row is ordinary catalog content, readable in the run
payload. A partition's values come from the control plane's configuration, `Osdu:Partitions:<partition>:Properties:<NAME>`
([configured partitions](partitions.md#configured-partitions)), which refuses a secret's value under a name that says
it is one; other properties are set with [sqlflow config](../cli/config.md) (`config set`, `config effective`).

### A flow's source connection

Two kinds of `${env:NAME}` reference do not follow that order: the connection of the ingestion tables a delivery flow
reads (`source.connection`, `${env:OSDU_DATA_DB}` in these examples) and a removal flow's key sources (a reference in a
`location` or a `connection`). They are resolved by the process's own resolver rather than the run's:

- In a run on a node they take the values set for no partition (steps 3 and 4: `Osdu:Properties`, the repository's
  value over the control plane's), then the node's environment. A value set for one partition (steps 1 and 2) does not
  reach them. A value check, which runs on a node as a task, takes its partition's values as every reference does.
- On the control plane, which reads a flow's ingestion tables for a record's Render and Source tabs, a flow's Preview
  tab and the scope values a run form offers, they take the control plane's own environment alone: neither
  `Osdu:Properties` nor a partition's values reach these reads.

So `Osdu__Properties__OSDU_DATA_DB`, the environment spelling of `Osdu:Properties:OSDU_DATA_DB`, gives the runs their data
database, and the control plane needs a variable named `OSDU_DATA_DB` of its own for those pages. Without it they answer
`Flow '<name>': the source connection reference could not be resolved on this node: Environment variable 'OSDU_DATA_DB' is not set.`
while the deliveries run. A value read from the environment is used as written and is not resolved again, so that
variable holds the connection string itself, never a `${keyvault:...}` reference: on Azure Container Apps, an app secret
that refers to the Key Vault secret, given to the variable as its `secretRef`.

## What each tier is given

| Tier | Beyond SQLFlow's own variables |
| --- | --- |
| Control plane | The partitions it delivers to, as `Osdu__Partitions__<data-partition-id>__Default`, `__Description` and `__Properties__<NAME>`; every `${env:...}` reference the flows use that no partition's values give (`OSDU_DATA_DB` among them), as `Osdu__Properties__<NAME>` for every run or as its own variables; the references the flows' source connections name (`OSDU_DATA_DB`) as its own variables whatever the configuration gives, since its reads of a flow's ingestion tables take them from its environment alone ([a flow's source connection](#a-flows-source-connection)); `SQLFLOW_DELIVERY_PRIVATE_NETWORKS` (and the two switches, where the nodes have them). The other `Osdu:*` settings ([the control plane](control-plane.md#configuration)). |
| Node | `SQLFLOW_CATALOG_DB` (required), which the ledger is read and written through and the flows that read the dimension views name; the `${env:...}` references its pool's flows use that neither a partition's values nor `Osdu:Properties` give (in the compose and Kubernetes layouts `OSDU_DATA_DB`), a source connection set only for a partition included ([a flow's source connection](#a-flows-source-connection)); `SQLFLOW_DELIVERY_PRIVATE_NETWORKS` and the switches it needs; `OSDU_TELEMETRY_*` when its metrics are exported. |
| CLI | The catalog connection (`--db`, else `SQLFLOW_CATALOG_DB`), which the `osdu` schema is read through; the references of the flows it runs locally; the network switches. |
| MCP server | Its own variables ([the MCP server](../guides/mcp.md#running-it-as-a-service)); no secret. |

Where the tiers have the flow references as their own variables, keep the control plane's list the same as the nodes':
a reference missing there makes a probe or a preview fail while the deliveries still work. Set as `Osdu:Properties`,
one list serves the runs on both tiers, but not the control plane's reads of a flow's ingestion tables, which need the
source connections as its own variables ([a flow's source connection](#a-flows-source-connection)).

## See also

- [SQLFlow: environment variables and .sqlflow/env](../../../../sqlflow/docs/reference/concepts/environment-variables.md)
- [The control plane](control-plane.md)
- [Deploying OSDU Delivery](../guides/deployment.md)
- [sqlflow config](../cli/config.md)
