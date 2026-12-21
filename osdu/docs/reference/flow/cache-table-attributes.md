---
id: delivery-flow-cache-table-attributes
title: "Table attributes (types[].attributes on a table): each row given values of the record of another cached type it names"
type: flow-reference
summary: "Give each row of a table type values of the record of another cached type its columns name: an alias row its curve type's id."
keywords:
  - "types[].attributes"
  - table attributes
  - attach values to a lookup table
  - lookup table with record ids
  - one row per alias
  - alias table
  - alias cache
  - curve type alias
  - code to id
  - table holds no OSDU ids
  - no partition in data
  - join a table to a cached type
  - "cache: LogCurveType.id"
  - "findBy: Code = key"
  - attributes on a table
  - takes no 'attributes'
yamlPath: "types[].attributes.<name>.cache, types[].attributes.<name>.findBy (flowType: cache)"
related:
  - delivery-flow-cache
  - delivery-flow-cache-origins
  - delivery-flow-cache-attributes
  - delivery-flow-mapping-lookups
  - delivery-flow-mapping-lookups-redirect
  - delivery-concept-partition-cache
  - delivery-concept-change-detection
  - delivery-guide-lookup-table-cache
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Documents/CacheDocumentMapper.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/TableAttributeSpec.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/ReferenceCaptureSpec.cs
  - osdu/src/SqlFlow.Delivery/Engine/Snapshots/TableAttributes.cs
  - osdu/src/SqlFlow.Delivery/Engine/Snapshots/TableCapture.cs
  - osdu/src/SqlFlow.Delivery/Engine/Snapshots/CacheRefresh.cs
  - osdu/src/SqlFlow.Delivery/Engine/Snapshots/CacheKeeper.cs
  - osdu/src/SqlFlow.Delivery/Documents/CacheLineage.cs
---

# Table attributes (types[].attributes on a table): each row given values of the record of another cached type it names

A table an ingestion flow loads names OSDU records by their codes, never by their ids: the same table delivers to every
partition, and an id holds the partition. A table type's `attributes` give each row, as the type is captured, values of
the record of another type of the partition's cache that the row's own columns find: the record's id, in the partition the
cache belongs to, and any field that type caches. A mapping then reads them as it reads a column of the row, and every
node reading one row reads values of one record.

```yaml
flowType: cache
name: osdu-logcurvetype-cache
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
  connection: ${env:OSDUDATA_DB}

types:
  - kind: "osdu:wks:reference-data--LogCurveType:*"
    name: LogCurveType
    fetchRecords: true
    fields:
      - data.Code
      - data.NameAlias
      - { path: data.ExtensionProperties.LogCurveFamilyID, as: LogCurveFamilyID }
      - { path: data.ExtensionProperties.LogCurveMainFamilyID, as: LogCurveMainFamilyID }

  # One row per alias of a curve type, loaded from the master data in git.
  - table: OsduData.silver.CurveTypeAlias
    name: LogCurveTypeAlias
    key: RecId
    fields: [key, AliasName, AliasNameType, RedirectAliasName, RedirectAliasNameType]
    attributes:
      LogCurveTypeID: { cache: LogCurveType.id, findBy: Code = key }
      LogCurveFamilyID: { cache: LogCurveType.LogCurveFamilyID, findBy: Code = key }
      LogCurveMainFamilyID: { cache: LogCurveType.LogCurveMainFamilyID, findBy: Code = key }
```

| RecId | key | AliasName | AliasNameType | RedirectAliasName | RedirectAliasNameType | LogCurveTypeID (attached) |
| --- | --- | --- | --- | --- | --- | --- |
| 17 | Acme-GR | GR | Composite_Interpreted | | | `dev:reference-data--LogCurveType:Acme-GR` |
| 18 | Acme-IMAGE_GR | GR1 | Image_GR_Interpreted | GR | Composite_Interpreted | `dev:reference-data--LogCurveType:Acme-IMAGE_GR` |
| 19 | Acme-NEW | NEW | Composite_Interpreted | | | (none: the partition holds no Acme-NEW yet) |

