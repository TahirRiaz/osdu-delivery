---
id: delivery-guide-consolidating-aliases
title: "Consolidating aliases: several incoming names for one thing, delivered to OSDU as one record"
type: guide
summary: "When a source names one thing in several ways, keep every name as an alias and say on its record which alias it is read as, so deliveries use one record."
keywords:
  - consolidate aliases
  - alias consolidation
  - redirection
  - how redirects work
  - several names for one thing
  - many to one
  - three incoming values one record
  - synonym
  - duplicate mnemonics
  - curve mnemonic
  - curve type
  - alias redirect
  - NameAliasRedirect
  - "$redirect"
  - "$entry"
  - "$to"
  - "$alsoSet"
  - RedirectCurveID
  - read an alias as another alias
  - alias without an alias set
  - master data decides
  - reference data harmonisation
related:
  - delivery-guide-consolidating-aliases-example
  - delivery-flow-mapping-lookups-redirect-entry
  - delivery-flow-mapping-lookups-redirect
  - delivery-flow-mapping-lookups
  - delivery-flow-mapping-lookups-composite
  - delivery-flow-mapping-values
  - delivery-flow-mapping-modifiers
  - delivery-flow-cache
  - delivery-flow-cache-records
  - delivery-concept-partition-cache
  - delivery-concept-change-detection
  - delivery-concept-preflight
  - delivery-guide-reference-data-cache
  - delivery-guide-lookup-table-cache
  - delivery-guide-writing-a-mapping
  - delivery-guide-bulk-data
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Documents/MappingMapper.Record.cs
  - osdu/src/SqlFlow.Delivery/Model/MappingDefinition.cs
  - osdu/src/SqlFlow.Delivery/Rendering/EntryValues.Cache.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/ReferenceRedirects.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/ReferenceEntries.cs
  - osdu/src/SqlFlow.Delivery/Snapshots/EntryQuestion.cs
  - osdu/src/SqlFlow.Delivery/Engine/Snapshots/CacheImpact.cs
  - osdu/src/SqlFlow.Delivery/Validation/Preflight.RedirectEntry.cs
---

# Consolidating aliases: several incoming names for one thing, delivered to OSDU as one record

A source often names one thing in several ways. A gamma ray curve arrives as `GR` from one tool, `GRC` from another
and `GAMMA_RAY` from an older export. Each name is known: the reference data holds a record for it. Delivered as they
arrive, the same measurement ends up under three curve types in OSDU.

Consolidating aliases means that every incoming name is still recognised, and everything delivered points at **one**
reference record:

| Incoming name | Without consolidation | With consolidation |
| --- | --- | --- |
| `GR` | Acme-GR | Acme-GR |
| `GRC` | Acme-GRC | Acme-GR |
| `GAMMA_RAY` | Acme-GAMMA_RAY | Acme-GR |

```mermaid
flowchart LR
  subgraph names["Incoming name"]
    n1["GR"]
    n2["GRC"]
    n3["GAMMA_RAY"]
  end
  subgraph found["Record the name finds"]
    r1["Acme-GR"]
    r2["Acme-GRC"]
    r3["Acme-GAMMA_RAY"]
  end
  used["Curve type used:<br/>Acme-GR"]
  n1 --> r1
  n2 --> r2
  n3 --> r3
  r1 -- "no rule" --> used
  r2 -- "rule: read as GR" --> used
  r3 -- "rule: read as GR" --> used
```

The decision is data, not code. The reference record of a name says which name it is read as, and a mapping that looks
the name up follows what the record says. This guide explains why that is worth doing, when to use it, how to set it up
and what happens when a rule changes. The exact syntax and messages are on
[redirecting by an entry of a list](../flow/mapping-lookups-redirect-entry.md), and the whole files to copy, with the rows
they read and the log they deliver, are in [the complete example](consolidating-aliases-example.md).

## The words used here

