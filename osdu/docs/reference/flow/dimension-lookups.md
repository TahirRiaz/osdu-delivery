---
id: delivery-flow-dimension-lookups
title: "Dimension lookups: attributes and element fields found in a dataset the record holds, and how each was found"
type: flow-reference
summary: "A dimension's lookups: an item of an array of objects the record holds, found by findBy lines, redirected, read into a column, with how it was found."
keywords:
  - lookups
  - dimension lookup
  - dataset in the record
  - data.ExtensionProperties dataset
  - lookup attribute
  - lookup field
  - "{ lookup, read }"
  - findBy
  - redirect
  - "$record."
  - fetchRecords
  - whole records
  - source.recordQueryPath
  - how a value was found
  - verify a looked-up value
yamlPath: "dimensions[].lookups, dimensions[].elements.lookups"
related:
  - delivery-flow-dimension
  - delivery-flow-dimension-attributes
  - delivery-flow-dimension-elements
  - delivery-flow-dimension-table
  - delivery-flow-mapping-lookups
  - delivery-flow-mapping-lookups-composite
  - delivery-flow-mapping-lookups-redirect
  - delivery-flow-cache-records
  - delivery-table-dimension-attribute
  - delivery-table-dimension-element
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Documents/DimensionDocumentMapper.Lookups.cs
  - osdu/src/SqlFlow.Delivery/Model/DimensionFlowDefinition.cs
  - osdu/src/SqlFlow.Delivery/Engine/Dimensions/DimensionLookups.cs
  - osdu/src/SqlFlow.Delivery/Engine/Dimensions/DimensionLabeler.cs
  - osdu/src/SqlFlow.Delivery/Engine/Dimensions/DimensionElementReader.cs
  - osdu/src/SqlFlow.Delivery/Engine/Dimensions/DimensionBlueprint.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/ReferenceSnapshot.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/ReferenceRedirects.cs
  - osdu/src/SqlFlow.Delivery/Ledger/DimensionStage.cs
  - osdu/src/SqlFlow.Delivery/Ledger/SqlServerDimensionStore.Merge.cs
  - osdu/src/SqlFlow.Delivery/Ledger/SqlServerDimensionStore.TableRead.cs
  - osdu/gui/src/features/delivery/dimensions/LookupHow.tsx
---

# Dimension lookups: attributes and element fields found in a dataset the record holds, and how each was found

A record often carries a small dataset of its own: an array of objects under `data.ExtensionProperties`, a table of codes
per source system, the curve types a log's mnemonics stand for. A [dimension](dimension.md)'s `lookups` find one item of
such an array, the way a mapping's findBy lines find a cached record
([lookups](mapping-lookups.md)), and its attributes and element fields read columns out of it. Every value a lookup gives
keeps beside it how its item was found, or why none was, for a person to check where the value is shown.

## Example

A well log whose extension properties hold its curve types, one item per alias, and the alias set its curves are named in:

```json
"ExtensionProperties": {
  "AliasSet": "Composite_Interpreted",
  "CurveTypes": [
    { "AliasName": "GR", "AliasSetID": "dev:reference-data--AliasNameType:Image_Interpreted:", "Code": "Acme-IMG_GR", "Family": { "Name": "Image" } },
    { "AliasName": "GR", "AliasSetID": "dev:reference-data--AliasNameType:Composite_Interpreted:", "Code": "Acme-GR_OLD", "ReplacedBy": "Acme-GR" },
    { "AliasName": "GR_NEW", "AliasSetID": "dev:reference-data--AliasNameType:Composite_Interpreted:", "Code": "Acme-GR", "Family": { "Name": "Gamma Ray" } },
    { "AliasName": "DT", "AliasSetID": "dev:reference-data--AliasNameType:Other:", "Code": "Acme-DT", "Family": { "Name": "Sonic" } }
  ]
}
```

A dimension of the log's curves, each row carrying its curve type and family:

