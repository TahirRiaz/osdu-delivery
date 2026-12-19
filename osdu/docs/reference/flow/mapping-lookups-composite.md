---
id: delivery-flow-mapping-lookups-composite
title: "A findBy line of several comparisons: finding a cached record by several fields together, joined by and"
type: flow-reference
summary: "A $findBy line joined by and finds the cached record holding every value: a lookup table keyed by one column, read by several of its columns."
keywords:
  - composite lookup
  - lookup by several columns
  - multi-column join
  - "$findBy and"
  - identity key
  - lookup table key
  - composite key
  - "findBy several fields"
  - repeated array
  - same item of an array
  - NameAlias AliasName AliasNameTypeID
  - alias name type
  - alias set code
  - reference code
yamlPath: "(documentType: mapping) record.<property>.$findBy, lookups.<name>.$findBy"
related:
  - delivery-flow-mapping-lookups
  - delivery-guide-lookup-table-cache
  - delivery-flow-cache
  - delivery-concept-partition-cache
  - delivery-concept-change-detection
  - delivery-concept-preflight
  - delivery-table-cache-set-value
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Documents/MappingMapper.Record.cs
  - osdu/src/SqlFlow.Delivery/Model/MappingDefinition.cs
  - osdu/src/SqlFlow.Delivery/Rendering/EntryValues.cs
  - osdu/src/SqlFlow.Delivery/Rendering/EntryValues.Cache.cs
  - osdu/src/SqlFlow.Delivery/Rendering/EntryValues.FindBy.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/ReferenceSnapshot.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/CacheUsage.cs
  - osdu/src/SqlFlow.Delivery/Engine/Snapshots/CacheImpact.cs
  - osdu/src/SqlFlow.Delivery/Ledger/ILedgerCacheSets.cs
  - osdu/src/SqlFlow.Delivery/Validation/Preflight.cs
  - osdu/src/SqlFlow.Delivery/Templates/MappingBuilder.cs
  - osdu/src/SqlFlow.Delivery/Templates/MappingBuilder.Lookups.cs
---

# A findBy line of several comparisons: finding a cached record by several fields together, joined by and

When no one field tells the records apart, a `$findBy` line compares several, joined by `and`, and finds the record that
holds every value. A cached type is kept under one key: a lookup table under one unique column of its own
([the lookup table guide](../guides/lookup-table-cache.md)), OSDU records under their ids. A table whose rows only
several columns tell apart is keyed by an identity column and read by those columns together.

```yaml
LogCurveTypeID:
  $cache: CurveMap.log_curve_type_id
  $findBy:
    - well = wellbore_name and mnemonic = curve_mnemonic
    - mnemonic = curve_mnemonic
  $required: false
```

Reads as: the curve type of the `CurveMap` row whose `well` is the row's `wellbore_name` and whose `mnemonic` is its
`curve_mnemonic`; else of the row whose `mnemonic` is the `curve_mnemonic`. The cache flow keeps the table under its
identity column and keeps the columns the line compares:

```yaml
types:
  - table: OsduData.silver.CurveMap
    key: row_id
    fields: [well, mnemonic, log_curve_type_id]
```

## How a line of several is read

