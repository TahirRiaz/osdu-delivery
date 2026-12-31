# Change log

What changed in the OSDU Delivery extension for VS Code, newest first. The extension has a version of its own; the
product's own changes are in the [repository's change log](https://github.com/TahirRiaz/osdu-delivery/blob/main/CHANGELOG.md).

## [Unreleased]

### Pages

- **A page's link is one click away.** The link sign beside a page's title copies a link to the page in the browser, named
  for what it shows and on the tab it is on, and the one in a card's heading a link that opens the page on that card. A chat
  that draws a card for the link says on it what the page shows. The signs are there once `sqlflow.guiUrl`, or the
  environment, names the GUI's address
  ([sharing a page](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/guides/share-a-page.md)).
- **A page comes back on the tab it was left on,** and in the partition it was read in, when the editor restarts: both are in
  its address now ([what an address keeps](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/guides/share-a-page.md#what-an-address-keeps)).

### The explorer

- **The explorer downloads a dataset's file and a well log's curves.** The file opens in the browser from a link OSDU
  signs, and the curves of the version in view are saved as one Parquet file, up to 256 MB here
  ([downloading files and curves](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/explorer-downloads.md)).
- **A link opened from a page reaches the browser exactly as the page wrote it.** Its escapes were undone on the way, which
  a signed link to a file does not survive.

### Environments

- **The repository's page lists the pipelines its environment ignores.** A flow of `lifecycle: development`, or of none,
  is ignored in test and prod, and one of `test` in prod; the page names each with its lifecycle, says why, and a click opens its file
  ([which flows an environment takes](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/environments.md#which-flows-an-environment-takes)).
- **The Pipelines page filters by lifecycle,** and the MCP server's `list_pipelines` takes `lifecycle`: which flows are
  still in development, in test or in production
  ([seeing what is ignored](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/environments.md#seeing-what-is-ignored)).

### Writing documents

- **A mapping's redirect can change what belongs with the value.** The editor knows `$alsoSet` beside `$redirect`, which gives
  other properties of the item, such as a curve's `CurveID`, what the redirect's entry holds. The mapping's **Overview** says
  on both properties that the one changes the other, and a record's **Preview** lists every value changed with what it was,
  and each curve whose bulk data goes under its new name
  ([changing what belongs with the value](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-lookups-redirect-entry.md#changing-what-belongs-with-the-value)).
- **`lifecycle` takes `test`, and the short words `dev` and `prod`.** The editor offers them, marks another value, and says
  on hover which environments take the flow. A flow without the key is development, not production. It knows the key on `api`, `cpy` and `sftp` flows too
  ([the lifecycle declaration](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/flow/overview.md#the-lifecycle-declaration)).

## [1.0.15]

### The explorer

- **The explorer's filter checks several values in a list.** Each value listed under a property has a box to check, and a
  second value checked makes the condition **is one of** (**is none of** from **is not**); typing narrows the list without
  dropping what is checked, and the values checked and the conditions in force are drawn in the accent colour
  ([conditions and properties](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/explorer.md#conditions-and-properties)).

### Writing documents

- **The editor reads YAML anchors and aliases.** A block written once with an anchor and used again with an alias
  (`$findBy: &curveType`, then `$findBy: *curveType`) was marked `invalid YAML: an anchor (&name) is not read here`,
  though the flow ran. The language server reads an alias as the loader does: what it brings in is checked under the
  key it stands at, and a finding about it is marked on the alias
  ([what the editor marks](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/vscode-problems.md#as-you-type-the-language-engine)).

### Documentation

- **Search Docs puts the page that answers first.** The MCP server ranks a page's text as well as its title, keywords
  and summary, matches word forms, and weighs a page by the kind of answer the words ask for: "what is the ledger" opens
  the ledger's concept, "how do I write a cache flow file" its guide, "sqlflow records" the verb's page, and a misspelt
  word is corrected
  ([documentation and flow language](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/mcp.md#documentation-and-flow-language)).
- **Open Docs for Key Under Cursor opens the page for the document's own kind.** A mapping key (`$redirect`, `$when`)
  opens its page, which it did not before, and a key several kinds share (`incremental`, `source.options`) opens the
  page of the flow's own kind or source type.

## [1.0.14]

### Dimensions

- **A dimension's attributes and element fields can be looked up in a dataset the record holds.** `lookups` with `in`,
  `findBy` and `redirect`, read by `{ lookup, read }`, and `fetchRecords` for datasets under `data.ExtensionProperties`;
  the language server knows the keys, a dimension's Table and Keys tabs mark each looked-up value with how it was found,
  or why none was, and the docs the MCP server serves describe them
  ([dimension lookups](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/dimension-lookups.md)).

### Cache flows

- **A table type takes attributes read from the partition's cache.** `attributes: { LogCurveTypeID: { cache:
  LogCurveType.id, findBy: Code = key } }` on a table type gives each row values of the record its columns name; the
  language server knows `cache` and `findBy` under a table's attributes, and the docs the MCP server serves describe them
  ([table attributes](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/cache-table-attributes.md)).

### Flows

- **A delivery flow's Records tab searches as the Records page does.** It finds a record in any interface of the flow,
  opening on **All interfaces** until one is picked, says which value of each record matched, finds a label as its row
  shows it, and keeps the search when a record opened from it is closed
  ([finding records](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/ledger.md#finding-records)).
- **`sqlflow validate` names a key that does nothing.** A key a landing or ingestion flow's loader reads past is a warning
  with its line and what was probably meant, as the editor already marked it, and so is an option under `source.options` the
  flow's reader does not read, or whose value it cannot; every run's trace says the same
  ([loading and error contract](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/flow/overview.md#loading-and-error-contract)).
- **Three keys say a source may be empty.** The language server and the docs the MCP server serves know
  `target.allowEmptySource`, a landing flow's `load.allowEmptySource` and `matchKeys.allowEmptySource`, without which an empty
  read no longer empties a target replaced on each run, nor marks rows deleted
  ([replacing the target](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/flow/ing.md#replacing-the-target-on-each-run),
  [landing](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/flow/load.md#loadallowemptysource)).
- **The editor offers only the source types the product reads.** Completion, hover and the key checks of the language
  server, and the MCP server's `list_flow_keys`, `describe_flow_key` and docs, no longer offer `duckdb` or `delta`, the
  keys only that reader reads, or its page; a flow naming either type is flagged, as the product refuses to run it
  ([the source readers](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/architecture.md#one-composition-in-every-host)).

### Mappings

- **A mapping's template findings arrive however busy the editor is.** A key the template lacks was reported only
  when no other document changed within the next 300 ms; a change elsewhere (an output channel is a document) dropped
  the check. Each open mapping is now checked on its own.
- **A lookup can redirect a record.** `$redirect` beside `$findBy` on a `$cache` node or a lookup uses the record the
  found record names in fields of its own, by one field or the several its key is made of (`name = nameRedirect and
  type = typeRedirect`), and the language server and the docs the MCP server serves describe it. A mapping's
  **Overview** draws it as a loop on the lookup's dot and a `redirect` mark on the line, and a property's panel shows what
  is followed
  ([redirecting a record](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-lookups-redirect.md)).
- **A redirect can be read from the entry for the alias a record was found by.** `$redirect: { $entry: ..., $to: ... }`
  uses the record holding the alias that the found record's entry for its alias names (a curve type's
  `NameAliasRedirect`); the language server's description of `$redirect` and the docs the MCP server serves describe it
  ([redirecting by an entry of a list](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-lookups-redirect-entry.md);
  the guide [consolidating aliases](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/consolidating-aliases.md)
  sets it up from end to end).
- **A findBy line meets fields of one repeated array in one item.** `NameAlias.AliasName = ... and
  NameAlias.AliasNameTypeID = ...` finds the record holding both in one alias, never one in one alias and the other in
  another, with `data.NameAlias` cached whole; the preflight refuses the line against a cache that keeps the two apart
  ([fields of one repeated array](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-lookups-composite.md#fields-of-one-repeated-array)).
- **A field holding OSDU references is met by their code.** A findBy comparison on `NameAlias.AliasNameTypeID` finds the
  alias whose reference ends in `Composite_Interpreted`, encoded or decoded, as a line on `id` does, and the
  preflight refuses a line on `NameAlias.AliasNameType`, naming the property the records hold; the docs the MCP server
  serves describe both
  ([a field holding OSDU references](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-lookups.md#special-values)).

### A flow's pages

- **The Delivery page's cards stay in the order of the flows' names.** A run, a failure or a release no longer moves a
  card; the line under a flow's name says what it needs, and **Filter flows** with `failed` or `held` leaves the flows
  that need someone
  ([Delivery](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/gui-ledger.md#delivery)).
- **A large removal is approved like held records.** A delivery flow's card on the Delivery page says when rows left
  its source and wait for an approval, or a removal's guard holds keys; the flow's Delivery tab counts them and approves
  them with **Approve removals (N)** beside **Release blocked**, and its Deletions tab says them first with the same
  button. The removal's page and the ingestion run's page offer the same **Approve**. Its dialog says what runs (the ingestion flow again for exactly the rows
  shown, then the removal) before anything is queued
  ([approving the rows a key match held](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/removal-marks.md#approving-the-rows-a-key-match-held)).
- **Removals OSDU refused are left in OSDU with one button.** Records whose removal OSDU refuses the flow's credentials
  (they own no such record) are counted on the card and the Delivery tab; **Leave in OSDU (N)**, beside
  **Release blocked**, settles them in the ledger without asking anything of OSDU, so they stop coming back as held
  ([when OSDU refuses a removal](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/removal-refused.md)).
- **Any record can be left in OSDU.** **Remove** offers **Leave in OSDU** for any records: nothing is asked of OSDU, the
  ledger marks them removed, and with **Delete from the ledger** forgets them without a run ever sending them again. A
  record whose removal OSDU refused offers it on its page, which says what the removal's last try came to; **Delete
  ledger** can leave every record in OSDU
  ([leaving any record in OSDU](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/removal-refused.md#leaving-any-record-in-osdu)).
- **An ingestion flow's run dialog bounds the rows its key match marks** under Run settings, **Key match, rows at most**,
  and the command line takes `--match-keys-threshold-rows`
  ([the key match's threshold](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/flow/ing-match-keys-threshold.md#a-runs-own-threshold)).

### A run you start

- **Copy takes only the problem lines while only they are shown.** With a trace showing its warnings and errors alone,
  **Copy trace** is **Copy problems** and copies just those lines, each with its time, level, step, message, SQL and
  error; **Download** still saves the whole trace
  ([a run an action starts](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/gui.md#a-run-an-action-starts)).

## [1.0.13]

### Access and safety

- **An account deactivated or demoted stops or narrows at once.** Its signed-in pages, the MCP server and the CLI act
  with the account as it stands at every request, not until the session next renews
  ([sessions roll](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/authentication-and-identity.md#sessions-roll-they-do-not-expire-under-the-user)).
- **A token you make lives at most a year,** unless the control plane allows longer: the Access tokens page starts at
  90 days and offers no more than allowed, and `sqlflow login --no-expiry` gets the longest allowed
  ([personal access tokens](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/authentication-and-identity.md)).
- **The command line inside runs on .NET 10,** which Microsoft supports with security fixes to November 2028; .NET 9 no
  longer gets them.
- **Open Access Audit** opens the Access audit page for an admin: every sign-in, token, device approval and user
  change, newest first, searchable and filterable
  ([Access audit](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/access-audit.md)).
- **A page offers only what your role allows.** A viewer sees no run, schedule, sync or delivery actions, and with Entra
  sign-in the role is the app role Entra assigns you
  ([what each role may do](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/authentication-and-identity.md#what-a-viewer-an-operator-and-an-admin-may-do)).
- **A chat's agent starts nothing destructive.** The MCP server marks its calls, and a removal, reversal, undo or ledger
  deletion is refused to it; run those from the GUI or the CLI. A schedule that removes records still fires from the chat
  ([what an AI client cannot start](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/mcp.md#what-an-ai-client-cannot-start)).
- **An api flow run from the extension's CLI against a local service needs `SQLFLOW_ACQUIRE_ALLOW_LOOPBACK=true`,** and
  `verifyTls: false` needs `SQLFLOW_ACQUIRE_ALLOW_INSECURE_TLS=true` on the machine
  ([acquisition network settings](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/environment-variables.md#acquisition-network-settings)).

### Writing documents

- **`sqlModules` is a key the editor knows.** A file, ingestion or stored-procedure flow lists the `.sql` files beside
  it that define the procedures, functions and views it keeps on its target; the editor checks the key and describes
  it on hover, and `validate` reads each file
  ([SQL modules](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/flow/sql-modules.md)).
- **A mapping's `$required` takes a condition.** `$required: log_source = "COMPOSITE"`, or a nested `iif(...)`,
  makes a property required only for the rows the condition holds for. The editor takes it without a warning,
  `validate` refuses a condition that gives a value or reads no column, a held record names the condition, and the
  mapping builder and overview show it as **Required where**
  ([required where a condition holds](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-values.md#required-where-a-condition-holds)).

### The assistants

- **A diagram fills the chat's width, and you can zoom and pan it.** A flowchart too wide for the chat is drawn top
  down, so it is shown at full size instead of as a thin strip (the assistant keeps left to right when you ask for it).
  In the OSDU Delivery chat and in a chat that shows MCP Apps views, hold Ctrl and turn the wheel (or pinch) to zoom
  where the pointer is, drag to pan, and open it full screen from the control in its corner
  ([zoom and pan](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/guides/mcp-diagrams.md#zoom-and-pan)).

### A flow's pages

- **Redeliver's check of what bringing records up to date would send stays on screen.** It was asked again each time one
  of the flow's runs moved on, its own plan run among them, so each answer showed for a few seconds before the next took
  its place. It is asked once each time the dialog opens
  ([redelivering records](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/removal-and-reversal.md#redelivering-records)).
- **A flow's Delivery tab counts its restricted records**, beside the statuses, as the Delivery page's card counts them;
  the count opens them on the Records tab
  ([the GUI](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/gui.md)).
- **The run dialog says an ordinary deliver run renders only the rows that changed**, so a fix to the engine reaches the
  records already delivered when **Send again** brings them up to date
  ([change detection](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/change-detection.md)).
- **A removal flow's run dialog changes the guard for one run.** Its Run settings hold **Guard, % of compared keys** and
  **Guard, keys at most**, each showing the flow's own value (20% by default), so a large removal goes through without
  editing the flow; keys earlier runs held go with it when everything fits, approved under your name
  ([a run's own guard](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/removal-guard.md#a-runs-own-guard)).
- **A removal flow's run dialog asks nothing about its removals.** The partition and the checkbox list of removals, each
  with its delivery flow, are gone: a run carries out every removal the flow declares, as its schedule does
  ([a removal flow's run](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/removal.md#a-run)).
- **An ingestion flow's run dialog changes its key match threshold for one run.** Its Run settings hold **Key match
  threshold, %** beside the flow's own `matchKeys.thresholdPercent`, so marks the key match withheld for a large removal
  go through on that run without editing the flow; a re-run opens with the threshold it was given, and the run's page
  shows it
  ([the key match's threshold](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/flow/ing-match-keys-threshold.md#a-runs-own-threshold)).
- **A run whose key match withheld its marks ends with a warning,** shown in its run list row and on its page.
- **A removal flow's Removals tab says when the key match withheld the marks it reads,** naming the ingestion flow's run
  and how many marks, with a link to that run; the removal run's page counts them as **Marks withheld**
  ([when the key match withheld its marks](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/removal-marks.md#when-the-key-match-withheld-its-marks)).

## [1.0.12]

### The assistants

- **Ask for a diagram and you get a picture.** The MCP server the extension registers has a `render_diagram` tool: the
  assistant writes the diagram in Mermaid and the server draws it as SVG in the GUI's colours, dark unless you ask for
  light, in a layered layout with right-angle edges (ELK or Mermaid's classic layout when you ask). The OSDU Delivery
  chat shows the picture in the answer, with **Download SVG**, and so does a chat that shows MCP
  Apps views; every diagram the editor's assistant draws is also saved under `~/.sqlflow/osdu-delivery-mcp-diagrams/`,
  and in a chat without views the assistant gives you that file's path
  ([diagrams from the MCP server](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/guides/mcp-diagrams.md)).

## [1.0.11]

### Writing documents

- **The editor knows every key the loaders read, and only those.** It no longer warns that keys a run reads would be
  ignored (an ingestion flow's `target.desiredIndexes`, `transform:` and `healthCheck:`, an api flow's `items[]`, a
  translate flow's `invoke.auth` and `invoke.reliability`, a copy target's credentials, a stored procedure's
  `procedure.parameters`), and now warns on `connections:` and the pre/post hooks where a kind's loader ignores them. A value
  is checked as its loader reads it: a SQL-Server-only endpoint lists only SQL Server's providers, an api flow's
  `date_window` may be written `dateWindow`, a report's words match exactly, and `flowType: ING` is `ing`
  ([what the editor marks](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/vscode-problems.md)).
- **The assistants' `validate_flow` asks the loader as well.** The MCP server the extension registers checks a document
  with the command line packaged beside it, as a run would, and says which check found each problem
  ([the MCP server](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/mcp.md#documentation-and-flow-language)).
- **Validate Repository reports what the loader refuses too**, for every file that is not open, read as the file at its
  path, so what a file names beside it is found.

## [1.0.10]

### The explorer

- **Where a deployment reads OSDU with each person's own rights, a page here says to open it in a browser.** The
  explorer and a record's OSDU tab read OSDU with a token Microsoft gives a browser signed in with Microsoft, which a page
  in the editor has none of; the title bar shows **OSDU needs a browser** and the page's own bar opens it there. Every
  other page works as before
  ([reading OSDU with your own rights](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/user-rights.md)).

### A flow's pages

- **A flow's Issues tab lists what a check finds wrong with records it delivered anyway.** A **Findings** view beside
  **Blocked** shows each rule of the schema the records' documents break and each assertion of the mapping they fail,
  which a delivery in the report mode sends anyway, with the property, the rule, how many records and samples, and the
  records restricted until complete by what they miss; **Records** opens the Records tab narrowed to one
  ([findings](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/record-lifecycle.md#findings)).
- **A flow's Issues tab runs the mapping's check of its rows.** A **Check** view runs the dry run of the mapping's
  **Properties** on the flow's own rows, attribute by attribute, and a finding's panel says where it comes from, with
  **Check it now**, which opens the check at its attribute
  ([the GUI](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/gui.md)).
- **A record's Verify reads its content back.** It compares the record's document and what its route delivered beside
  it (a log's bulk data, RAFS tables, a Seismic Store dataset's objects, an ETP object and its arrays) with what was sent;
  the verify badge's hover and the record's journey say what was compared and what differs, and `sqlflow records show`
  prints it ([content verification](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/content-verification.md)).

### Mappings

- **A lookup can match case.** `$caseSensitive: true` on a `$cache` node, a lookup or a `$search` node, and
  `caseSensitive: true` beside a `replace`, find a record only by the value as written, case included, so keys that
  differ only by case stay two records. A mapping's page has a **Match case** switch in the find, lookup and replace
  editors, and the overview says how such a lookup decides
  ([case-sensitive lookups](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-lookups-case.md)).
- **A list of values keeps a number or a boolean every time it is given.** The dimensions of a 4 by 4 array read from two
  columns render as `[4, 4]`, not `[4]`, in a mapping's staged records and in what a run sends; a text given twice is
  still written once
  ([lists of values](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-values.md#lists-of-values)).
- **A dataset's mapping need not fill `DatasetProperties`.** `sqlflow check` and a run no longer refuse the mapping of a
  dataset kind on the `dataset` route, or of a workflow's dataset anchor, for leaving them out: the Dataset service fills
  them ([the preflight](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/preflight.md#the-preflight-gate)).

### Writing documents

- **A delivery flow's `target.dspdm` takes `tenant`.** The editor documents and checks the new key: the tenant a
  multi-tenant DSPDM writes the flow's rows under, which the dspdm route now finds them in when a business object's unique
  key names `TENANT_ID`
  ([DSPDM](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/ddms-services.md#production-ddms-core-service-dspdm)).

### Security

- **No bundled dependency with a known advisory.** The extension bundles minimatch 11.0.10, past its matcher cache
  advisory GHSA-3924-r96c-gp9w, and the pages it shows sanitize with dompurify 3.5.1, past the SAFE_FOR_TEMPLATES
  bypasses GHSA-hrxw-jjj6-2g2j and GHSA-qm7q-q8h9-jg8q.

## [1.0.9]

### Writing documents

- **What a run would refuse a document for is underlined on the line it is about, as you type.** The command line the
  extension carries reads each open file as the loader a run uses does, when it opens, once you pause typing and when
  any file is saved, and marks what it refuses on the node it names: a `$restrictWhenMissing` whose mapping names no
  `restrictedAccess` on that setting, a rule broken on its key, a mapping a flow pins that is not there on `mapping`.
  A value of the wrong kind for its key, and a key written twice in a block, are marked as you type too
  ([what the editor marks](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/vscode-problems.md)).
- **A document keeps its colours while it is typed.** Keys keep your theme's colour for a YAML key instead of turning
  plain once the language server answered, and a half-typed line no longer makes the colours come and go. A syntax
  error is underlined on its whole line, and the keys above it are still checked
  ([colours](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/vscode-problems.md#colours)).

## [1.0.8]

### Mappings

- **Staged records render with the file you are editing.** On a mapping's page (**Preview Mapping**), a staged record and
  the Overview's rendered record are rendered with the text in your editor in place of the mapping the estate last
  synced, and everything else as synced from main, so you see what the mapping makes of real rows before you commit it.
  Nothing is written or sent. The dry run and the value checks still read the synced mapping
  ([previewing a mapping](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/vscode.md#previewing-a-mapping)).
- **A record that would go out restricted until complete says so.** Its preview names the access restriction and the
  values it goes without, `$restrictWhenMissing` at work before anything reaches OSDU
  ([restricted access](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-restricted-access.md#finding-what-is-missing)).

### Templates

- **Comparing two versions of a kind says which changes matter to your mappings.** Compare versions weighs every change
  against what the synced mappings of the kind write: the significant ones (what a mapping has to change, or what it
  writes that the newer version deprecates) come first, the minor ones after, and the changes no mapping uses are folded
  away. Its **Report** also saves as an HTML page to read, print or send, and says for each mapping what the move means,
  line by line of its document ([comparing template
  versions](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/template-versions.md)).

### Lineage

- **A trace's side and reach are glyphs on the canvas.** While a node is traced, the canvas's control in its lower left
  corner holds three arrows over the zoom, **Upstream**, **Both sides** and **Downstream**, each pointing the way that
  side lies in the drawing, and the reach as one glyph showing how many hops are drawn, which opens **1 hop**, **2
  hops**, **3 hops** and **All, to the ends**. Each says what it does on hover. The line under the bar names the traced
  node and the way out, and no longer spells out the sides and the hops ([reading the lineage
  graph](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/guides/lineage-graph.md#trace)).

## [1.0.7]

### What a drop zone's files carry

- **`source_columns` reads the drop zone a pre flow's own YAML names.** The scan runs on a node from the flow's stored
  YAML, with the values the flow's runs are supplied with, so a location such as `${env:LANDING_URL}/wells` resolves as
  it does in a run. In 1.0.6 it was read by the control plane, which does not hold those values, and failed as an unset
  variable. The tool takes a `pool` for a flow whose runs run in a pool of their own
  ([scanning a flow's source](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/file-discovery-and-lifecycle.md#scanning-a-flows-source)).

## [1.0.6]

### Templates

- **A report on moving to another version of a kind.** Compare versions on the Templates page has a **Report** that
  copies as Markdown or saves as Markdown or JSON what moving from one version to the other takes: what breaks, what each
  synced mapping of the kind has to change, and what a mapping may now use. The MCP server's
  `delivery_osdu_schema_compare` returns the same report ([comparing template
  versions](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/template-versions.md#the-report)).

### Lineage

- **A mapping is drawn as its delivery's input.** On the lineage graph a mapping sits right above the delivery
  rendering with it, in that delivery's wave, even when it reads what an earlier wave delivered, and a trace draws every
  delivery it draws with its mappings ([the mapping in
  lineage](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/lineage.md#the-mapping-is-a-node-between-the-cache-and-the-flow)).
- **The lineage graph's bar is one row.** The bar holds the search, the scope, how much is drawn and **What moved**.
  **View** holds how the drawing is made (the wave range, kinds, folders and stacks, described steps, the layout), and
  **More** holds Download as SVG and the object explorer. The line under the bar counts what is drawn, holds a trace's
  controls while a node is traced, and names only the reductions made. Nothing stands on the canvas but the drawing and
  one control in its lower left corner (the zoom buttons, under a map of the drawing when it is large), and a node's
  details dock to the canvas's right edge ([reading the lineage
  graph](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/guides/lineage-graph.md#the-bar)).
- **The lineage graph shows what moved.** **What moved** in the graph's bar makes every card say what its node did in
  the day looked at (the files that arrived, the rows a flow read and changed, what landed in a table, the records a
  delivery flow delivered) and chart it over the window, and inks and weighs every line by what it carried, so a
  delivery is followed from where it enters to where it stopped. The line under the bar names the day looked at,
  between the arrows that step it, and nothing stands under the canvas. A selected node's panel holds that node's own
  days, each with what it moved, and its runs that day. A row on the Data streams board opens its flow's trace this way
  ([following data on the lineage
  graph](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/guides/follow-a-data-stream.md)).

### Saving an environment

- Saving an environment in a window that opened before the extension was installed or updated said only that
  `sqlflow.environments` "is not a registered configuration". The side bar now says the window has not loaded the
  setting, and the notification offers **Reload Window**, after which the save goes through
  ([the setting](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/vscode-environments.md#the-setting)).

### Delivery

- **The Delivery page filters its flows.** The field first in its header narrows the flow cards to the flows whose card
  shows every word typed (a name, a path, a batch, a partition, or a verdict such as failed or held), says how many
  match, and keeps the partition's totals. It used to look a record up on the Records page instead, which **Find a
  Record** and the Home page still do
  ([the Delivery page](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/gui-ledger.md#delivery)).

### Runs

- **A run that succeeded with warnings shows it.** Wherever a run's status shows, one that succeeded with warnings wears
  the warning tone and an alert, and its label says how many; a pipeline's **Last run** says the count beside the
  duration, and `sqlflow runs show` prints it after the status
  ([column type history](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/column-type-history.md#the-gui)).
- **A run's page lists its column type changes.** A **Type changes** card lists what the run did about each change to an
  existing column's type: the column, from which type to which, the tier and the outcome, and on opening a row why, the
  values that refused it and the steps to make it by hand. A pipeline's page shows the ones its latest run left for an
  operator until a run no longer reports them
  ([column type history](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/column-type-history.md#the-gui)).

### Pages left open

- **A page behind another tab asks for nothing.** A page you keep open behind another tab, and the side bar while it is
  closed, no longer polls the control plane: it reads what went stale as soon as it is in front again. Several pages left
  open no longer add up past the calls a minute a person is allowed
  ([the side bar and the pages](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/vscode.md#the-side-bar-and-the-pages)).
- **A page refused for calling too often comes back by itself.** A page the control plane refused with a 429 waits as
  long as it is told, then reads again what was refused, where it used to show "HTTP 429" until it was closed. The
  Delivery page reads every flow's counts in one call, and a flow whose document does not parse says **Not counted** and
  why on its card ([rate
  limiting](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/control-plane.md#health-probes-and-rate-limiting)).

### Dimensions

- **A dimension's Table tab says how fresh each row is.** Two columns, **Inserted** and **Updated**, show when a build
  first wrote the row and when one last changed it (the table's `InsertedDate_DW` and `UpdatedDate_DW`), with the UTC
  time on hover, and the rows can be ordered by either, the latest first. The editor's help on a dimension's
  `attributes`, `columns` and a view's columns names the two, which no attribute or key or value column can take
  ([the dimension's table](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/dimension-table.md)).

### The command line

- **`sqlflow plan` plans an ingestion flow.** It reads the live source and target and prints what the next run would do:
  the columns it adds, and every change to an existing column's type with its tier, what it costs and its verdict (planned,
  pending an opt-in, refused with the values that do not convert, or manual with the steps). It changes nothing, and
  exits 2 when a change needs attention and 1 when the load is blocked ([plan](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/cli/plan.md)).
- **`schema.convertTypes` in an ingestion flow.** The editor knows the new key, which lets a run convert an existing
  column to the type its source now declares after checking every stored value, and a pre flow's typed view is rebuilt
  on every run, also one that finds no new file ([column type changes](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/column-type-changes.md)).
- **`sqlflow records release` names the records it releases.** It takes `--key`, `--issue` or `--all`, and with none of
  them stops and says so, where it used to release every blocked record of the flow. The control plane the pages and the
  MCP server talk to refuses a release, redelivery, bringing up to date or deletion from the ledger that names no
  records in the same way; **Release blocked** and **Redeliver** on the pages, and the MCP server's `allHeld`, say which
  records they mean and work as before
  ([records release](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/cli/records.md#records-release)).
- **`sqlflow records adopt --key` takes `--confirm`.** Adopting records named by key takes the partition typed back, as
  adopting every record or an issue's already did and as the pages' **Adopt** in the Records tab's selection bar does;
  without it nothing is asked
  ([records adopt](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/cli/records.md#records-adopt)).

### What changed in a table, and the type a column should have

- **Schema changes covers every table a flow reaches.** Each sync records a table or view whose columns it read
  differently from the time before, and **Schema changes** lists the columns that moved under each change (added,
  dropped, or changed in type, nullability or place), finds a change by a column's name, and sets the table's columns
  before the window against now. No snapshot flow is needed
  ([schema history](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/concepts/schema-history.md)).
- **The MCP server answers three new questions.** `source_columns` reads the headers of the newest files at a pre
  flow's source and sets their columns against the table it loads into; `infer_column_types` counts what a table's
  column values convert to; `delivery_column_types` says, for each column a delivery flow's mapping reads, the type it
  should have for the OSDU property it fills, and why
  ([column types](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/column-types.md)).

## [1.0.5]

### Environments

- **Dev, test and prod, each in its colour.** Save each control plane you work against with a name and a stage
  (development, test, production), and switch between them from the menu at the top of the side bar. The sign-in kept
  for each comes with it, so an environment you signed in to opens with no browser while its session lasts; the list
  says which hold one. Switching to production asks first.
- **Always know where you are.** The environment in use is a line and a name in green, orange or red across the side
  bar, on every page's strip (production on red) and in the status bar (production on the editor's red).
- **Adding one is a form, not an input box**: the address is checked as you type, the name comes from it, and the stage
  is picked when the name says one (and asked for when it does not). The sign-in's card shows the environment you sign
  in to, and **Sign in to** names it. **Switch or Add an Environment** replaces **Set Control Plane URL**, and the list
  is the `sqlflow.environments` setting, in your own settings only.
- Moving to another control plane closes the pages open from the one before, whose addresses name its own flows, runs
  and records, and **Open in the browser** follows the environment's GUI address
  ([environments in the extension](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/vscode-environments.md)).
- The Home page has one scroll bar, where it showed a second beside its own.

### A run you start

- **Delete ledger**, **Redeliver**, **Sync timelines**, **Release blocked**, **Adopt**, **Remove**, a reversal and the
  other actions that queue a run open the run's live trace in the page's bottom panel, with **Open run** to its page,
  and keep it behind the trace indicator once the panel is closed. A delivery flow's **Delivery**, **Records** and
  **Submissions** tabs name a run of the flow while it is queued or running, with how long it has run, what it is doing,
  **Trace** and **Open run**
  ([a run an action starts](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/gui.md#a-run-an-action-starts)).

### A record set aside, not held

- A record whose queued document was not where the run sending it reads its work from (another node wrote it, or it was
  pruned) shows **Set aside: its queued document could not be read where it was sent from** on its timeline, and **Set
  aside: waiting for the next run** until a run sends it, rather than **Held** with "Not tried again until someone
  releases it": nothing about it is wrong and nobody has to release it
  ([work queued where a run cannot read it](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/submissions.md#work-queued-where-a-run-cannot-read-it)).

### Why a record was delivered

- A record's timeline titles each **Delivered** row with what sent it, and opens to every input that moved (the mapping
  with its fingerprint and estate commit on each side, the source row, the cache, a request and who made it, ...) and the
  paths of the document that changed; a delivery made before says its reason was not recorded. A submission's page counts
  its deliveries by what sent them, and the MCP server the extension carries returns the reason in `delivery_record` and
  the counts in `delivery_submissions`
  ([delivery reasons](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/delivery-reasons.md)).
- Each cause in a submission's counts, a run's **Delivered for** and the hover over a run's **Delivered** count on a
  flow's **Runs** tab opens the records sent for it, under a **Delivered for** chip on the Records tab. A record's header
  says why its last delivery was sent, and a **Nothing to send** entry says what moved when a mapping, the cache or a
  request reached a record without changing it. The MCP server's `delivery_run` counts a run's deliveries by cause, and
  `delivery_flow_records` takes `trigger`.

### A run's records

- A delivery flow's **Runs** tab has a **Records** icon on each run that opens the flow's Records tab narrowed to the
  records the run touched, those of the parts a delivery split over nodes included, and **Records of this run** on a
  run's page opens them in the interface and partition the run worked in.
- What a link narrowed a flow's Records tab to (a run, a submission, an issue, a set of missing values) is a chip at the
  top of the list whose id opens what it names and whose cross drops it, with **Clear all** for several. The run's chip
  says its operation, how it ended and when, and leads from a part to the whole run
  ([a delivery flow's page](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/gui.md#a-delivery-flows-page)).
- A delivery flow's **Runs** tab shows what each run **Delivered**, found **Unchanged**, **Held** and **Failed**, in
  place of the row counts (Rows loaded, Inserted, Updated, Deleted, Files) a delivery run never reported.

### A field that contains another

- A mapping property's hover describes the `$findAll` line `<field> contains <field>`, which keeps the cached rows whose
  text under one field holds their text under another, and the mapping builder's find all adds such a line under the
  fields that must be empty
  ([$findAll](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-lookups-find-all.md)).

### Mappings read more strictly, and kept current

- A mapping property's hover says that a `$findBy` text reads `{$param.<name>}` and that the first line finding exactly
  one record wins. The command line and the MCP server the extension carries refuse a modifier text YAML would read
  back otherwise (an unquoted `01` or `1.0`), naming its line, and give the fix for an empty modifier setting, a stray
  `otherwise` and an unquoted `{$param.<name>}`
  ([rules that hold for every modifier](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-modifiers.md#rules-that-hold-for-every-modifier)).

## [1.0.4]

### Restricted until complete

- A mapping completes and explains `restrictedAccess` in its header, and a property's hover describes
  `$restrictWhenMissing` beside `$required`: a record whose marked value is missing goes out under the registered access
  restriction `restrictedAccess` names, and gets its own access back once the value arrives
  ([restricted until complete](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/flow/mapping-restricted-access.md)).
- A flow's card counts its **Restricted** records after its status counts, restricted until complete or by an
  operator, each once, with each kind on hover, and Home counts them beside Drifted.
- A flow's Records tab and the Records page show an **Access** column, and an **Access** filter beside the status filter
  lists the records restricted either way, restricted until complete, or restricted by an operator; each record
  restricted until complete says on hover what it goes without, and its page names the restriction and links to every
  record missing the same values. The mapping builder's switch marks a node, and **Check values** counts its rows as
  restricted.

### A mapping's overview

- The YAML beside a mapping's overview, in **Preview** or on its page, closes from the button at the end of its heading,
  as **YAML** on the toolbar closes it.
- A part's menu leaves out **Details**: **Show in the YAML** shows the lines of the same part beside the canvas, and a
  double click, or Enter, still opens its details
  ([a mapping's overview](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/concepts/mapping-overview.md#the-menus)).

## [1.0.3]

### Signing in

- Before you sign in, the side bar is the way in: the product and what it is for, the control plane you sign in to with
  whether it answers, and **Sign in**. While your browser is open it shows the code to approve, with **Open the page
  again** and **Cancel** (**Cancel the Sign-In**), and it turns into the menu once you approve.
- The browser's page that approves the code carries the product's brand, as its login page does, with the account the
  editor will act as and what it may do.
- The side bar's search, account and home buttons appear once you are signed in, when they have something to open.

### The command line

- Signing in, or switching the control plane in your settings, makes it the command line's current control plane, so
  `sqlflow` reaches it from any shell or script with no `--url`, however many control planes you are signed in to.
  `sqlflow use <url>` switches it, and `sqlflow use` alone says which one a command reaches and why.

## [1.0.2]

### Your other tools

- Signing in puts the `sqlflow` command line and the MCP server in `~/.sqlflow/bin`, at the end of your own PATH, and
  registers the server with Claude Code for all its sessions, so Copilot and Claude Code sessions, terminals of your own
  and scripts have them, signed in as you. It says what it changed, with **Undo**; **Make the Command Line and Server
  Available to Other Tools** and **Remove the Command Line and Server from Other Tools** do and undo it
  ([your other tools](https://github.com/TahirRiaz/osdu-delivery/blob/main/osdu/docs/reference/guides/vscode.md#your-other-tools)).
- **Connect an AI Assistant** registers Claude Code the same way, where it put a command in a terminal for you to run.
- The server's `get_environment` tells an assistant how to call the command line where it runs, what its verbs do, and
  what a sandboxed shell has to be allowed; the chat's servers run from `~/.sqlflow/bin`, so an assistant is never sent
  into the extension's own folder, whose name changes with every version.
- A chat's server takes the editor's sign-in for the control plane the editor uses, where one started before it was named
  said no one was signed in.

### The command line

- `sqlflow --help`, `sqlflow -h` and `sqlflow help` print the usage and succeed, where they ended with an error unless a
  whole command came with them.

## [1.0.1]

### Reports

- A report (`flowType: rpt`), read-only queries over the data shown as figures, charts and tables, is understood as it
  is typed: completion, hover and problems for its keys. New Document starts one
  ([writing a report](https://github.com/TahirRiaz/osdu-delivery/blob/main/sqlflow/docs/reference/guides/write-a-report.md)).
- The side bar's menu lists the Reports page under Explore, and **Open Reports** opens it. A report opens on its own
  page in a tab, which runs its queries when it is opened and draws their answers, narrowed by the report's filters or
  by a click on a bar.
- A report document carries a **Report Page** lens that opens its report beside the file, and **Open Flow Page** on one
  opens the report as well. A report has no run, so it carries no last-run lens.

### The Marketplace page

- A shorter page: what OSDU Delivery does, why it pays off, how to start, and links to its open-source repositories.

## [1.0.0]

The first release.

### Writing documents

- Completion, hover and problems for every key of every document kind, from the language engine the control plane
  validates with. A YAML file is recognised as a pipeline document by what it holds.
- A mapping completes the properties of its template, says what the schema says on hover, and reports a key the
  template lacks or a required property nothing fills, from the template folders of the working copy.
- Links from a flow to the mapping it pins and the schedule it joins, and from a mapping to its template.
- New Document, New Mapping from a Template, Fetch a Template into This Repository, Validate Repository, and Compare
  with Synced.

### The estate in the editor

- One drawn side bar, the web GUI's own navigation: its search, its menu, and a button that syncs a repository on the
  control plane signed in to, after a confirmation for one that holds its commit.
- Every page of the web GUI opens in a tab of the editor, in the colours of the editor's theme, and comes back after a
  restart on the page it showed.
- Preview Mapping opens a mapping's page beside its file and reads the file: its overview, its staged records with the
  documents they render to, and the properties of its template. It follows the file as it is saved.
- A flow runs from its page, with the GUI's own run form, and the run's page shows its trace as it is written.

### Sign-in, the assistant and the command line

- Sign in through the browser, Microsoft single sign-on included. The editor, its chat, the assistants you connect and
  the `sqlflow` command line share one sign-in.
- The OSDU Delivery MCP server is registered with the editor's chat, and Connect an AI Assistant registers it with
  Claude Code, Cursor or Codex.
- The `sqlflow` command line is on the path of every integrated terminal.
