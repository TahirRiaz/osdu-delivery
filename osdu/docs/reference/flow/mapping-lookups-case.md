---
id: delivery-flow-mapping-lookups-case
title: "Case-sensitive lookups ($caseSensitive): codes and keys whose case tells records apart"
type: flow-reference
summary: "$caseSensitive: true matches a value only as written, case included: keys such as GR and gr stay two entries, and Gr finds neither."
keywords:
  - "$caseSensitive"
  - caseSensitive
  - case sensitive lookup
  - case-sensitive match
  - match case
  - keys that differ only by case
  - duplicate keys different case
  - GR and gr
  - exact match only
  - ignore case
  - replace caseSensitive
  - exactmatch
yamlPath: "(documentType: mapping) record.<property>.$caseSensitive, lookups.<name>.$caseSensitive, $modifiers[].replace + caseSensitive"
related:
  - delivery-flow-mapping-lookups
  - delivery-flow-mapping-lookups-composite
  - delivery-flow-mapping-modifiers
  - delivery-flow-mapping-values
  - delivery-flow-delivery-lookups
  - delivery-concept-partition-cache
  - delivery-concept-change-detection
  - delivery-table-cache-set-value
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Documents/MappingMapper.Record.cs
  - osdu/src/SqlFlow.Delivery/Documents/MappingMapper.cs
  - osdu/src/SqlFlow.Delivery/Model/MappingDefinition.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/ReferenceSnapshot.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/CacheUsage.cs
  - osdu/src/SqlFlow.Delivery/Rendering/EntryValues.Cache.cs
  - osdu/src/SqlFlow.Delivery/Rendering/EntryValues.Search.cs
  - osdu/src/SqlFlow.Delivery/Rendering/EntryValues.Modifiers.cs
  - osdu/src/SqlFlow.Delivery/Rendering/ReplaceTables.cs
  - osdu/src/SqlFlow.Delivery/Engine/Snapshots/CacheImpact.cs
  - osdu/src/SqlFlow.Delivery/Templates/MappingBuilder.Yaml.cs
  - osdu/tests/SqlFlow.Delivery.Tests/CaseSensitiveLookupTests.cs
  - osdu/tests/SqlFlow.Delivery.Tests/CaseSensitiveCacheChangeTests.cs
---

# Case-sensitive lookups ($caseSensitive): codes and keys whose case tells records apart

