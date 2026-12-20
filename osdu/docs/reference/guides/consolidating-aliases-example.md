---
id: delivery-guide-consolidating-aliases-example
title: "Consolidating aliases, a complete example: the five YAML files, the rows they read and the log they deliver"
type: guide
summary: "Five whole files to copy: curve types delivered with their redirect rules, the cache flow, and a well log mapping and flow that read GRC and GAMMA_RAY as GR."
keywords:
  - consolidate aliases example
  - alias redirect example yaml
  - complete example
  - files to copy
  - "$redirect example"
  - NameAliasRedirect mapping
  - deliver redirect rules
  - curve type mapping
  - well log mapping
related:
  - delivery-guide-consolidating-aliases
  - delivery-flow-mapping-lookups-redirect-entry
  - delivery-flow-cache
  - delivery-flow-delivery
  - delivery-flow-mapping
  - delivery-concept-templates
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Documents/MappingMapper.Record.cs
  - osdu/src/SqlFlow.Delivery/Documents/CacheDocumentMapper.cs
  - osdu/src/SqlFlow.Delivery/Rendering/EntryValues.Cache.cs
  - osdu/samples/welldb/templates/osdu_wks_reference-data--LogCurveType_1.1.0.json
  - osdu/samples/welldb/templates/osdu_wks_work-product-component--WellLog_1.4.0.json
---

# Consolidating aliases, a complete example: the five YAML files, the rows they read and the log they deliver

The whole of the guide [consolidating aliases](consolidating-aliases.md) as files to copy: three names for a gamma ray
curve, `GR`, `GRC` and `GAMMA_RAY`, each with a curve type of its own, and a log whose curves all go out as Acme-GR. The
guide says why each part is there. This page shows the parts together.

```text
cache/welldb-curvetypes-00-cache.yaml          3. caches the curve types with their rules
flows/welldb-curvetypes-03-delivery.yaml       2. delivers the curve types
flows/welldb-welllogs-03-delivery.yaml         5. delivers the logs
mappings/LogCurveType@1.2.0.yaml               1. writes the aliases and the rules on each curve type
mappings/WellLog@1.5.0.yaml                    4. follows the rules
templates/                                     the LogCurveType, WellLog and Wellbore templates
```

The template versions are those of the sample estate's [templates](../../../samples/welldb/templates); put your own
partition's in their place ([templates](../concepts/templates.md)). The logs are delivered without their curve data, to
keep to the subject.

## The rows

`OsduData.silver.LogCurveType`, one row per curve type:

| code | name |
| --- | --- |
| Acme-GR | Gamma ray |
| Acme-GRC | Gamma ray, corrected |
| Acme-GAMMA_RAY | Gamma ray, older exports |
| Acme-DT | Sonic |

`OsduData.silver.LogCurveTypeAlias`, one row per alias. The last two columns are the rule, empty where there is none:

| code | alias_name | alias_set | read_as_name | read_as_set |
| --- | --- | --- | --- | --- |
| Acme-GR | GR | Composite_Interpreted | | |
| Acme-GRC | GRC | Composite_Interpreted | GR | Composite_Interpreted |
| Acme-GAMMA_RAY | GAMMA_RAY | Composite_Interpreted | GR | Composite_Interpreted |
| Acme-DT | DT | Composite_Interpreted | | |

`OsduData.silver.WellLog`, one row per log:

| log_id | log_name | wellbore_name | alias_set |
| --- | --- | --- | --- |
| LOG-0123 | Composite log | WB-0001 | Composite_Interpreted |

`OsduData.silver.WellLogCurve`, one row per curve of a log:

| log_id | curve_ordinal | mnemonic |
| --- | --- | --- |
| LOG-0123 | 1 | GR |
| LOG-0123 | 2 | GRC |
| LOG-0123 | 3 | GAMMA_RAY |
| LOG-0123 | 4 | DT |

## 1. The curve type mapping: mappings/LogCurveType@1.2.0.yaml

