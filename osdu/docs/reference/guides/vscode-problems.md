---
id: delivery-guide-vscode-problems
title: "What the VS Code extension marks in a document, and where"
type: guide
summary: "Every problem of a document is underlined on its line as you type: keys and values by the language engine, what a run would refuse by the loader itself."
keywords:
  - problems
  - underline
  - squiggle
  - diagnostics
  - errors in the editor
  - problems panel
  - syntax error
  - invalid yaml
  - wrong type
  - key written twice
  - loader checks
  - what a run would refuse
  - validate --stdio
  - restrictWhenMissing
  - restrictedAccess
  - semantic colours
  - colours vanish
  - sqlflow.cliPath
related:
  - delivery-guide-vscode
  - delivery-guide-writing-a-mapping
  - delivery-flow-mapping-restricted-access
  - cli-validate
sourceRefs:
  - sqlflow/tools/sqlflow-lang/src/features.rs
  - sqlflow/tools/sqlflow-lang/src/document.rs
  - sqlflow/tools/sqlflow-lang/src/placement.rs
  - sqlflow/tools/sqlflow-lsp/src/checks.rs
  - sqlflow/tools/sqlflow-lsp/src/server.rs
  - sqlflow/src/SqlFlow.Cli/ValidateServe.cs
  - sqlflow/tools/sqlflow-vscode/src/host.ts
  - sqlflow/tools/sqlflow-vscode/src/cli.ts
---

# What the VS Code extension marks in a document

Every problem of an open document is underlined on the line it is about, listed in the Problems panel and marked in the
scroll bar, so a mistake in a long file is found without reading it. Two checks mark it: the language engine, which knows
every key of every kind, as you type; and the loader, the same code a run and `sqlflow validate` use, which knows
everything else a run would refuse the document for.

## As you type: the language engine

| What | Where it is marked |
| --- | --- |
| A key the kind does not have, or one written under the wrong block | The key, saying where a key of that name belongs when it belongs somewhere else. An error when the kind's loader refuses the document over it, a warning when the loader ignores it. |
| A value outside the set its key allows | The value, with the values allowed. |
| A value of the wrong kind: text where a key takes a whole number, a number, or true or false | The value, as an error: the loader cannot read it. A reference the run resolves (`${env:NAME}`, `{$param.name}`) is not judged. |
| A key written twice in one block | The second one, naming the line of the first: YAML keeps one of the two values and drops the other without a word. |
| A YAML syntax error | The whole line, saying what to check (the indentation, a colon, a quote left open). The keys above it are still checked and keep their colours; the lines below it wait until it parses. |
| A key or value an alias brings in | The alias. A block marked with an anchor (`$findBy: &curveType`) and used again with an alias (`$findBy: *curveType`) is read where the alias stands, as the loader reads it, so a key the block may hold at its anchor but not at its alias is marked on the alias. An alias inside the block its own anchor marks, or aliases that repeat more than 100,000 values, are syntax errors. |
| A required key missing | The `flowType` or `documentType` key, which decides what the document must hold, else its first key. Only once the whole document parses. |

A mapping's `record` is checked against its template as well: see [Writing documents](vscode.md#writing-documents).

## What a run would refuse: the loader

The command line the extension carries (`sqlflow validate --stdio`, [validate](../../../../sqlflow/docs/reference/cli/validate.md#checking-documents-for-an-editor))
reads each open file as the file it is, saved or not: when it opens, once you pause typing, and again when any file is
saved, since one file can refuse another (a flow, the mapping it pins). What it refuses is marked on the node it names:

| The loader says | Marked on |
| --- | --- |
| `record.data.Code is marked $restrictWhenMissing, and the mapping names no restrictedAccess: ...` ([restricted access](../flow/mapping-restricted-access.md)) | `$restrictWhenMissing` under `Code` |
| `record.data.Depth: $restrictWhenMissing restricts the record when the value is missing, and $required: false leaves the property out ...` | `$restrictWhenMissing` under `Depth` |
| `parallelism.recordsAtOnce must be at least 1.` | `recordsAtOnce` |
| `render.mapping: Mapping 'Well@9.9.9' was not found under '../mappings'. ...` | `mapping` under `render` |
| `source.endpoint is required: ...` | `source`, the block the key belongs in |
| A refusal that names no node of the document (`'target' is required.`) | The `flowType` or `documentType` key, else the first key |

- **One refusal at a time.** The loader stops at the first thing it refuses, as a run does; fixed, the next one shows.
- **Said once.** Where the language engine already marks the same node (a misspelt key, a value of the wrong kind), its
  words are kept, since they say what to write instead, as an error when the loader refuses the document over it.
- **It follows its node.** A finding stays on its node while lines above it are added or removed, until the loader has
  read the file again.
- **Not for a file that is not saved anywhere yet** (an Untitled document): what it names beside it has no folder to be
  found in. While a document has a syntax error, only that is shown.
- **Fast once started.** The command line starts once, with VS Code, and stays: its first answer takes a few seconds,
  every later one a few milliseconds.
- **When it cannot run.** Without a command line in the package (a build from source that has none) and with
  `sqlflow.cliPath` empty, the loader's checks are off and the editor's own run as before; the extension's output says so.
  A command line that stops three times within five minutes is left stopped, and a message says so; the language
  server's output says why, and reloading the window starts it again. Setting `sqlflow.cliPath` takes effect at once.

## Colours

VS Code's YAML grammar colours a document in your theme's colours: keys, values, comments, `flowType` and its kind. The
language server colours only a value its key allows, in the theme's colour for an enum member, so `renderedHash` under
`detect` reads as one of the values `detect` takes. It colours nothing else, so the theme's colours stay while you type,
and an unknown key or a value outside its set is underlined rather than recoloured.
