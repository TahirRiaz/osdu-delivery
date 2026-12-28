---
id: delivery-flow-mapping-lookups-redirect-entry
title: "Redirecting by an entry of a list ($redirect: $entry, $to): an alias read as another alias, kept on the record"
type: flow-reference
summary: "Read an alias as another from a list the record keeps: $redirect with $entry and $to follows the entry, and $alsoSet changes what goes with it."
keywords:
  - "$entry"
  - "$to"
  - "$redirect: { $entry, $to }"
  - "$alsoSet"
  - "$alsoSet: { CurveID: RedirectCurveID }"
  - change another property with a redirect
  - rename a curve with a redirect
  - RedirectCurveID
  - entry redirect
  - redirect from a list
  - redirect per alias
  - alias redirect list
  - alias read as another alias
  - NameAliasRedirect
  - ExtensionProperties.NameAliasRedirect
  - RedirectAliasName
  - RedirectAliasNameType
  - alias set redirect
  - curve alias redirect
  - no alias table
  - drop the alias table
  - several redirections on one record
  - two entries for one alias
yamlPath: "(documentType: mapping) record.<property>.$redirect.$entry, record.<property>.$redirect.$to, record.<property>.$alsoSet, lookups.<name>.$redirect.$entry, lookups.<name>.$redirect.$to"
related:
  - delivery-guide-consolidating-aliases
  - delivery-guide-bulk-data
  - delivery-flow-mapping-lookups-redirect
  - delivery-flow-mapping-lookups-composite
  - delivery-flow-mapping-lookups
  - delivery-flow-cache
  - delivery-flow-cache-table-attributes
  - delivery-concept-change-detection
  - delivery-concept-preflight
  - delivery-table-cache-set-value
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Documents/MappingMapper.Record.cs
  - osdu/src/SqlFlow.Delivery/Documents/MappingMapper.AlsoSet.cs
  - osdu/src/SqlFlow.Delivery/Model/MappingDefinition.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/ReferenceRedirects.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/ReferenceEntries.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/EntryQuestion.cs
  - osdu/src/SqlFlow.Delivery/Rendering/EntryValues.Cache.cs
  - osdu/src/SqlFlow.Delivery/Rendering/RedirectChanges.cs
  - osdu/src/SqlFlow.Delivery/Engine/Snapshots/CacheImpact.cs
  - osdu/src/SqlFlow.Delivery/Validation/Preflight.RedirectEntry.cs
---

# Redirecting by an entry of a list ($redirect: $entry, $to): an alias read as another alias, kept on the record

A record found by one of its aliases may keep, beside its aliases, a list of the aliases the business reads as another
alias: one entry per redirected alias, naming the alias to read instead. `$redirect` written with `$entry` and `$to`
reads the entry for the alias the record was found by, and uses the record holding the alias it names:

```yaml
$redirect:
  $entry: NameAliasRedirect.AliasName = NameAlias.AliasName and NameAliasRedirect.AliasNameType = NameAlias.AliasNameTypeID
  $to: NameAlias.AliasName = NameAliasRedirect.RedirectAliasName and NameAlias.AliasNameTypeID = NameAliasRedirect.RedirectAliasNameType
```

Reads as: among the entries of the found record's `NameAliasRedirect`, take the one whose `AliasName` and `AliasNameType`
hold the alias the record was found by, the values the findBy line compared at `NameAlias.AliasName` and
`NameAlias.AliasNameTypeID`; then use the record holding, in one of its `NameAlias` items, the alias that entry names in
`RedirectAliasName` and `RedirectAliasNameType`. `$entry` compares a field of the entry (on the left) with a field of the
record found (on the right); `$to` compares a field of the record to use (on the left) with a field of the entry (on the
right), as every [`$redirect`](mapping-lookups-redirect.md) line does.