A lookup matches a value as written first, and only when no record holds it so, ignoring case, taking that answer when
exactly one record gives it ([how a value is matched](mapping-lookups.md#how-a-value-is-matched)). That suits names and
most codes. It does not suit a table whose keys differ only by case: a curve dictionary listing `GR` and `gr` as two
mnemonics, a unit table where `M` and `m` mean different units. There the default takes `dt` as `DT` when the table lists
only `DT`, and holds every record whose value is `Gr`, because two keys answer to it once case is ignored.

`$caseSensitive: true` makes the first comparison the only one. A value finds the record holding it as written, case
included, or no record at all. It is off by default, so a mapping that does not name it matches as it always did.

## Where it goes

```yaml
lookups:
  curve:
    $cache: CurveDictionary
    $findBy: mnemonic = curve_mnemonic
    $caseSensitive: true                 # GR and gr are two curves; Gr is neither

record:
  data:
    LogCurveTypeID:
      $cache: CurveDictionary.log_curve_type_id
      $findBy: mnemonic = curve_mnemonic
      $caseSensitive: true
      $required: false
    CurveUnit:
      $from: curve_unit
      $modifiers:
        - replace: $cache.UnitAlias
          caseSensitive: true            # beside the replace, as otherwise, match and field are
        - ref
```

| Written on | Effect |
| --- | --- |
| a `$cache` node with `$findBy` | Each line compares its values as written. A line of several comparisons keeps case for every one of them ([a line of several comparisons](mapping-lookups-composite.md)). |
| a `lookups` entry | The lookup finds its record so, for every `$lookup` node reading it. The setting goes on the lookup, never on the node reading it. |
| a `$search` node | The platform is asked the exact question alone (`<property>.keyword`), never the second question on the lowercased copy a partition with `featureFlag.keywordLower.enabled` keeps ([searches](mapping-lookups.md#searches-and-search)). |
| beside a `replace` | `caseSensitive: true` matches the incoming value against the table's keys as written: a table written in the mapping and one read from the cache alike ([replace](mapping-modifiers.md#replace)). |

## What it gives

| The cache holds | Default | `$caseSensitive: true` |
| --- | --- | --- |
| `GR` and `gr`, the value is `gr` | the `gr` record | the `gr` record |
| `GR` and `gr`, the value is `Gr` | record held: `'Gr' matches 2 CurveDictionary records by mnemonic once case is ignored (GR, gr)` | no record: left out where `$required: false`, else held |
| only `DT`, the value is `dt` | the `DT` record | no record |
| two records both holding `X` exactly | record held, naming both | record held, naming both |

A required node holds the record naming the rule it matched by: `osdu.data.LogCurveTypeID: no CurveDictionary matches 'Gr'
by mnemonic, case included, in version <version> of the cache of partition 'dev'`. The value is still trimmed first, and
a node's [modifiers](mapping-modifiers.md) still change it before it is compared, so `upper` before a case-sensitive line
compares the upper-case value as written.

A lookup table keeps keys that differ only by case as rows of their own: a capture of an ingestion table refuses two rows
only when their keys are the same text once trimmed ([lookup tables](cache-origins.md#ingestion-tables-table)), and a
[dictionary](dictionary.md) only a key written twice.

## When the cache changes

A record found while keeping case is recorded as matched as written (`exactmatch` in
[`osdu.CacheSetValue`](../tables/cache-set-value.md)). A later version that changes the value's case alone (`DT` to `Dt`)
tags the records found by it `unmatched`, since the node no longer finds the record; a node ignoring case still does, and
is not tagged.

A value no record held as written is recorded to be asked again as written, of a lookup table as of a type of OSDU records:
a later version holding it in another case reaches no record, and one holding it as written tags the records built without
it `listed` ([change detection](../concepts/change-detection.md)).

## What it is not

- **Not for `$findAll`.** A `$findAll` reads every row whose key holds the value, ignoring case, and refuses the setting.
- **Not beside `$ignoreSeparators`.** The separator fold lower-cases what it folds, so the two are refused together: keep
  `$caseSensitive` for codes and keys, `$ignoreSeparators` for names written several ways.
- **Not for a lookup table joined into a delivery's reads** (`source.*.lookups`). That join compares each key under its
  column's collation in SQL Server, so a case-sensitive collation (`Latin1_General_100_BIN2`, or any `_CS_` collation)
  keeps case there ([lookup tables joined into a delivery's reads](delivery-lookups.md)).

## Errors when the mapping is read

| Written | Message |
| --- | --- |
| on a `$from`, `$expr`, `$parent`, `$child` or `$base` node | `$caseSensitive says how a value finds its record, case included, so it applies to a $cache or a $search node that finds one with $findBy; this node reads dataset.curve_mnemonic.` |
| on a literal `$value` | `a literal $value takes only $when and $description beside it; ...` |
| beside `$ignoreSeparators` | `$caseSensitive matches a value as written, case included, and $ignoreSeparators folds case away with punctuation and spacing; keep one: ...` |
| beside `$findAll` | `$caseSensitive says how a value finds one record with $findBy, and $findAll reads every row whose key holds the value, ignoring case; remove $caseSensitive, ...` |
| on a `$lookup` node | `$caseSensitive says how a record is found, and a $lookup node reads the record its lookup finds; write $caseSensitive on the lookup under lookups.` |
| not `true` or `false` | `$caseSensitive is true or false.`, or beside a replace `replace's caseSensitive is true or false.` |

## In the mapping builder

The find section of a cache or search entry, a lookup's editor and a replace's editor each have a **Match case** switch.
Turning it on turns the separator fold off, and the other way round, since the mapping refuses both. The mapping overview
says of such a lookup that a value matches as written, case included, and only so.