- Each side of an `and` is a comparison as a line of one is, `<field> = <column>` or `<field> = 'text'`
  ([findBy lines](mapping-lookups.md#findby-lines)). The word `and` joins them in any case wherever it stands outside
  quotes, so `Name = 'Rock and Roll'` compares one field. A line compares each field once.
- The lines are still tried in order, and a line of several is one of them. It is skipped when any of its values is
  empty, and the node's modifiers change every column it compares.
- It reads a `$cache` node's type, or a `lookups` entry's. A search asks the platform one property at a time, so each of
  its lines compares one; a `$findAll` takes each condition as a line of its own.

## How the values are matched

By the steps a single value is ([how a value is matched](mapping-lookups.md#how-a-value-is-matched)), applied to the
values together:

1. **Exactly**: the records holding every value as written.
2. **Ignoring case**, only when no record holds them all exactly.
3. **Ignoring separators**, only with `$ignoreSeparators: true` and only when both steps above found nothing.

With `$caseSensitive: true` the first step is the only one, for every value of the line
([case-sensitive lookups](mapping-lookups-case.md)).

One record at the first step that finds any wins. Several hold the record whatever `$required` says, naming them:
`well 'C-3' and mnemonic 'GR' match 2 CurveMap records once case is ignored (4, 5) in <version>; make the incoming values
exact with a replace modifier, or compare another field that tells them apart`. A record holding only some of the values
is not found, however many hold each one.

A field holding a set meets its comparison by any one of its values, except that fields inside one repeated array are met
in one item of it ([below](#fields-of-one-repeated-array)). A comparison of `id` compares the record id and the code it
ends with, and a value naming a record (`dev:master-data--Well:1:`) is compared as the id it names. A field holding OSDU
references is met by each reference's id and code too, in the same item and by the same steps, when no record meets the
line by what the fields hold as written ([a field holding OSDU references](mapping-lookups.md#special-values)).

When no line finds a record, the reason names every value of every line tried: `no CurveMap matches well 'Z-9' and
mnemonic 'NPHI' or mnemonic 'NPHI' in <version>`.

## Fields of one repeated array

Fields whose paths lead into one repeated array of the cached record are met **in one item** of it. An OSDU curve type
lists its aliases in `data.NameAlias`, an array of alias items, and an alias name is unique only within its alias set. An
alias item holds the set as a reference to an `AliasNameType` record, beside the organisation that defined it:

```json
{
  "AliasName": "GR",
  "AliasNameTypeID": "dev:reference-data--AliasNameType:Composite_STAT_COMP_Interpreted:",
  "DefinitionOrganisationID": "dev:master-data--Organisation:Equinor:"
}
```

A row names the set by its code, with no partition (`Composite_STAT_COMP_Interpreted`, or `Cased Hole_STAT_ILT_Interpreted`
with its space), so the same rows deliver to every partition. The reference meets the code, encoded as the id writes it or
decoded, as a line on `id` meets a record's code ([a field holding OSDU references](mapping-lookups.md#special-values)):

```yaml
LogCurveTypeID:
  $cache: LogCurveType.id
  $findBy:
    - NameAlias.AliasName = curve_id and NameAlias.AliasNameTypeID = $dataset.alias_name_type
    - NameAlias.AliasName = curve_id
  $required: false
```

Reads as: the curve type that has the alias `curve_id` in the alias set whose code the dataset names. A curve type
holding `GR` in one alias and the asked alias set in another does not meet the line; only an alias holding both does. A
fixed set is written as text, `NameAlias.AliasNameTypeID = 'Wireline_FMB_Raw'`, and the full reference meets the line
too. The same holds at every step (exactly, ignoring case, ignoring separators) and inside arrays within arrays: paths
share the items of every array on their common path. Fields of different arrays (`NameAlias.AliasName` and
`Families.Name`), and a field beside the array (`Code`), are each met by any one of their values, as before.

The cache keeps the pairing only where it keeps the array whole. A cache flow capturing the two paths as fields of their
own keeps two loose sets, every alias's name in one and every alias's type in the other, and which name went with which
type is gone:

| The cache flow's `fields` | A line comparing the two |
| --- | --- |
| `data.NameAlias` | Met in one alias. |
| `data.NameAlias`, `data.NameAlias.AliasName`, `data.NameAlias.AliasNameTypeID` | Met in one alias: the whole array is read. |
| `data.NameAlias.AliasName`, `data.NameAlias.AliasNameTypeID` | Refused once a record holds more than one value at either, since no version kept so can pair them. |
| `data.NameAlias.AliasName`, `data.NameAlias.AliasNameType` (a path no alias holds) | The line finds nothing, since the version holds no `NameAlias.AliasNameTypeID`, and a later line decides: the capture warns that no record carried `data.NameAlias.AliasNameType`, and the preflight that the version does not cache `NameAlias.AliasNameTypeID`. |

The refusal is the preflight's error and, for a render that meets it anyway, a hold whatever `$required` says:
`NameAlias.AliasName and NameAlias.AliasNameTypeID are paths into NameAlias, which <version> keeps as separate fields, and
LogCurveType '<id>' holds 3 values at NameAlias.AliasName, so which of them one NameAlias item holds together is lost;
capture data.NameAlias whole in the cache flow that fills LogCurveType, and a line comparing them is met in one item of
it`. A cache version captured before the change still loads, and a line it does not hold the fields of finds nothing in
it, until a refresh of the changed cache flow writes a version holding the array whole. A path kept under an `as` name of
its own is a field of its own, and no longer a path into the array.

A line naming a property the alias items do not hold, where they hold one whose name differs only by its `ID` suffix
(`NameAlias.AliasNameType` against a version holding the array whole), is refused by the preflight, naming the property
they hold ([what is checked](#what-is-checked)): read alone, the line would find nothing while a later line found a record
it was written to tell apart.

Records rendered before lines were met in one item, or before a reference met a code, recorded what they found then, and
those still hold, so a refresh does not tag a record a line found across items, nor one a later line found because the
code met no reference. A `plan` run with `rerender` on the delivery flow renders its records under today's rules and says
which would change, and a `deliver` run with `rerender` sends only those
([a delivery flow's payload](../cli/run.md#a-delivery-flows-payload)).

## How it stays fast

Each combination of fields a line compares is indexed in memory the first time a render asks for it, as a single field
is, so finding a record is one probe however common each value is alone. The index belongs to the cache version a run
loads and is built again from the next version. Nothing of it is stored, so a combination no mapping compares any more is
never indexed. A combination one record holds more than 64 sets of values under (sets at fields read apart multiply: ten
aliases beside ten names are a hundred, where fields of one repeated array give one set per item, so eleven aliases over
six alias sets are eleven) is not indexed, and is matched by reading the records the rarest of its values names instead,
with the same result.

## What a cache change does to it

- **Found**: the record the line found is recorded by each of its values, so a later version in which the record no
  longer holds one of them tags the records built from it `unmatched`. Values it held in one item of a repeated array are
  recorded together, as one dependency whose path is the fields joined by `and` and whose value is the values as a JSON
  list, so a version in which it still holds each of them but no longer in one item tags them too:
  `LogCurveType '<id>' no longer holds NameAlias.AliasName = 'GR' and NameAlias.AliasNameTypeID = '<set>' together, in
  one item, which delivered records found it by`. A value met by a reference's code is recorded as the code, and the
  record still holds it while the reference ends in that code, whatever version it names.
- **Not found**: the values no record met together are recorded together, of a lookup table as of a type of OSDU records
  ([`osdu.CacheSetValue`](../tables/cache-set-value.md)). A later version holding a record that meets them all, by what
  it holds or by a reference's code, tags the records built without one `listed`, and a record sharing only some of the
  values, or holding them in different items of one array, reaches none of them. The Cache page
  lists them among what records were built without, as `well = Z-9 and mnemonic = NPHI`.
- Values too long to be kept whole as one ledger key (512 characters, written as a JSON list) are not recorded, as a key
  longer than any a table can hold is not.

## What is checked

The [preflight](../concepts/preflight.md) refuses a node when the cache version holds every field of none of its lines,
and warns of each field it does not hold, naming the line that therefore finds no record. For a path into a value the
version caches whole it says no record holds the path there, since the capture is not the reason. It refuses a line
comparing a field no record holds where the records hold one whose name differs only by its `ID` suffix, and names it:
`... finds LogCurveType by NameAlias.AliasName and NameAlias.AliasNameType, and no LogCurveType record of cache version
'<version>' holds 'NameAlias.AliasNameType' in the NameAlias it caches, so that line finds no record; its records hold
'NameAlias.AliasNameTypeID', which differs from it only by an ID suffix: compare 'NameAlias.AliasNameTypeID'.` A render
finding nothing by such a line says the same in its reason. It refuses a line comparing fields of one repeated array that
the version keeps as separate fields ([above](#fields-of-one-repeated-array)). A
[search term](../concepts/search-terms.md) does not follow a column a line compares together with others, since one of
its values does not name a record.

Refused when the mapping is read:

| Written | Message |
| --- | --- |
| `$findBy: well = wellbore_name and` | `$findBy 'well = wellbore_name and' has nothing on one side of an and; each side compares one field, ...` |
| `$findBy: well = a and well = b` | `$findBy 'well = a and well = b' compares well twice; a line compares each field once, ...` |
| `and` on a `$search` node's line | `... compares several properties at once, and a search asks the platform for one property at a time; write each as a line of its own, tried in order.` |
| `and` on a `$findAll` line | `... joins conditions with and; a $findAll takes each condition as a line of its own, ...` |

The mapping builder edits a line of several as one line: its first comparison, and each further one added with `+` under
it. A search entry's lines take none.