```yaml
- name: LogCurve
  kind: osdu:wks:work-product-component--WellLog:1.4.0
  path: id
  label: data.Name
  fetchRecords: true
  columns: { key: WellLogID, value: WellLogName }
  elements:
    path: data.Curves
    lookups:
      curveType:
        in: data.ExtensionProperties.CurveTypes
        findBy:
          - AliasName = Mnemonic and AliasSetID = $record.data.ExtensionProperties.AliasSet
          - AliasName = Mnemonic
        redirect: Code = ReplacedBy
    fields:
      Mnemonic: Mnemonic
      CurveType: { lookup: curveType, read: Code }
      Family: { lookup: curveType, read: Family.Name }
```

| element | Mnemonic | CurveType | Family | How (on hover) |
| --- | --- | --- | --- | --- |
| 1 | GR | Acme-GR | Gamma Ray | `item 2 of data.ExtensionProperties.CurveTypes, by line 1 (AliasName 'GR' and AliasSetID 'Composite_Interpreted'), exactly, redirected to item 3` |
| 2 | DT | Acme-DT | Sonic | `no item meets line 1 (AliasName 'DT' and AliasSetID 'Composite_Interpreted'); item 4 of ..., by line 2 (AliasName 'DT'), exactly` |
| 3 | XX | | | `no item of data.ExtensionProperties.CurveTypes is found: no item meets line 1 (...); no item meets line 2 (AliasName 'XX')` |

A key's attribute reads the same way, out of the record the key names:

```yaml
- name: Wellbore
  kind: osdu:wks:master-data--Wellbore:1.3.0
  path: id
  label: data.FacilityName
  fetchRecords: true
  unlabelled: Not specified
  columns: { key: WellboreID, value: WellboreName }
  lookups:
    code:
      in: data.ExtensionProperties.Codes
      findBy: System = 'SourceA'
  attributes:
    SourceCode: { lookup: code, read: Code }
```

## How a lookup is written

A dimension's `lookups` are read by its attributes, `elements.lookups` by its element fields. A lookup nothing reads is
refused, since the likelier truth is a column naming another one.

| Key | Default | Meaning |
| --- | --- | --- |
| `in` | required | Where the dataset is. For a key's lookup, the path of the array in the record the key names, or a list of paths, each but the last reading the reference the next record is found by, as a label's steps; for an element's, one path of the element's record. The path may filter the objects it holds (`data.ExtensionProperties.Codes[Active=true]`), reading through no reference. |
| `findBy` | required | One line or a list, at most 10, tried in order. A line compares fields of an item (a path inside it, on the left) with a value, several joined by `and`: in a key's lookup a path of the record holding the dataset, in an element's a path of the element, or of its record written `$record.`; or quoted text (`'SourceA'`). |
| `redirect` | none | One line or a list, each comparing a field of the item to use with a field of the item found, whose value names it (`Code = ReplacedBy`). |
| `ignoreSeparators` | `false` | A last tier with punctuation and spacing folded away, as a mapping's `$ignoreSeparators`. Not with `caseSensitive`. |
| `caseSensitive` | `false` | Values compared as written only, as a mapping's `$caseSensitive`. |

An attribute or a field reads a lookup with `{ lookup: <name>, read: <path> }`: the path inside the item found
(`Code`, `Family.Name`, `Names[Kind=Short].Value`), an object it reaches kept whole as its JSON. It takes `keep`, `many`,
`decode` and `trim` as a value read at a path does ([Dimension attributes](dimension-attributes.md)). Several columns
reading one lookup read one item: the lookup is made once for a key, or an element.

## How an item is found

