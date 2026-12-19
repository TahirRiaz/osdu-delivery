---
id: delivery-flow-mapping-lookups-redirect
title: "Redirecting a record ($redirect): using the record a found record names in its place"
type: flow-reference
summary: "$redirect replaces a record a lookup finds by the one it names in fields of its own, by one field or the several its key is made of."
keywords:
  - "$redirect"
  - redirect
  - lookup redirect
  - entry redirection
  - replaced by
  - superseded record
  - deprecated reference data
  - use another record instead
  - nameRedirect typeRedirect
  - RedirectTo
yamlPath: "(documentType: mapping) record.<property>.$redirect, lookups.<name>.$redirect"
related:
  - delivery-flow-mapping-lookups
  - delivery-flow-mapping-lookups-composite
  - delivery-flow-mapping-lookups-case
  - delivery-flow-cache
  - delivery-guide-lookup-table-cache
  - delivery-concept-partition-cache
  - delivery-concept-change-detection
  - delivery-concept-preflight
  - delivery-table-cache-set-value
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Documents/MappingMapper.Record.cs
  - osdu/src/SqlFlow.Delivery/Model/MappingDefinition.cs
  - osdu/src/SqlFlow.Delivery/Rendering/EntryValues.Cache.cs
  - osdu/src/SqlFlow.Delivery/Rendering/EntryValues.FindAll.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/ReferenceSnapshot.cs
  - osdu/src/SqlFlow.Delivery/Engine/Snapshots/CacheImpact.cs
  - osdu/src/SqlFlow.Delivery/Validation/Preflight.cs
  - osdu/src/SqlFlow.Delivery/SearchTerms/SearchTermCompiler.cs
  - osdu/src/SqlFlow.Delivery/Documents/MappingOutline.cs
  - osdu/src/SqlFlow.Delivery/Templates/MappingBuilder.FromDefinition.cs
---

# Redirecting a record ($redirect): using the record a found record names in its place

A lookup finds a record, and the business does not want that record used: it names another to use in its place. The
redirect lives with the record, in fields of its own the cache captures: a column of a lookup table, or a property of an
OSDU record such as one under `data.ExtensionProperties`. Whoever keeps the data keeps the redirects, every mapping reading
the type follows them, and a cache refresh that adds, changes or removes one reaches the records built from it.

`$redirect` says how a record names the one to use: by one field, or by the several fields its key is made of. A table
whose rows a `name` and a `type` tell apart names the row to use in `nameRedirect` and `typeRedirect`:

```yaml
lookups:
  curve:
    $cache: Curves
    $findBy: name = mnemonic and type = curve_type
    $redirect: name = nameRedirect and type = typeRedirect
```

Reads as: the `Curves` row whose `name` and `type` are the row's; and when that row holds a `nameRedirect` and a
`typeRedirect`, the row whose `name` and `type` are those instead. The left of each comparison is a field of the record to
use, the right a field of the record found.

| name | type | nameRedirect | typeRedirect | A row looking up |
| --- | --- | --- | --- | --- |
| GR | LWD | | | `GR`, `LWD` reads this row. |
| GR | WL | | | `GR`, `WL` reads this row. |
| GR_OLD | WL | GR | WL | `GR_OLD`, `WL` reads the row `GR`, `WL`. |

One field is enough where one tells the records apart. OSDU reference data captured with its replacement's code:

```yaml
# cache flow
types:
  - kind: "osdu:wks:reference-data--LogCurveType:*"
    name: LogCurveType
    fetchRecords: true
    fields:
      - data.Code
      - data.NameAlias
      - { path: data.ExtensionProperties.RedirectTo, as: RedirectTo }
```

```yaml
# mapping
LogCurveTypeID:
  $cache: LogCurveType.id
  $findBy: NameAlias.AliasName = curve_id and NameAlias.AliasNameTypeID = $dataset.alias_name_type
  $redirect: Code = RedirectTo
```