How a mapping finds the row of a curve's alias and follows the redirect is [a table of alias
rows](mapping-lookups-redirect.md#a-table-of-alias-rows). Redirects the master data keeps on the curve type itself, beside
its aliases, need no table of rows: [redirecting by an entry of a list](mapping-lookups-redirect-entry.md).

## How an attribute is written

`<name>: { cache: <Type>.<field>, findBy: <lines> }`, the words of a mapping's cache node without the `$`:

| Setting | Meaning |
| --- | --- |
| `cache` | The cached type of the partition the record is found in, and what is read of it: `id`, the record id, or a field or path the type caches (`LogCurveType.LogCurveFamilyID`). |
| `findBy` | One line or a list, tried in order: `<field of the type> = <column of the row>`, several joined by `and` on one line when the record must meet them together. The right side is the type's `key` or a column under `fields`, by the name it is kept under. |

- **The record is found as a mapping's findBy line finds one** ([how a value is matched](mapping-lookups.md#how-a-value-is-matched)):
  exactly, then ignoring case when one record answers; `id` compares the record id and the code it ends with, encoded and
  decoded, and a field holding OSDU references their ids and codes. A line whose column is empty on a row is skipped, and
  the first line finding exactly one record wins: `findBy: [Code = key, id = key]` finds a record by its Code, else by
  the code its id ends with.
- **Attributes reading one type by the same lines find each row's record once**, so the id and the families on a row are
  always of one record.
- **Names:** a letter, then letters, digits and underscores, at most 64; at most 64 attributes; unique ignoring case
  among the key, the columns and the attributes, and not `id`. A type of attributes alone may leave `fields` out.
- **What is kept** is what the record holds at the field, whole (a text, a list, an object), and for `id` the record id
  as the cache keeps it, without the separator before a version. A mapping writing it to a relationship writes it as every
  cached reference is written: with that separator, checked against the records the partition's cache holds of its entity
  type ([record ids held in cached fields](mapping-lookups.md#record-ids-held-in-cached-fields)).

## What a row is given

| The row's lines find | The row |
| --- | --- |
| One record | Holds each attribute under its name; one the record holds nothing at is left out. |
| No record (the partition does not hold it yet) | Is kept, without the attributes, and the refresh logs how many and the first five. |
| Several records | Is kept, without the attributes, rather than with values of a record nobody chose; the refresh warns, naming the first five. |

A row without an attribute reads as an empty column: a node reading it gives nothing (`$required` decides), and records
that it read nothing, so the version whose row holds the value reaches the record ([below](#what-a-cache-change-does)).

## Where the values come from

- **The same capture first.** A refresh captures a flow's tables after its other types, so a table reads a type its own
  flow declares as this refresh found it. Declaring the table in the flow that fills the type it reads, as above, gives
  the rows values of the records just captured, on every refresh.
- **Otherwise the partition's newest version.** A type another flow fills is read as the cache holds it now.
- **Nowhere: the capture is refused.** A type neither holds fails the capture, and nothing of the table is captured:
  `Cache flow '<flow>': type LogCurveTypeAlias reads LogCurveTypeID, LogCurveFamilyID, LogCurveMainFamilyID from
  LogCurveType, which neither this capture nor the cache of partition 'dev' holds, so nothing of LogCurveTypeAlias was
  captured. Run the cache flow that fills LogCurveType first, or declare LogCurveTypeAlias in that flow, beside it, ...`.
  So does a field no record of a type with records holds (`no LogCurveType record of this capture holds the fields
  LogCurveFamilyID (LogCurveFamilyId) read, ...`), naming what the type caches: a misspelt field would leave every row
  without the value.

## When a record they read changes

A version that adds, changes or removes records of a type a table's attributes read brings the table up to date at once:
the table is read again from its ingestion table, as its cache flow reads it, each row given the values of that version,
and merged as its flow's own. That is so whoever wrote the version: a cache flow's refresh, a pipeline's `cache.before` or
`cache.after` step. A table brought up to date that changed brings up to date the tables reading it in turn, each once.
A pipeline's `cache.before` reads the tables it names after the OSDU types it names, so their attributes read what it
has just captured.

## What a cache change does

The records a mapping built from a row depend on the row ([change detection](../concepts/change-detection.md)): a version
in which an attached value changed (a curve type's family corrected) tags them `changed`, one in which a row gained a
value it lacked (the curve type arrived) tags the records built without it, and one in which the row is gone tags them
`removed`. A relationship written from an attached id also depends on the record it names, as every cached reference
does, so a version that drops the curve type reaches the record.

## Lineage

The flow reads the cache type node of each type its tables' attributes read that another flow writes, so lineage orders it
after that flow ([lineage](../concepts/lineage.md)); a type the flow declares itself is no edge.

## What goes wrong

| Message | Cause |
| --- | --- |
| `types[<n>].attributes.<name> names the record of another cached type the row reads and how the row finds it, ...` | An attribute written as an OSDU type's path on a table. |
| `types[<n>].attributes.<name>.findBy is required: ...` | No `findBy`. |
| `types[<n>].attributes.<name>.cache names the cached type and the field read of its record, such as cache: LogCurveType.id; ...` | `cache` without a field. |
| `... '<line>' compares with a fixed text, which every row would find the same record by; ...` | A quoted text in `findBy`. |
| `... finds the LogCurveType record of attribute <name> by <lines>, and the type keeps no column '<column>'; ...` | A column the type does not keep, or one under another name. |
| `... and '<column>' is an attribute, which a row holds only once it is attached; ...` | A line comparing another attribute. |
| `... and column '<column>' is read as JSON, ...` | A line comparing a column read with `decode: json`. |
| `Cached type '<type>' reads attribute <name> from <type>, its own type; ...` | An attribute reading its own table. |
| `types[<n>] holds table <table>, which takes no 'lookupKinds': ...` | `lookupKinds` on a table. |
| `types[<n>] holds dictionary <name>, which takes no 'attributes': ...` | Attributes on a dictionary or dimension type. |

## Related

- [Cache type origins](cache-origins.md#ingestion-tables-table): what a table type holds, and the rows it leaves out.
- [Cache attributes](cache-attributes.md): an OSDU type's attributes, read through the references of its records.
- [Redirecting a record](mapping-lookups-redirect.md): an alias that resolves to another, followed by a mapping.