```yaml
documentType: mapping
name: LogCurveType
version: 1.2.0
template:
  kind: osdu:wks:reference-data--LogCurveType:1.1.0
  version: cb4614b0dc3c2871
description: The curve types, each with its aliases and the rules saying which of them is read as another alias.

dataset:
  system: welldb
  key: [code]
  idFrom: key                     # the id is made of the code: dev:reference-data--LogCurveType:Acme-GR

parameters:
  dataPartition: { required: true }
  aclOwner: { required: true }
  aclViewer: { required: true }
  legalTag: { required: true }

record:
  acl:
    owners: ["{$param.aclOwner}"]
    viewers: ["{$param.aclViewer}"]
  legal:
    legaltags: ["{$param.legalTag}"]
    otherRelevantDataCountries: [US]
  data:
    Code: { $from: code }
    Name: { $from: name }
    NameAlias:                    # every row of the alias table is an alias
      $forEach: aliases
      $required: false
      $item:
        AliasName: { $from: alias_name }
        AliasNameTypeID:
          $from: alias_set
          $modifiers: [ref]
    ExtensionProperties:
      NameAliasRedirect:          # a row naming an alias to read it as is a rule too
        $forEach: aliases
        $where: not empty(read_as_name)
        $required: false
        $item:
          AliasName: { $from: alias_name }
          AliasNameType: { $from: alias_set }
          RedirectAliasName: { $from: read_as_name }
          RedirectAliasNameType: { $from: read_as_set }
```

## 2. The curve type flow: flows/welldb-curvetypes-03-delivery.yaml

```yaml
flowType: delivery
name: welldb-curvetypes-03-delivery
batch: welldb
partitions: [dev]

source:
  connection: ${env:OSDU_DATA_DB}
  record:
    object: OsduData.silver.LogCurveType
    key: [code]
    primaryKey: RecId
  datasets:
    aliases:
      object: OsduData.silver.LogCurveTypeAlias
      join: { code: code }
      orderBy: [alias_name, alias_set]
  work: ../.work/curvetypes

render:
  mapping: LogCurveType@1.2.0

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

## 3. The cache flow: cache/welldb-curvetypes-00-cache.yaml

```yaml
flowType: cache
name: welldb-curvetypes-00-cache
batch: welldb
partitions: [dev]

source:
  endpoint: ${env:OSDU_URL}
  auth:
    type: oauth2ClientCredentials
    secondarySecretRef: ${env:OSDU_CLIENT_ID}
    secretRef: ${env:OSDU_CLIENT_SECRET}
    token:
      url: ${env:OSDU_TOKEN_URL}
      body:
        scope: ${env:OSDU_SCOPE}

types:
  - kind: "osdu:wks:reference-data--LogCurveType:*"
    name: LogCurveType
    fetchRecords: true            # the rules are in storage, never in the search index
    onChange: auto                # approve: a changed rule waits for a person before any log is sent
    fields:
      - data.Code
      - data.NameAlias
      - { path: data.ExtensionProperties.NameAliasRedirect, as: NameAliasRedirect }
```

## 4. The well log mapping: mappings/WellLog@1.5.0.yaml

```yaml
documentType: mapping
name: WellLog
version: 1.5.0
template:
  kind: osdu:wks:work-product-component--WellLog:1.4.0
  version: 26a3c3441882db4f
description: Well logs, each curve under the curve type its name is read as.

dataset:
  system: welldb
  key: [log_id]

parameters:
  dataPartition: { required: true }
  aclOwner: { required: true }
  aclViewer: { required: true }
  legalTag: { required: true }

searches:
  Wellbore:
    kind: "osdu:wks:master-data--Wellbore:*"
    schema:
      kind: osdu:wks:master-data--Wellbore:1.3.0
      version: 58d6bdbd9d066a06