| Word | Meaning |
| --- | --- |
| Reference record | The OSDU record a delivered record points at. Here it is a curve type, `reference-data--LogCurveType`. |
| Alias | A name the reference record is known by, together with the set the name belongs to: `GRC` in `Composite_Interpreted`. The record lists its aliases in `data.NameAlias`. |
| Alias set | The naming scheme a name comes from, an OSDU `AliasNameType`. The same name in two sets is two aliases. |
| Rule | One entry of a second list on the reference record, saying that one of its aliases is read as another alias. Here the list is called `NameAliasRedirect`. |

## Why consolidate

**What goes wrong without it.** Records in OSDU point at reference data so that they can be found and compared by it.
When one thing sits under three reference records:

- a search for gamma ray curves by curve type misses every curve filed under the other two;
- counts, dashboards and quality rules are split three ways, and each must know all three names to be right;
- every consumer builds its own list of which names mean the same, and the lists drift apart.

**Why not fix it somewhere else.**

| Fix | Why it falls short |
| --- | --- |
| Rename in the source | The source is rarely yours to change, and its history keeps the old names. |
| Rewrite the names in the ingestion SQL | The rule is hidden in one pipeline's code, the source's own name is lost, and every other pipeline reading the same reference data needs the same code. |
| Delete the extra reference records | Other records and systems may reference them, and the name is then unknown: curves carrying it lose their type. |

**What consolidation as data gives.**

- **One owner.** Whoever maintains the reference data maintains the rules, in the same place, with no change to a
  mapping or a flow.
- **Visible.** The rule is on the reference record in OSDU, so anyone can see that `GRC` is read as `GR`, and why a log
  carries the type it does.
- **Shared.** Every mapping that reads the rules reads the same ones.
- **Nothing lost.** The curve keeps the name the source gave it. Only the reference it points to is the consolidated one.
- **Reversible and traced.** Adding, changing or removing a rule reaches the records built from it, and the ledger
  keeps, for each delivered record, which rule it was built from.

## Choose the right tool

First make sure the names mean one thing. Consolidation changes which record a curve points at and converts nothing: the
curve keeps its values and its unit. Two names are one thing when someone searching for one of them wants the other too.

Then pick by what the reference data should look like afterwards:

| The situation | Use |
| --- | --- |
| The names are spellings of one thing, and the reference data needs only one record | List every name as an alias of that one record. A lookup finds a record by any of its aliases, so nothing more is needed. |
| The reference data keeps a record per name (they come from a governed dictionary, others reference them, they were delivered before), and deliveries should use one | Keep the records, and say on each which alias it is read as: **this guide**. |
| A whole record is replaced by another, whichever alias found it | A [record redirect](../flow/mapping-lookups-redirect.md): `$redirect: Code = ReplacedBy`. |
| The names belong to the source alone, and the reference data should not know them | A [lookup table](lookup-table-cache.md) from the source's name to the code. |
| The source spells a few codes differently from the record (`METRES` for `m`) | A [replace modifier](../flow/mapping-modifiers.md), before the lookup. |

The first row is the simplest consolidation, and the right one when you are free to shape the reference data. The rest
of this guide is the second row.

## How it works

Three steps, for every incoming name:

1. **Look up.** The name and its alias set are looked up in the partition's cache, and find a record, as any lookup does
   ([lookups](../flow/mapping-lookups.md)).
2. **Check for a rule.** The record found is asked whether it holds a rule for that alias.
3. **Use the result.** With no rule, the record found is used. With a rule, the record holding the alias the rule names
   is used instead, and step 2 is asked of that record in turn, so a rule leading to another rule is followed to the end.

For `GRC` in `Composite_Interpreted`, that is:

| Step | Asked | Answer |
| --- | --- | --- |
| 1 | Which curve type has the alias `GRC` in `Composite_Interpreted`? | Acme-GRC |
| 2 | Does Acme-GRC hold a rule for `GRC` in `Composite_Interpreted`? | Yes: read it as `GR` in `Composite_Interpreted` |
| 3 | Which curve type has the alias `GR` in `Composite_Interpreted`? | Acme-GR |
| 2 again | Does Acme-GR hold a rule for `GR` in `Composite_Interpreted`? | No, so Acme-GR is used |

Nothing is read from OSDU while a record renders: the rules are part of the cached reference data.

## Set it up

The example is curve types found by a curve's mnemonic and alias set. The same setup works for any cached type of OSDU
records found by an alias.

### 1. Put the rules on the reference records

Each record keeps, beside its aliases, the list of its aliases that are read as another alias. The list goes under
`data.ExtensionProperties`, which every OSDU kind leaves open for properties of your own. Only redirected aliases are
listed, so most records hold no list:

```json
{
  "id": "dev:reference-data--LogCurveType:Acme-GRC",
  "data": {
    "Code": "Acme-GRC",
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
}
```

| Property of a rule | Meaning |
| --- | --- |
| `AliasName`, `AliasNameType` | The alias the rule is for: one of the record's own aliases, by its name and its alias set. |
| `RedirectAliasName`, `RedirectAliasNameType` | The alias to read it as: an alias of the record every delivery should use. |

Acme-GAMMA_RAY holds the same kind of rule for `GAMMA_RAY`. Acme-GR holds none: it is where the names end.

The names of the list and of its properties are yours, since the mapping says which is which. An alias set may be written
in a rule as its code (`Composite_Interpreted`), with no partition in it, while the alias itself holds the set as an OSDU
reference: the two are matched by the code the reference ends with.

#### When this estate delivers the reference records

Keep one row per alias in a table, with the alias to read it as on the same row. Both lists are then written from that
table, so a rule is always for an alias its own record holds:

| code | alias_name | alias_set | read_as_name | read_as_set |
| --- | --- | --- | --- | --- |
| Acme-GR | GR | Composite_Interpreted | | |
| Acme-GRC | GRC | Composite_Interpreted | GR | Composite_Interpreted |
| Acme-GAMMA_RAY | GAMMA_RAY | Composite_Interpreted | GR | Composite_Interpreted |

The flow delivering the curve types declares the table as a child dataset of theirs:

```yaml
record:
  object: OsduData.silver.LogCurveType
  key: [code]
  primaryKey: RecId
datasets:
  aliases:
    object: OsduData.silver.LogCurveTypeAlias
    join: { code: code }
    orderBy: [alias_name, alias_set]
```

Its mapping writes every row as an alias, and the rows naming an alias to read as as rules:

```yaml
data:
  Code: { $from: code }
  Name: { $from: name }
  NameAlias:
    $forEach: aliases
    $required: false
    $item:
      AliasName: { $from: alias_name }
      AliasNameTypeID:
        $from: alias_set
        $modifiers: [ref]
  ExtensionProperties:
    NameAliasRedirect:
      $forEach: aliases
      $where: not empty(read_as_name)
      $required: false
      $item:
        AliasName: { $from: alias_name }
        AliasNameType: { $from: alias_set }
        RedirectAliasName: { $from: read_as_name }
        RedirectAliasNameType: { $from: read_as_set }
```

When something else loads the reference records, it has to write the list too. A write to OSDU replaces the whole record,
so a load that leaves the list out removes the rules.

### 2. Keep both lists whole in the cache

The cache flow keeps the aliases and the rules as whole lists, so that a name and its set, and the four values of a
rule, are each read together. `fetchRecords: true` reads the records from storage, since the search index holds
nothing inside `ExtensionProperties` ([records read whole](../flow/cache-records.md)):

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

Refresh it, so the cache holds the rules before a mapping reads them:

```bash
sqlflow run osdu-reference-00-cache.yaml --set partition=dev
```

### 3. Follow the rules in the mapping

The lookup stays as it was. `$redirect` adds the two lines that read a rule:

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