When other properties belong with the value redirected, `$alsoSet` beside the `$redirect` changes them with it, from the
same entry ([changing what belongs with the value](#changing-what-belongs-with-the-value)).

Why a source's names are worth reading as one, and the whole setup from the reference records to the delivered log, is
the guide [consolidating aliases](../guides/consolidating-aliases.md).

## When to use it

| The data says | Use |
| --- | --- |
| Each alias of a record may be read as a different alias, in a list the record keeps beside its aliases | `$redirect: { $entry, $to }`, this page |
| The record found is not to be used: it names one record in its place, in fields of its own | `$redirect: <field> = <field>` ([redirecting a record](mapping-lookups-redirect.md)) |
| One row per alias, in a table loaded from git, with the redirect on the row | A table with [attributes](cache-table-attributes.md), redirected by its columns ([a table of alias rows](mapping-lookups-redirect.md#a-table-of-alias-rows)) |

With the list on the record itself, one cached type answers every lookup: the alias with its set, the name alone, and the
redirect, so a mapping needs no second type of alias rows and no `$coalesce` fallback between two types.

## Example: curve aliases read as other aliases

A well log's curves are filed under a curve type (`reference-data--LogCurveType`) found by the curve's alias: its mnemonic
and the alias set it was named in. The master data keeps the redirected aliases on the curve type, in
`data.ExtensionProperties.NameAliasRedirect`, each set written as its code; most curve types hold none:

```json
{
  "Code": "Acme-IMAGE_GR",
  "NameAlias": [
    { "AliasName": "GR1", "AliasNameTypeID": "dev:reference-data--AliasNameType:Image_GR_Interpreted:" },
    { "AliasName": "GRC", "AliasNameTypeID": "dev:reference-data--AliasNameType:Image_GR_Interpreted:" },
    { "AliasName": "GRX", "AliasNameTypeID": "dev:reference-data--AliasNameType:Image_GR_Interpreted:" }
  ],
  "ExtensionProperties": {
    "NameAliasRedirect": [
      { "AliasName": "GR1", "AliasNameType": "Image_GR_Interpreted", "RedirectAliasName": "GR", "RedirectAliasNameType": "Composite_Interpreted" },
      { "AliasName": "GRC", "AliasNameType": "Image_GR_Interpreted", "RedirectAliasName": "GR1", "RedirectAliasNameType": "Image_GR_Interpreted" }
    ]
  }
}
```

The cache flow keeps both lists whole, so an alias and an entry are each read in one item:

```yaml
types:
  - kind: "osdu:wks:reference-data--LogCurveType:*"
    name: LogCurveType
    fetchRecords: true
    fields:
      - data.Code
      - data.NameAlias
      - { path: data.ExtensionProperties.NameAliasRedirect, as: NameAliasRedirect }
      - { path: data.ExtensionProperties.LogCurveFamilyID, as: LogCurveFamilyID }
      - { path: data.ExtensionProperties.LogCurveMainFamilyID, as: LogCurveMainFamilyID }
```

Each curve finds its curve type by the alias with its set, else by the name alone. The three nodes of a curve carry the
same lines, written once with [YAML anchors](mapping.md#writing-a-node-once-yaml-anchors), so they end at the same
record:

```yaml
Curves:
  $forEach: curves
  $item:
    CurveID: { $from: mnemonic }
    LogCurveTypeID:
      $cache: LogCurveType.id
      $findBy: &byAlias
        - NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = $dataset.alias_set
        - NameAlias.AliasName = mnemonic
      $redirect: &aliasRedirect
        $entry: NameAliasRedirect.AliasName = NameAlias.AliasName and NameAliasRedirect.AliasNameType = NameAlias.AliasNameTypeID
        $to: NameAlias.AliasName = NameAliasRedirect.RedirectAliasName and NameAlias.AliasNameTypeID = NameAliasRedirect.RedirectAliasNameType
      $required: false
    LogCurveFamilyID:
      $cache: LogCurveType.LogCurveFamilyID
      $findBy: *byAlias
      $redirect: *aliasRedirect
      $required: false
    LogCurveMainFamilyID:
      $cache: LogCurveType.LogCurveMainFamilyID
      $findBy: *byAlias
      $redirect: *aliasRedirect
      $required: false
```

With Acme-GR holding GR in `Composite_Interpreted`, and Acme-IMAGE_GR the entries above and a few more:

| mnemonic | alias_set | Found | Entry read | The curve gets |
| --- | --- | --- | --- | --- |
| GR | Composite_Interpreted | Acme-GR | None: Acme-GR holds no entry for it | Acme-GR's id and families |
| GR1 | Image_GR_Interpreted | Acme-IMAGE_GR | GR1 to GR in Composite_Interpreted | Acme-GR's |
| GRC | Image_GR_Interpreted | Acme-IMAGE_GR | GRC to GR1 in Image_GR_Interpreted, a chain: the entry for GR1 names GR in Composite_Interpreted | Acme-GR's |
| GRX | Image_GR_Interpreted | Acme-IMAGE_GR | None: the entries for GR1 and GRC are for other aliases | Acme-IMAGE_GR's |
| GR2 | Image_GR_Interpreted | Acme-IMAGE_GR | GR2 to GRX in Image_GR_Interpreted, an alias of the same record, which no entry redirects | Acme-IMAGE_GR's |
| GR1 | (none) | Acme-IMAGE_GR, by the name alone | None: no alias set chooses an entry | Acme-IMAGE_GR's |
| A1 | Image_GR_Interpreted | Acme-IMAGE_GR | A1 to A2, whose entry names A1 | The log is held: the entries lead in a circle |
| GRM | Image_GR_Interpreted | Acme-IMAGE_GR | GRM to GONE in Composite_Interpreted, which no curve type holds | The log is held |
| DUP | Image_GR_Interpreted | Acme-IMAGE_GR | Two entries for DUP | The log is held: which alias to read cannot be told |
| ILT_OLD | Cased Hole_ILT_Interpreted | Acme-ILT_OLD | ILT_OLD to ILT in `Cased%20Hole_ILT_Interpreted` | Acme-ILT's: the set's code, escaped or not, meets the reference an alias holds |

The mapping's [overview](../concepts/mapping-overview.md#reading-the-canvas) draws it as a loop on the lookup's dot and a
`redirect` mark on the line, lists `NameAliasRedirect` once on the cached table, marked **redirects**, and shows in a property's
panel how the entry is chosen and what it names.

## Changing what belongs with the value

A value read as another one often takes others with it. A curve read as another curve's alias may have to go by that
curve's name, not only by its type. The entry says the name, in a field of its own:

```json
{ "AliasName": "AMP", "AliasNameType": "Composite_Interpreted",
  "RedirectAliasName": "CBL", "RedirectAliasNameType": "Composite_Interpreted", "RedirectCurveID": "CBL" }
```

and `$alsoSet`, beside the `$redirect`, says which property of the same item takes it:

```yaml
Curves:
  $forEach: curves
  $item:
    CurveID: { $from: curve_id }
    Mnemonic: { $from: curve_id }
    LogCurveTypeID:
      $cache: LogCurveType.id
      $findBy: NameAlias.AliasName = curve_id and NameAlias.AliasNameTypeID = $dataset.alias_set
      $redirect:
        $entry: NameAliasRedirect.AliasName = NameAlias.AliasName and NameAliasRedirect.AliasNameType = NameAlias.AliasNameTypeID
        $to: NameAlias.AliasName = NameAliasRedirect.RedirectAliasName and NameAlias.AliasNameTypeID = NameAliasRedirect.RedirectAliasNameType
      $alsoSet:
        CurveID: RedirectCurveID
```

Reads as: when the redirect follows an entry, also give the curve's `CurveID` what the entry holds in `RedirectCurveID`.

| curve_id | Entry followed | `CurveID` | `Mnemonic` | `LogCurveTypeID` |
| --- | --- | --- | --- | --- |
| GR | None | GR | GR | The type holding GR |
| AMP | AMP to CBL, `RedirectCurveID` CBL | CBL | AMP | The type holding CBL |
| TT | TT to TTRA, with no `RedirectCurveID` | TT | TT | The type holding TTRA |

The property on the left keeps a node of its own, which says its value wherever the redirect does not:

- No entry followed, or the entry followed holds nothing at the field: the property keeps what its own node gives.
- In a chain, the last entry followed decides, alone: one before it that names a value is not fallen back to.
- The order the properties are written in changes nothing: an item is set once all its nodes have given their values.
- A property whose own `$when` leaves it out of the item stays out.
- The value is converted to the property's type as any cached value is. An entry holding several values at the field, or
  one the property cannot take, holds the record.

It sets any number of properties of the item, each from one field of the entry (`CurveID: RedirectCurveID`,
`Inner.Name: Display.Name`), and nothing outside the item. A list repeating the same rows elsewhere in the record is
another item, so its own redirected node carries its own `$alsoSet`.

**A curve's `CurveID` takes its bulk data with it.** The Wellbore DDMS matches the columns of a log's bulk data by
`data.Curves[].CurveID`, so a curve renamed so has its column renamed as it is sent, with no setting of its own and
without a change to the source's files ([curves a redirect renames](../guides/bulk-data.md#curves-a-redirect-renames)).

The mapping's [overview](../concepts/mapping-overview.md) says on both properties that the one changes the other. A
record's preview, in the GUI and by [`sqlflow preview`](../cli/preview.md), lists every value a redirect changed, with
what it was and what it became.

`$alsoSet` is written on a property of an item under `$forEach`, beside a `$redirect: { $entry, $to }`, on the `$cache`
node itself or on an alternative of its `$coalesce`, where it applies when that alternative gives the value:

| Written | Refused with |
| --- | --- |
| Without a `$redirect`, or beside one that names fields of the record | `$alsoSet sets other properties of the item from the entry a $redirect: { $entry, $to } follows, and this node ...` |
| A property the item does not write | `$alsoSet sets Mnemonic, which record.data.Curves.$item does not write; the property keeps the value of its own node where no entry is followed, so give it one. ...` |
| The property the node itself fills | `$alsoSet sets LogCurveTypeID, the property the node itself fills; it sets other properties of the item.` |
| A field outside the entry's list | `$alsoSet.CurveID takes 'NameAlias.AliasName', which is not a field of an entry of NameAliasRedirect, the list the $redirect reads; ...` |
| One property set by two nodes | `$alsoSet sets CurveID, which the $alsoSet of ... sets too; one node sets a property.` |
| On a property outside a `$forEach` | `$alsoSet sets properties of the item its node is in, and this node is in no item of a $forEach; ...` |
| On a `lookups:` entry, or a node reading one | `... a lookup is found once, by the record's row; write the item's node as a $cache node with its own $findBy, $redirect and $alsoSet.` |

## How the entry is chosen

1. The lookup's findBy lines find the record as they always do ([lookups](mapping-lookups.md)).
2. The alias is what the line that found the record compared at the fields `$entry` reads on its right: here the
   mnemonic and the alias set the first line compared. A record found by a line that compares only some of them (the
   second line, the name alone), or by an OSDU id, chooses no entry and is read as found: an entry applies to an alias
   only when every field of its key has a value the lookup came in with.
3. Among the entries of the record's list, the entry holding the alias at every field `$entry` reads on its left, all
   in one entry, is chosen, matched as a findBy line matches ([how a value is
   matched](mapping-lookups.md#how-a-value-is-matched)): exactly, then ignoring case, then with `$ignoreSeparators` on the
   node ignoring separators; `$caseSensitive` keeps the exact comparison alone. When no entry meets the alias as written,
   it is compared again with every OSDU reference on either side read as its id and its code, escaped or decoded, so an
   entry holding a set's code meets an alias set given as the reference, and the other way round.
4. No entry for the alias: the record is read as found. The entries the record holds for its other aliases change
   nothing.
5. One entry: the alias it names, at the fields `$to` reads on its right, is the alias to use, and the record to use is
   the one holding it at the fields `$to` names on its left, in one item of `NameAlias`, the set compared code against
   reference ([fields of one repeated array](mapping-lookups-composite.md#fields-of-one-repeated-array)). It may be the
   record found, under another of its aliases, or another record.
6. At the record reached, the alias just named is looked up among that record's own entries, and followed again, until
   an entry names no other.
7. An entry naming the alias to use at only some of the fields `$to` reads names none: the record it is on is read as
   reached. The [preflight](#what-is-checked) warns of such entries.

## What holds the record

The record is held, whatever `$required` says, rather than written with a record the business said not to use, or one
nobody chose:

| The entries | The hold |
| --- | --- |
| Two for one alias | `LogCurveType '<id>' holds 2 NameAliasRedirect entries for NameAlias.AliasName 'DUP' and NameAlias.AliasNameTypeID 'Image_GR_Interpreted', met exactly, in <version> (...), and $redirect reads the alias to use from one; the record keeps one entry per alias` |
| One naming an alias no record holds | `LogCurveType '<id>' redirects by its NameAliasRedirect entry for NameAlias.AliasName 'GRM' and NameAlias.AliasNameTypeID 'Image_GR_Interpreted' to NameAlias.AliasName 'GONE' and NameAlias.AliasNameTypeID 'Composite_Interpreted', and <version> holds no LogCurveType record holding it, so the record to use instead cannot be read` |
| One naming an alias several records hold | `... to NameAlias.AliasName 'GR' and ..., which 2 LogCurveType records hold exactly (...) in <version>; the alias redirected to is one record's` |
| One holding several values where one alias is named | `<path>: its NameAliasRedirect entry for ..., held by LogCurveType '<id>' in <version>, holds 2 values at 'NameAliasRedirect.RedirectAliasName' (...), and $redirect names one alias to use by it; the entry names one` |
| Leading in a circle, over one record or several | `the NameAliasRedirect entries of LogCurveType in <version> lead in a circle (NameAlias.AliasName 'A1' and ... of '<id>' to NameAlias.AliasName 'A2' and ... of '<id>' to ...), so no alias of them is the one to use; one of them names no other` |

## Writing it

`$redirect` is a map of exactly `$entry` and `$to`, each one line of comparisons joined by `and`, on a `$cache` node
with `$findBy`, on an alternative of `$coalesce` that is one, or on a `lookups:` entry, where every node reading the
lookup reads the record redirected to. It is the node's only redirect: never in a list of lines.

- Both sides name fields as the cache keeps them; a quoted text, a column or `$dataset.<column>` has no place in a
  redirect.
- Every field of the entry, the left of `$entry` and the right of `$to`, lies in one list: the leading path they share
  (`NameAliasRedirect`), which the cache keeps whole.
- The fields of the record `$entry` reads on its right are the fields `$to` names the record to use by, each once: the
  alias an entry names is looked up among the entries of the record it leads to by those fields.
- A findBy line of the node compares every one of them, since the entry is chosen by what that line compared.

| Written | Refused with |
| --- | --- |
| `$entry` alone | `$redirect: { $entry, $to } needs $to: $to names the record to use by what the entry holds, such as ...` |
| A key beside them | `a $redirect read from an entry of a list takes $entry and $to, not '$from', ...` |
| Entry fields in two lists | `... so every field of the entry (...), on the left of $entry and on the right of $to, is a path into that list, ...; these share no list.` |
| `$entry: NameAliasRedirect.AliasName = mnemonic and ...` | `$redirect: { $entry, $to } chooses the entry by 'mnemonic', which $to does not name the record to use by; $entry compares each field of the entry with a field of the record that $to compares too (...)` |
| `$to` naming a field `$entry` does not read | `... names the record to use by 'NameAlias.AliasNameTypeID', which $entry does not choose the entry by; ...` |
| A node whose findBy lines compare the name alone | `... chooses the entry by the values a $findBy line compared at NameAlias.AliasName and NameAlias.AliasNameTypeID to find the record, and no $findBy line compares all of them, so no record found could be redirected; ...` |
| The map in a list of lines | `a $redirect read from an entry of a list is written alone, $redirect: { $entry: ..., $to: ... }, never in a list of lines.` |

## What a cache change does to it

Every step is recorded with the record ([`osdu.CacheSetValue`](../tables/cache-set-value.md)), so a refresh tags exactly
the records built from what it moved ([change detection](../concepts/change-detection.md)):

- At each record asked, the alias asked for and what the entries meeting it named, none included, as an `entry` value of
  that record, at the path `NameAliasRedirect[AliasName and AliasNameType] to RedirectAliasName and
  RedirectAliasNameType`: `{"for":["GR1","Image_GR_Interpreted"],"names":[["GR","Composite_Interpreted"]]}`. A refresh
  asks the record again for the same alias: one that gives it an entry for the alias, changes what the entry names, or
  removes it tags the records built from it `changed` (`LogCurveType '<id>': what its NameAliasRedirect entries name for
  AliasName 'GRX' and AliasNameType 'Image_GR_Interpreted' changed from nothing to RedirectAliasName 'DT' and
  RedirectAliasNameType 'Composite_Interpreted'`). One changing an entry for any other alias tags none of them. A
  question too long for the ledger's columns records the whole list instead, which every change to it reaches. The cache page's
  **Deliveries** lists such a change as `LogCurveType.NameAliasRedirect` for `GR1, Image_GR_Interpreted`, what the entry named
  before and names now beside it, or **no entry**.
- The fields a node's `$alsoSet` takes are asked with the alias to use, and stand at the end of the path and of what the
  entry named (`... to RedirectAliasName and RedirectAliasNameType and RedirectCurveID`). A version changing only the name
  an entry gives a curve so tags the records that use it, and none of a mapping without the `$alsoSet`.
- Each record the walk reached, by the alias it was reached under, as a findBy line records the record it finds, so a
  refresh that moves that alias out of the record reaches them too.
- A record found by the name alone asked no entry, and records none.

Two aliases of one record a render found (two curves of one log under one curve type) are each recorded, so a version
moving either reaches the record. A record held for a redirect that leads nowhere keeps what its held render read, and is
planned again when its row or the mapping moves, or an operator releases it.

## What is checked

The [preflight](../concepts/preflight.md) refuses a field `$to` names the record to use by that the type does not cache,
and a list the cache keeps as fields of their own (`NameAliasRedirect.AliasName` captured apart from
`NameAliasRedirect.RedirectAliasName`), which loses which values one entry holds together. It warns of a list no record
holds (`no LogCurveType record of <version> holds 'NameAliasRedirects', so no record found is redirected; ...`) and of a
field of the entry no entry holds (`... reads 'AliasNameTyp' of each NameAliasRedirect entry, and no entry of <version>
holds it, so no entry is chosen; check the name. The entries hold: AliasName, AliasNameType, RedirectAliasName,
RedirectAliasNameType.`).

It also refuses a field an `$alsoSet` takes that no entry of the version holds, since the property would never change and
nothing would say so: `... gives CurveID the 'RedirectCurveID' of the NameAliasRedirect entry followed ($alsoSet), and no
entry of <version> holds it, ...`. Fill the field on an entry and capture the list again before a mapping reads it.

Then it reads every entry of every record of the version as a render would, from its record found by the entry's own
alias, and warns, counting each kind and naming the first:

- entries that redirect to no record a render can use: an alias no record holds or several hold, two entries for one
  alias, several values where one alias is named, a circle;
- entries for an alias their own record does not hold, which no lookup reads (`... are for an alias their own record does
  not hold at NameAlias.AliasName and NameAlias.AliasNameTypeID, so no lookup reads them; ...`);
- entries holding only part of the alias they are for, which no lookup chooses;
- entries naming the alias to use at only some of the fields `$to` reads, which name none.

A [search term](../concepts/search-terms.md) does not follow a column whose record may be redirected, nor one into a
property an `$alsoSet` may change, and the mapping builder does not lay out a redirect: a mapping that writes one is
edited in its file.