A record may name its replacement by its key instead, `NameAlias.AliasName = RedirectAliasName and
NameAlias.AliasNameTypeID = RedirectAliasNameType`, met in one alias of the record redirected to as a findBy line meets it
([fields of one repeated array](mapping-lookups-composite.md#fields-of-one-repeated-array)): `RedirectAliasNameType` may
hold the alias set's code (`Composite_STAT_COMP_Interpreted`) or its reference, since the reference an alias holds meets
both.

## How a redirect is followed

- `$redirect` goes on a `$cache` node with `$findBy`, on an alternative of `$coalesce` that is one, and on a `lookups:`
  entry, where every node reading the lookup reads the record redirected to, so an id and the values read from its record
  never come from two records.
- One line, or a list tried in order. A line applies to a record that holds a value at every field it reads on the right;
  the first that applies decides, and a record none applies to is the one the node reads.
- The record to use is found as a findBy line finds one ([how a value is matched](mapping-lookups.md#how-a-value-is-matched)):
  exactly, then ignoring case when one record answers, then with `$ignoreSeparators` on the node ignoring separators;
  `$caseSensitive` keeps the exact comparison alone. `id` on the left compares the record id and the code it ends with, a
  field holding OSDU references compares their ids and codes too ([special values](mapping-lookups.md#special-values)),
  and a value already an OSDU id (`dev:reference-data--LogCurveType:Equinor-GR:`) names its record by that id.
- A record redirected to that names another is redirected again, until one names no other: the record the node reads is
  the last.
- The redirect is in the same cached type: a record names another of its own type.

| The redirect | The node |
| --- | --- |
| Names no record (every line's fields empty) | Reads the record found. |
| Names one record | Reads it, or the record it is redirected to in turn. |
| Names a record the version does not hold | Holds the record, whatever `$required` says: `LogCurveType '<id>' redirects by 'Code = RedirectTo' to Code 'Equinor-GONE', and <version> holds no such LogCurveType record, so the record to use instead cannot be read`. |
| Names several records | Holds the record: `... to NameAlias.AliasName 'GR', which matches 2 LogCurveType records exactly (...) in <version>; the record redirected from names one`. |
| Is read from a field holding several values | Holds the record: `LogCurveType '<id>' holds 2 values at 'RedirectTo' in <version> (...), and $redirect '<line>' names one record by it; ...`. |
| Leads in a circle | Holds the record: `the LogCurveType redirects in <version> lead in a circle ('<a>' to '<b>' to '<a>'), so no record of them is the one to use; one of them names no other`. |

A redirect that leads nowhere holds the record rather than leaving the property out: the business said not to use the
record found, and a record without the property would hide that.

## What a cache change does to it

Every step is recorded with the record ([`osdu.CacheSetValue`](../tables/cache-set-value.md)): the values the record was
found by, each field a line read of it with what it held, or that it held nothing, and the record each step found, as a
findBy line records it. So a refresh that gives the record found a redirect, changes one or removes it tags the records
built from it `changed`, and a refresh that moves the record redirected to tags them as a change of any record they read
does ([change detection](../concepts/change-detection.md)). A record held for a redirect to an OSDU id the version does
not hold waits for that record, and is released by the version that brings it in.

## What is checked

The [preflight](../concepts/preflight.md) refuses a line comparing a field of the record to use that the type does not
cache, warns of a field of the record found that no record holds (the line redirects nothing, and the name may be
mistyped), and reads every record of the version for the redirects a render would follow, warning how many lead nowhere
a render can use and naming the first. A [search term](../concepts/search-terms.md) does not follow a column whose record
may be redirected, since the value no longer names the record written. The mapping builder does not lay out a redirect: a
mapping that writes one is edited in its file.

Refused when the mapping is read:

| Written | Message |
| --- | --- |
| `$redirect` beside `$from`, `$expr`, `$search` or another node that finds no cached record | `$redirect replaces the record a $cache node finds by another of its type, so it applies to a $cache node with $findBy; ...` |
| `$redirect` beside `$findAll` | `$redirect replaces the one record $findBy finds by another, and $findAll reads every matching row; ...` |
| `$redirect` on a `$lookup` node | `... write $redirect on the lookup under lookups.` |
| `$redirect: Code = 'Equinor-GR'` | `$redirect 'Code = 'Equinor-GR'' compares with a fixed text; a record is redirected by what it holds itself, so both sides name fields of the cached type, ...` |
| `$redirect: Code = $dataset.code` | `$redirect 'Code = $dataset.code' names '$dataset.code' as a field of the record found; both sides name fields of the cached type as the cache keeps them, ...` |
| `$redirect: Code = A and Code = B` | `$redirect 'Code = A and Code = B' compares Code twice; a line compares each field once.` |