The dataset's objects are matched as a mapping's findBy lines match a cached type's records, by the same matcher
([how a value is matched](mapping-lookups.md#how-a-value-is-matched)): each object an item, numbered from 1 in the order the
record holds them, each property a field.

- **Lines in order.** The first line that finds exactly one item wins. A line whose value is missing, or several (a path
  reaching two values), is not tried, and the explanation says so.
- **One item.** Fields of a line are met in one item, and fields of one nested array of an item in one entry of it
  ([fields of one repeated array](mapping-lookups-composite.md#fields-of-one-repeated-array)).
- **Tiers.** Exactly, then ignoring case, then, with `ignoreSeparators`, ignoring punctuation and spacing.
- **References.** A field holding OSDU references (`AliasSetID`) meets each one's id and the code it ends with, encoded or
  decoded, so `Composite_Interpreted` meets `dev:reference-data--AliasNameType:Composite_Interpreted:`
  ([special values](mapping-lookups.md#special-values)).
- **Several items** answering a line give no value, never the first: the explanation names them.
- **Redirect.** An item found is replaced by the item its `redirect` names, and so on, the way a cache node's `$redirect`
  is followed ([redirecting a record](mapping-lookups-redirect.md)); a redirect to no item, to several, from several
  values, or in a circle gives no value.

A dataset of more than 10,000 objects in one record is not looked up in, and the explanation says so.

## Whole records

The search index holds what a kind's schema describes, and `data.ExtensionProperties`, which every OSDU schema leaves open,
is in no index ([whole records in a cache type](cache-records.md)). A dimension looking up in a dataset there reads its
records whole: `fetchRecords: true` reads every record it reads by id (the record a key names, the records its steps reach,
and the records holding its elements) from the storage service, a hundred a request, through `source.recordQueryPath`.
The flow's identity needs `service.storage.viewer` beside `service.search.user`. Without it, a lookup in an extension
property finds nothing in any record, and every row says `the record holds nothing at data.ExtensionProperties...`. A
record the search found that storage no longer holds is read as the index holds it, counted in the build's notes.

## Checking a value

How each value was found, or why none was, is kept beside it in the ledger, on its
[`osdu.DimensionAttribute`](../tables/dimension-attribute.md) or [`osdu.DimensionElement`](../tables/dimension-element.md)
row (`How`, at most 1,000 characters), and shown where the value is:

- **Table tab**: a looked-up value carries a mark; hovered, it says how its item was found, or for an empty cell why none
  was, with the text to copy beside it.
- **Keys tab**: an attribute read out of a dataset carries the same mark beside the record it was read in.
- **Definition tab**: the column's inspector says how it is looked up (`Looked up: an item of data.ExtensionProperties.Codes
  where System = 'SourceA', reading Code`).

An element field whose lookup found nothing is a row with no value that keeps why. A key's attribute that found nothing
keeps why beside the `unlabelled` value the key is given; a dimension naming none counts such keys in the build's notes by
reason, with the first keys met (`1 key(s) have no SourceCode, since no item of data.ExtensionProperties.Codes meets a
line`). The explanation enters the text the build compares a key's values by, so a build that finds the same value by
another item writes the row again.

## Loads and lineage

A record's dataset changes with the record: its `modifyTime` moves, and an incremental load reads the key again as it does
for any change of a record a key is read through ([Full and incremental loads](dimension-incremental.md)). A lookup reads
nothing outside the records the dimension reads, so it adds nothing to the flow's [lineage](../concepts/lineage.md).

## Refused when the document is read

| Written | Message |
| --- | --- |
| `{ lookup: other, read: Code }` with no lookup `other` | `attributes.Code.lookup names 'other', which is not declared under lookups; it declares code.` |
| a lookup no column reads | `lookups.code is read by none of the attributes; read it with { lookup: code, read: <path inside the item> }, or take it out.` |
| `findBy: System` | `... must read <field of an item> = <path>, or <field of an item> = 'text', such as AliasName = Mnemonic and Set = 'Composite'.` |
| `findBy: System = 'A' and System = 'B'` | `... compares System twice; a line compares each field once.` |
| `redirect: Code = 'X'` | `... must read <field of the item to use> = <field of the item found>, such as Code = ReplacedBy; an item is redirected by what it holds itself.` |
| `ignoreSeparators` and `caseSensitive` | `... names ignoreSeparators and caseSensitive; folding punctuation and spacing away folds case away with them, so a lookup takes one of the two.` |
| `in` reading through a reference (`->`) | `... filters through a reference (->); the dataset is read whole in the record holding it, so its path filters on the objects' own properties.` |
| an element's lookup with a list `in` | `elements.lookups.<name>.in is one path of the element's record, ...` |

A cache type's attributes are read the same way as a dimension's ([cache attributes](cache-attributes.md)), and declare
no lookups: `{ lookup }` there is refused naming that.
