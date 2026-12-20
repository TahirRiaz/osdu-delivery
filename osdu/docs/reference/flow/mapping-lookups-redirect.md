---
id: delivery-flow-mapping-lookups-redirect
title: "Redirecting a record ($redirect): using the record a found record names in its place"
type: flow-reference
summary: "When the data names another record to use in place of the one a lookup finds, $redirect follows it: aliases, superseded codes."
keywords:
  - "$redirect"
  - redirect
  - lookup redirect
  - entry redirection
  - alias redirect
  - alias resolves to another alias
  - redirected alias
  - one row per alias
  - alias table
  - "$entry"
  - alias read as another alias
  - RedirectAliasName
  - RedirectAliasNameType
  - replaced by
  - superseded record
  - deprecated reference data
  - use another record instead
  - when to use redirect
  - nameRedirect typeRedirect
  - RedirectTo
yamlPath: "(documentType: mapping) record.<property>.$redirect, lookups.<name>.$redirect"
related:
  - delivery-guide-consolidating-aliases
  - delivery-flow-mapping-lookups-redirect-entry
  - delivery-flow-mapping-lookups
  - delivery-flow-mapping-lookups-composite
  - delivery-flow-mapping-lookups-case
  - delivery-flow-cache
  - delivery-flow-cache-table-attributes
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

A lookup finds a record, and the data says not to use it: the record names another to use in its place. The redirect
lives with the record, in fields of its own the cache captures (columns of a lookup table, or properties of an OSDU record
such as one under `data.ExtensionProperties`), so whoever keeps the data keeps the redirects, every mapping reading the
type follows them, and a cache refresh that adds, changes or removes one reaches the records built from it.

```yaml
$redirect: AliasName = RedirectAliasName and AliasNameType = RedirectAliasNameType
```

Reads as: when the record found holds a `RedirectAliasName` and a `RedirectAliasNameType`, use instead the record of the
same type whose `AliasName` and `AliasNameType` are those. The left of each comparison is a field of the record to use,
the right a field of the record found.

## When to use it

Use `$redirect` when the cached data itself says, record by record, "not this one, that one":