- `$entry` picks the rule: the entry whose alias is the alias the record was found by.
- `$to` picks the record to use: the one holding the alias that entry names.

The mapping names no alias and no record. It is written once, and a new rule needs no change to it. Where several
properties read the same record (a curve's type and its families), give them the same lines, so they all end at one
record ([writing a node once](../flow/mapping.md#writing-a-node-once-yaml-anchors)).

### 4. Check it before anything is sent

```bash
sqlflow validate welldb-welllog-03-delivery.yaml                           # the documents read
sqlflow check welldb-welllog-03-delivery.yaml --partition dev --connect    # every rule of the cache version leads somewhere
sqlflow preview welldb-welllog-03-delivery.yaml --partition dev            # one log, as it would be sent
```

`check` needs `--connect` here: a rule that leads nowhere is a warning, printed as an `issue` line with what the tables
hold. In the GUI, the mapping's **Overview** draws the redirect as a loop on the lookup's dot, and a record's **Render**
tab shows the document it renders now beside the one OSDU holds.

## The result

With the records above, and Acme-DT holding the alias `DT` and no rule, a log whose curves are named in
`Composite_Interpreted` is delivered so:

| Incoming name | Record found | Its rule for the name | Delivered as |
| --- | --- | --- | --- |
| `GR` | Acme-GR | none | Acme-GR |
| `GRC` | Acme-GRC | read as `GR` | Acme-GR |
| `GAMMA_RAY` | Acme-GAMMA_RAY | read as `GR` | Acme-GR |
| `DT` | Acme-DT | none | Acme-DT |

```json
"Curves": [
  { "CurveID": "GR",        "LogCurveTypeID": "dev:reference-data--LogCurveType:Acme-GR:" },
  { "CurveID": "GRC",       "LogCurveTypeID": "dev:reference-data--LogCurveType:Acme-GR:" },
  { "CurveID": "GAMMA_RAY", "LogCurveTypeID": "dev:reference-data--LogCurveType:Acme-GR:" },
  { "CurveID": "DT",        "LogCurveTypeID": "dev:reference-data--LogCurveType:Acme-DT:" }
]
```

The curves are still named `GR`, `GRC` and `GAMMA_RAY`, as in the source. All three now carry the same curve type.

## When the name has to change too

Some curves should go to OSDU under the name they are read as, not only under its type. Say the name on the rule, where
the rule is kept:

```json
{ "AliasName": "GRC", "AliasNameType": "Composite_Interpreted",
  "RedirectAliasName": "GR", "RedirectAliasNameType": "Composite_Interpreted", "RedirectCurveID": "GR_C" }
```

and one more line in the mapping, beside the `$redirect`, saying what else the rule changes:

```yaml
CurveID: { $from: mnemonic }
Mnemonic: { $from: mnemonic }
LogCurveTypeID:
  $cache: LogCurveType.id
  # $findBy and $redirect as in step 3
  $alsoSet:
    CurveID: RedirectCurveID
```

`GRC` then goes out as `GR_C`, with `GRC` kept in its `Mnemonic`. A rule without a `RedirectCurveID` changes the type
alone, and a curve no rule is followed for keeps its name. A log's curves each need a name of their own: two curves given
one name hold the log. A log with curve data has the curve's column renamed as it is sent, and its files are not touched
([curves a redirect renames](bulk-data.md#curves-a-redirect-renames)). The line sets any property of the curve, not only
its name ([changing what belongs with the
value](../flow/mapping-lookups-redirect-entry.md#changing-what-belongs-with-the-value)).

Fill `RedirectCurveID` on a rule, and refresh the cache, before the mapping reads it: a field no rule holds is refused by
the preflight.

## When the alias set is missing or unknown

The mapping above chooses a rule by the name and the alias set together. A curve that comes with no alias set, or with
one no curve type lists, is found by the second line, the name alone. **No rule is read for it, and it is delivered under
the record found**, with no warning: `GRC` goes out as Acme-GRC. That is the careful choice, since a rule is written for
one set and the name may mean something else in another.

When a name means the same in every set, let the name alone choose a rule too. A `$coalesce` tries the full alias first
and the name second, each with its own redirect:

```yaml
LogCurveTypeID:
  $coalesce:
    - $cache: LogCurveType.id
      $findBy: NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = $dataset.alias_set
      $redirect:
        $entry: NameAliasRedirect.AliasName = NameAlias.AliasName and NameAliasRedirect.AliasNameType = NameAlias.AliasNameTypeID
        $to: NameAlias.AliasName = NameAliasRedirect.RedirectAliasName and NameAlias.AliasNameTypeID = NameAliasRedirect.RedirectAliasNameType
    - $cache: LogCurveType.id
      $findBy: NameAlias.AliasName = mnemonic
      $redirect:
        $entry: NameAliasRedirect.AliasName = NameAlias.AliasName
        $to: NameAlias.AliasName = NameAliasRedirect.RedirectAliasName
  $required: false
```

A source that never gives an alias set needs only the second alternative, written as the node itself. Chosen by the name
alone, a curve type can hold one rule for a name: two rules for `GRC`, one for each of two sets, hold the log.

What each name ends at, with either mapping:

| Name | Alias set | The mapping of step 3 | With `$coalesce` |
| --- | --- | --- | --- |
| `GRC` | `Composite_Interpreted` | Acme-GR | Acme-GR |
| `grc` | `Composite_Interpreted` | Acme-GR: case is ignored when nothing matches exactly | Acme-GR |
| `GRC` | none | Acme-GRC, no rule read | Acme-GR |
| `GRC` | one no curve type lists | Acme-GRC, no rule read | Acme-GR |
| `GRC` | another set, in which some curve type lists it and holds no rule | That curve type | That curve type |
| `GRC` | none, and two curve types list the name | The log is held: the name does not say which | The log is held |
| `XYZ`, which no curve type lists | any | The curve goes out without a type, as `$required: false` says | The same |

## Rules to know

- **A rule is for one alias.** A record with ten aliases and one rule redirects that one alias. The other nine are read
  as before.
- **The same name in another alias set is another alias.** It is consolidated only when it has a rule of its own.
- **An alias belongs to one record.** When two records list the same name in the same set, a lookup cannot choose
  between them, and the log is held.
- **Rules are followed to the end.** `A` read as `B`, and `B` read as `C`, delivers `C`. Pointing each alias straight at
  the final one is easier to read and to maintain.
- **A name must be known to be consolidated.** A rule is read from the record a name finds. A name no record lists as an
  alias finds nothing, and no rule can apply to it: add it as an alias first.
- **The reference records stay.** Nothing is removed or merged in OSDU. The records of `GRC` and `GAMMA_RAY` remain, and
  each now says what it is read as. The rule lives on that record, so deleting the record takes both the alias and the
  rule with it.

## When a rule cannot be followed

A rule that leads nowhere holds the record being delivered, with the reason, rather than delivering it under a record
nobody chose. This is so whatever `$required` says, and a later alternative of a `$coalesce` does not stand in for it:

| The rule | What happens |
| --- | --- |
| Names an alias no record holds | Held: the record to use cannot be read. |
| Names an alias several records hold | Held: the alias to use must be one record's. |
| Is one of two rules for the same alias | Held: which alias to read cannot be told. |
| Leads in a circle (`A` to `B`, `B` to `A`) | Held: none of them is the one to use. |
| Names the alias to use without its set, or without its name | Not a rule: the record found is used as it is. |

The [preflight](../concepts/preflight.md) reads every rule of the cache version before a run and warns of each of these.
It also warns of rules no lookup can reach: a rule for an alias its own record does not hold, or one giving only part of
the alias it is for. So a mistake in the reference data is seen before the first record is held.

To get held records moving again:

1. Correct the rule on the reference record.
2. Refresh the cache.
3. Release the held records: **Release blocked** on the flow's **Delivery** tab, **Release** on the issue that holds
   them, or `sqlflow records release <flow.yaml> --issue <id>`. The flow's next run builds them again.

Step 3 is needed. A refresh does not move a record that was held before it was ever delivered: it waits until its row or
the mapping changes, or until someone releases it. A log delivered earlier and held now is not touched in OSDU meanwhile.

## Changing a consolidation

A rule is added, changed or removed where the reference data is maintained. Then:

1. the reference record is delivered to OSDU with its new list;
2. a refresh of the cache captures it, or the flow delivering the reference data puts it there as it ends
   ([`cache.after`](../flow/delivery.md#cache));
3. the records built from that alias are tagged, and the next run of each flow delivers them again under the new rule, as
   any cache change reaches the records built from it
   ([change detection](../concepts/change-detection.md#cache-changes-reaching-records)).

| The change | What is delivered again |
| --- | --- |
| A rule is added for `GRC` | The logs that looked up `GRC`, now with Acme-GR. |
| The rule names another alias | The same logs, with the record the new alias leads to. |
| The rule is removed | The same logs, with Acme-GRC again. This is the way back. |
| Only the rule's `RedirectCurveID` changes | The same logs, under the new curve name, for a mapping that takes it. |
| A rule changes for another alias of the same record | Nothing. |
| A name nobody knew is added as an alias | The logs delivered without a type for that name, now with one. |

Only the log's document is sent again, unless a curve's name changed: then its curve data goes with it, since the two
always carry the same names.

Under `onChange: approve` on the cache flow, the change waits for someone to approve it on the Cache page before any
record is sent. The page's **Deliveries** tab lists the change by its alias, with what the rule named before and names
now, and how many records it reaches.

### The first time, on logs already delivered

Do the steps in the order of this guide: the rules on the reference records, then the cache, then the mapping. Adding
`$redirect` to a mapping changes the mapping, so the flow's next run reads all its logs again and sends those that now
render differently: the ones with a consolidated name. A log with none of them is not sent. To see one first, open its
**Render** tab, or name it with `sqlflow preview --key`.

## Questions

**Does OSDU follow the rules?** No. The list is a property of your own, and OSDU stores it without reading it. The rules
work where a mapping follows them. A log written by another tool keeps the curve type that tool gave it.

**Is the name the source used still there?** Yes, wherever the mapping writes it: here in each curve's `CurveID`, or in its
`Mnemonic` where a rule [renames the curve](#when-the-name-has-to-change-too).

**Can a record say why it has the type it has?** Yes. The ledger keeps, for each delivered record, the alias that was
looked up, the rule read for it and the record it led to, with the cache version
([from a cache change to OSDU](../concepts/partition-cache.md#from-a-cache-change-to-osdu)).

**Can Acme-GRC be retired later?** Only once nothing needs it. First move the alias: add `GRC` to Acme-GR, and take the
alias and its rule off Acme-GRC, before the next refresh, so the name is still known and belongs to one record. That is
the first row of [choose the right tool](#choose-the-right-tool). Other records in OSDU may still reference Acme-GRC, so
look for them before removing it.

## Related

- [The complete example](consolidating-aliases-example.md): the five YAML files, whole, with their input and output.
- [Redirecting by an entry of a list](../flow/mapping-lookups-redirect-entry.md): the reference for `$entry` and `$to`,
  with every case, every hold and what is recorded.
- [Redirecting a record](../flow/mapping-lookups-redirect.md): a whole record replaced by another, and a table of
  alias rows.
- [A findBy line of several comparisons](../flow/mapping-lookups-composite.md): how a name and its alias set are met in
  one alias.
- [Caching OSDU reference data](reference-data-cache.md), [cache flow](../flow/cache.md) and
  [partition cache](../concepts/partition-cache.md): how the reference data gets into the cache, and how its versions
  change.