record:
  acl:
    owners: ["{$param.aclOwner}"]
    viewers: ["{$param.aclViewer}"]
  legal:
    legaltags: ["{$param.legalTag}"]
    otherRelevantDataCountries: [US]
  data:
    Name: { $from: log_name }
    WellboreID:
      $search: Wellbore
      $findBy: data.FacilityName = wellbore_name
    Curves:
      $forEach: curves
      $item:
        CurveID: { $from: mnemonic }        # the source's own name, kept
        LogCurveTypeID:                     # the curve type that name is read as
          $cache: LogCurveType.id
          $findBy:
            - NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = $dataset.alias_set
            - NameAlias.AliasName = mnemonic
          $redirect:
            $entry: NameAliasRedirect.AliasName = NameAlias.AliasName and NameAliasRedirect.AliasNameType = NameAlias.AliasNameTypeID
            $to: NameAlias.AliasName = NameAliasRedirect.RedirectAliasName and NameAlias.AliasNameTypeID = NameAliasRedirect.RedirectAliasNameType
          $required: false
```

A source whose logs do not always give an alias set takes the `$coalesce` form of this node
([when the alias set is missing or unknown](consolidating-aliases.md#when-the-alias-set-is-missing-or-unknown)).

## 5. The well log flow: flows/welldb-welllogs-03-delivery.yaml

```yaml
flowType: delivery
name: welldb-welllogs-03-delivery
batch: welldb
partitions: [dev]

source:
  connection: ${env:OSDU_DATA_DB}
  record:
    object: OsduData.silver.WellLog
    key: [log_id]
    primaryKey: RecId
  datasets:
    curves:
      object: OsduData.silver.WellLogCurve
      join: { log_id: log_id }
      orderBy: [curve_ordinal]
  work: ../.work/welllogs

render:
  mapping: WellLog@1.5.0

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

## Run it

The first two commands read and send nothing. The order of the rest matters once: the logs need the rules in the cache.

```bash
sqlflow validate flows/welldb-curvetypes-03-delivery.yaml
sqlflow validate flows/welldb-welllogs-03-delivery.yaml

sqlflow run flows/welldb-curvetypes-03-delivery.yaml --set partition=dev     # the curve types, with their rules
sqlflow run cache/welldb-curvetypes-00-cache.yaml --set partition=dev        # into the cache
sqlflow preview flows/welldb-welllogs-03-delivery.yaml --partition dev       # one log, as it would be sent
sqlflow run flows/welldb-welllogs-03-delivery.yaml --set partition=dev       # the logs
```

## What is delivered

Acme-GRC, with its alias and its rule (its `data`):

```json
{
  "Code": "Acme-GRC",
  "Name": "Gamma ray, corrected",
  "NameAlias": [
    { "AliasName": "GRC", "AliasNameTypeID": "dev:reference-data--AliasNameType:Composite_Interpreted:" }
  ],
  "ExtensionProperties": {
    "NameAliasRedirect": [
      { "AliasName": "GRC", "AliasNameType": "Composite_Interpreted",
        "RedirectAliasName": "GR", "RedirectAliasNameType": "Composite_Interpreted" }
    ]
  }
}
```

The log's curves, all three gamma ray names under one curve type:

```json
[
  { "CurveID": "GR", "LogCurveTypeID": "dev:reference-data--LogCurveType:Acme-GR:" },
  { "CurveID": "GRC", "LogCurveTypeID": "dev:reference-data--LogCurveType:Acme-GR:" },
  { "CurveID": "GAMMA_RAY", "LogCurveTypeID": "dev:reference-data--LogCurveType:Acme-GR:" },
  { "CurveID": "DT", "LogCurveTypeID": "dev:reference-data--LogCurveType:Acme-DT:" }
]
```

## Change a rule

To read a name as another, fill the last two columns of its row; to stop, empty them. Then run the curve type flow, the
cache flow and the well log flow again, in that order. No YAML changes. The control plane marks the logs that looked the
name up within about a minute of the refresh, and the next run of the well log flow sends those and no others
([changing a consolidation](consolidating-aliases.md#changing-a-consolidation)).

## Related

- [Consolidating aliases](consolidating-aliases.md): why, when, every case, and what to do when a rule cannot be
  followed.
- [Redirecting by an entry of a list](../flow/mapping-lookups-redirect-entry.md): the reference for `$entry` and `$to`.
- [Delivery flow](../flow/delivery.md), [cache flow](../flow/cache.md) and [mapping](../flow/mapping.md): every other key
  these files can take.