- an alias that must resolve to another alias (a curve mnemonic filed under one alias set that the business wants read as
  another), kept on the record in a list read with [`$entry` and `$to`](mapping-lookups-redirect-entry.md), the case
  [the example](#example-an-alias-read-as-another-alias) works through and the guide
  [consolidating aliases](../guides/consolidating-aliases.md) sets up from end to end;
- a code or record superseded by another, the old one kept so old sources still find it (`ReplacedBy`, `SupersededBy`,
  `UseInstead`, `RedirectTo`);
- two records merged into one, the other kept pointing at it.

The sign is a field, or a pair of fields, holding the key of another record of the same type, empty on most records.

Use something else when:

| You want | Use |
| --- | --- |
| A source's spelling turned into the code every row writes (`GAPI` into `gAPI`) | A [replace modifier](mapping-modifiers.md), or a lookup table's field read with `$cache` |
| One record of several that answer, told apart by another field | That field on the [findBy line](mapping-lookups-composite.md) |
| Another column, or another lookup, when the first finds nothing | A later findBy line, or [`$coalesce`](mapping-values.md) |
| A value of a related record (the id of the curve type an alias row belongs to) | A field the row holds: for a table, a [table attribute](cache-table-attributes.md) |

A redirect is no fallback: it applies to a record that was found, and only when that record names another.

## Example: an alias read as another alias

A well log's curves are filed under a curve type (`reference-data--LogCurveType`) found by the curve's alias: its
mnemonic and the alias set it was named in. Some aliases must be read as another alias, and the master data keeps those
on the curve type itself, beside its aliases: a list in `data.ExtensionProperties.NameAliasRedirect`, one entry per
redirected alias, each naming the alias to read instead. Most curve types hold none, and one may hold several.

The cache flow keeps the list whole beside the aliases:

```yaml
types:
  - kind: "osdu:wks:reference-data--LogCurveType:*"
    name: LogCurveType
    fetchRecords: true
    fields:
      - data.Code
      - data.NameAlias
      - { path: data.ExtensionProperties.NameAliasRedirect, as: NameAliasRedirect }
```

Each curve finds its curve type by the alias with its set, else by the name alone, and reads the entry for the alias it
was found by ([redirecting by an entry of a list](mapping-lookups-redirect-entry.md)):

```yaml
LogCurveTypeID:
  $cache: LogCurveType.id
  $findBy:
    - NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = $dataset.alias_set
    - NameAlias.AliasName = mnemonic
  $redirect:
    $entry: NameAliasRedirect.AliasName = NameAlias.AliasName and NameAliasRedirect.AliasNameType = NameAlias.AliasNameTypeID
    $to: NameAlias.AliasName = NameAliasRedirect.RedirectAliasName and NameAlias.AliasNameTypeID = NameAliasRedirect.RedirectAliasNameType
  $required: false
```

| mnemonic | alias_set | Found | The entry for the alias | The curve gets |
| --- | --- | --- | --- | --- |
| GR | Composite_Interpreted | Acme-GR | None | Acme-GR's id |
| GR1 | Image_GR_Interpreted | Acme-IMAGE_GR | Names GR in Composite_Interpreted | Acme-GR's, not Acme-IMAGE_GR's |
| GRC | Image_GR_Interpreted | Acme-IMAGE_GR | Names GR1 in Image_GR_Interpreted, whose entry names GR in Composite_Interpreted | Acme-GR's: entries are followed to the last |
| GRX | Image_GR_Interpreted | Acme-IMAGE_GR | None: the entries for GR1 and GRC are for other aliases | Acme-IMAGE_GR's |
| GR1 | (none) | Acme-IMAGE_GR, by the name alone | None chosen: no alias set to choose by | Acme-IMAGE_GR's |
| A1 | Image_GR_Interpreted | Acme-IMAGE_GR | Names A2, whose entry names A1 | The log is held: the entries lead in a circle |

The family nodes carry the same `$findBy` and `$redirect`, so every node of a curve ends at the same record. One cached
type answers every line, the alias, the name alone and the redirect, so no table of alias rows and no `$coalesce`
fallback is needed; [redirecting by an entry of a list](mapping-lookups-redirect-entry.md) has the rules, the holds and
what a refresh does.

## How a redirect is followed

- `$redirect` goes on a `$cache` node with `$findBy`, on an alternative of `$coalesce` that is one, and on a `lookups:`
  entry, where every node reading the lookup reads the record redirected to, so an id and the values read from its record
  never come from two records.
- A redirect read from an entry of a list the record holds is a map of `$entry` and `$to`, chosen by the alias the record
  was found by ([redirecting by an entry of a list](mapping-lookups-redirect-entry.md)); the rest of this section is
  about lines read from fields of the record.
- One line, or a list tried in order. A line applies to a record that holds a value at every field it reads on the right;
  empty text and blank text are no value. The first line that applies decides, and a record none applies to is the one
  the node reads.
- The record to use is found as a findBy line finds one ([how a value is matched](mapping-lookups.md#how-a-value-is-matched)):
  exactly, then ignoring case when one record answers, then with `$ignoreSeparators` on the node ignoring separators;
  `$caseSensitive` keeps the exact comparison alone. Fields of one repeated array the cache keeps whole are met in one
  item of it ([fields of one repeated array](mapping-lookups-composite.md#fields-of-one-repeated-array)), `id` on the left
  compares the record id and the code it ends with, a field holding OSDU references compares their ids and codes too
  ([special values](mapping-lookups.md#special-values)), and a value already an OSDU id
  (`dev:reference-data--LogCurveType:Acme-GR:`) names its record by that id.
- A record redirected to that names another is redirected again, until one names no other: the record the node reads is
  the last.
- The redirect is in the same cached type: a record names another of its own type.

| The redirect | The node |
| --- | --- |
| Names no record (every line's fields empty) | Reads the record found. |
| Names one record | Reads it, or the record it is redirected to in turn. |
| Names a record the version does not hold | Holds the record, whatever `$required` says: `LogCurveTypeAlias '23' redirects by 'AliasName = RedirectAliasName and AliasNameType = RedirectAliasNameType' to AliasName 'GONE' and AliasNameType 'Composite_Interpreted', and <version> holds no such LogCurveTypeAlias record, so the record to use instead cannot be read`. |
| Names several records | Holds the record: `... to NameAlias.AliasName 'GR', which matches 2 LogCurveType records exactly (...) in <version>; the record redirected from names one`. |
| Is read from a field holding several values | Holds the record: `LogCurveType '<id>' holds 2 values at 'RedirectTo' in <version> (...), and $redirect '<line>' names one record by it; ...`. |
| Leads in a circle | Holds the record: `the LogCurveTypeAlias redirects in <version> lead in a circle ('21' to '22' to '21'), so no record of them is the one to use; one of them names no other`. |

The mapping's [overview](../concepts/mapping-overview.md#reading-the-canvas) draws a redirect as a loop on the lookup's dot and a
`redirect` mark on the line, marks the fields naming the record to use **redirects** on the cached table, and lays the lines out
in the property's panel.

A redirect that leads nowhere holds the record rather than leaving the property out: the business said not to use the
record found, and a record without the property would hide that.

## Other shapes

### A table of alias rows

Master data kept as one row per alias, in a table loaded from git with the alias to read instead on the row, is a type
of its own, each row given its curve type's id by [table attributes](cache-table-attributes.md):

| RecId | key | AliasName | AliasNameType | RedirectAliasName | RedirectAliasNameType |
| --- | --- | --- | --- | --- | --- |
| 17 | Acme-GR | GR | Composite_Interpreted | | |
| 18 | Acme-IMAGE_GR | GR1 | Image_GR_Interpreted | GR | Composite_Interpreted |

```yaml
  - table: OsduData.silver.CurveTypeAlias
    name: LogCurveTypeAlias
    key: RecId
    fields: [key, AliasName, AliasNameType, RedirectAliasName, RedirectAliasNameType]
    attributes:
      LogCurveTypeID: { cache: LogCurveType.id, findBy: Code = key }
```

```yaml
LogCurveTypeID:
  $coalesce:
    - $cache: LogCurveTypeAlias.LogCurveTypeID
      $findBy: AliasName = mnemonic and AliasNameType = $dataset.alias_set
      $redirect: AliasName = RedirectAliasName and AliasNameType = RedirectAliasNameType
    - $cache: LogCurveType.id
      $findBy: NameAlias.AliasName = mnemonic
  $required: false
```

A name a curve type lists in two sets is two rows, which a lookup cannot choose between, and rows are never taken as one
because they give the same value, since two rows of one name may redirect differently; so the name alone falls back to the
curve types themselves, an alternative of `$coalesce`. An alias row whose curve type the partition does not hold yet gives
nothing, and the alternative after it is tried. Where the redirects can live on the curve type,
[the entry form](mapping-lookups-redirect-entry.md) needs neither the second type nor the fallback.

### A lookup table, a code, a key

A lookup table whose rows a `name` and a `type` tell apart names the row to use in `nameRedirect` and `typeRedirect`:

```yaml
lookups:
  curve:
    $cache: Curves
    $findBy: name = mnemonic and type = curve_type
    $redirect: name = nameRedirect and type = typeRedirect
```

OSDU reference data captured with its replacement's code, one field telling the records apart:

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
  $findBy: NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = $dataset.alias_set
  $redirect: Code = RedirectTo
```

A record may name its replacement by its key instead, `NameAlias.AliasName = RedirectAliasName and
NameAlias.AliasNameTypeID = RedirectAliasNameType`, met in one alias of the record redirected to as a findBy line meets it:
`RedirectAliasNameType` may hold the alias set's code (`Composite_Interpreted`) or its reference, since the reference an
alias holds meets both. Such a redirect names a record, not one of its aliases: a record whose aliases resolve to
different records keeps a list of entries, one per alias, read with [`$entry` and `$to`](mapping-lookups-redirect-entry.md),
as [the example](#example-an-alias-read-as-another-alias) does.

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
mistyped), and reads every record of the version for the redirects a render would follow: it warns how many lead nowhere
a render can use, naming the first, and how many hold some of the fields a line reads and nothing at the rest, which are
read as found (`1 LogCurveTypeAlias record(s) of <version> hold some of the fields a $redirect line reads and nothing at
the rest, so they are read as found, not redirected; the first: LogCurveTypeAlias '18' holds RedirectAliasName and nothing
at RedirectAliasNameType, ...`). A [search term](../concepts/search-terms.md) does not follow a column whose record may
be redirected, since the value no longer names the record written. The mapping builder does not lay out a redirect: a
mapping that writes one is edited in its file.

Refused when the mapping is read:

| Written | Message |
| --- | --- |
| `$redirect` beside `$from`, `$expr`, `$search` or another node that finds no cached record | `$redirect replaces the record a $cache node finds by another of its type, so it applies to a $cache node with $findBy; ...` |
| `$redirect` beside `$findAll` | `$redirect replaces the one record $findBy finds by another, and $findAll reads every matching row; ...` |
| `$redirect` on a `$lookup` node | `... write $redirect on the lookup under lookups.` |
| `$redirect: Code = 'Acme-GR'` | `$redirect 'Code = 'Acme-GR'' compares with a fixed text; a record is redirected by what it holds itself, so both sides name fields of the cached type, ...` |
| `$redirect: Code = $dataset.code` | `$redirect 'Code = $dataset.code' names '$dataset.code' as a field of the record found; both sides name fields of the cached type as the cache keeps them, ...` |
| `$redirect: Code = A and Code = B` | `$redirect 'Code = A and Code = B' compares Code twice; a line compares each field once.` |
