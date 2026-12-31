# Changelog

All notable changes to OSDU Delivery are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- **A shared link says what it opens.** Pasted into Teams, a mail or a document, a link reads as the page and its open tab
  (`orders_ods · Runs · OSDU Delivery`), as the browser's tab and history now do, instead of `OSDU Delivery` alone; a
  link sign beside every page's title copies it, and the one in a card's heading copies a link that opens the page on that
  card, after a sign-in too ([sharing a page](sqlflow/docs/reference/guides/share-a-page.md)).
- **An address keeps the tab and the partition in view.** A page's open tab is in its address (`?tab=`), and so is the
  partition of every page read in one (`?partition=`), so a link, a reload and the workbench's own tabs come back to what
  was on screen ([what an address keeps](sqlflow/docs/reference/guides/share-a-page.md#what-an-address-keeps)).
- **The card a chat draws for a link says what the link shows:** what the page is called, and under it what it is for and what
  it is narrowed to (`Held records, matching F-12. Delivers WellLog records from dw.WellLog to OSDU, partition dev`), with no
  picture and no slogan. The page writes both into its address, so they are read by whoever is sent the link
  ([the card a chat shows](sqlflow/docs/reference/guides/share-a-page.md#the-card-a-chat-shows)).
- **A flow's `lifecycle:` decides which environments take it.** Dev, test and prod read one repository, and each now takes
  the flows that have reached its own lifecycle: `development` (or `dev`) only in dev, the new `test` in dev and test,
  `production` (or `prod`) in all of them. The rest are ignored there, with what they delivered and their ledgers kept.
  The environment's name says its lifecycle, and `ControlPlane:Environments:Lifecycle` (`lifecycle` in the Terraform and
  Bicep `environments`) says it for any other name
  ([which flows an environment takes](sqlflow/docs/reference/concepts/environments.md#which-flows-an-environment-takes),
  [for the OSDU flows](osdu/docs/reference/flow/overview.md#the-platform-envelope)).
- **The repository's page lists the pipelines its environment ignores,** each with its lifecycle, its file and since when,
  and says why; `sqlflow db sync --lifecycle` says which flows a sync from the command line takes
  ([seeing what is ignored](sqlflow/docs/reference/concepts/environments.md#seeing-what-is-ignored),
  [sqlflow db](sqlflow/docs/reference/cli/db.md#options)).
- **The Pipelines page filters by lifecycle,** so the flows still in development, in test or in production are one pick
  away, or one link (`/pipelines?lifecycle=development`); `GET /api/v1/pipelines` and the MCP server's `list_pipelines`
  take `lifecycle` too
  ([seeing what is ignored](sqlflow/docs/reference/concepts/environments.md#seeing-what-is-ignored)).
- **The explorer downloads a dataset's file and a well log's curves.** A value that names a dataset of one file has a
  download beside it, which opens the file straight from the platform's storage, and a record with curves in the Wellbore
  DDMS downloads those of the version in view as one Parquet file. Whoever may use the explorer may download, with their
  own rights where OSDU is read that way, and the control plane's log says who was given which
  ([downloading files and curves](osdu/docs/reference/concepts/explorer-downloads.md)).
- **The explorer's filter checks several values in a list.** Each value the editor lists under a property has a box to
  check, and a second value checked makes the condition **is one of** (**is none of** from **is not**), with no change of
  condition first; typing narrows the list without dropping what is checked, so values found by several searches are
  checked together. The values checked and the conditions over the grid are drawn in the accent colour, so a filter in
  force is hard to miss ([conditions and properties](osdu/docs/reference/concepts/explorer.md#conditions-and-properties)).
- **A key that does nothing says so.** `sqlflow validate` and every run of a landing or ingestion flow warn about a key its
  loader reads past, misspelled or under the wrong section, with its line and what was probably meant, about an option under
  a landing flow's `source.options` its reader does not read or whose value it cannot (`maxRows: ten`, `header: yes`), and
  about the skip flags a history ignores. Such a key did
  nothing and said nothing; a delivery flow's own documents refuse one already
  ([loading and error contract](sqlflow/docs/reference/flow/overview.md#loading-and-error-contract),
  [source.options](sqlflow/docs/reference/flow/source.md#sourceoptions)).
- **A run warns when an incremental source fell below its watermark,** as a source table recreated with its ids counting
  from the start again does: it read as one with nothing new, on every run
  ([a source that fell below the watermark](sqlflow/docs/reference/flow/ing-schema-incremental.md#a-source-that-fell-below-the-watermark)).
- **A redirect can be read from the entry for the alias a record was found by.** `$redirect: { $entry: ..., $to: ... }`
  on a `$cache` node or a lookup reads, among the entries of a list the record found holds (a curve type's
  `NameAliasRedirect`, beside its aliases), the one for the alias the findBy line found it by, all in one entry and
  matched as a findBy line matches, and uses the record holding the alias it names, which may be the same record under
  another alias; the alias named is looked up among that record's entries in turn. Entries for other aliases change
  nothing, a record found by the name alone chooses none, and two entries for one alias, an alias no record holds or
  several hold, or a circle hold the record. What each record's entries named for the alias is recorded, so a refresh that
  adds, changes or removes the entry for it tags exactly the records built from it, and the preflight reads every entry of
  the version: targets that lead nowhere, entries for an alias their record does not hold, a mistyped list or field. A
  curve type that keeps its redirects needs no table of alias rows and no `$coalesce` fallback. The cache page's
  **Deliveries** lists a change to an entry by the alias it is for and what it named before and names now
  ([redirecting by an entry of a list](osdu/docs/reference/flow/mapping-lookups-redirect-entry.md); the guide
  [consolidating aliases](osdu/docs/reference/guides/consolidating-aliases.md) sets it up from end to end).
- **A redirect can change what belongs with the value.** `$alsoSet: { CurveID: RedirectCurveID }` beside that `$redirect`
  gives other properties of the same item what the entry followed holds, so a curve read as another one can take its name
  too; a property keeps its own value where no entry is followed or the entry says none. A curve renamed so has its column
  renamed in the log's bulk data as it is sent, the files left as they are, and a name changed in the reference data sends
  the record and its bulk data together. The mapping's overview, the record's preview and the ledger show the old name and
  the new one ([changing what belongs with the
  value](osdu/docs/reference/flow/mapping-lookups-redirect-entry.md#changing-what-belongs-with-the-value), [curves a
  redirect renames](osdu/docs/reference/guides/bulk-data.md#curves-a-redirect-renames)).
- **A dimension looks values up in a dataset its record holds.** `lookups` on a dimension, and under its `elements`, find
  one item of an array of objects the record holds (`in: data.ExtensionProperties.CurveTypes`) by `findBy` lines, as a
  mapping's findBy lines find a cached record: in one item, by tiers, a reference met by its code, several items giving
  none, and `redirect` followed in the dataset. An attribute or an element field reads it with `{ lookup, read }`, and
  `fetchRecords: true` reads the records whole from storage (`source.recordQueryPath`), since the index leaves
  `data.ExtensionProperties` out. How each value was found, or why none was, is kept beside it and shown on the Table and
  Keys tabs ([dimension lookups](osdu/docs/reference/flow/dimension-lookups.md)).
- **A table type's rows can carry values of the OSDU records they name.** `attributes` on a table type
  (`LogCurveTypeID: { cache: LogCurveType.id, findBy: Code = key }`) gives each row, as it is captured, the id and any field
  of the record of another type of the partition's cache its own columns find, so a table that names curve types by their
  codes, one row per alias, gives a mapping the curve type's id in the partition, and a `$redirect` on its alias columns
  is followed to the row whose values are written. A version that moves that type reads the table again at once, whichever
  refresh or pipeline step wrote it, and the preflight warns of a row naming the record to redirect to by some of a line's
  fields only ([table attributes](osdu/docs/reference/flow/cache-table-attributes.md),
  [a table of alias rows](osdu/docs/reference/flow/mapping-lookups-redirect.md#a-table-of-alias-rows)).
- **A record a lookup finds can name another to use in its place.** `$redirect` on a `$cache` node or a lookup reads
  the record to use from fields of the record found, which its cache flow captures (a lookup table's columns, or an OSDU
  record's extension properties), by one field (`Code = RedirectTo`) or by the several its key is made of
  (`name = nameRedirect and type = typeRedirect`). A record redirected again is followed to the last; one that names a
  record the cache does not hold, several, or a circle holds the record. Every step is recorded, so a cache refresh that
  adds, changes or removes a redirect tags the records built from it. A mapping's **Overview** draws a redirect as a loop on
  the lookup's dot and a `redirect` mark on its line, and a property's panel shows what is followed
  ([redirecting a record](osdu/docs/reference/flow/mapping-lookups-redirect.md)).
- **One approval lets a large removal of source rows through.** When a source loses many rows at once on purpose, the
  ingestion flow's key match holds them and so does a removal's guard; **Approve removals (N)** on the delivery flow's
  Delivery tab (beside **Release blocked**) or its Deletions tab, or **Approve** on the removal's page or the ingestion
  run's page, says what it runs and then runs the ingestion flow again letting through
  exactly the rows shown, followed by each removal that reads those rows' marks, with the keys it already held, as one run
  group under your name (`GET` and `POST /api/v1/runs/{runId}/key-match-approval`). If the source lost more in between,
  nothing more is let through and you are asked again; rows a run already marked are let through the removal alone
  ([approving the rows a key match held](osdu/docs/reference/flow/removal-marks.md#approving-the-rows-a-key-match-held)).
- **Removals OSDU refuses are counted, and a person can leave them in OSDU.** When OSDU refuses the flow's credentials the
  removal of a record they do not own (403), the deletion is `refused`, counted on the run and the flow, and tried again
  every run; **Leave in OSDU (N)** beside **Release blocked** (or `POST /api/v1/delivery/flows/{pipelineId}/leave-in-osdu`,
  `sqlflow records leave-in-osdu`) marks them done in the ledger and keeps the records out of every delivery, asking nothing
  of OSDU ([when OSDU refuses a removal](osdu/docs/reference/flow/removal-refused.md)).
- **Any record can be left in OSDU, and a ledger deleted without touching OSDU.** **Remove** offers **Leave in OSDU** for
  any records (it was **Leave as it is**, for records removed already): nothing is asked of OSDU, the ledger marks them
  removed, a removal waiting on them is done, and no run sends them again unless their row changes; with **Delete from the
  ledger** they are forgotten too, never asking for their row again. A record whose removal OSDU refused offers it on its
  page, and the page says what a removal's last try came to. **Delete ledger** offers **Leave every record in OSDU**
  (`leaveInOsdu`). This ends the loop of a record OSDU refuses the flow, held, released and refused again
  (`POST /api/v1/delivery/flows/{pipelineId}/records/leave-in-osdu`, `sqlflow records leave-in-osdu --key`;
  [leaving any record in OSDU](osdu/docs/reference/flow/removal-refused.md#leaving-any-record-in-osdu)).
- **A delivery flow's card and tabs say what its removals wait on.** Rows a key match held and keys a removal's guard
  held lead the card's verdict (or sit under failed and held records) and lead to the flow, whose Delivery tab counts them
  beside its held records and whose Deletions tab says them first; a removal run that found nothing because the key match
  held the rows shows its marks withheld under **Found**. The flow counts carry them as `removals`
  ([the Delivery page](osdu/docs/reference/concepts/gui-ledger.md#delivery)).
- **A run keeps what its key match came to.** The catalog keeps every run's key match on its row, an ingestion run's
  included, and the run's page, `GET /api/v1/runs/{runId}` (`matchKeysJson`) and `sqlflow runs show` say it
  ([the key match's threshold](sqlflow/docs/reference/flow/ing-match-keys-threshold.md)).
- **A run can bound the rows its key match marks.** `matchKeysThresholdRows` (Run settings: **Key match, rows at most**,
  `POST /api/v1/runs`, `--match-keys-threshold-rows` on `sqlflow run` and `sqlflow trigger`) withholds the action when
  more rows would be marked or deleted, whatever their share, and is kept on the run beside who gave it
  ([the key match's threshold](sqlflow/docs/reference/flow/ing-match-keys-threshold.md#a-runs-own-threshold)).
- **A mapping's `$required` takes a condition.** `$required: log_source = "COMPOSITE"`, or a nested `iif(...)` for several
  branches, makes a node required only for the rows the condition holds for, read against the row the node reads (under
  a `$forEach`, the child row, and the record's row as `$dataset.<column>`); other rows go without the value, and a held
  record's reason names the condition (`..., and the entry is required where log_source = "COMPOSITE"`). It goes on
  value nodes, `$lookup`, `$coalesce` and `$forEach`, restricts only where it holds beside `$restrictWhenMissing`, and
  is shown in the outline, the shape and the mapping builder; `true` and `false` render as before. See
  [required where a condition holds](osdu/docs/reference/flow/mapping-values.md#required-where-a-condition-holds).
- **An ingestion run can give its key match a threshold of its own.** A key match withholds its marks when more of the
  table would be marked than `matchKeys.thresholdPercent` allows (20% by default); one run of the flow now takes
  `matchKeysThresholdPercent` (0 to 100) in place of it, from the Trigger run dialog's Run settings (**Key match
  threshold, %**, beside the flow's value), `POST /api/v1/runs` or `--match-keys-threshold` on `sqlflow run` and `sqlflow
  trigger`. Schedules keep the flow's threshold, the run keeps who gave it, an AI client is refused it, and a source read
  that lands no key is still withheld
  ([the key match's threshold](sqlflow/docs/reference/flow/ing-match-keys-threshold.md)).
- **A removal of the marks alone says when the key match withheld them.** A removal flow that reads only the record
  table's deleted marks found nothing when the ingestion flow's key match had withheld them, and said nothing. It now
  reads the note the key match leaves on the table, warns, and its run, the Removals tab, `sqlflow removal runs` and the
  MCP server's `delivery_removals` name the key match's run, how many marks it withheld and how to let them through
  (`MarksWithheld` and `KeyMatchNote` on `osdu.RemovalRun`)
  ([when the key match withheld its marks](osdu/docs/reference/flow/removal-marks.md#when-the-key-match-withheld-its-marks)).
- **Every sign-in and access change is kept in an access audit.** Sign-ins (by password, Entra ID, the bootstrap
  secret or a device, succeeded, refused or locked out), personal access tokens, device approvals, every user and role
  change, the configured node credential and external trigger exchanges are recorded with who, to what, how and from
  where; an admin reads them on Admin > Access audit or at `GET /api/v1/access-audit`, and they are removed after
  `ControlPlane:AccessAudit:RetentionDays` (400) ([Access audit](sqlflow/docs/reference/concepts/access-audit.md)).
- **An Azure estate keeps audit logs, and can run on private networks.** The vault, the landing storage, the SQL server
  (auditing every sign-in and every `UPDATE` and `DELETE` on the ledger) and AI Foundry send their audit logs to Log
  Analytics for `log_analytics_retention_in_days`, deleted secrets and files are kept, and `private_networking` (off by
  default) reaches them over private endpoints with their public access off
  ([Securing an Azure estate](osdu/docs/reference/guides/estate-security.md)).
- **CI checks what ships.** CodeQL analyses the C#, TypeScript and Rust, Dependency review fails a pull request that brings
  a high or critical advisory, Container images scans each image with Trivy and keeps a CycloneDX SBOM of it, the base
  images are pinned by digest and kept current by Dependabot, and every workflow action is pinned by commit
  ([CONTRIBUTING](CONTRIBUTING.md#dependencies)).
- **A removal flow's run can change its guard for itself.** A removal that finds more than its guard allows (20% of the
  keys it compares by default) waits for an approval of the count; to let a large removal through without editing the
  flow, a `remove` or `plan` run takes `guardPercent` (0 to 100) and `guardRecords` in its payload, the Trigger run
  dialog's Run settings send them, and a schedule's runs keep the flow's `guard`. Such a run also approves the keys
  earlier runs held when everything fits under its guard, and the ledger keeps who gave it on the run and each key it let
  through (`ApprovedBy`). An empty read of the source's keys is held whatever the guard
  ([a run's own guard](osdu/docs/reference/flow/removal-guard.md#a-runs-own-guard)).
- **A flow keeps the procedures, functions and views it calls in its repository.** A file flow, an ingestion flow
  and a stored-procedure flow take `sqlModules:`, a list of `.sql` files beside the document, each one procedure,
  function or view (as SQL Server Management Studio scripts it, without its `USE`). Every run keeps them on the
  flow's own target: created when missing, replaced with `CREATE OR ALTER` when the database holds another definition
  (the replaced one kept in the run's SQL trace, with a warning), left alone when it holds this one, so nothing is
  created by hand when a flow moves from test to production. `validate` checks the files, lineage reads them, and
  editing one changes the flow ([SQL modules](sqlflow/docs/reference/flow/sql-modules.md)).
- **OSDU can be read with each person's own rights.** With `Osdu:UserRights:Enabled` on, the explorer, its builders'
  previews and a record's OSDU tab read OSDU with a token Microsoft Entra gives the GUI for the person signed in, so each
  person sees what their own entitlements let them see; writes, operator actions, runs and schedules keep the
  partition's client. The GUI asks Microsoft for the token silently and offers **Sign in to read OSDU** when Microsoft
  needs the person, and every refusal says why. Off by default: the Terraform (`osdu_user_rights`) and Bicep
  (`osduUserRights`) list ADME's `access_as_user` permission on the sign-in registration, optionally with consent, before
  the switch is turned on ([reading OSDU with your own rights](osdu/docs/reference/concepts/user-rights.md)).
- **A verify reads a record's content back and names what differs from what was sent.** A verify compared versions only,
  so a record OSDU held at the version a delivery made but not as it was sent passed. With `content` in its payload
  (`sqlflow run <flow> --operation verify --payload '{"content":true}'`), and always from a record's **Verify** in the GUI,
  it reads back each record's document, compared path by path with what was delivered, and what its route delivered
  beside it: a Wellbore DDMS log's bulk data, RAFS's content tables, a Seismic Store dataset's objects (downloaded with
  the service's read credential) and an ETP object with its arrays, each compared with a digest its delivery recorded. A
  record whose content differs is `drifted`; the ledger keeps what was compared and what differs, never a value
  (`osdu.Record.LastVerifyDetail`), shown by `sqlflow records show`, the API's `lastVerifyDetail` and the GUI's verify
  badge ([content verification](osdu/docs/reference/concepts/content-verification.md)).
- **A flow's Issues tab lists what a check finds wrong with records it delivered anyway.** In the default
  `validation.mode: report` a delivery sends a record that breaks its schema, and an assertion that reports lets its record
  through, so the Issues tab, which listed only blocked records, missed what a mapping's data check finds. The ledger now
  keeps what the last check of each record's document found, by issue (`osdu.RecordFinding`), and the tab has a
  **Findings** view beside **Blocked**: each rule of the schema broken and each assertion failed, with the property, the
  rule, how many records and samples, beside the records restricted until complete by what they miss; the Records tab
  narrows to one (`?finding=`). Records checked before are read from their attempts in the background.
  `GET /flows/{pipelineId}/findings`, `sqlflow records findings`, `records list --finding` and the MCP server's
  `delivery_flow_issues` with `findings=true` answer it ([findings](osdu/docs/reference/concepts/record-lifecycle.md#findings)).
- **A flow's Issues tab runs the mapping's check of its rows.** A **Check** view beside **Blocked** and **Findings** runs the
  dry run of the mapping's **Properties** on the flow's own rows, each attribute with the rows that fail it, why and the
  source values behind them, and a finding's panel says where it comes from, with **Check it now**, which opens the check
  at its attribute ([the GUI](osdu/docs/reference/concepts/gui.md)). `GET /flows/{pipelineId}/interfaces` names each
  interface's synced mapping (`mappingId`).
- **A lookup can match case.** `$caseSensitive: true` on a `$cache` node found by `$findBy`, on a `lookups` entry or on a
  `$search` node finds a record only by the value as written, never again once case is ignored, so keys that differ only
  by case (`GR` and `gr`) stay two records and a third spelling (`Gr`) finds neither; `caseSensitive: true` beside a
  `replace` does the same for its table, written or read from the cache. It is off by default, so a mapping that does not
  name it matches as before, and a record found so is tagged `unmatched` when a refresh changes no more than the case of
  the value it was found by. The mapping builder has a **Match case** switch for each
  ([case-sensitive lookups](osdu/docs/reference/flow/mapping-lookups-case.md)).
- **VS Code marks what a run would refuse a document for, on the line it is about, as you type.** The loader that a run
  and `sqlflow validate` use reads each open file through the command line the extension carries, and its finding is
  underlined on the node it names: `$restrictWhenMissing` with no `restrictedAccess` on that setting, a rule broken
  (`parallelism.recordsAtOnce must be at least 1.`) on its key, a mapping a flow pins that is not there on `mapping`.
  The language engine also marks a value of the wrong kind for its key and a key written twice in a block.
  `sqlflow validate --stdio` answers an editor for each document it sends
  ([what the editor marks](osdu/docs/reference/guides/vscode-problems.md),
  [validate](sqlflow/docs/reference/cli/validate.md#checking-documents-for-an-editor)).
- **A mapping's page in VS Code renders staged rows with the file you are editing.** Staged records and the Overview's
  rendered record render a row with the editor's text in place of the synced mapping, the rest of the estate as synced
  from main, so a mapping is validated against real rows before it is committed; nothing is written or sent.
  `POST /flows/{pipelineId}/preview` takes it as `workingCopy`
  ([previewing a mapping](osdu/docs/reference/guides/vscode.md#previewing-a-mapping)).
- **A preview says when a record would go out restricted until complete.** Staged records, the Overview's rendered
  record and a record's Render tab name the access restriction and the values the record goes without, in the words of a
  delivered record's page; the API answers it as the document's `restriction`
  ([finding what is missing](osdu/docs/reference/flow/mapping-restricted-access.md#finding-what-is-missing)).
- **Every column keeps its type history, and a run that succeeded with warnings shows it.** Each change to an existing
  column's type a run reports is kept with its tier and outcome: a run's page lists them (opening one shows why, the
  values that refused it and the steps to make it by hand), a pipeline's page shows the ones its latest run left for an
  operator, and a change a run made sets the column's type in the catalog at once. `GET /api/v1/runs/{runId}/type-changes`
  and `GET /api/v1/schema-changes/columns?objectKey=&column=` answer them. A run counts its warnings (`warningCount`),
  so one that succeeded with warnings keeps the status succeeded and wears the warning tone wherever a run's status
  shows ([column type history](sqlflow/docs/reference/concepts/column-type-history.md)).
- **Changing the type of a column an ingestion target already has.** Declare the type in the pre flow and the next runs
  take the column to it in the pre view and in the ingestion target, with no hand-written SQL and no reload: a widening
  automatically (one that rewrites the table with `schema.allowTableRewrite`), a checked conversion such as text to a
  date with the new `schema.convertTypes` after a check that every stored value converts, and a key column or a lossy
  change refused with the manual steps. The table keeps every row, its `RecId` and its system dates; values that do not
  convert refuse the change with a count and a sample until the pre flow maps them and a full-load run re-renders them
  ([Column type changes](sqlflow/docs/reference/concepts/column-type-changes.md)).
- **Schema history without a snapshot flow.** Each sync, and each schema registration run, records a table or view whose
  columns it read differently from the time before, with every column added, dropped, or changed in type, nullability or
  place. `GET /api/v1/schema-changes` returns each change's `origin` (`Sync` or `Snapshot`), its `objectKey` and its
  `columns`, filters by `objectKey` and finds a change by a column it moved; the comparison of a sync change sets the
  table's columns before the window against now; **Schema changes** lists the moved columns, and the MCP server's
  `database_schema_changes` and `database_object_compare` describe both origins
  ([schema history](sqlflow/docs/reference/concepts/schema-history.md)).
- **What new files in a drop zone carry.** `POST /api/v1/pipelines/{id}/source-columns` queues a scan that reads the
  header of each of the newest files a file flow's source matches, without loading a row, and sets their columns against
  the table the flow loads into: the columns new to it, its columns no file carries, and the ones asked about, file by
  file. A node reads them from the flow's own YAML with the values its runs are supplied with, so a location such as
  `${env:LANDING_URL}/wells` resolves as it does in a run. The MCP server's `source_columns` queues it and answers with
  the result ([scanning a flow's source](sqlflow/docs/reference/concepts/file-discovery-and-lifecycle.md#scanning-a-flows-source)).
- **The type a column's values convert to, with the counts behind it.** The compute operation `inferColumnTypes` (the MCP
  server's `infer_column_types`) profiles a table's columns on a node with the engine's own type inference, and
  `sqlflow infer` prints the same counts: how many values convert to each type, the widest scale and the longest value,
  never a value ([type inference](sqlflow/docs/reference/concepts/type-inference.md#profiling-a-table-on-request)).
- **The type a delivery flow's source column should have.** `GET /api/v1/delivery/flows/{pipelineId}/column-types` (the
  MCP server's `delivery_column_types`) sets each column the flow's mapping reads beside the OSDU properties it fills,
  with its catalog type, the type its pre flow declares and the one its last run detected, the type to declare and
  whether the render would hold its records; asked to profile, the MCP tool adds the column's value counts
  ([column types](osdu/docs/reference/concepts/column-types.md)).
- **Every delivery flow's counts in one call.** `GET /api/v1/delivery/flows/stats?partition=` answers each flow's counts
  as a whole and in the partition named, and says why for a flow that cannot be counted; the Delivery page and the home
  page read it in place of a call or two per flow. A flow whose document does not parse shows **Not counted** with why on
  its card, first among the flows that need someone, and the home page counts the rest and says how many it left out,
  where both used to wait on that flow forever ([the delivery API](osdu/docs/reference/concepts/api.md#flows-and-records)).
- **A report on moving to another version of a kind, read against the mappings that would move.** Compare versions on
  the Templates page's Browse OSDU tab weighs every change against what the synced mappings of the kind write: a change
  is significant when it asks something of one (it breaks what the mapping writes, requires what it may leave out, or
  deprecates what it writes, as OSDU marks a deprecation), minor when it touches what one writes and asks nothing, and
  not in use when no synced mapping writes what it changes. The sheet lists the significant changes first and folds
  away the rest. Its **Report** copies as Markdown or saves as an HTML page, Markdown or JSON: which changes are
  significant, and for each mapping what it has to change, what it writes that is deprecated (with what replaces it) or
  changed without breaking it, and what it may now fill, each with the line of its document and how it fills the
  property. `GET /api/v1/delivery/templates/osdu/compare` carries each change's weight and the mappings that use it,
  `GET /api/v1/delivery/templates/osdu/compare/report` serves the report (`format` `html`, `md` or `json`), and the MCP
  server's `delivery_osdu_schema_compare` returns it ([comparing template
  versions](osdu/docs/reference/concepts/template-versions.md#the-report)).
- **The lineage graph shows what moved.** **What moved** in the graph's bar turns the graph into a view of what happened
  on it: every card leads with what its node did in the day looked at (the files that arrived, the rows a flow read and
  changed, what landed in a table, the records a delivery flow delivered) and charts it over the window, and every line
  is inked and weighed by what it carried, so a delivery is followed from where it enters to where it stopped. The line
  under the bar names the day looked at, between the arrows that step it, and nothing stands under the canvas. A
  selected node's panel holds that node's own days, each with what it moved (a click looks at that day), and its runs
  that day with their errors and files beside its verdict. A row on the Data streams board opens its flow's trace this
  way; `GET /api/v1/datastreams/activity` and `/activity/fires` answer the same ([following data on the lineage
  graph](sqlflow/docs/reference/guides/follow-a-data-stream.md)).
- **Every row of a dimension's table says how fresh it is.** `osdu.dim_<dimension>` carries SQLFlow's audit columns,
  `InsertedDate_DW` (when a build first wrote the row) and `UpdatedDate_DW` (when a build last changed it), in UTC; a build
  that finds a row as it was leaves both, so a reader takes what changed since a time by `UpdatedDate_DW`. A table built
  before gets them on its next build, its rows taking that build's time. The dimension's Table tab shows both, `sqlflow
  dimensions table` and the table export carry them, and a view can name them
  ([the dimension's table](osdu/docs/reference/flow/dimension-table.md)).
- **Environments in the VS Code extension.** Save the control planes you work against (dev, test, prod) with a name
  and a stage, and switch between them from the side bar: the sign-in kept for each comes with it, production asks
  first, and the environment in use shows in green, orange or red across the side bar, on every page and in the status
  bar. Adding one is a form in the side bar that checks the address answers and picks the stage from the name
  ([environments in the extension](osdu/docs/reference/guides/vscode-environments.md)).
- **Every delivery says why it was sent.** A delivered attempt keeps every input that moved since the version the ledger
  holds (the source row, a child or lookup row, the mapping with its old and new fingerprint and estate commit, the
  template, the parameters, an enrichment, the cache and the changes that reached the record, a request and who made it,
  drift, a change key, the payload) and the paths of the document that changed, never their values. The record's timeline
  titles each **Delivered** row with it (`Delivered: mapping WellLog@1.4.0 changed (852db64); acl.viewers changed`), a
  submission counts its deliveries by what sent them, and `sqlflow records show`, the attempts and submission routes and
  the MCP server's `delivery_record` and `delivery_submissions` return it; a delivery made before says its reason was not
  recorded ([delivery reasons](osdu/docs/reference/concepts/delivery-reasons.md)).
- **What sent a run's or a submission's records opens them, and a record says why it was not sent.** A submission's
  counts by cause, a run's **Delivered for** on its page and the hover over a run's **Delivered** count on a flow's
  **Runs** tab each open the flow's Records tab narrowed to the records sent for that cause (`?trigger=`, the records
  listing's `trigger`, the MCP server's `delivery_flow_records`); `GET /delivery/runs/lookup` and `delivery_run` count a
  run's deliveries by cause. A record's header says why its last delivery was sent. A record rendered because its mapping,
  the cache, a request or a row it reads moved, and found rendering what OSDU already holds, gets a **Nothing to send**
  entry naming what moved ([when nothing is sent](osdu/docs/reference/concepts/delivery-reasons.md#when-nothing-is-sent)).
- **A `$findAll` line compares two fields of the same row.** `GroupName contains CountryName` keeps the rows whose text
  under the first field holds their text under the second, by letters and digits alone and ignoring case, so a rule such
  as "a country group's name says its country" holds for every country without naming one. A renamed group or a
  corrected name redelivers the records built from it, and the mapping builder writes the line too
  ([$findAll](osdu/docs/reference/flow/mapping-lookups-find-all.md#the-lines)).
- **A delivery flow's runs lead to the records they touched.** Each run on a delivery flow's **Runs** tab, and on the
  runs board filtered to delivery flows, has a **Records** icon that opens the flow's Records tab narrowed to the records
  the run delivered, held, failed, passed over or removed; **Records of this run** on a run's page opens them in the
  interface and partition the run worked in ([a delivery flow's page](osdu/docs/reference/concepts/gui.md#a-delivery-flows-page)).
- **Switch between dev, test and prod from the title bar.** Each deployment's configuration names the environment it is
  and lists every one with the address of its GUI (Terraform's `environments`, Bicep's `environments`, a comment to
  uncomment in the Radix configuration, or `ControlPlane__Environments__*` anywhere else). The title bar then says which
  environment you are in, and its **Environment** menu opens another one's GUI, where it signs you in
  ([Environments](sqlflow/docs/reference/concepts/environments.md)). The setting never stops a deployment: left out,
  nothing changes, and a mistake in it is left out of the title bar and logged when the control plane starts
  ([a mistake in the setting](sqlflow/docs/reference/concepts/environments.md#a-mistake-in-the-setting)). Partitions of
  one deployment are not a substitute: they keep a run's data apart, not people, agents or an untested mapping
  ([partitions or environments](osdu/docs/reference/concepts/partitions.md#partitions-or-environments)).
- **The command line has a current control plane.** `sqlflow login` makes the control plane it signs in to the current
  one, so does signing in through the VS Code extension or switching its control plane, and `sqlflow use <url>` names it;
  any shell or script then reaches it with no `--url`, with several control planes signed in to. `--url`, `SQLFLOW_URL` and
  a repository's `.sqlflow/env` still come first, and `sqlflow use` alone says which control plane a command reaches and
  why ([signing in](sqlflow/docs/reference/cli/control-plane.md#signing-in)).
- **Signing in to the VS Code extension gives your other tools the command line and the server.** `sqlflow` and the MCP
  server go to `~/.sqlflow/bin`, at the end of your own PATH, so a Copilot or Claude Code session, a terminal of your own
  and a script run `sqlflow` signed in as you; and the server is registered with Claude Code for all its sessions. The
  extension says what it changed, with **Undo**, and two commands do and undo it
  ([your other tools](osdu/docs/reference/guides/vscode.md#your-other-tools)).
- **Reports: read-only queries over the data, shown as figures, charts and tables.** A report (`flowType: rpt`) is a
  document in a repository that names a connection and declares queries that only read; the new **Reports** page lists
  them, and a report's own page runs its queries when it is opened and shows each answer as figures, ranked bars,
  columns, a line, a share of a whole, a matrix or a table, with the report's parameters as its filters, kept in view
  in a one-line header, and a click on a bar setting one (the staging area narrowed to one log source, say): the tile
  that sets a filter names it, and a tile it does not narrow says so. Each query runs on a worker as one
  read-only `SELECT` in a transaction that is always rolled back, taking nothing from the page but typed values; a
  report is never run as a flow, and an assistant run can neither run one nor read its answers
  ([report](sqlflow/docs/reference/flow/rpt.md), [report views](sqlflow/docs/reference/flow/rpt-views.md),
  [how a report runs](sqlflow/docs/reference/concepts/reports.md),
  [writing a report](sqlflow/docs/reference/guides/write-a-report.md)). The VS Code extension lists and opens them
  as well ([the extension](osdu/docs/reference/guides/vscode.md)).
- **Lineage can be followed past the estate, into the steps other systems run.** A lineage description
  (`flowType: lin`) says what a step on another platform reads and writes: the job that fills a drop-off zone, the
  notebook before it, a report that reads a table afterwards. Descriptions chain by the objects they name, reach the
  estate by naming the flow that reads or writes an object (`feeds`, `fedBy`), carry prose `context` on what happens
  to the data, and may map columns from source to target. A description is metadata only: it is never run, it is in
  no wave, and lineage, waves, dependencies and the lists of pipelines are what they were without it. It is shown when
  asked for: **Described steps** on the lineage graph, `described=true` on the lineage API, `sqlflow lineage`'s
  `described lineage:` summary, and the assistant's `object_lineage(described: true)`, `list_lineage_descriptions`
  and `column_mapping`. The editor checks and completes the document like any flow
  ([lineage description](sqlflow/docs/reference/flow/lin.md),
  [column mappings](sqlflow/docs/reference/flow/lin-columns.md),
  [described lineage](sqlflow/docs/reference/concepts/described-lineage.md),
  [describing a step another system runs](sqlflow/docs/reference/guides/describe-an-upstream-step.md)).
- **The assistant traces a column back to its source, and says what is missing.** **Explain its lineage** on a column
  asks the assistant where the value comes from and what happens to it on the way: on a mapping's Overview (a column
  of a table on the canvas, its Details, and the lines of the YAML that read it) and on an object's column list. The
  assistant follows the one column through the flows and the lineage descriptions (`trace_column`,
  `GET /api/v1/lineage/objects/column-trace`), says of each step whether a description states it, the flow declares
  it, or the column is only assumed to keep its name, and reports as missing whatever the lineage does not record:
  with no lineage description before a landed file, the answer is that this information is missing
  ([column trace](sqlflow/docs/reference/concepts/column-trace.md),
  [mapping overview](osdu/docs/reference/concepts/mapping-overview.md)).
- **A dimension build's trace says what its write is doing.** Each step of the write (deleting what earlier builds
  removed, merging, writing the table) logs when it starts and ends with its counts and how long it took; a wait for
  another build's write lock is logged with how long it waited; and a step still running after a minute logs again, at
  doubling intervals up to ten minutes, with what its statement is doing as the database reports it, a lock it waits for
  among it. The build's notes on the Dimensions page end with the same timings (`Written in ...`)
  ([what the trace says of a write](osdu/docs/reference/flow/dimension-build.md#what-the-trace-says-of-a-write)).
- **What a flow no repository declares left behind can be deleted.** **Delete** on a row of Orphaned ledgers, or **Delete
  what they left behind** for a selection, deletes the orphaned ledgers no flow is to take over, in one partition, once
  the partition is typed back. The dialog first lists what each holds and what stays and why: nothing is asked of OSDU,
  and a ledger that is the only record of something in OSDU (a delivery record OSDU may still hold, an inventory's
  removal) is refused. Each deletion is in the ledger's audit trail as `delete-orphaned-ledger`
  (`POST /api/v1/delivery/ledgers/orphaned/delete`, `/delete/preview`;
  [deleting what a missing document left behind](osdu/docs/reference/concepts/renaming-a-pipeline.md#deleting-what-a-missing-document-left-behind)).
- **The explorer builds a cached type as it builds a dimension.** **Build**, in the explorer's header, takes the place of
  **Build a dimension** and offers both: a dimension, or a cached type, the item a cache flow lists under `types:`. The
  cache builder docks beside the records and tells the type in steps (the records, what is kept of each, the attributes
  read through the records they link to, how they are read, the type a mapping reads). The **+** beside a record's value
  follows what is being built: **Keep in the cache** in a record of the type, **Add as an attribute** in a record a link
  led to, where a dimension offers its key, its name and its columns. The head of a docked builder switches to the other
  thing, from the same records. The draft is read back by the loader a cache flow is read by and compared with the
  catalog's cache flows, which fill one type of a name together; **Preview** reads the first 25 records as a refresh
  would cache them (`POST /api/v1/delivery/explorer/cache/compose`, `/cache/preview`). **Write the flow file** asks the
  assistant for the whole cache flow file: `delivery_flow_file` takes `flowType: cache`, reading the estate's cache flows
  (`GET /api/v1/delivery/cache/flow-patterns`) and checking a whole document
  (`POST /api/v1/delivery/cache/flow-check`)
  ([the cache builder](osdu/docs/reference/concepts/explorer-cache-builder.md),
  [writing a cache flow file](osdu/docs/reference/guides/cache-flow-file.md)).
- **The dimension builder's Write the flow file has the assistant write the whole dimension flow.** The builder wrote only
  the item a flow lists under `dimensions:`. Beside **Copy the YAML**, **Write the flow file** asks the assistant for the
  whole file holding it: modelled on the estate's dimension flows (their source, auth, partitions, parameters and
  schedule, as written), its tables kept in the database the estate's flows write their data to rather than the
  catalog's, and checked before it is shown. The conversation opens in the assistant's panel, which slides in over the
  records, wide and resizable, and leaves the builder in view. The
  assistant's new `delivery_flow_file` tool reads the patterns (`GET /api/v1/delivery/dimensions/flow-patterns`)
  and checks a whole document by the loader, its templates, the tables other flows write, the registry's partitions and
  the target (`POST /api/v1/delivery/dimensions/flow-check`); both are open to an assistant run
  ([writing a dimension flow file](osdu/docs/reference/guides/dimension-flow-file.md)).
- **Compute usage: how long the nodes worked, and which team it is charged to.** Every run attempt and compute task a
  node does is measured on the node, from the moment it is handed the work until it reports the outcome, and written with
  its wall-clock time, the node's cores and slots and the compute units that comes to (one compute unit is one core held
  for one hour). **Admin > Compute usage** shows a period's units a day and divides them over teams, repositories,
  project folders and flows, opens the work behind any share, and downloads the division as CSV
  (`GET /api/v1/delivery/compute-usage`, `/compute-usage/work`, `/compute-usage/teams`, an admin's). It is a measurement
  only: no price, limit or licence comes with it ([compute usage](osdu/docs/reference/concepts/compute-usage.md)).
- **A repository document names its team.** `team:` in `osdu-delivery.yaml` says who the flows under it belong to, of
  every kind; the nearest document above a flow wins, each sync records it, and the work that ends after the sync is
  charged to it ([the team](osdu/docs/reference/flow/repository.md#the-team)).
- **Maintenance lists the node work.** **Node work, piece by piece** (`osdu.compute-work`) takes a retention like the
  other optional areas; its cleanup adds each removed piece of work to the total of its day, team and flow first, so no
  usage is lost with it
  ([what may be removed](osdu/docs/reference/concepts/storage-and-retention.md#what-may-be-removed-and-what-it-costs)).
- **The explorer lists every type the partition holds, its own custom ones among them.** The type list was the search
  service's groups of `kind`, at most 1,000 and the largest first, so a partition's own kinds, and any kind with no record
  the connection may read, were missing. It is now completed from the partition's Schema service (every status and scope,
  listed once and kept ten minutes, the refresh icon lists it again): a kind registered with no records is a quiet row of
  none, the kinds the groups left out are counted apart, and a type naming no group (`acme:wells:Completion:1.0.0`) sits
  in a group of its authority and source that can be picked like any other
  ([where the types come from](osdu/docs/reference/concepts/explorer.md#where-the-types-come-from)).
- **Templates, Browse OSDU, reads the partition's Schema service too.** Beside the OSDU data definitions, the partition
  in the title bar lists every schema registered there, its custom ones among them (**Custom only**), each laid out as a
  template and downloaded as a template file (`POST /api/v1/delivery/explorer/schemas`, `POST /api/v1/delivery/explorer/schema`;
  [the partition's Schema service](osdu/docs/reference/concepts/templates.md#the-partitions-schema-service)).
- **Every run says what started it.** A schedule on its own, a schedule after the schedule it chains behind (naming the
  parent fire it followed), a person or API client, an external trigger, or the command line: the runs board has a
  Started by column and filter, a run's and a run group's page say it under the title, a chained run's page lists the
  fires behind it back to the person or clock that set them off, the schedule timeline names it for each run, and
  `sqlflow runs list --started-by` and `runs show` print it
  ([what started a run](sqlflow/docs/reference/concepts/what-started-a-run.md)).
- **An admin sets how many versions a partition's cache keeps.** **Set versions kept** on the Cache page's Setup tab,
  `PUT /api/v1/delivery/cache/retention` and `sqlflow cache keep <partition> --versions <n>` take a number from 2 to 1000,
  show what it prunes first, save it for the partition and apply it at once; a purge may name one too (`versionsKept`,
  `--keep-versions`) (migration CacheVersionsKept, module version 1.71.0;
  [How many versions are kept](osdu/docs/reference/concepts/partition-cache.md#how-many-versions-are-kept)).
- **A dimension flow keeps its tables and views in another database.** `target` takes `connection`, `database` and
  `schema`, each optional; a build merges each dimension in the catalog as before, then writes its `dim_` table where the
  target says, and its views beside the tables. A table step that fails leaves the dimension written and the next build
  lays the table out whole, and a flow whose target moves leaves nothing where its tables were. The GUI, the CLI and the
  API name each table and view where it is kept (migration DimensionTableTargets, module version 1.70.0;
  [Dimension target](osdu/docs/reference/flow/dimension-target.md)).
- **An inventory names every id it lists by its record's name.** A build reads the first of `FacilityName`, `Name`,
  `ProjectName`, `Code` or a file's name each record holds, as the explorer names records, and keeps it in
  `osdu.InventoryRecord.Name` (migration InventoryRecordNames, module version 1.68.0). The Ids grid leads each row with
  the name, the lookup shows it, and the API, the CLI's `records` and `lookup` and the export carry it. Rows kept before
  take their names from the next build, which does not count them as changed ([Names](osdu/docs/reference/flow/inventory.md#names)).
- **A file flow reads a Power Apps (Microsoft Dataverse) table.** `source.type: dataverse` with the environment URL and
  the table's logical name lands the table typed from its metadata, so a column added or lengthened in Power Apps
  reaches the target through schema evolution; an incremental `watermarkColumn` (`versionnumber` or `modifiedon`) asks the
  service only for rows past the target's high-water mark, and throttling is waited out as the service asks
  ([Dataverse source](sqlflow/docs/reference/flow/source-types/dataverse.md)).
- **`sqlflow template register` registers a repository's custom schemas with a partition's Schema service.** It reads
  the connection and partition from an env file (`.sqlflow/env` by default), finds every template whose kind's authority
  is not `osdu`, shows where each stands in OSDU and what it would write, and registers or updates it in development,
  or publishes it once `publish` is typed back, reading each write back; `--dry-run` writes nothing and `--confirm
  <partition>` writes without asking ([template register](osdu/docs/reference/cli/template-register.md)).
- **The explorer's dimension builder previews the table it makes.** **Preview**, beside **Build** and **YAML**, shows the
  rows of the 100 keys most records hold, read from OSDU as a build reads them and laid out as the `dim_` table is (a row
  for each value a key collects), with the keys that make no row and what a build would refuse;
  `POST /api/v1/delivery/explorer/dimension/preview` answers it. Nothing is written
  ([the preview](osdu/docs/reference/concepts/explorer-dimension-builder.md#the-preview)).
- **The Pipelines page filters by schedule, and by a wave of its fire.** A Schedule filter beside the repo narrows the
  tree to the flows that joined a schedule, the members one fire of it runs, and `GET /api/v1/pipelines` takes
  `scheduleId` for the same list. With a schedule picked, each flow shows the wave of the fire it runs in, numbered as the
  run board numbers them, and a Wave filter narrows the tree to one wave
  ([Reading a schedule's plan](sqlflow/docs/reference/flow/schedule.md#reading-a-schedules-plan)).
- **A column or a table picked on a mapping's overview brings its YAML into view, as a property does.** The lines of each
  property, alternative and rule on the rows that read it light up, with those of the `dataset` or `parameters` block
  naming it, the column is marked where the lines name it, and the first is scrolled to; **Show in the YAML** on its menu
  opens the document there ([a mapping's overview](osdu/docs/reference/concepts/mapping-overview.md#working-with-it)).
- **The grid of a table's rows on a mapping's overview gives the T-SQL that reads the same rows in SSMS.** **SQL** in its
  heading, or **Show the SQL** on a table's menu, shows the script of a flow's table with its lookup tables joined as a
  delivery joins them, or of a cached type's records at the version shown, a column per field, so a lookup join is
  cross-checked against the cache; `GET /api/v1/delivery/cache/items/sql` writes the cache's
  ([the SQL of a table's rows](osdu/docs/reference/concepts/mapping-overview-sql.md)).
- **A delivery flow joins a lookup table into its own reads, for a lookup table too large for the cache.**
  `source.record.lookups` and `source.datasets.<name>.lookups` name a lookup table and its `join`, each column of its
  uniquely indexed key (one or several) to the column it matches, and every read becomes a LEFT OUTER JOIN in SQL Server, giving each row the lookup's columns as
  `<name>_<column>` with nothing held in memory; a run also reads the records whose lookup row moved, and the mapping
  overview marks the joined columns ([lookup tables joined into a delivery's reads](osdu/docs/reference/flow/delivery-lookups.md)).
- **A `$findBy` line finds a cached record by several fields together, joined by `and`.** `well = wellbore_name and
  mnemonic = curve_mnemonic` finds the row holding both values, so a lookup table that no one column tells apart is keyed
  by an identity column and read by its columns together; the lines are still tried in order, the builder edits such a
  line as one, and a row that comes to meet the values tags the records built without it
  ([a line of several comparisons](osdu/docs/reference/flow/mapping-lookups-composite.md)).
- **A mapping states rules on the rows it renders from beside its dataset, under `dataset.assert`, rather than on a
  property they are not about.** A rule judges a column of each row, how many child rows a record has, or that no two
  rows share some values, over the record's row, its rows of a child dataset (`rows: curves`) or every row of the run's
  scope (`per: run`, judged once by the database), and holds or reports the record as a property's `$assert` does
  ([rules on the incoming rows](osdu/docs/reference/flow/mapping-dataset-assertions.md)).
- **A mapping writes a property whose name holds a dot, such as the tag `lra.securityClassification`, as a key of its own.**
  A key of the record tree is one name, a dot, a bracket or a space in it included, so such a tag is written beside the
  record's other tags with its own `$from`, `$required` and `$assert`, rather than built as a whole `tags` object first.
  The template takes such a name under `tags` and inside an open object; every path names it in brackets
  (`osdu.tags['lra.securityClassification']`), and a search names it `tags.lra.securityClassification`
  ([property names holding a dot](osdu/docs/reference/flow/mapping-property-names.md)).
- **A mapping's YAML on its overview can be explained by the assistant, with the answer beside it.** **Explain** in the
  YAML's heading, or **Explain this** on a line's right-click menu, asks about the lines selected, the property a line
  writes or the whole mapping, and the conversation opens under the canvas, where a table's rows open, rather than in
  the drawer over the page ([explaining the YAML](osdu/docs/reference/concepts/mapping-overview.md#explaining-the-yaml)).
- **A table's rows under a mapping's overview can be searched, in the database rather than among the rows shown.** The field at
  the head of the grid finds the rows of the record table or a child table one of whose values holds the text as the grid shows
  it, the cached records whose id or values hold it, or the records OSDU's search finds by it, then shows the first 100 found
  with their count and marks the matches. `POST /flows/{pipelineId}/table-rows` takes the `search`
  ([searching the rows](osdu/docs/reference/concepts/mapping-overview.md#searching-the-rows)).
- **A large dimension build is spread over nodes, a share of its dimensions on each.** A build whose
  dimensions read at least 100,000 records together is split into parts (`parallelism.nodes`, 8 at most, a part per
  `parallelism.minRecordsPerNode` records, 50,000), each built on a node of its own; the run that split it builds the
  largest part, builds what a part did not, and writes the views. A build used one node whatever its size
  ([builds over nodes](osdu/docs/reference/flow/dimension-nodes.md)).
- **Each repository can sync only when asked, so a merge reaches an environment when its own trigger says.** An admin
  turns auto sync off per repository on External triggers > Repositories (or `sqlflow repos auto-sync <name> off`, or
  `autoSync: false` in the deployment's `repositories`). The repository then holds its commit until an external trigger
  moves it to exactly the merge it reports (never a later merge, never back) or someone syncs it now, which asks first;
  registering a partition and other recomputes sync the held commit again
  ([automatic sync](sqlflow/docs/reference/concepts/repository-auto-sync.md)).

- **The GUI comes in an Equinor design beside SQLFlow's, each light or dark, picked in the title bar or on the sign-in
  page.** The Equinor design takes the Equinor Design System's colours, Equinor's symbol in the title bar and Equinor's
  typeface for titles, both loaded from Equinor's own service. The design and mode a person last wore are kept in their
  browser and open their next visit, and a downloaded assertion dashboard carries the design it was downloaded in
  ([the designs](osdu/docs/reference/concepts/gui-designs.md)).

- **A record can be kept in OSDU and hidden, rather than removed: Remove offers Restrict access.** Its ACL in OSDU is
  replaced with the groups of an access restriction an administrator registered for the partition (the new Access
  restrictions page, `/api/v1/delivery/access-restrictions`), through storage's metadata patch, which keeps the version and
  every one before it. The ledger keeps the ACL the record had, and no run, release or ledger deletion touches the record
  until Lift the restriction gives it back; held records whose requirements changed are restricted the same way. A
  restriction runs as a `remove` run with `scope: restrict` and `restriction`, lifted with `scope: unrestrict`
  ([restricting access](osdu/docs/reference/concepts/access-restriction.md)).
  A restriction also reaches the records the mapping's enrichments add beside each record, a well log's LAS dataset and its
  file among them, and lifting gives each the ACL it had. The dialog asks OSDU, under the flow's own credentials, whether the
  flow could lift each restriction again (`POST /api/v1/delivery/flows/{pipelineId}/access-check`) and offers only those it
  could, and the control plane refuses a restriction the flow's route cannot make before a run is queued
  ([what a restriction reaches](osdu/docs/reference/concepts/access-restriction.md#what-a-restriction-reaches)).

- **A lookup table's column holding a JSON object's text is kept as that object with `decode: json`.** A cache flow's
  table type writes `{ column: tags, as: Tags, decode: json }`, and a mapping writes the object whole where the template
  takes one (the record's `tags`, say), every property name and JSON type as the column holds them, a dotted name such as
  `lra.dataID` included. A value that is not one JSON object refuses the capture, naming the type, each row's key and the
  column ([a column holding a JSON object](osdu/docs/reference/flow/cache-origins.md#a-column-holding-a-json-object)).

- **The assistant says an AI language model writes its answers, and marks each answer with the model that wrote it.**
  The chat and Explain say so under the composer, with the model, the provider and that an answer can be wrong; each
  answer carries "AI-generated by" its model, and an exported answer a header a program reads. Every stored answer
  records its provider and model (`model` on each message of `/api/v1/chat`), and the Slack bot marks every answer and
  its metadata the same way. How OSDU Delivery meets the EU AI Act is a page of its own
  ([EU AI Act compatibility](osdu/docs/reference/concepts/eu-ai-act.md)).

- **An admin may limit how long the assistant's conversations and query results are kept.** Chat conversations and
  compute tasks are optional areas of the Maintenance page; nothing goes until an admin sets a limit
  ([AI in OSDU Delivery](osdu/docs/reference/concepts/ai-features.md#what-is-kept)).

- **An estate chooses where its model processes prompts.** Bicep's `aiFoundryModelSkuName` and Terraform's
  `ai_foundry_model_sku_name` take `GlobalStandard` (the default), `DataZoneStandard` (the EU or US data zone) or
  `Standard` (the account's region) ([AI in OSDU Delivery](osdu/docs/reference/concepts/ai-features.md#switches-providers-and-models)).

- **A mapping's overview opens each of its parts in lineage, to show where it is populated from.** A right click on a
  table, a column, a property, the record's heading or the canvas offers **Open in lineage**, and the details panel and
  the panels under the canvas carry the lineage button: a table opens the node its flow reads, which the ingestion flow
  filling it writes, a cache table its cache type, a search, a parent or a child record its kind, the parameters the
  flow, a column its table, and a property each node its value comes from.
  `GET /api/v1/delivery/flows/{pipelineId}/source-tables` gives each table's node as `objectKey`
  ([a mapping's overview](osdu/docs/reference/concepts/mapping-overview.md#opening-a-part-in-lineage)).

- **The staged rows behind an assertion open in SQL.** A check that accounts for a delivery flow's staged rows
  (`delivered` with `staged: true`) shows **Show the rows in SQL** on the dashboard and in a run's report: the T-SQL that
  reads the rows it lists, or every row of the scope it read, from the delivery flow's own tables, written as a mapping's
  source query is, to run in SSMS. `POST /assertion-runs/{id}/source-sql` writes it
  ([the rows in the source](osdu/docs/reference/flow/staged-accounting.md#the-rows-in-the-source)).

- **A cache type attaches its parent records' properties to each cached record, as a dimension reads them.** A cache
  flow's OSDU type takes a dimension's `attributes` and `lookupKinds`, written and read exactly as a dimension's: paths
  through references (`WellName: [data.WellID, data.FacilityName]`), filters, `keep`, `many`, `decode`, `maxReferences` and
  `trim`. Each is kept on the cached record under its name, so a mapping finds and reads it as any cached field, and with
  `fetchRecords` the records a step reaches are read whole from storage ([cache attributes](osdu/docs/reference/flow/cache-attributes.md)).

- **A cache type caches any part of an OSDU record.** With `fetchRecords: true` on a cache flow's OSDU type, each record
  the search finds is read whole from the storage service, 100 ids a request, so a path the search index does not hold
  (a property of `data.ExtensionProperties`, `meta`) is cached like any other. Every capture of a type that any flow of the
  partition reads whole does so too, a pipeline's `cache.before` step included, and the Cache page says where a type's
  values are read from ([records read whole](osdu/docs/reference/flow/cache-records.md)).

- **Assertions compare OSDU with what the staged data holds now.** An assertion flow declares `queries`, each naming the
  database it runs against (`connection`, a reference) beside its one read-only `sql`, and any value a comparison takes may
  be a query's answer, named (`count: { query: staged-wellbores }`) or written in place. Known values read one row per row a
  query answers, their values its columns. Tokens are bound as values, and the run reads each query once, through SQLFlow's
  read-only guard, in a transaction that is always rolled back
  ([proof values from staged data](osdu/docs/reference/flow/staged-proof-values.md)).

- **A delivered assertion accounts for every staged row.** With `staged: true` it starts from the rows the delivery flow
  stages, read through its own connection, and each is in OSDU, held back by the ledger with its reason (held, failed,
  waiting, queued, removed, reverted), or not in OSDU with nothing to explain it (never planned, delivered and not found).
  `explained` weighs the rows the ledger explains, and `values` binds the flow's scope
  ([staged accounting](osdu/docs/reference/flow/staged-accounting.md)).

- **Known values hold each log's curve data to what its source files state.** A row's `curves` gives, curve by curve, the
  values a source states: a curve's value at a depth (`GR: { at: { 1500.1524: 74.2 } }`, matched exactly as written), and
  its `count`, `missing`, `min`, `max`, `sum`, `avg`, `first` and `last` depth and `step`. The run reads only those curves of
  the log from the Wellbore DDMS and judges them with the record's proof values in one verdict per row, and the editor
  completes and checks each measure ([curve proof values](osdu/docs/reference/flow/curve-proof-values.md)).

- **One assertion dashboard, grouped by set and by dimensions.** An assertion flow names its `set` (else it is in its
  `batch`'s), a `title`, and `dimensions` such as `Area: South`, which its tests take and add to, beside the `Set`, `Type` and
  `Check` every assertion has. The Assertions page and an assertion flow's Assertions tab are one dashboard: a verdict that
  says where most of what fails is, the figures, a map of where the data stands by any two dimensions, and the assertions
  grouped by what they need, each opening on what its checks expected and found; disabled ones are left out until included,
  then listed with their reasons. It presents full screen and downloads as one HTML page that works offline, and a set's
  report downloads as Markdown, JSON or JUnit XML (`GET /assertion-results`, `GET /assertion-sets/{set}/report`,
  [assertion sets, titles and dimensions](osdu/docs/reference/flow/assertion-sets.md)).

- **A value check says why an attribute fails, what to do, and proves it from the data.** Each finding of a check or a dry run
  leads with what is wrong in plain words (the cache type, field, value and source column behind it, such as "the cache holds
  no `reference-data--UnitOfMeasure` record `ft`"), what it does to the records, and what to do. **Prove it from the data**
  runs read-only queries on the page, or copies them for SSMS: where the source holds the values, the records to fix by their
  keys, and what the cache holds of what was looked for (`POST /flows/{id}/value-proof`,
  [why an attribute fails](osdu/docs/reference/concepts/value-proof.md)).

- **Restore an inventory's gone ids in OSDU.** On an inventory's **gone** tab, **Restore in OSDU** brings back the soft-deleted
  records behind the ids picked, or every one, at the version each had, and a soft-delete removal under **Removals** offers
  **Restore what it removed**, which still works after its ids were removed from the inventory. An id a ledger knows, one another
  identity created, and one storage purged is left with why; each id's outcome is kept with the removals. A restore is a run of
  the inventory flow (`--operation restore`, `POST /inventories/{partition}/{inventoryId}/restores`) for a flow that declares
  `removal` ([restoring gone ids](osdu/docs/reference/flow/inventory-removals.md#restoring-gone-ids)).

- **Check that a removed record is gone from OSDU.** A verify run now checks every record removed from OSDU beside the
  delivered ones, and the Records tab shows `gone` or **still in OSDU** for each; **Drifted only** lists the ones OSDU still
  holds. A removed record's OSDU tab reads its id, answering that OSDU holds no record under it, and the Records tab's OSDU
  cell opens it ([check that OSDU no longer holds a record](osdu/docs/reference/guides/rows-deleted-in-the-source.md#check-that-osdu-no-longer-holds-a-record)).

- **Leave rows out of a delivery with a filter.** `source.record.filter` and `source.datasets.<name>.filter` (and an interface's) take
  one SQL predicate, such as `AND DeletedDate_DW IS NULL`, that every read of the table appends: a row it leaves out is never read,
  held or sent ([narrowing the rows a delivery reads](osdu/docs/reference/flow/delivery-filter.md)).

- **A removal flow is SQLFlow's key match carried to OSDU.** It reads the rows the delivery flow's record table marks deleted as
  removed keys, so `keys` and `removed` are optional and a removal can run on the key match's marks alone; it marks the rows of
  the keys it takes out before taking them out, and unmarks a row whose key comes back, which the delivery then sends again as a new
  record under its id. The Removals page shows what each run marked and unmarked, and **Deliver again** unmarks the row
  ([the ingestion table's marks](osdu/docs/reference/flow/removal-marks.md)).

- **Large files reach OSDU on Azure.** A file above 32 MiB now goes to a signed Azure location in blocks and a commit, on every route
  that uploads files and for the files an enrichment adds, so a 16 GB LAS file arrives where one `PUT` could not take it. A file in
  Azure Storage is copied by the store from its own account, with no byte through the node, and is sent from the node when the store
  may not read it, with the reason on the record's steps. `uploadBlockMiB`, `uploadConcurrency` and `uploadServerCopy` tune it, and
  `uploadBlockMiB: 1` sends a small file down the same path to try it ([large files](osdu/docs/reference/flow/large-files.md)).

- **See what a mapping does, on one canvas.** A mapping now opens on **Overview**: its tables on the left, the record on the right, one
  line per property between them with what is done to its value on the way, and the cache tables, searches and parameters it looks
  values up in on a shelf above. Sections open with a click, pointing at anything traces it, **YAML** ties each line of the document
  to the canvas, and **Show a record** follows a staged row through the mapping. Every part has a right-click menu: a table
  shows its first 100 rows under the canvas (a cache table's records, a search's records in OSDU), the parameters their values,
  and the record's heading the record rendered as a document, copied as Markdown or JSON. `POST /mapping-builder/outline`,
  `GET /flows/{id}/source-tables` and `POST /flows/{id}/table-rows` answer the same
  ([a mapping's overview](osdu/docs/reference/concepts/mapping-overview.md)).

- **Try OSDU Delivery on a laptop from one command.** `bootstrap.ps1` or `bootstrap.sh`, or `dev.bat demo` and `./dev.sh demo` in a
  checkout, fetch, build and start everything with nothing to ask, deliver the two public sample estates to a stand-in for OSDU on the
  machine, and say whether every run succeeded and every assertion was evaluated and passed. `demo reset` starts over, and the demo
  refuses an environment it did not make ([the local demo](osdu/docs/reference/guides/local-demo.md)).

- **See what an attribute reads in the source, in SSMS.** An attribute's new **SQL** tab, under a mapping's **Properties**, writes the
  T-SQL to copy into SSMS: the source columns it reads with each row's key, file and row, over the rows a delivery reads, a child
  table left joined so a record with no child rows shows. After a check, **Failing rows** narrows it to the records the check listed.
  `POST /flows/{id}/source-sql` asks for the same, and a check's examples now carry `keyJson`
  ([the Mappings page](osdu/docs/reference/concepts/gui-build.md#mappings)).

- **See a mapping's records before they are delivered.** A mapping now opens on **Staged records**: the rows of a flow that renders
  with it, from any record table of any kind, paged and searched in the database so a table of any size lists at once, with
  what each child table holds of a row. Pick one to see its document. **Dry run** takes them through everything a delivery does
  short of sending them and says what each comes to (**Ready**, **Worth a look**, **Held**, **Passed over**) and what the next run
  would do with it, and it replaces **Check all attributes**: Properties reads the same run by attribute
  ([a dry run](osdu/docs/reference/concepts/dry-run.md)).

- **A document is held to the partition's Schema service before it is sent.** A dry run and a record's new **Schema service** tab,
  in a mapping and in a flow's Preview, hold each document to the schema the partition holds as well as the template the mapping
  pins, with how to meet each rule, and say where the two differ, whether the kind is registered, and whether its legal tags,
  references and id stand. The service serves schemas and validates nothing itself, so the check is the one a delivery makes
  ([the Schema service](osdu/docs/reference/concepts/dry-run.md#the-schema-service)).

- **A mapping's data check goes through the rows behind a count.** An attribute's new **Failing records** tab takes the rows a
  check found wrong one record at a time, on one page: why they fail, what is wrong in this record, what its source row holds
  in the columns the attribute reads, and the document it rendered to, folded down to the attribute with each value marked and
  each place it is left out said. Each value says where to fix it: the file, the row and the column. A row in **Data** opens its
  record there rather than leaving the sheet ([the Mappings page](osdu/docs/reference/concepts/gui-build.md#mappings)).

- **The rows failing an attribute can be saved as an Excel workbook, with the base data behind them.** **Export rows** in an
  attribute's **Data** tab saves a row for each issue with the reason, the file, row and column to fix and what it holds, and
  what the row holds in the record's key and the source columns the attribute reads. Amber marks the cell to fix, among columns
  told apart by colour, and a second sheet adds the issues up by reason.
  `POST /flows/{id}/check-values/export` asks for the same ([the Mappings page](osdu/docs/reference/concepts/gui-build.md#mappings)).

- **The VS Code extension.** `osdu-delivery-vscode` makes the editor the place a pipeline is developed: a repository's plain `*.yaml`
  files open as what they are, every key of every kind has completion, hover and checks, and a mapping completes and is checked
  against the template folders on its path as it is typed. A flow is run from its page, with the GUI's own run form
  ([the VS Code extension](osdu/docs/reference/guides/vscode.md)).

- **The GUI's pages in the editor.** The extension's side bar is the GUI's own navigation, its search and its menu, with a
  button that syncs a repository on the control plane signed in to, after a confirmation for one that holds its commit. Every
  page of the GUI opens in a tab, in the colours of the editor's theme and under your sign-in: a flow, a run with its trace,
  lineage, templates, a record's history. The files are the editor's own Explorer's, and no tree view or panel of the
  editor's own is left ([the side bar and the pages](osdu/docs/reference/guides/vscode.md#the-side-bar-and-the-pages)).

- **A mapping previewed from its file.** `Preview Mapping` (Ctrl+K V) opens the mapping's page beside its file and reads the
  file: its overview, its properties against the template and the shape of its record show a mapping before it is pushed,
  and follow the file as it is saved ([previewing a mapping](osdu/docs/reference/guides/vscode.md#previewing-a-mapping)).

- **A package for the Marketplace.** The extension is packaged once per platform, each with its own language server, MCP
  server and command line, by `npm run package` and by a workflow that builds all four and publishes them when asked
  ([building it](osdu/docs/reference/guides/vscode.md#building-it)).

- **Sign in once, with Microsoft, in the browser.** A client's browser sign-in now reaches the GUI, behind its usual sign-in, so an
  account that signs in with Entra approves the extension, an assistant's `login` or `sqlflow login`, which the control plane's
  own page could not offer since it takes a password. It needs no new app registration, and the extension, the MCP server and
  the command line share the credential ([signing in](osdu/docs/reference/guides/vscode.md#signing-in)).

- **An assistant can script.** The extension carries the `sqlflow` command line beside the language server and the MCP server,
  on the PATH of every integrated terminal, and `get_cli` tells an assistant where it is
  ([scripting](osdu/docs/reference/guides/vscode.md#scripting-with-the-command-line)).

- **The MCP server is built into the extension.** The editor's chat has the server's tools with nothing to install, one
  registration per mode, signed in with the editor, and a command connects Claude Code, Cursor and Codex to the same server
  ([the assistant](osdu/docs/reference/guides/vscode.md#the-assistant)).

- **More for an assistant to read.** `run_trace` reads what a run did, `delivery_flow_issues` what keeps a flow's records blocked,
  `delivery_inventories` and `delivery_removals` those flows, `list_flow_kinds` the kinds and their run operations, and
  `list_datasources` the connections flows use, `list_ai_contexts` where each AI context stands; `list_flow_keys` and `describe_flow_key` read a mapping or a schedule library as
  they read a flow, `delivery_dimensions` lays out a dimension's blueprint, and `sync_repo_source` and `run_schedule` act
  ([the MCP server](osdu/docs/reference/guides/mcp.md)).

- **Sync a repository from the Delivery page.** **Sync now** syncs the repository picked beside it, with the same message and
  trace as the Repos page, and the page reads its flows and counts again when a sync ends, so a commit reaches the flows
  without leaving the page. The list shows how each repository last synced and remembers the pick
  ([the Delivery page](osdu/docs/reference/concepts/gui-ledger.md#delivery)).

- **A run is found by the id the platform's logs show.** Paste a correlation id or a run id into the search, and it lists the
  run with every run of its execution, each part of a delivery split over nodes included; paste it into the Runs page's box,
  and that run is listed however old it is. An id no run has says what that means. The MCP server's new `delivery_run` tool
  and `GET /delivery/runs/lookup` answer the same
  ([from a log line to the run](osdu/docs/reference/concepts/request-correlation.md#from-a-log-line-to-the-run)).

- **A download flow writes every record of OSDU kinds to a folder, a JSON file each named after its id.** A new flow kind,
  `flowType: download`, lists its kinds as an inventory does and writes each record's metadata as storage holds it to a local
  folder or Azure Storage, `dev:master-data--Wellbore:WB-1` as `dev~master-data--Wellbore~WB-1.json`; its ledger keeps the
  version each file holds, so a run writes only what is new or changed, and the flow's Downloads tab lists every record with
  its file ([download flow](osdu/docs/reference/flow/download.md)).

- **Every OSDU request says what sent it.** Each request carries `correlation-id: osdu-delivery-<repository>-<operation>-<run id>`,
  which OSDU's services log with everything they do for it, so a run, or every run of a repository or a flow, can be
  found in the platform's logs by the value or a prefix of it. The repository's code is a new document at its root,
  `osdu-delivery.yaml` (`documentType: repository`, `code: wl`), and a flow names its operation code with
  `telemetry.operation`, or takes its kind's (`dlv`, `cache`, `ret`, `ast`, `dim`, `inv`, `rmv`, `dwn`). The product's own
  operations carry `osdu-delivery-<operation>-<id>` (`explore`, `probe`, `read`, ...), and a run's log says what its
  requests carry ([request correlation](osdu/docs/reference/concepts/request-correlation.md),
  [the repository document](osdu/docs/reference/flow/repository.md)).

- **Enrichments: a mapping adds to each record it renders.** A mapping's `enrich:` block declares what is added to each
  record from rows of its own: paths of the record, records of any kind the record links, or its bulk data. Each enrichment
  renders an enrichment mapping (`enrichment: true`) and can read what the mapping and the enrichments before it added with
  `$base`; the delivery flow binds its rows as the child dataset of its name (`source.datasets.<name>`). The record is
  rendered as one chain and sent once, so a change to the record's row, to an enrichment's rows, to a mapping or to the
  cache values they read writes it once, and a change that renders the same record sends nothing. `sqlflow check` lists
  the enrichments and `sqlflow preview` shows what each added ([enrichments](osdu/docs/reference/flow/enrich.md),
  [enrichment mappings](osdu/docs/reference/flow/mapping-enrichment.md)). A mapping without enrichments renders and hashes
  as before, and a pipeline's `cache.before: auto` brings up to date what every enrichment mapping reads
  ([cache](osdu/docs/reference/flow/delivery.md#cache)).

- **An enrichment adds records of any kind, linked with `$link`.** An enrichment whose mapping fills another kind than the
  record's adds a record for each of its rows under an id made from the record's own and kept for good: a dataset registered
  with the files its row names through the Dataset service (`source.datasets.<name>.files`), or any other record written
  through storage, each with the record's access list and legal block. The mapping links them with `$link: <name>`
  wherever its template takes a reference, such as `data.Datasets`. A changed row writes a new version of the same record
  and leaves the record as OSDU holds it ([records an enrichment adds](osdu/docs/reference/flow/enrich-records.md)). On a
  flow that carries `data.Datasets` over from the record OSDU holds (`preserveDataKeys`), an update keeps the links OSDU
  holds and adds or takes off the enrichment's own ([preserved keys](osdu/docs/reference/flow/enrich-records.md#preserved-keys)),
  and a pipeline's `cache.after` can take the records an enrichment adds ([the cache](osdu/docs/reference/flow/enrich-records.md#the-cache)).

- **A record's enrichments are traced from the record.** Its ledger row keeps where each enrichment's rows came from, and
  for every record an enrichment added its row, hash and landed version, beside every write in its attempts. A record's
  **Enrichments** tab, `sqlflow records enrichments` and `GET /api/v1/delivery/records/{flowId}/{key}/enrichments` show
  them, and a search for an added record's OSDU id finds the record it belongs to
  ([what the ledger keeps](osdu/docs/reference/flow/enrich.md#what-the-ledger-keeps)).

- **An enrichment that holds can be set aside.** An enrichment with `onHold: step` that cannot render for a record no
  longer holds it: the record goes ahead with what the enrichment added to its last delivery, and the flow's Records tab
  (**Step held**), its counts and the Delivery page list the records an enrichment holds in until it renders again
  ([an enrichment set aside on its hold](osdu/docs/reference/flow/enrich-holds.md)).

- **An enrichment supplies the record's bulk data, or has a workflow run over it.** On the ddms route, `bulk: true` names the
  record's DDMS bulk data by the enrichment's row, so a well log's curves can come from a table of their own and go only
  when they move ([an enrichment's bulk data](osdu/docs/reference/flow/enrich-bulk.md)); the flow's `workflows.<name>` runs
  OSDU workflows over the record and what the enrichment added once they landed, declared as `target.workflow` is
  ([an enrichment's workflow](osdu/docs/reference/flow/enrich-workflow.md)).

- **Export records to Excel.** A delivery flow's Records tab has **Export**, which downloads every record its filter
  matches (up to 25,000) as an Excel workbook to work through where the records come from: a row for each record with its
  status, issue and problem, the file and row it came from, its key's parts and where it landed in OSDU, and an About sheet
  saying what was exported. The Records page exports what its lookup reaches the same way, each record with its flow, and
  `sqlflow records export` writes the same file ([records export](osdu/docs/reference/cli/records.md#records-export)).

- **A repository's files open as code.** On a repo's page, a click on a flow, a mapping, a template or any other file
  shows its code in a window that slides in from the left over the page, syntax-coloured, resized by dragging its edge
  and maximized to read it alone, where a click used to open only a flow's page and other files did nothing. A flow's
  file offers Open pipeline. Files holding credentials (an environment file, a private key) and, in a repo synced from a
  local folder, files git ignores are not shown
  ([What a repository holds, and its page](sqlflow/docs/reference/concepts/control-plane.md#what-a-repository-holds-and-its-page)).

- **Sync and fire from GitHub after a merge.** An external trigger (Admin > **External triggers**) lets a GitHub
  workflow sync a repository at the commit it merged and then fire the schedules it picks, proving who it is with the
  token GitHub mints for the job, so no secret is stored; SQLFlow's action (`sqlflow/integrations/github`) follows the
  request and puts the sync's lines, each fire and every run in the job's log, the summary on the job's page and the
  traces in an artifact, and the page writes the workflow for the schedules a merge fires
  ([Syncing and firing schedules from GitHub](sqlflow/docs/reference/guides/github-actions.md)). A system that cannot
  present GitHub's token uses a key trigger, and a deployment may declare its triggers in its configuration
  ([External triggers](sqlflow/docs/reference/concepts/external-triggers.md)).

- **Run a flow with the parameters its document declares.** The trigger dialog of every OSDU flow kind lists the flow's
  parameters with their descriptions and defaults, a list to pick from for a parameter's new `choices` (a run given
  another value is refused) or, for a delivery flow, the values the column it is looked up in holds, with how many rows
  hold each (a scope parameter's column, or `lookup.column`); a field left empty takes the document's value, and the
  dialog says what would refuse the run as it is filled in. The Preview tab and a mapping's data check take the same
  fields, and the Schedules page shows what every flow a schedule runs is given and what would refuse its run
  ([Parameters](osdu/docs/reference/flow/parameters.md)).

- **Smoke test a delivery on its first records.** A deliver, plan, intake or replan run's payload takes `maxRecords` (1
  to 1,000, or 0 for the whole scope), the trigger dialog's **Records at most**: the run reads only the first records of
  its scope, records not yet in the ledger included, and leaves the scope's watermark where it is, so the next run of the
  scope still reads every row ([Running an OSDU flow](osdu/docs/reference/cli/run.md#a-delivery-flows-payload)). A flow's
  `source.record.maxRecords` sets the default in its document, which every run of its scope takes unless it gives its own
  ([The first records of the scope](osdu/docs/reference/flow/delivery.md#the-first-records-of-the-scope)).

- **Explain any page or piece of code.** Explain at the end of the tab strip has the assistant tell someone new what the
  page is for and what they do there, and Explain on a code window (or "Explain this" in its right-click menu) explains
  the selected lines or the whole document; the conversation slides in from the left, can be widened, maximized and
  followed up, and is kept on the Assistant page
  ([Explain](sqlflow/docs/reference/guides/chat-assistant.md#explain)).

- Maintenance (Operate > Health) shows what the whole database holds, the `osdu` schema included: every table in areas a person
  recognises, each marked keep, safe to remove or optional, with its size, how its data leaves and what removing it
  costs. **Clean up** is the safe purge: what is safe to remove starts ticked, superseded delivery attempts, finished
  activities' logs and superseded assertion runs are optional and never ticked for you, each area shows what would go at
  the age chosen, and an admin cleans up or keeps the age as a limit the hourly automatic cleanup applies; nothing is
  removed until then ([What the osdu schema stores](osdu/docs/reference/concepts/storage-and-retention.md)).

- **A renamed flow keeps its history.** Rename a delivery, retrieval, assertion, dimension or inventory flow, or its file,
  changing nothing else, and the repository sync moves the old name's ledger to the new one and says so in its result: a
  delivery flow's records carry on with their history and OSDU ids, and only what changed is sent. A file copied by mistake
  takes the ledger until the copy is deleted, and the sync says so
  ([Renaming a pipeline](osdu/docs/reference/concepts/renaming-a-pipeline.md)).

- **A dimension's attribute reads what a pipeline aggregating the same records reads.** `many: max` keeps the greatest of
  the values an attribute reads over every record it reaches (a wellbore's greatest field name, as a `MAX` over its fields
  would), `many: join` and `many: all` every one, `decode: url` decodes percent-escapes (`g%2Fcm3` is `g/cm3`),
  `trim: false` keeps white space, `keep: reference` keeps a reference's version, and `maxReferences` follows up to 1,000
  records a step; a path's filter can compare a value of the record a reference names
  (`[GeoTypeID->data.Code=Country]`), a dimension's `lookupKinds` pins the kind each entity type is looked up in, an
  element's field takes `many`, `decode` and `trim`, and the elements take `nulls: keep`. A dimension reads up to 64
  attributes and fields, where it read 20
  ([Dimension labels and attributes](osdu/docs/reference/flow/dimension-attributes.md)).

- **A dimension view groups its rows and joins a grouped view.** `groupBy` makes a view a row per key of its rows, its
  columns aggregates (`COUNT`, `MAX`, `MIN`, `SUM`, `AVG`, `STRING_AGG ... WITHIN GROUP`), text ordered by code point;
  `STRING_ESCAPE(..., 'json')` writes a JSON array per key; and a later view joins it on the key it groups by
  (`join: [{ on: WellLogID, view: <view> }]`), meeting one row of each
  ([Grouped views](osdu/docs/reference/flow/dimension-views.md#grouped-views)).

- **An incremental dimension load can load in full when records leave the index.** `fullLoadWhenRecordsLeave: true`
  loads a dimension in full when a record its last full load read was soft deleted or no longer matches its query, so its
  keys go with the next build rather than the next full load
  ([Incremental loads](osdu/docs/reference/flow/dimension-incremental.md)).

- **Orphaned ledgers are taken over from the GUI.** The Orphaned ledgers page lists the flows no repository declares any
  more whose ledgers still hold records or history, and hands a missing flow's ledgers to the declared flow you pick,
  suggesting the one that pins the same mapping: for a flow renamed and changed at once, deleted and added back in separate
  syncs, or renamed before this release
  ([Missing documents](osdu/docs/reference/concepts/renaming-a-pipeline.md#missing-documents-and-taking-them-over)).

- **The assistant links everything it names that the GUI can open.** In the GUI's chat, Slack or a desktop client, a
  record's label opens its page with its whole history, an OSDU id opens the explorer on that record in its partition,
  an OSDU kind the explorer on its records, and a flow, submission, test, template, cache version or change, dimension
  build, schedule or source file the page that shows it, on the interface and partition the answer is about
  ([links into the GUI](osdu/docs/reference/guides/mcp.md#links-into-the-gui)).

- **The Records page and the audit trail open in the partition a link names.** A link with `?partition=` makes it the
  title bar's, as the explorer already did, so a lookup or a flow's trail linked from another partition lands on what it
  names ([Records](osdu/docs/reference/concepts/gui-ledger.md#records), [audit trail](osdu/docs/reference/concepts/gui-ledger.md#audit-trail)).

- **How long things take is shown at every level.** A schedule's last fire, a run group, a pipeline's last and usual
  run, a submission and its work batches, the audit trail and a retrieval flow's runs say how long they took, and
  anything still executing counts up
  ([how long the last fire took](sqlflow/docs/reference/flow/schedule.md#how-long-the-last-fire-took),
  [a submission's page](osdu/docs/reference/concepts/gui-ledger.md#a-submissions-page)).

- **An inventory finds the records OSDU holds more than once.** On an inventory's new **Duplicates** tab, build a key by
  clicking, in one of its records shown as JSON, the values the copies of one record hold equal, and **Find duplicates**:
  those properties of every id are downloaded, a search per 1,000 ids, and grouped at once by any key of them, with the
  groups' sizes to tell a key too broad. **Pick the copies to keep** then reads each group's copies: the one holding the
  most values is kept and the others are picked to remove, with the groups a rule cannot decide left for you to choose.
  Compare any two copies side by side, keep another copy, then select the copies to remove and remove them from the Ids
  tab; a copy is removed only while the copy its group keeps is still in OSDU
  ([finding duplicate records](osdu/docs/reference/flow/inventory-duplicates.md)).

- **A delivery's work location may name the deployment's storage.** `source.work` may open with a reference,
  `work: ${env:LANDING_URL}/.work/welllog/{logSource}`, which each run resolves with the values the control plane
  supplies ([delivery flow, source](osdu/docs/reference/flow/delivery.md#source)).

- **The workbench opens on a home page that asks the assistant.** Home greets you on the brand's navy with a question
  box: a question typed there, or one of the delivery questions it offers, opens the Assistant asking it. Under the
  headline counts, Delivery says how much of the title bar's partition is delivered, with Find a record and Open
  Delivery, and the newest runs sit beside the runs by state ([the home page](osdu/docs/reference/concepts/gui.md#the-home-page)).

- **One run delivers several values of a scope parameter.** Give a parameter `source.record.scope` binds a list (several
  picked in its field in the GUI, `--set` repeated on the CLI, an array in a trigger, a sequence in a schedule's or a
  removal's `values`) and the run reads the rows holding any of them, as one scope with one watermark
  ([several values of a scope parameter](osdu/docs/reference/flow/delivery.md#several-values-of-a-scope-parameter)).

- **A canonical record links the custom records that stand beside it with `$child`.** A mapping of a kind other templates
  are linked to writes `$child: <kind>` on a property its template has room for, a property of `ExtensionProperties` or
  a tag on a canonical template, and each record links its child of that kind, the record with the same minted id, once
  OSDU holds it; until then the property is left out and the record is never held for it. When the child lands, the
  record is planned again and its flow's next run sends it with the link, its document alone. The mapping builder offers
  a **Child record** input and a template's sheet names its children ([Mapping $child](osdu/docs/reference/flow/mapping-child.md);
  the whole shape, both templates, mappings and flows, in [Linked records](osdu/docs/reference/guides/linked-records.md)).
- **Records a source no longer holds are taken out of OSDU by a removal flow.** A `flowType: removal` document reads the
  keys a source holds now, whole, from its files or a table, and optionally a list of the keys it removed, compares them
  with a delivery flow's ledger on a schedule of its own, and takes out of OSDU (reversibly) each record whose key is gone,
  once, recording it in that flow's ledger and keeping it out until a newer row arrives. A run that finds more gone than
  its guard allows takes nothing out and waits for an approval on the new **Removals** page, where every deletion is listed
  and can be delivered again; a delivery flow's **Deletions** tab, a record's page, `sqlflow removal` and
  `sqlflow records removed` and `lift-removal` show the same ([Removal flow](osdu/docs/reference/flow/removal.md)).
- **Records whose business keys OSDU already holds are adopted in one batch.** When the ids a flow's rows make from their
  keys are records OSDU already holds that no ledger claimed, written by an earlier deployment or another instance of the
  delivery, the records are held, and **Adopt (N)** on the flow's Delivery tab asks every one of them, records held so
  before this release included, once the partition is typed back; the next run takes each over at the version OSDU holds
  and writes the row there, so the ledger maintains it from then on, and the Records tab's selection, the Issues tab, a
  record's page and `sqlflow records adopt` ask fewer
  ([Adopting a record OSDU already holds](osdu/docs/reference/concepts/record-lifecycle.md#adopting-a-record-osdu-already-holds)).
- **A private GitHub repository can be read with a GitHub App instead of a personal access token.** Give the
  deployment a read-only App (`SQLFLOW_GITHUB_APP_ID` with its private key, or `github_app` in the Terraform and
  `githubApp` in the Bicep), or name one in a source's credential reference (`${githubapp:...}`), and every sync and
  checkout asks it for a short-lived token for that repository alone, so no token is stored and none belongs to a person
  ([Reading a private GitHub repository with a GitHub App](sqlflow/docs/reference/guides/github-app.md)).
- **The Repos page says which credential each repository is read with, and tests it.** A mark beside each remote, the
  repository page and the register dialog show whether a source reads with its own token, a GitHub App, the host's
  token or nothing; Git credentials shows the deployment's App and checks it with GitHub; Test access reads the branch
  tip with the credential a sync would use ([Git credentials](sqlflow/docs/reference/concepts/control-plane.md#git-credentials-a-reference-never-a-secret)).
- **A custom template can be linked to the canonical kind it stands beside.** A template file naming a record kind in
  `x-osdu-inheriting-from-kind` is linked to it: each of its records has a parent, the record of that kind with the same
  minted id, and the sync, the Templates page, the API (`parent`) and the MCP server's template tool say which
  ([Linked templates](osdu/docs/reference/concepts/templates.md#linked-templates)).
- **A mapping reads sections of its records' parent with `$parent`.** A record of a linked template takes any section of
  its canonical parent from OSDU as it renders, such as the wellbore DDMS's references to a well log's curve files
  (`$parent: data.DDMSDatasets`), so a custom record delivered through storage points at the same bulk data; a record
  whose parent is not in OSDU is held, and is released and sent once the parent lands. The ledger keeps each record's
  parent and the version of it every document was rendered from, the record page links a record and its parent both
  ways, and the mapping builder offers the parent as an input ([Mapping $parent](osdu/docs/reference/flow/mapping-parent.md)).
- **Every table of the osdu schema has a reference page.** Each says what one row is, what every column holds, what
  each key and index serves and what writes and reads the table, and
  [The osdu schema](osdu/docs/reference/concepts/database.md) lists them by what they serve; the MCP server's
  `search_docs` searches them when its `type` is `table`.
- **A kind of the OSDU data definitions downloads as a template file.** **Download** on the Templates page's Browse
  OSDU tab, on a kind's row or in its sheet (`GET /api/v1/delivery/templates/osdu/file`), gives the kind's bundled schema,
  naming its kind, as the file a template folder keeps, under the kind's file name; **Download** in a repository
  template's sheet copies one a repository holds. `sqlflow template capture --out` writes the same form, with the keys in
  the order the schema was written rather than sorted ([Templates](osdu/docs/reference/concepts/templates.md#a-template-as-a-file)).
- **A repository's template folders hold the templates its documents fill.** A folder named `templates`, anywhere in a
  repository and as many as it needs, holds the templates of the mappings, searches, assertion tests and dimensions
  beside and below it, read nearest first, so two projects of one repository can fill different versions of one kind.
  A repository adds and removes a template by committing and deleting its file; its sync records which file holds which
  template, and every reader reads the file ([Template folders](osdu/docs/reference/concepts/templates.md#template-folders)).
- **A mapping can name its template's kind alone.** Leave `template.version`, or a search's `schema.version`, out and the
  mapping fills the one version of the kind the nearest template folder holding it holds; a folder holding two versions of
  the kind asks for the version ([How documents name their template](osdu/docs/reference/concepts/templates.md#how-documents-name-their-template)).
- **A template of one's own is used as it is committed.** `sqlflow template import <file> --kind <kind> --out
  <folder>/<file>.json` writes the schema of any record kind into a template folder, naming its kind, and the next sync
  uses it with no step in the GUI; `capture` and `import` need no database
  ([Templates of one's own](osdu/docs/reference/concepts/templates.md#templates-of-ones-own)).
- **`sqlflow template folders`** lists a working copy's template folders, and with `--for <document>` the templates a
  document reads and what a kind named alone settles to, with no database
  ([sqlflow template](osdu/docs/reference/cli/template.md#folders)).
- **The template a repository's document reads, from the API.** `GET /api/v1/delivery/templates/resolve` answers the
  template a document of a synced repository reads, or why none
  ([API](osdu/docs/reference/concepts/api.md#mappings-templates-and-the-mapping-builder)).

- **The sample is a complete package.** Beside its well logs, the welldb sample delivers the wells and wellbores they
  are logged in, each wellbore's directional survey (its stations to the Wellbore DDMS) and formation tops, and every
  OSDU reference value its records refer to, OSDU's own published values and the well database's own curve types, so it
  fills an empty partition with records whose references all resolve. Lineage orders it: the reference data, which puts
  what it delivers into the partition's cache as it runs, then wells, wellbores, logs and surveys, which bring the cache
  types they read up to date before they render. The reference values and the
  order are explained on [The OSDU order](osdu/docs/reference/concepts/osdu-order.md) and in the
  [sample](osdu/samples/welldb). The sample also reads OSDU back with every other kind of flow: assertions of the wells
  (their mapping's own `$assert` rule and known values), dimensions and a view over the logs, a weekly inventory, and a
  retrieval of the wellbores.
- **Lineage orders delivery flows by what their records refer to.** A delivery flow runs after the flows of its
  repository delivering the entity types its records refer to, as OSDU's schemas declare them, however its mapping writes
  the reference (a column, a literal, the cache or a search), and each repository sync warns where its waves cannot keep
  that order ([The OSDU order](osdu/docs/reference/concepts/osdu-order.md)).
- **The Order page.** Under Build, Delivery: which schedules run best before which, with how their next fires fall and the
  schedules that refer to each other in a circle; a partition's order level by level; and OSDU's lineage of any release
  of the OSDU data definitions, built on demand. The same is served under `/api/v1/delivery/order`
  ([The OSDU order](osdu/docs/reference/concepts/osdu-order.md#in-the-gui-and-the-api)).
- **A pipeline updates the cache before and after it runs.** A delivery flow's `cache` block names, by cache type or by
  OSDU entity type, what must be current before it renders (`before`) and what it brings up to date as it ends (`after`),
  so the pipelines after it in a schedule render against what it delivered; the run page shows what each step did
  ([cache](osdu/docs/reference/flow/delivery.md#cache)).
- **A record held for a missing reference comes back by itself.** Once the cache holds the record its reference names, by
  a refresh or a pipeline's cache step, the held record is released and planned again, a record delivered before
  included, under an activity naming the cache version
  ([The partition cache](osdu/docs/reference/concepts/partition-cache.md#a-record-held-for-a-reference-waits-for-it)).
- **A cache run can refresh some of its types.** Pick them in the run dialog, or name them in the payload's `types`; the
  rest of the partition's cache stays as it is ([Cache flow](osdu/docs/reference/flow/cache.md#operations-and-the-run-payload)).
- **Select an inventory's ids by what OSDU holds.** On an inventory's report, Filter takes the explorer's conditions on
  the records (a property, or a column of a source system): a match run of the inventory flow finds the ids that hold
  them, each tab counts its matching ids, the grid lists them with their values, and every matching orphan, stale or
  forgotten id can be removed at once, however many
  ([Selecting ids by what OSDU holds](osdu/docs/reference/flow/inventory-selections.md)).
- **The menu's sections fold, and the menu starts folded.** A click on a section's name in the side bar, such as Health
  or Flows, folds its entries away or brings them back. A browser opening the workbench for the first time shows every
  group and section folded to its name; from then on each starts as it was left
  ([The menu](osdu/docs/reference/concepts/menu.md)).
- **The Records page searches as a flow's Records tab does, across every flow.** **Match anywhere** finds a term inside
  the source key, the label, the OSDU id or the ingestion file (`-0002` finds `LOG-0002/1`), and **Drifted only** and
  **Step held** narrow the page beside its status and flow pickers; each is in the address, the export takes them, and
  `GET /api/v1/delivery/records` takes `mode=contains`, `drifted` and `stepHeld`
  ([Records](osdu/docs/reference/concepts/gui-ledger.md#records), [finding records](osdu/docs/reference/concepts/ledger.md#finding-records)).
- **Proof values of records found by what they hold.** An assertion flow's `knownValues` finds each record a sheet
  describes by full paths in the OSDU record and values, including lists of paths up to the record a reference names
  (`'[data.WellboreID, data.FacilityName]'`, as a dimension's label reads) and down to the records naming one, then
  holds it to the sheet's proof values,
  saying row by row which hold, which differ, which are not found and which are found twice
  ([Known values](osdu/docs/reference/flow/known-values.md)).
- **Tests switched off, and proof values that hold for a while.** A test, an assertion, a row of known values or a proof
  value takes `disabled: <why>` and is reported as skipped with its reason. A test or an assertion says when its values
  were stated (`asOf`) and how long they hold (`validFor: 90d`, or `validUntil`); past that it is not judged and is
  flagged as needing new proof values, a warning on the board. `asOfField: createTime` compares only the records OSDU had
  created by that day
  ([Disabling a test](osdu/docs/reference/flow/assertion.md#disabling-a-test-and-the-day-its-values-hold-until)).
- **Numbers a little off warn rather than fail.** A `count`, an `aggregate` or a known value's proof value takes
  `warnWithin: 10%` (or a distance, `warnWithin: 5`): a number that misses by no more is a warning, so its test is warned
  rather than failed, and the result says by how much it missed
  ([A warning band](osdu/docs/reference/flow/assertion.md#a-warning-band)).
- **A test names its template by the mapping.** `template: WellLog@1.5.0` checks a test against the template that
  mapping fills, so a test reads as the delivery does and follows the mapping when it moves to another version; a
  template version (`template: 2f8a99cb38d32480`) is taken as before ([Tests](osdu/docs/reference/flow/assertion.md#tests)).
- **Aggregates that leave values out.** An aggregate's `except` lists values it does not count, such as a log's index
  curve `MD` among its curves ([Assertions](osdu/docs/reference/flow/assertion.md#assertions)).
- **Restricted until complete.** `$restrictWhenMissing: true` on a mapping's node sends a record whose value is missing
  under the ACL of the registered access restriction the mapping names in `restrictedAccess`, rather than holding it, and
  the delivery that finds every such value gives it its own access back. The ledger keeps the access OSDU holds each
  record under and what it goes without, shown in an **Access** column on the Records tab and the Records page, on the
  record's page and in the export. A flow's card counts the records restricted either way, until complete or by an
  operator, in a **Restricted** count after its status counts (as do Home and the Delivery page's summary), and the Records
  tab and the Records page narrow to either kind or both with an **Access** filter beside the status filter, or with
  `--access-restricted`, `--incomplete` and `--missing <group>`, or `accessRestricted=true`, `incomplete=true` and
  `missing=<group>` ([Restricted until complete](osdu/docs/reference/flow/mapping-restricted-access.md)).
- **An assistant asked for a diagram answers with a picture.** The MCP server's `render_diagram` takes the diagram the
  model writes in Mermaid and draws it as SVG with merman, in the GUI's colours and dark unless light is asked for, laid
  out by Shoal with right-angle edges unless its `layout` argument asks for `elk` or `dagre`. The
  GUI chat shows it inline in the answer, with **Download SVG**: the server stores the drawing with its conversation
  (`catalog.ChatDiagram`, through `POST /api/v1/chat/conversations/{id}/diagrams`) and the answer places it, and it goes
  when the conversation does ([the chat assistant](sqlflow/docs/reference/guides/chat-assistant.md#diagrams)). A client
  that shows MCP Apps views shows it in the chat (the tool's view, `ui://sqlflow/diagram`); over stdio it is also saved
  under `~/.sqlflow/osdu-delivery-mcp-diagrams/`, whose path a client without views is given. The Slack bot is not
  offered the tool ([diagrams from the MCP server](sqlflow/docs/reference/guides/mcp-diagrams.md)). A flowchart too
  wide for a chat column is drawn top down, and the answer says so (`keep_direction` keeps a direction the person asked
  for, [fitted to the chat](sqlflow/docs/reference/guides/mcp-diagrams.md#fitted-to-the-chat)); in the chat and in the
  view the picture zooms (Ctrl and the wheel, or a pinch), pans and opens full screen
  ([zoom and pan](sqlflow/docs/reference/guides/mcp-diagrams.md#zoom-and-pan)).

### Changed
- **A flow that names no `lifecycle:` is development, not production.** It alerts nobody, in any estate, and an environment
  named `test`, `prod` or `production` stops taking it: the first sync after the upgrade deactivates every pipeline there
  whose file does not say it has come that far, so its schedules stop and nothing more is delivered by it. Before
  upgrading, write `lifecycle: production` in the flows that run in production or have to alert, the pre-ingestion and
  ingestion flows in front of a delivery included; until that is done, set `ControlPlane:Environments:Lifecycle` to
  `development` to keep taking every flow. What was deactivated goes on from its ledger at the first sync after the line
  is added ([which flows an environment takes](sqlflow/docs/reference/concepts/environments.md#which-flows-an-environment-takes)).
- **`lifecycle:` is read on `api`, `cpy` and `sftp` flows,** where it was dropped without a word; an unknown value fails the
  load there too ([the lifecycle declaration](sqlflow/docs/reference/flow/overview.md#the-lifecycle-declaration)).
- **The documentation search answers the kind of question asked.** `search_docs` ranks a page's text as well as its
  title, keywords and summary, matches word forms ("deliveries" finds "delivery"), and weighs each page by whether it
  explains, gives the reference of a key or verb, walks through a task or says why, for the `intent` an assistant passes
  or, without one, the kind of answer the question's words ask for. A question that names a page (`sqlflow records`,
  `flowType delivery`, a key path) finds it first, a keyword phrase a page's author wrote for the question counts, and a
  misspelt question is searched once as corrected. The answer says the intent and topic searched for and each page's
  kind, and Search Docs in VS Code ranks the same way
  ([documentation and flow language](osdu/docs/reference/guides/mcp.md#documentation-and-flow-language)).
- **A flow's Records tab searches as the Records page does, in every interface of the flow.** The tab of a source with
  several interfaces searched only the interface picked at its top, so a record the Records page finds was missing from
  the page its flow's card opens. It now opens on **All interfaces** (the card's counts open every record they count) and
  narrows to one when it is picked, which is where records are selected and acted on. Each hit says which value matched, and
  the search and its filters are in the address, so coming back from a record finds them as they were left. On both pages a
  label is found as its row shows it, across its words (`NO 16/2-10 / COMP`), a held or failed record shows its last
  error, and an empty answer says so when more records start with the term than were read. `GET /api/v1/delivery/records`
  and its export take `pipelineId` ([finding records](osdu/docs/reference/concepts/ledger.md#finding-records)).
- **A key match never acts on an empty source read, whatever its threshold.** An ingestion flow's
  `matchKeys.thresholdPercent: 100` let a read that landed no key mark every row deleted, for a removal to take out of OSDU;
  it is withheld now, and `matchKeys.allowEmptySource: true` lets it through. Rows another flow adds while the key match acts
  are held to the same bounds ([the key match's threshold](sqlflow/docs/reference/flow/ing-match-keys-threshold.md#an-empty-source)).
- **A target replaced on each run is replaced only by a read that returned rows.** With `target.truncateBeforeLoad`, an
  empty read keeps the rows and warns, unless `target.allowEmptySource` is on; and the truncate and the load commit together
  ([replacing the target](sqlflow/docs/reference/flow/ing.md#replacing-the-target-on-each-run)).
- **A landing flow that replaces its table (`load.mode: truncateLoad`) keeps it when the file holds no rows.** A file with
  only its header emptied the table and the run reported success; now the run keeps the rows and warns, unless
  `load.allowEmptySource` is on, and a file that cannot be read leaves the table as it was
  ([load.allowEmptySource](sqlflow/docs/reference/flow/load.md#loadallowemptysource)).
- **A landing's inferred view gives a landed text back as what it says, or not at all.** A column of `Y` and `N` read as NULL
  throughout, a column of 0 and 1 read every later number as 1, a blank as 0 or 1900-01-01, a lone `-` as 0, and a
  uniqueidentifier with more text after it as the plain id, so a record could be delivered with a value its source does not
  hold. Types already chosen stay, and a run warns with how many values a view reads as NULL
  ([emitted expression](sqlflow/docs/reference/concepts/type-inference.md#emitted-expression-and-error-modes)). A column with
  a declared `type` and no `expr` is read the same way ([type](sqlflow/docs/reference/flow/transform.md#type)).
- **A separator groups thousands only where thousands are.** On a server whose decimal is a point, a landing's inferred view
  read `1,5` as 15 and `12 34` as 1234. Such a column stays text in a new view; a view that already has it as a number reads
  the value as NULL, with a warning, or stops on it (`onConvertError: fail`), until the flow maps it
  ([numeric normalization](sqlflow/docs/reference/concepts/type-inference.md#numeric-normalization)).
- **A landing's inferred view never drops a time's offset without saying so.** A column holding times such as
  `2026-06-01T12:00:00+05:00` stays text in a new view, with a warning, until the flow declares a type for it
  (`datetimeoffset`, say); a view that already reads it as a date and time keeps that type and warns
  ([times with an offset](sqlflow/docs/reference/concepts/type-inference.md#times-with-an-offset)).
- **Of several source rows with one key, an ingestion flow loads the latest,** by its watermark, then the file and line it was
  landed from, where SQL Server picked one by chance; a history no longer opens a version over an unchanged source
  ([several staged rows with one key](sqlflow/docs/reference/concepts/upsert-and-change-detection.md#several-staged-rows-with-one-key)).
- **A time at another offset stops a file load into a column that keeps none,** where it was moved to the loading machine's
  time zone ([times with and without an offset](sqlflow/docs/reference/flow/load.md#times-with-and-without-an-offset)).
- **The Delivery page's cards go by the flows' names, whatever their records do.** A card no longer moves when its
  verdict changes: a run, a failure or a release leaves every card where it was, so a flow is found where it was last
  seen. A flow that needs someone still says so in the line under its name, the header line counts those flows, and
  **Filter flows** with `failed` or `held` leaves just them; a flow that delivers only to other partitions still comes
  last ([Delivery](osdu/docs/reference/concepts/gui-ledger.md#delivery)).
- **The AI Foundry account the deployment creates takes no keys, and the worker holds no role on it.** The Terraform's
  `disable_local_auth` and the Bicep's `disableLocalAuth` are on by default: the control plane calls the account with
  its managed identity, and the worker runs no AI feature. Anything outside the estate that called the account with a
  key calls it with an Entra identity instead; a Bicep deployment leaves the worker's old role to remove once
  ([AI Foundry without keys](osdu/docs/reference/guides/estate-security.md#ai-foundry-without-keys)).
- **A findBy line meets fields of one repeated array in one item of it.** `NameAlias.AliasName = curve_id and
  NameAlias.AliasNameTypeID = $dataset.alias_name_type` finds only the record holding both in one alias; a record holding
  the name in one alias and the alias set in another no longer meets it, and a record whose aliases multiply past 64 name
  and set combinations is indexed again. The pairing needs the array cached whole (`data.NameAlias`): a line comparing
  two paths into one array that the cache keeps as fields of their own is refused by the preflight and holds its records
  until a refresh of the changed cache flow. Records rendered before this change through a match across items are not
  tagged by a refresh, since what they recorded still holds: a `plan` run with `rerender` lists those that now render
  differently, and a `deliver` run with `rerender` sends only them. A record that keeps both values but no longer in one
  item is a change that tags the records found by it
  ([fields of one repeated array](osdu/docs/reference/flow/mapping-lookups-composite.md#fields-of-one-repeated-array)).
- **A field holding OSDU references is met by the code they end with.** A findBy comparison on `UnitOfMeasureID`, or on an
  alias's `NameAlias.AliasNameTypeID`, finds the record holding
  `dev:reference-data--AliasNameType:Cased%20Hole_STAT_ILT_Interpreted:` by `Cased Hole_STAT_ILT_Interpreted`, by
  `Cased%20Hole_STAT_ILT_Interpreted` or by the id, as a line on `id` meets a record's code, so a row naming reference
  data without a partition finds it; on a line of several it is met in one alias with the name. Only a value no record
  holds as written is compared so, at every step, so a line that found a record, or several, finds the same; a line that
  found nothing may find one the next time its records are rendered, and a refresh does not tag them for this alone. A
  `$findAll` key is compared as before
  ([a field holding OSDU references](osdu/docs/reference/flow/mapping-lookups.md#special-values)).
- **A findBy line naming a property the records do not hold, where they hold it with an ID suffix, is refused.**
  `NameAlias.AliasNameType`, against a cache holding `data.NameAlias` whole, fails the preflight naming
  `NameAlias.AliasNameTypeID`, the property OSDU's alias items hold, so a delivery flow whose mapping compares it stops
  until the line is corrected, where it used to find nothing by that line and let a later one decide. A render finding
  nothing by such a line names the property too, and a path into a value the cache holds whole that no record holds is
  warned of as such ([what is checked](osdu/docs/reference/flow/mapping-lookups-composite.md#what-is-checked)).
- **A value several records rightly share points to another field.** The hold for one field's value that several records
  answer to says, as a line of several already did, to compare another field that tells them apart, as well as to make
  the value exact ([how a value is matched](osdu/docs/reference/flow/mapping-lookups.md#how-a-value-is-matched)).
- **Copy in a trace takes only the problem lines while only they are shown.** With a trace panel showing its warnings
  and errors alone, **Copy trace** is **Copy problems** and puts those lines on the clipboard, each with its time, level,
  step and message and its SQL and error under it, in the layout of a run's whole trace text; **Download** still saves
  the whole trace. A repository sync's or a discovery's trace now copies and downloads in that same layout, with the date
  and level its lines lacked ([a run an action starts](osdu/docs/reference/concepts/gui.md#a-run-an-action-starts)).
- **A key match weighs its threshold against the rows it could still mark.** The share is of the target's rows within its
  filter, and when it marks, those not marked yet, so rows marked long ago no longer dilute it: after a large removal, a
  broken read of what is left is held instead of marking everything. A table with many marks withholds sooner than before
  ([the key match's threshold](sqlflow/docs/reference/flow/ing-match-keys-threshold.md)).
- **A key match that withholds its marks is a run warning.** The ingestion run still succeeds, now with a warning its
  warning count includes, keeps what it withheld in `run.json` (`result.matchKeys`), and leaves the note
  `SqlFlow_MatchKeysWithheld` on its table until a key match marks again; leaving or dropping the note needs `ALTER` on
  the table, and a refusal is a warning
  ([the key match's threshold](sqlflow/docs/reference/flow/ing-match-keys-threshold.md#a-withheld-action)).
- **OSDU Delivery runs on .NET 10,** the long-term support release, supported to November 2028; .NET 9 left support on
  2026-11-10. A local run needs the .NET 10 SDK, which `dev.bat` and `./dev.sh` offer to install, and the images build
  on the .NET 10 bases (Ubuntu 24.04) ([run it locally](osdu/docs/reference/guides/run-locally.md#what-you-need)).
- **A personal access token lives at most a year** (`ControlPlane:Auth:MaxTokenDays`, default 365): a longer expiry is
  refused, one asked for with none (`sqlflow login --no-expiry`, the Access tokens page's old default) is given the
  year, and the page starts at 90 days. Set it to 0 to allow tokens that never expire; tokens made before keep their
  expiry ([personal access tokens](sqlflow/docs/reference/concepts/authentication-and-identity.md)).
- **Each role does what its scopes allow, and no more.** Read, operate and author routes now check their scope, as admin
  routes did: a viewer reads, an operator also runs, syncs and authors, an admin also administers, and registering,
  editing or removing a repository source is an admin's. A viewer no longer runs report queries, compute tasks or
  explorer reads. Before deploying, give everyone who runs flows the operator role
  ([what a viewer, an operator and an admin may do](osdu/docs/reference/concepts/authentication-and-identity.md#what-a-viewer-an-operator-and-an-admin-may-do)).
- **An Entra user's role is the app role Entra assigns them,** `SqlFlow.Admin`, `SqlFlow.Operator` or `SqlFlow.Viewer`,
  applied at every sign-in; anyone with none of them, `SqlFlow.User` included, is a viewer, and the Users page no longer
  edits it. Before deploying, assign the roles to groups (`azure_ad_role_group_object_ids`)
  ([assigning the Entra app roles](osdu/docs/reference/concepts/authentication-and-identity.md#assigning-the-entra-app-roles)); a registration the deployment does not
  create (`provision_entra_app = false`) is given the three roles by hand first
  ([a registration the deployment does not create](osdu/docs/reference/concepts/authentication-and-identity.md#a-registration-the-deployment-does-not-create)).
- **While Entra signs people in, password sign-in is the break-glass admin's alone,** and no other account is given a
  password; `ControlPlane:Auth:LocalSignIn: all` reopens it
  ([break-glass only](sqlflow/docs/reference/concepts/authentication-and-identity.md#password-sign-in-is-break-glass-only-with-entra)).
- **An AI assistant or MCP client starts nothing destructive.** A delivery's reverse, undo, remove and delete-ledger, an
  inventory's remove and restore, a removal flow's run, and the routes that remove, reverse, delete or purge answer it
  with 403 `Not available to an AI client`; a person runs them in the GUI or with the CLI. A schedule is not fenced:
  `run_schedule` fires one that removes records as the GUI's Run now does
  ([what an AI client cannot start](osdu/docs/reference/guides/mcp.md#what-an-ai-client-cannot-start)).
- **A git credential goes only to an https remote on an allowed host:** the GitHub App's host, or one
  `SQLFLOW_GIT_CREDENTIAL_HOSTS` lists, which the templates set from `repositories`
  ([git credentials](sqlflow/docs/reference/concepts/control-plane.md#git-credentials-a-reference-never-a-secret)).
- **A flow's HTTP requests reach only what the host's network policy allows,** judged on every address a name resolves
  to, with each redirect checked. A private target needs its range in `SQLFLOW_ACQUIRE_PRIVATE_NETWORKS` (the templates
  set it from `privateNetworks`), loopback needs `SQLFLOW_ACQUIRE_ALLOW_LOOPBACK`, and `verifyTls: false` needs
  `SQLFLOW_ACQUIRE_ALLOW_INSECURE_TLS`
  ([acquisition network settings](sqlflow/docs/reference/concepts/environment-variables.md#acquisition-network-settings)).
- **Each app reads only the vault secrets it needs, and the vault has purge protection.** List the secrets flows name
  directly in `flow_vault_secrets` (`["*"]` keeps the whole vault); set `key_vault_purge_protection_enabled = false`
  first in an environment that is torn down and made again, since purge protection cannot be turned off; a Bicep estate
  removes its old vault-wide grant by hand; Terraform now needs the azapi provider
  ([who reads which secret](osdu/docs/reference/guides/estate-security.md#who-reads-which-secret)).
- **The deployment rolls each app to the digest its build produced,** so a moved tag cannot change what runs; the GUI
  image serves from nginx 1.31; `main` requires the CodeQL and Dependency review checks once the repository settings are
  applied ([the images](osdu/docs/reference/guides/deployment.md#the-images)).
- **The OpenAPI description is served to signed-in callers alone**
  ([control plane](sqlflow/docs/reference/concepts/control-plane.md#authentication-and-scopes)).
- **A removal flow's Trigger run dialog asks nothing about its removals.** It listed the partition and every removal
  with its delivery flow under a checkbox, which read as a choice of which delivery flow to remove from, though the
  flow's document names it and nothing ticked ran them all. A run from the dialog carries out every removal the document
  declares, in the title bar's partition, as a schedule's run does; a run of some is `sqlflow run` with `entries` in its
  payload ([a removal flow's run](osdu/docs/reference/flow/removal.md#a-run)).
- **Building the MCP servers needs Rust 1.95.** merman, which draws `render_diagram`'s diagrams, builds with nothing
  older, so a build with Rust 1.94 stops at it; the images (`osdu/deploy/docker/mcp.Dockerfile`, SQLFlow's
  `Dockerfile.mcp`) build on `rust:1.95-slim-bookworm` ([diagrams from the MCP server](sqlflow/docs/reference/guides/mcp-diagrams.md)).
- **The MCP server's `validate_flow` asks the loader as well.** Beside the key census's check, it validates the document
  with the loader a run uses, through the `sqlflow` command line packaged beside the server (`sqlflow validate --stdio`),
  so an assistant sees what a run would refuse a flow for across keys (two keys that exclude each other, a key another
  needs, a value out of range). Each problem names the check that found it, `path` names where the document lives, and an
  answer that starts `OK:` says when the loader's check could not run
  ([the MCP server](osdu/docs/reference/guides/mcp.md#documentation-and-flow-language)).
- A pre flow rebuilds its typed view on every run, also when it finds no new file, so a column or type declared in its
  transform reaches the view (and the ingestion flow adds or converts it in its target) on the next run, not when the next
  file lands. Inference no longer re-types a column the view already has. An ingestion run reports every pending,
  refused or manual type change as a warning, and stops before writing when a value would change on its way into a
  column that kept its type ([Column type changes](sqlflow/docs/reference/concepts/column-type-changes.md)).
- **The lineage graph's bar is one row.** The graph showed every control at once: two rows of labelled groups over a
  line that said most of them again. The bar now holds what is chosen every time (the search, the scope, how much is
  drawn, **What moved**). **View** holds how the drawing is made (the wave range, kinds, folders and stacks, described
  steps, the layout), each choice saying what it does, and wears a mark while one differs from how the scope opens. The
  line under the bar counts what is drawn, names the traced node while a node is traced, and names only the reductions
  made. Nothing stands on the canvas but the drawing and one control in its lower left corner, whose tools are glyphs
  that say what they do on hover: a trace's side (three arrows pointing the way each side lies) and reach (the count of
  hops, which opens its choices) while a node is traced, and the zoom, under a map of the drawing when it is too large
  to see whole. A node's details dock to the canvas's right edge. **More** holds Download as SVG and the object
  explorer. Every choice and every link works as before; a level's node count is on hover ([reading the lineage
  graph](sqlflow/docs/reference/guides/lineage-graph.md#trace)).
- **`sqlflow records adopt --key` takes the partition typed back.** Every adoption from the command line now takes
  `--confirm <partition>`, records named by `--key` as well as every record or an issue's, the rule the API's flow routes
  already kept; a command without it, or with another partition, asks nothing. The refusals of a release or an adoption
  are decided once, in the engine, for the API, the CLI and the MCP server alike
  ([records adopt](osdu/docs/reference/cli/records.md#records-adopt)).
- `reliability.maxRequestBodyBytes` bounds each block of a file going to an Azure location, rather than holding a file that can be split. It still
  holds a file that has to go in one request ([large files](osdu/docs/reference/flow/large-files.md#a-request-body-ceiling)).
- **Acting on every record of a flow has to be asked for by name.** A release, a redelivery, bringing records up to date
  (and its preview) and deleting from the ledger take `all: true` for every record; a request that names no records
  (no `keys`, no `filter`, no `all`), such as a missing body, is refused with 400 where it used to act on every record of
  the flow, and one that names them more than one way is refused too. A release by keys takes at most 25,000, as a
  redelivery does. `sqlflow records release` needs `--key`, `--issue` or `--all`, where leaving them out released every
  blocked record. The GUI and the MCP server already said which records they meant and act as before
  ([interventions](osdu/docs/reference/concepts/api.md#interventions), [records release](osdu/docs/reference/cli/records.md#records-release)).
- `InsertedDate_DW` and `UpdatedDate_DW` are columns every dimension's table has, so a dimension flow naming an attribute,
  an element field, or its key's or value's column (`columns:`) after either is refused when it loads
  ([labels and attributes](osdu/docs/reference/flow/dimension-attributes.md)).
- **The Delivery page's search filters its flows.** The field first in its header narrows the flow cards to the flows
  whose card shows every word typed (name, path, batch, partition, or a verdict such as failed or held) and says how many
  match, where it used to open the Records page looked up for the term; a record is still looked up from the home page
  and on Records ([the Delivery page](osdu/docs/reference/concepts/gui-ledger.md#delivery)).
- **Set Control Plane URL** in the VS Code extension is replaced by **Switch or Add an Environment**, and moving to
  another control plane closes the pages open from the one before, since their addresses name its flows, runs and
  records ([environments in the extension](osdu/docs/reference/guides/vscode-environments.md#switching)).
- **Delete ledger and Remove work several pages of records at once.** They worked one page of 500 records at a time,
  and removed what each record's deliveries had registered (a file delivery's `dataset--File.Generic`) with a call of
  its own. A removal now runs `parallelism.recordsAtOnce` pages at once (8 by default), each sized so every lane has
  work, under the flow's rate limit; the datasets of a page go in one bulk call per 500. What a refusal or a failure
  does is unchanged: the ledger is deleted only once OSDU answered for every record
  ([how a removal works through many records](osdu/docs/reference/concepts/removal-and-reversal.md#how-a-removal-works-through-many-records)).
- **A run an action starts shows as it starts.** **Delete ledger**, **Redeliver**, **Sync timelines**, **Release
  blocked**, **Adopt**, **Remove**, a reversal and the other actions that queue a run open the run's live trace in the
  bottom panel, with **Open run** to its page, and keep it behind the title bar's trace indicator once the panel is
  closed, where they raised a toast alone. While any run of a delivery flow is queued or running, its **Delivery**,
  **Records** and **Submissions** tabs name it, with how long it has run, what it is doing, **Trace** and **Open run**
  ([a run an action starts](osdu/docs/reference/concepts/gui.md#a-run-an-action-starts)).
- **The page that approves a sign-in from your editor or terminal looks like a device sign-in, not a second login
  page.** One card on the brand's navy field shows your editor or terminal linked to the product, the code in a box per
  character to compare with the one your tool shows (typed or pasted in any case, with or without its dash), the account
  it signs in as with **Use another account**, and **Deny** and **Approve** side by side
  ([the device-authorization grant](sqlflow/docs/reference/concepts/authentication-and-identity.md)).
- **A delivery flow's runs count records.** A delivery flow's **Runs** tab, and the runs board filtered to delivery
  flows, show what each run **Delivered**, found **Unchanged**, **Held** and **Failed** in place of SQLFlow's Rows
  loaded, Inserted, Updated, Deleted and Files, which a delivery run never reported and which showed a dash on every row.
  On a run's page, **Unchanged** now also counts the records OSDU already held when the run came to send them, and a
  drain's count shows where it showed a dash. A run started from the command line keeps what it reported, so its page
  and the lists show its counts too, where they showed a dash
  ([a delivery flow's page](osdu/docs/reference/concepts/gui.md#a-delivery-flows-page)).
- **A `$findBy` or `$findAll` text reads the mapping's parameters.** A quoted text such as
  `'{$param.dataPartition}:master-data--GeoPoliticalEntity:NO:'` is compared with its parameter's value, as every other
  literal is, where it was compared with the token itself and matched nothing; a parameter the mapping does not declare
  in such a text is now refused when the mapping is read ([findBy lines](osdu/docs/reference/flow/mapping-lookups.md#findby-lines)).
- **A modifier's text written as a number YAML reads back otherwise is refused.** An unquoted `01`, `1.0`, `1e3` or
  `TRUE` in a replace, `otherwise`, `equals` or split's `separator` was read as `1`, `1`, `1000` or `True` and delivered
  so; the mapping is now refused naming the line, and quoting the value keeps it. An unquoted value that reads back as
  written (`1`, `2.5`, `true`) is taken as before
  ([rules that hold for every modifier](osdu/docs/reference/flow/mapping-modifiers.md#rules-that-hold-for-every-modifier)).
- **The Records tab says what a link narrowed it to.** A run, a submission, an issue or a set of missing values a link
  narrowed the list to is a chip at the top of the list, read as a sentence (**Touched by run …1a2b3c**) whose id opens
  what it names and whose cross drops it, with **Clear all** for several; the status and access pickers show when they
  are set. The run's chip says its operation, how it ended and when, leads from a part of a split delivery to the whole
  run, and says when the run worked in another interface or partition, with the way there. A run now keeps narrowing the
  list when another interface is picked ([a delivery flow's page](osdu/docs/reference/concepts/gui.md#a-delivery-flows-page)).
- **An issue names the property its records are held for.** A property name in brackets (`tags['dra.securityClassification']`)
  is kept in an issue's pattern rather than read as a value (`tags['<value>']`), so records held for two properties are two
  issues, each naming its own. A record blocked before this version keeps the issue it was sorted into until it is blocked
  again ([issues](osdu/docs/reference/concepts/record-lifecycle.md#issues)).
- **Signing in looks like the product.** In the VS Code extension, the side bar before you sign in shows the product
  and its pitch, the control plane you sign in to with whether it answers, and **Sign in**; while your browser is open it
  shows the code to approve, with **Open the page again** and **Cancel**. The GUI's page that approves the code stands on
  the login page's brand field, names the account the client will act as and what it may do
  ([signing in](osdu/docs/reference/guides/vscode.md#signing-in)).
- **The MCP tool `get_cli` is `get_environment`.** Beside the command line's path it says how to call it where the
  assistant runs, which control plane it reaches, and its verbs with what each does, the delivery module's among them; the
  server's instructions send an assistant to it before work a script does better
  ([the command line](osdu/docs/reference/guides/vscode.md#scripting-with-the-command-line)).
- **A build's command line is `sqlflow`.** The OSDU Delivery command line builds as `sqlflow`, the name every document
  gives it, where a build made `SqlFlow.Delivery.Cli.Host` beside SQLFlow's own `sqlflow`, which has none of the delivery
  verbs; a script that ran `SqlFlow.Delivery.Cli.Host` from a build folder runs `sqlflow` now
  ([getting started](osdu/docs/reference/guides/getting-started.md)).
- **A dimension's full load writes only the keys whose content changed.** A key, a record id and a collected text are
  found by their text under a unique index, where they were found by a SHA-256 of it, and a key keeps the hash of its
  objects and of the attribute values read through its record: a build writes only the keys whose hash moved, and lays
  out the dimension's table rows of those keys alone. A weekly full load of a dimension that did not change writes few
  rows however many it reads: on a reproduction of a well log curve dimension (10,602 logs, 116,622 curves of 17 fields),
  the write went from 43 seconds to 3 and the full load from 67 to 21. The `dim_` tables lose their `key_hash` column and a view joins a table on its key's text (`IX_key_text`). A key longer
  than 800 characters is left out, where 1,024 were kept; an OSDU id is about a hundred. The migration empties the
  records keys were read through and held by, so every dimension's next build loads in full and lays its table out
  whole ([decision 0058](osdu/docs/wiki/decisions/0058-dimension-keys-by-their-text.md),
  [staging](osdu/docs/reference/flow/dimension-staging.md)).
- **A dimension's `dim_` table is clustered on its `id`.** Its rows are kept in the order of the identity, where they were
  kept by partition, key number and `id`, so its other indexes carry the row's `id` alone; `IX_key` (`partition`,
  `key_id`, `id`) is a unique nonclustered index a build's writes seek. A table laid out before is laid out again once, on
  its dimension's next build ([the dimension's table](osdu/docs/reference/flow/dimension-table.md)).
- **The render context keeps each cached value once.** Every value of every set a delivered record was built from
  repeated what it was read from, its hash and its text; a value is now one row
  ([`osdu.CacheSetValue`](osdu/docs/reference/tables/cache-set-value.md)) however many sets hold it, and a set's entry is
  the set's number beside the value's. On a reproduction of four million rows in 12,500 sets the tables went from
  2,290 MB to 482 MB. The migration carries the context over row for row in its own transaction and checks the count, so
  the first start after the update takes longer the more a ledger holds (31 seconds for those four million rows on a
  workstation); the hourly sweep now also removes the values no set holds
  ([The render context](osdu/docs/reference/concepts/storage-and-retention.md#the-render-context),
  [decision 0059](osdu/docs/wiki/decisions/0059-cached-values-kept-once.md)).
- **A dimension reading `elements` is keyed by `id`.** A key's objects are its own record's, numbered in the order the
  record holds them; a dimension declaring `elements` on another `path` is refused where its document is read, naming
  the rule ([elements](osdu/docs/reference/flow/dimension-elements.md)).
- **A spread dimension build deals its dimensions by the time each is expected to take.** A dimension is weighed by the
  records it reads times the seconds a record took in its last full build, so one that writes many rows a record (a log's
  curves) has a part of its own; the spread's log line says how the dimensions were weighed and about how long each part
  is expected to take ([builds over nodes](osdu/docs/reference/flow/dimension-nodes.md#how-the-dimensions-are-dealt)).
- **Idle workers are removed after two minutes at most, and sooner the more of them are idle.** An idle worker is
  compute paid for nothing, and a delivery split over many nodes leaves one per part behind. With managed workers, the
  idle workers a pool can spare now share `IdleMinutes` (2 by default, where each waited 5): one waits two minutes, and
  of six, three leave after 30 seconds, then one each after 40, 60 and 120, never sooner than 30 seconds. A running job
  keeps its workers: while a schedule still has steps waiting to start no idle worker leaves, and while runs are
  executing each idle worker waits the whole two minutes, so the shorter, shared wait applies only once a pool has
  nothing queued or running. With an autoscaler, the worker
  templates take an idle pool to zero a minute after its last work, where the platforms waited five; this applies once
  the worker template is deployed again
  ([managed workers](sqlflow/docs/reference/guides/deployment.md#managed-workers-the-control-plane-starts-its-own-workers),
  [scale-in](osdu/docs/reference/guides/deployment.md#scale-in-placement-and-the-modules-own-settings)).
- **`Dispatch:LongPollSeconds` and `Dispatch:NodeFlushSeconds` may add up to 50 at most.** A control plane set to more
  (the defaults are 30 and 5) refuses to start and names both settings: a node's last poll reaches the Nodes page one
  parked poll and one flush later, and past the 60 seconds a node counts as online for, every worker read offline between
  polls and an autoscaler stopped counting the busy ones
  ([configuration](sqlflow/docs/reference/concepts/control-plane.md#configuration)).
- **The Schedule timeline opens on its latest two days, for planning where a new schedule fits.** One line over the chart
  gives the free window, the busiest hour, the average run, the runs and the active schedules, where six tiles in two
  rows pushed it below the fold; the free window is shaded on every day, and counts the hours a run executes in, not only
  the hour it starts. The overview switches between the latest days and the whole window, a zoom now holds through the
  page's refresh, and a disabled or paused schedule no longer marks a next fire
  ([the menu](osdu/docs/reference/concepts/menu.md)).
- **A flow renamed and changed in its own file is suggested to take its old ledger over.** The Orphaned ledgers page counts
  the file a missing flow was last declared in (**same file**) above its mapping and folder, so the flow now declared there
  is suggested even where several flows share the folder; and rows without a suggestion can be selected too, for a
  deletion ([taking them over](osdu/docs/reference/concepts/renaming-a-pipeline.md#missing-documents-and-taking-them-over)).
- **The explorer's partition's own groups sit under one Custom row.** Groups the OSDU data definitions do not name, and
  the namespaces of types naming no group, fold under **Custom** after OSDU's own groups; a partition's own kind of an
  OSDU type stays under that type. Browse OSDU's choice reads **OSDU standard** and **Registered in** the partition, the
  standard schemas' summary links to the partition's custom schemas, and **Custom only** is **Custom schemas only**.
- **A schedule's Run now and an external trigger's fire are recorded as asked for.** Their runs carry the trigger source
  `manual` and name the person or trigger, where they read as the schedule firing on its own (`schedule`); past runs
  are corrected the same way when the control plane upgrades, and a schedule fired behind its parents records `chain`.
  The OSDU kinds' Requested by column on the runs board gives way to the board's own Started by
  ([what started a run](sqlflow/docs/reference/concepts/what-started-a-run.md)).
- **A partition's cache keeps its newest 3 versions.** Every refresh prunes the records of the older versions, however
  recently they were replaced, where before it kept every version replaced in the last 7 days (`retentionDays`), which
  still prunes a version among the newest once it is older. The current version, the one it replaced and pinned versions
  are kept as before, and a pruned version stays listed under History
  ([Retention](osdu/docs/reference/concepts/partition-cache.md#retention)).
- **Dimension views no longer need `target.connection`, and a target in another database is built there.** A flow
  naming no target keeps its views beside its tables in the catalog; one whose `target.connection` reaches another
  database than the module's, refused before, now keeps its tables and views in it
  ([Dimension target](osdu/docs/reference/flow/dimension-target.md)).
- **The render context keeps only the sets of cached values a record points at.** Every hour the control plane removes
  each set no record points at, as its set or the one it is held on, that no render has used for a day, with its values
  (`osdu.CacheSet`, `osdu.CacheSetEntry`). A record's set is replaced whenever a render reads other values, and nothing
  reads the sets it left, which on a working estate had come to hold half the database. The change log
  (`osdu.UpdateTag`) stays ([The render context](osdu/docs/reference/concepts/storage-and-retention.md#the-render-context)).
- **A dimension keeps only its latest state.** A key or value a build no longer finds is still marked removed by that
  build, and the next build's write now deletes it before it merges, with its attributes, elements and records, 25 keys
  a round under the dimension's lock; a key that comes back is a new arrival with a new id. Each change in the log keeps
  its key's and values' text (`osdu.DimensionChange` `Original`, `FromValue`, `ToValue`, migration DimensionChangeTexts,
  module version 1.69.0), so it still names what left ([What a build keeps](osdu/docs/reference/flow/dimension.md#what-a-build-keeps)).
- **An inventory's export has a `name` column after `id`**, so a script reading its columns by position reads one column
  further along from `kind` on ([export](osdu/docs/reference/cli/inventory.md#export)).
- **An inventory's storage read (`read: storage`) and its missing checks read records by id, 100 to a request.** They read
  each id's system properties with its name through `POST /query/records`, asking only for the properties a record is
  named by, where the headers route took 1,000 ids a request and returns no data: a storage build sends about ten times
  the read requests it did. A removal still checks ids through the headers route
  ([Reading OSDU](osdu/docs/reference/flow/inventory.md#reading-osdu)).
- **The Assertions page says what is wrong in words, worst first, and an open assertion reads as a brief.** The summary
  is a ring of how the assertions stand, the verdict, and the **Largest gaps** named (`Nothing found, 62 expected`),
  each opening its assertion; a square of the map draws a mark for each of its assertions; and what needs attention is
  listed with the most that does not hold first, a row leading with it (`172 short of 812 (21.2%)`). In an open
  assertion a check that does not hold is a card with its figures in a row (**Expected**, **Found**, **Short by**) over
  one bar that draws them, what is missing hatched, in plain words (`5 records`, `at least 5`); the records that fail it
  are gathered by why under **Where it does not hold**, and each value a row of proof values differs in is a line of
  **Expected**, **Found** and **Off by**. An answer of an OSDU service is said by the service and what it answered, with
  the text as written a click away. The checks that hold are a line each, what the assertion is about and how it was
  checked stand beside them with a step to the next, and the downloaded dashboard reads the same
  ([the dashboard](osdu/docs/reference/flow/assertion-sets.md#the-dashboard),
  [an open assertion](osdu/docs/reference/flow/assertion-sets.md#an-open-assertion)).
- **A check shows what it tested and the values it read, in place of saying in words that it holds.** A check's line is
  its mark, what it tests, whole (`data.WellboreID resolves to a master-data--Wellbore`, `record count equals 1`), under
  the name its document gives it, and the value it found (`COMPOSITE`, `m (3), gAPI (2), g/cm3, +5 more`), where it read
  a name, a fragment of the rule and `The record passes`. Any check opens on what it did: what it tested, how it found
  out, what it found, and the values it read, each beside whether it holds. A check's outcome keeps its `criterion` and
  its `readings` (the values of a field, the references looked up, the legal tags, the groups, each proof value of a
  row with what it had to be and what the record holds), in the API and in a JSON report; a result recorded before a
  run kept them shows how many it judged until the assertion runs again
  ([what a check keeps](osdu/docs/reference/flow/assertion-sets.md#what-a-check-keeps)).
- **The Mappings and Templates grids page their rows as the audit trail does, and say what is wrong first.** Each lists
  a page of rows, its foot picking how many a page shows and moving to the previous and next page, where a grid fitted
  to the window scrolled inside itself and hid how many rows were below. The rows of several repositories are listed
  under a heading for each, with its count and when its sync last saw it, in place of a repository and a synced column
  on every row; a mapping that does not load, or a file that holds no template, says why in its row, and a line over
  the grid counts them with **List only these**. A mapping's row adds its description and links its template version
  to Templates; Browse OSDU opens a kind from its row, marks only a schema that is not published, puts its search
  first, and pages through every kind of a release or a partition, where it listed the first 200
  ([the Build pages](osdu/docs/reference/concepts/gui-build.md#mappings)).
- **Explain sits beside a page's title.** The question-mark button after a page's name (at the end of the lineage graph's
  toolbar) has the assistant explain the page; it no longer takes room at the end of the tab strip
  ([Explain](sqlflow/docs/reference/guides/chat-assistant.md#explain)).
- **A detail page's header is lean.** A flow's, a run's, a repository's and a submission's page show the same facts in
  about two thirds of the height: the identifiers on the line under the title, and each fact's caption beside its value,
  so a dozen facts take a line or two and the page's own content starts higher
  ([the page scaffold](sqlflow/gui/DESIGN.md#71-page-scaffold)).
- **The lineage graph draws what you ask for instead of everything it knows.** A repository is a scope and opens as its
  flows alone, laid in one band per wave so every arrow runs with the plan's order; **Show** adds the objects flows hand over, everything, or the data alone; look-alike
  nodes draw as one stack, and a folder's flows as one node when asked; the wave filter is a range; the legend hides kinds; and **Trace** draws only what is upstream
  and downstream of one node, by hops and by side. A line under the bar says what is drawn and takes each reduction back,
  a level too wide for one line is laid in staggered lines, **Layout** turns the graph left to right, and the two views
  named Flows and Objects are now levels of **Show**. Links to the
  earlier page still open ([reading the lineage graph](sqlflow/docs/reference/guides/lineage-graph.md),
  [OSDU flows in lineage](osdu/docs/reference/concepts/lineage.md#where-you-see-it)).
- **`GET /api/v1/lineage/project-graph` draws a whole repository.** A `repoId` with no `project` seeds every active flow
  of the repository; it answered `400` before
  ([the control plane](sqlflow/docs/reference/concepts/control-plane.md)).
- **A schedule's name opens its run board, and its flow count opens its flows.** On the Schedules page a click on a
  schedule's name opens the board **Run now** opens, where Start fires it, in place of the Runs page on its runs (its last
  fire is still a click on Last run, and its history the Runs page's Schedule filter). The flow count opens the Pipelines
  page on the schedule's flows, a schedule of one flow included, which went to that flow's page
  ([Reading a schedule's plan](sqlflow/docs/reference/flow/schedule.md#reading-a-schedules-plan)).
- **The explorer's dimension builder tells the dimension as a story of steps, and opens the record a key names itself.**
  From the records read, one row per key, named by a value, with columns, cleaned, it makes a table whose example row
  ends it; only the step asking for a pick says what to do, each step's settings open in place, a problem is said at its
  step, and the YAML is a view of its own. The + beside a value, whose tooltip says what the value can be, offers **One
  row for each value**, **Collect into a column**, **Name each row by this** and **Add as a column**, and **Open the
  *type* record** opens the example key's record on the trail, from a record of the kind found holding it when none is open
  ([building a dimension in the explorer](osdu/docs/reference/concepts/explorer-dimension-builder.md)).
- **A cache flow's table type captures up to 1,000,000 rows, where it stopped at 100,000, and `types[].maxRows` sets
  another number, up to 5,000,000.** A table holding more than its type takes still refuses the capture, now naming the
  number and the key to raise; a plan warns first, and a pipeline's `cache.before` step reads the table with the same
  number ([more rows than a million](osdu/docs/reference/flow/cache-origins.md#more-rows-than-a-million)).
- A mapping key holding a dot under `data` (`GeoContexts.FieldID:`) is read as one property name and refused by the preflight,
  `sqlflow check` and the builder, which name the path it meant, rather than refused as the mapping is read, so
  `sqlflow validate`, which reads no template, no longer reports it; a key holding a dot directly under `record` is still
  refused as it is read ([property names holding a dot](osdu/docs/reference/flow/mapping-property-names.md)).
- **A click on a mapping's overview keeps a part lit, and a double click opens its details.** A click on a property, a column,
  a table or a line from one opened the panel over the canvas; it now only lights and shades the part, and a double click or
  Enter opens the panel, which then follows what is clicked until it is closed. Space opens or closes a section, which Enter did
  ([a mapping's overview](osdu/docs/reference/concepts/mapping-overview.md#working-with-it)).
- **A schedule runs every flow of a wave at once unless it sets `maxConcurrency`, so a fire with more work than one node
  takes asks for more nodes.** A schedule that left the key out ran four flows at a time, one node's run slots, so its
  fire never brought up a second node. Set `maxConcurrency` on a schedule whose flows should spare something they share
  ([deployment](osdu/docs/reference/guides/deployment.md#the-images)).
- **A schedule's flows wait only for the flows of the same run they depend on.** A flow that another schedule's deliveries
  ordered, such as a cache refresh behind a reference-data delivery, waited in its own schedule's run as though those
  deliveries ran there too; the sixteen cache flows of one estate ran as four waves where they now run as one
  ([lineage](osdu/docs/reference/concepts/lineage.md#how-the-nodes-order-flows)).
- **Access restrictions and Partitions are in the menu's Admin group, with every other page an admin runs**, where they
  were under OSDU. The group is shown to admins only; anyone signed in still opens both pages by their address, and
  Partitions from the title bar's partition picker ([the menu](osdu/docs/reference/concepts/menu.md)).
- **The Delivery page's cards lead with what needs someone, and the flows that do come first.** Each card shows its flow's
  records as a ring of shares in place of the bar across it, a verdict under the name (failed, held and whether they can be
  adopted, drifted, delivering, all delivered) that links to where it is acted on and says why on hover, the delivered,
  pending, held and failed counts each opening those records in the flow's Records tab, and when the flow last delivered,
  was verified and took a submission. The page heading counts only what asks for someone, and a flow's Records tab opens
  narrowed by `?status=`, `?drifted=true`, `?stepHeld=true` or `?restricted=true`
  ([the Delivery page](osdu/docs/reference/concepts/gui-ledger.md#delivery)).
- **The GUI opens in the Equinor design's dark mode until a person picks a design**, where it opened in SQLFlow's design in
  the operating system's mode. A browser that kept a light or dark choice opens in the Equinor design in that mode; the
  SQLFlow design is one pick away in the title bar's menu ([the designs](osdu/docs/reference/concepts/gui-designs.md)).
- **Only a person records a verdict on an assistant's answer.** The confirm endpoint refuses a GUI chat run's own token
  ("A verdict is the person's"), where the model's confirmation was stored as the person's; the person confirms with the
  row under the answer, and the Slack bot still confirms under its own credential
  ([AI in OSDU Delivery](osdu/docs/reference/concepts/ai-features.md#what-a-model-may-do)).
- **Explain is off on every view of record content.** A record's Source and Render tabs, a preview, a cache item, a cache
  change's values and the record a mapping overview renders no longer offer Explain, so no record content or source row
  is sent to the assistant's model outside a `!` question
  ([AI in OSDU Delivery](osdu/docs/reference/concepts/ai-features.md#what-a-model-is-sent)).
- **The activity bar opens the pages worked in most, in one click.** Its icons are the Assistant, Delivery, Repos,
  Schedules, the Explorer, Mappings and Assertions, under a menu button that shows and hides the side bar; they were an
  icon per menu group, which only unfolded that group in the side bar. A shortcut is lit while its page is shown and
  selects its entry in the side bar's menu, and every other page is in the side bar
  ([the activity bar](osdu/docs/reference/concepts/menu.md#the-activity-bar)).
- **Nodes is listed under Operate, beside Runs.** It was under Operate's Health section, which starts folded, so it could
  not be seen under Operate ([The menu](osdu/docs/reference/concepts/menu.md)).
- **A record's Render sets what it renders to now on the left and what OSDU holds on the right**, under headings that name
  each side (**Rendered now**, **In OSDU** with the version read) in the foreground rather than in small grey type. Every
  comparison's Explain and Copy name its sides by those headings ([a record's page](osdu/docs/reference/concepts/gui-ledger.md#a-records-page)).
- **"Sign in with Microsoft" signs in in the same tab, without the account picker.** The page goes to Microsoft's sign-in
  and comes back, where it opened a popup that always asked which account to use. When **Username** holds an email address
  (it holds the last sign-in's name) Microsoft signs that account in straight away; otherwise it asks only when the browser
  holds more than one account. A sign-in started from a link returns to that page ([Entra single sign-on](sqlflow/docs/reference/concepts/authentication-and-identity.md#microsoft-entra-id-single-sign-on)).
- **A search on a mapping's overview zooms to what it finds.** Once the typing stops in **Property or column**, the canvas
  frames the properties found and the columns they read, close enough to read (up to 140%, never under 100%), with each
  property found and each column the search names shaded. Clearing the search takes the view back to where it was, unless it
  was moved since ([a mapping's overview](osdu/docs/reference/concepts/mapping-overview.md#working-with-it)).
- **An assertion stands by its latest result of the assertion as it is now.** A disabled assertion counts as disabled, with its
  reason, whatever an earlier run found, where it counted as not run; and one whose latest result checked an earlier version of
  it is not run until a run checks it as it is, where it showed that old outcome. `sqlflow assertions status` says the same, and
  its JSON carries `standing` and `why` in place of `outcome` ([where an assertion stands](osdu/docs/reference/flow/assertion-sets.md#where-an-assertion-stands)).
- **Only the latest status of assertions is kept.** A run that completes removes its flow's earlier runs whose results later
  runs replaced, each whole, so a flow keeps its newest run and the runs holding an assertion's latest result; earlier reports
  and their links are gone ([only the latest status is kept](osdu/docs/reference/flow/assertion-sets.md#only-the-latest-status-is-kept)).
- **A report reads each check once.** A run's report and a set's show each check's result, what it expected (its warning band,
  the values left out and the day the values were stated beside it), what it found and why, in place of the columns that
  repeated them, with the query and the template under **How it was checked** ([the report](osdu/docs/reference/flow/assertion.md#the-report)).
- **A mapping's property panel shows what a lookup compares.** Clicking a property on a mapping's overview lays out its way as
  **Input**, **Changed**, **Compared in** a table (each line's field beside the column or text it has to equal, with the row's
  value when a record is shown), **Fetched** and **Written to**, with how the lines decide the record
  ([a mapping's overview](osdu/docs/reference/concepts/mapping-overview.md#the-way-a-value-is-filled)).
- **An attribute's SQL opens on its failing rows.** Once a check has found rows wrong with an attribute, its SQL tab starts on
  **Failing rows** rather than **Every row** ([the Mappings page](osdu/docs/reference/concepts/gui-build.md#mappings)).
- **A mapping's Dry run is on Properties.** The **Dry run** button and how many rows it reads now stand in the toolbar of
  **Properties** only, rather than over every view; **Staged records** keeps its scope's values and still marks each record with
  what the last dry run found ([the Mappings page](osdu/docs/reference/concepts/gui-build.md#mappings)).
- **The issues workbook and `sqlflow values` lead with what is wrong.** The workbook's Issues column **Reason** is now **What is
  wrong**, in plain words, with the render's sentence moved to **Reason as rendered**; its Summary adds **What to do**; and
  `sqlflow values` prints each finding's headline, then `effect`, `where`, `reason`, `values`, `source` and `to fix` lines
  ([why an attribute fails](osdu/docs/reference/concepts/value-proof.md)).
- **An inventory's actions say where they act.** The gone tab's **Remove** is now **Remove from inventory**, which forgets the ids
  here and changes nothing in OSDU, and a removable finding's **Remove** is now **Remove from OSDU**
  ([removing gone ids](osdu/docs/reference/flow/inventory-removals.md#removing-gone-ids)).
- **An operation's trace waits in the title bar instead of taking the page's room.** Sync now, a discovery and a run
  still running when its page opens no longer open the bottom panel: a trace icon appears at the right of the title bar,
  with an arc turning around it and rings spreading from it while the work runs, and a check, a warning mark or a cross
  on its corner when it ends unread. A click opens the trace in the bottom panel, or lists the traces when there are
  several; a trace someone asked for (a failed sync's mark, a run's **Trace**, an external trigger's request) still
  opens at once. The bottom panel now drags up to the page's whole height, where it stopped at 70%
  ([Delivery](osdu/docs/reference/concepts/gui-ledger.md#delivery)).
- A removal flow whose delivery flow's record table carries the soft-delete column now writes to it: it needs `UPDATE` on the table
  through the delivery flow's source connection, and fails before taking anything out when the write is refused. A deletion is also
  lifted when its row is loaded again, and a row loaded again after its deleted mark is no longer held
  ([the ingestion table's marks](osdu/docs/reference/flow/removal-marks.md)).
- **A mapping is a page of its own.** The Mappings list opens with its search ready, finding a mapping by anything its row shows,
  and a mapping opens on a full page with an address rather than a sheet, with any other mapping a searchable click away. The page
  fills the window with one toolbar and a handle between the records and the code that keeps its width. **Render**, **Source YAML**
  and **Record shape** are pages of one section beside the records, and it opens on the first record's document, a required
  parameter with no default starting on the value its record table holds most
  ([the Mappings page](osdu/docs/reference/concepts/gui-build.md#mappings)).

- **A value check names a repeated item's own file and row.** `sqlflow values` and a mapping's data check give the file and row
  of an item's child row rather than its record's, fill `item` for a failed assertion, and say which source columns to fix
  (`columns`), so a reason connects to the cell ([sqlflow values](osdu/docs/reference/cli/values.md#the---rows-file)).

- `sqlflow login` with no `--username` opens the browser to sign in, where it used to ask for a username and a password;
  `--username` keeps the password sign-in, and `--device` prints the link rather than opening a browser
  ([signing in](sqlflow/docs/reference/cli/control-plane.md#signing-in)).

- **A run's requests carry the run's correlation id, and so do its attempts.** The `correlation-id` an OSDU request
  carries was a new GUID for each try, and the searches of cache, retrieval, dimension, inventory and assertion runs
  carried none; every request of a run now carries the run's value, which each attempt's `correlationId` names. A
  `correlation-id` in a flow's `headers` is refused, and retrieval and inventory flows, and cache flows holding no
  dictionary, now run from a checkout of their repository rather than a snapshot of their one file, since every run reads
  the repository document ([request correlation](osdu/docs/reference/concepts/request-correlation.md),
  [which kinds need the repository](osdu/docs/reference/flow/overview.md#which-kinds-need-the-repository)).
- **A flow's Preview tab answers first.** The form is one line (the key, the scope's fields and **Preview**, with what a
  preview does on its info mark), and the answer opens on a verdict: what the next run would do and why, where the record
  would land and how the ledger holds it, and a line for each thing to know before trusting it, in full on hover. The
  details follow in four tabs, **Document**, **Render**, **Delivery** and **Source**, in place of a page of stacked boxes,
  ten facts and five tabs ([A delivery flow's page](osdu/docs/reference/concepts/gui.md#a-delivery-flows-page)). What the
  next run would do now reads as a neutral chip led by a glyph in its tone, on a record's Render tab as well.
- **A delivery flow's tabs sit by what they are about.** What the ledger holds (Delivery, Records, Issues, Deletions),
  then when and how the flow ran (Runs, Submissions, Schedules), then what it is (Preview, YAML), so Submissions sits
  beside the Runs that coordinate them ([A delivery flow's page](osdu/docs/reference/concepts/gui.md#a-delivery-flows-page)).
- **A flow's Submissions tab fits the window.** The submission's id, which its row already opens, gives way to an icon
  that opens the run that coordinated it; an error is a mark with the whole reason and a copy on hover, in place of a line
  that ran off the grid; and the time received reads as the Records tab's times do
  ([A delivery flow's page](osdu/docs/reference/concepts/gui.md#a-delivery-flows-page)).
- **A record's page says why it is held once, and its Render tab leads to the record.** The error under a held or
  failed record reads as the Issues tab reads one (the property, how far through a list, the reason on one line, the
  whole on hover with a copy), with blocked said in the same line. The Render tab says the next run's reason on one line
  and why a delivery would hold the record under **Held for**, each reason under its property with a `$coalesce`'s
  alternatives numbered, in place of three red blocks repeating it, so the **Rendered record** follows on screen; the
  Preview page shows the holds the same way ([a record's page](osdu/docs/reference/concepts/gui-ledger.md#a-records-page)).
- **The Issues tab is redesigned.** A flow's issues fill a grid that fits the window, each headed by the property its
  error names over what it says, with a filter by words or id; an issue opens in the bottom panel over the grid, as a
  run's trace does, with Up and Down stepping through the issues, in place of the detail beside the list. An issue reads
  as its records share it, with what they all name written in and a chip only where each says its own: the issues
  listing gives it as `shared`, and `sqlflow records issues` prints it in place of the pattern
  ([A delivery flow's page](osdu/docs/reference/concepts/gui.md#a-delivery-flows-page),
  [issues](osdu/docs/reference/concepts/record-lifecycle.md#issues)).
- A record's tabs no longer carry counts: the Enrichments and Artifacts tabs are named alone, and each tab's own first
  line still counts what it holds ([A record's page](osdu/docs/reference/concepts/gui-ledger.md#a-records-page)). A contains
  search of a flow's records also matches the ingestion file a record came from
  ([finding records](osdu/docs/reference/concepts/ledger.md#finding-records)).
- The Schedules page marks what a schedule runs its flows with by an icon, tinted when it gives an operation or values,
  with the values on hover and a click opening what each flow is given, so a schedule giving a list no longer widens the
  table into a sideways scroll ([The GUI](sqlflow/docs/reference/concepts/run-inputs.md#the-gui)).
- **The menu is grouped by what you do there.** SQLFlow's pages and OSDU Delivery's sit side by side in Operate, Ledger,
  OSDU, Build (Flows, Delivery, Sources), Explore, Admin and Settings, in place of Workspace, Tools and the OSDU group's
  sections: Subscribers is under Explore, Maintenance under Operate's Health, Datasources and Integrations under Build's
  Sources, and every page keeps its address ([The menu](osdu/docs/reference/concepts/menu.md)).
- An incremental load of a dimension that finds more than 250,000 records changed, or more than 250,000 keys to read
  again, loads in full, which reads a range at a time
  ([Full and incremental loads](osdu/docs/reference/flow/dimension-incremental.md)). A running dimension build stages
  what it reads in tables of its own (`osdu.dimstage_*`), heaps loaded in bulk and dropped when the build ends, and a
  build whose staging was dropped under it (a later build took it for one its process left, or its dimension was
  removed) fails saying so and writes nothing
  ([A dimension build's staging](osdu/docs/reference/flow/dimension-staging.md)).
- Dimension builds are much faster. Labels and attributes are read in batches sized by what the keys before them
  reached, two at a time, where a batch was sized for the most every key might reach, so a dimension of 160,000 wellbores
  reads its labels in a few hundred searches rather than tens of thousands; a build asks the search at most
  `recordsAtOnce` x `recordsAtOnce` requests at once, its dimensions together
  ([What a build holds](osdu/docs/reference/flow/dimension-build.md#what-a-build-holds)). An incremental load writes and
  compares only the rows of the dimension's table whose keys it read again
  ([The dimension's table](osdu/docs/reference/flow/dimension-table.md)). A view's check reads each row once, and a check
  is kept, not read again, when nothing the view reads changed since it ran; the Checks tab says **kept**
  ([Dimension views](osdu/docs/reference/flow/dimension-views.md)).
- A delivery flow's `source.record.maxRecords` is the default its runs take rather than a ceiling: a run's payload
  `maxRecords` may now ask for more records than the document says, fewer, or 0 to read the whole scope, and a `replan`
  run takes it too; until now a payload could only ask for fewer
  ([The first records of the scope](osdu/docs/reference/flow/delivery.md#the-first-records-of-the-scope)).
- A flow's parameters, and a delivery flow's **Records at most**, moved from each kind's own trigger fields to the
  dialog's **Flow parameters** and **Run settings**, read from the flow's document; a delivery's `verify`, `drain`,
  `sync`, `reverse`, `undo`, `remove` and `delete-ledger` runs, which take no parameter values, ask for none
  ([Parameters](osdu/docs/reference/flow/parameters.md#in-the-gui-and-on-a-schedule)).
- The dimension flow's reference is a page per topic: `flow/dimension.md` holds the flow and its keys and links the pages
  that hold the rest (labels and attributes, elements, clean steps, the dimension's table, incremental loads, builds and
  errors), so a link to a section of the old page opens that section's own page
  ([Dimension flow](osdu/docs/reference/flow/dimension.md#the-pages-of-a-dimension-flow)).
- The Home page opens on the headline counts, without a heading, with the assistant's question box below them and then the delivery
  section, so what the estate is doing now is the first thing read.

- The automatic cleanup is configured as `ControlPlane:Maintenance:Enabled` and `ControlPlane:Maintenance:PollSeconds`;
  a control plane given `ControlPlane:RunTrace:*` refuses to start and names the new section, so move or remove those
  settings. Run events now take a limit like SQL statements, each pipeline's latest run and every failed run keeping
  theirs ([Maintenance](sqlflow/docs/reference/concepts/maintenance.md)).

- **Two ingestion trace steps run on the source and are named so.** An ingestion flow's source-minimum probe is traced as
  `source.incremental.min-probe` (was `incremental.min-probe`) and its match-keys read of the source's keys as
  `source.matchkeys.keys` (was `matchkeys.source-keys`), so lineage records their tables on the source; a query of the run
  statements by step name needs the new names
  ([observed tier](sqlflow/docs/reference/concepts/lineage-tiers.md#observed-the-latest-runjson-of-each-flow)).
- **A removal is a run of the flow, listed under Runs.** **Remove** on the Records tab and on a record's page queues a
  `remove` run of the pipeline, which shows under **Runs** with its trace and outcome, waits for a delivery of the
  pipeline that is running, and ends failed when OSDU refuses a record; the removal routes answer `runId` in place of
  `taskId`, and the `delivery-delete` node task is gone
  ([Removing records from OSDU](osdu/docs/reference/concepts/removal-and-reversal.md#removing-records-from-osdu)).
- **What runs at once is a flow's `parallelism` block, each key named for what it is; `reliability` keeps what makes a
  request hold.** A delivery flow writes `nodes`, `minRowsPerNode`, `recordsAtOnce`, `renderThreads`, `recordsPerBatch`
  and `interfacesAtOnce`. They were `fanOut` (which counted the parts beside the first run), `fanOutMinRecords`,
  `concurrency`, `renderers` (`reliability.renderParallelism` before), `batchRecords` and `interfaces`
  (`reliability.parallelInterfaces`), and `batchSize` is gone: retries are claimed `recordsAtOnce` at a time, at least
  50. An assertion, dimension, inventory or retrieval flow writes what one of its runs works on at once with the same
  `parallelism.recordsAtOnce` (it was `parallelism.concurrency`). A document that still writes an old name, or a setting under `reliability`, is refused, naming the key it is now: rename them in every flow
  when you upgrade ([parallelism](osdu/docs/reference/flow/delivery.md#parallelism)).
- **A large delivery is spread over the workers by default, each part on a worker of its own.** A run is split into a
  part per 1,000 rows it reads, up to `parallelism.nodes` (8 by default), so an incremental run of a few changed rows
  stays on one worker and a full delivery of thousands is spread over several. Each part is a run of the same flow that
  delivers its range of the primary key from a worker to itself, and the autoscaler starts a worker per part; the first
  run coordinates and closes the delivery. The flows need no change beyond the renamed keys: `source.work` stays a folder
  of each worker's own. `parallelism.nodes: 1` keeps a flow on one worker, and a flow without `source.record.primaryKey`,
  which the rows are split on, runs on one as before. `reliability.rateLimitRps` holds for the whole delivery, and each
  run's trace says why it was not split ([many nodes](osdu/docs/reference/concepts/submissions.md#many-nodes)).

- **`--set` repeated for one name gives it a list.** `--set logSource=A --set logSource=B` used to keep `B`; it now gives
  `logSource` both values, which only a delivery flow's scope parameter takes, and any other parameter refuses. Give a name
  once to give it one value ([sqlflow run](osdu/docs/reference/cli/run.md#the-kind-arguments)).

- **A source's Interfaces table fits its panel instead of scrolling sideways.** Why an interface goes by its route is on
  the route's hover, with a copy beside it; the kind takes the width the other columns leave, clipped from the left with
  the whole kind on hover and a copy beside it; and a long mapping name or list of interfaces waited for clips with the
  whole on hover ([A delivery flow's page](osdu/docs/reference/concepts/gui.md#a-delivery-flows-page)).
- **A verify no longer calls a newer version drift when it holds the content the flow wrote.** Every write through the
  storage route records the hash of what it wrote, so a record another writer sent again unchanged, such as another
  instance of the delivery linked to it, is a match; records written before this change compare versions alone until
  their next write ([routes, storage](osdu/docs/reference/flow/routes.md#storage)).
- **The sign-in page says what OSDU Delivery is for, and is set on the brand's navy.** In place of four paragraphs of
  features, it shows the README's pitch in two lines and one sentence, a picture of the kinds of data it delivers
  (wells, logs, seismic, documents, production data and more) flowing into OSDU, the "powered by SQLFlow" lockup, and the
  sign-in form, in both themes ([The GUI](osdu/docs/reference/concepts/gui.md)).
- **The side bar's menu is a tree.** Each group is a branch, each section a branch under its group and each entry a
  leaf under its section, every level indented under the one above with a guide line, and a
  group's and a section's name the same size as its entries. Tab enters the menu at the page shown, the arrow keys move
  through it and fold or unfold a branch, and Enter opens a page
  ([The menu](osdu/docs/reference/concepts/menu.md)).
- **The explorer reads a partition through the partition's own connection, and needs no flow.** It signs in with the
  platform and client the deployment names for the partition (`OSDU_URL`, `OSDU_TOKEN_URL`, `OSDU_SCOPE`,
  `OSDU_CLIENT_ID` and `OSDU_CLIENT_SECRET`, from `Osdu:Partitions:<id>:Properties` or the control plane's environment,
  naming any that is missing), so a deployment can be searched before a flow is synced;
  `GET /api/v1/delivery/explorer/connection` answers the `endpoint` it reaches in place of the borrowed flow's `through`
  and `route` ([The explorer](osdu/docs/reference/concepts/explorer.md#how-it-reaches-osdu)).
- **`sqlflow dev setup` offers a GitHub App for a GitHub repository before a token.** It asks for the App's client ID
  and the path of its `.pem` file, and `sqlflow dev check` reports an App that is only half configured; Enter at the new
  question keeps the token as before ([dev](osdu/docs/reference/cli/dev.md)).
- **The compose stacks give the control plane the git credentials too.** A repository registered there with no
  credential reference now syncs with `SQLFLOW_GITHUB_APP_*` or `SQLFLOW_GIT_TOKEN` from `.env`, as the worker already
  checked out with them ([deployment](osdu/docs/reference/guides/deployment.md)).
- **Documents read their templates from the repository, not from the saved templates.** A mapping, its searches, an
  assertion test and a dimension read the template they fill from the template folders on their path, and a run,
  `sqlflow check`, lineage and the sync do too; a mapping whose template no folder on its path holds no longer loads,
  and the sync says where it looked, and a record rendered for a version no folder holds any longer is `unverified`.
  For an estate whose templates were saved in the module's
  database, make each version its documents pin a file in a template folder before upgrading: download a version a
  release publishes on Browse OSDU, or write it with `sqlflow template capture --release <tag> --out <folder>/<file>.json`;
  read one of your own from the running control plane with `GET /api/v1/delivery/templates/schema?kind=&version=` and
  write it with `sqlflow template import <file> --kind <kind> --out <folder>/<file>.json`; every pin keeps its version
  ([Upgrading an estate](osdu/docs/reference/concepts/templates.md#upgrading-an-estate-that-saved-templates-in-the-database)).
- **The Templates page lists the templates the synced repositories hold.** Its Repositories tab lists every file of
  every synced repository's template folders, read from the file, in place of the saved versions; a link naming a kind
  and version opens the file holding it. `GET /api/v1/delivery/templates` answers those files, and
  `GET /api/v1/delivery/templates/detail` and `/schema` name one by `repoId` and `path` instead of `kind` and `version`
  ([The GUI](osdu/docs/reference/concepts/gui-build.md#templates), [API](osdu/docs/reference/concepts/api.md#mappings-templates-and-the-mapping-builder)).
- **The mapping builder starts from a template a repository holds.** It offers the files of the picked repository's
  template folders and proposes the mapping alone, into the `mappings` folder beside the one holding its template;
  `POST /api/v1/delivery/mapping-builder/draft` takes `repoId` and `templatePath` instead of `kind` and `version`
  ([The GUI](osdu/docs/reference/concepts/gui-build.md#mapping-builder)).
- **The explorer checks a record against a repository's template.** Validation's **Saved template** is now
  **Repository template**: `schema` takes `template` instead of `saved` on the validate routes, and an answer lists the
  versions the repositories hold in `templateVersions` instead of `savedVersions`
  ([Explorer](osdu/docs/reference/concepts/explorer.md#validate)).
- **The MCP server's template tools read the repositories.** `delivery_templates` lists the template files and lays one
  out by `repoId` and `path` instead of `kind` and `version`, and `delivery_scaffold_mapping` takes `repoId` and
  `templatePath` ([The MCP server](osdu/docs/reference/guides/mcp.md)).
- **`sqlflow template capture` and `import` require `--out`.** A template is a file, so both write one and save nothing
  in a database ([sqlflow template](osdu/docs/reference/cli/template.md)).
- **The decision records and the pattern catalog are pages of the wiki.** They moved to
  [osdu/docs/wiki](osdu/docs/wiki/index.md), in SQLFlow's wiki format, and the MCP server knows them by new ids:
  `delivery-wiki-0014-inventory-removals` for what was `delivery-decision-0014`, and `delivery-wiki-pattern-catalog` for
  `delivery-guide-pattern-catalog`; an old id finds nothing, so search for the page instead.
- **A repository's waves can change at its next sync.** Flows that referred to each other only by ids written from
  columns or literals now run in the order of what they refer to, and a delivery checked against a cache whose flow also
  captures what it delivers now runs before that cache flow rather than unordered against it. Schedules keep their
  members; their fires run them in the new waves ([Lineage](osdu/docs/reference/concepts/lineage.md#how-the-nodes-order-flows)).

- **The sample estate's lookup tables and reference records cover the sample's own curves.** The welldb curve
  dictionary lists the mnemonics the five sample logs carry and one spelling filed under another, the unit table the
  spellings those curves use, and the sample reference records the units, curve types and families they name, so the
  example reads as one small, consistent set ([Sample cache records](osdu/samples/cache-records/README.md)).
- **A Radix environment is complete in its configuration.** `radixconfig.yaml` names the workers' credential (the
  vault's `node-token`, generated before the first deploy in SQLFlow's token form) and the flow repository, as the
  Terraform estate does, so the control plane adopts the one and registers the other when it starts, and nothing is
  minted or registered by hand after the first deploy; `git-token` is read as a reference by both tiers rather than
  mounted. An environment deployed before this mints nothing new: store its token as `node-token` and add the
  repository's settings ([Setting up a Radix environment](osdu/docs/reference/guides/radix-setup.md)).

- **The Tests page is the Assertions page.** The GUI calls each test of an assertion flow an assertion, as the flow
  type names them, and each of its assertions a check: the page, a flow's tab, the board, the sheet, the run dialog
  (whose operation reads **Check**) and the reports say so. Flow documents, the API and the CLI keep `tests:`,
  `assert:` and the `test` operation ([The GUI](osdu/docs/reference/concepts/gui.md#osdu)).
- **The board says what an assertion's document says now.** A disabled assertion shows its reason, one whose proof
  values are past their day shows that it needs new proof values, the Definition tab says where the schema comes from
  and how long the proof values hold, and a skipped result no longer reads as an error
  ([The GUI](osdu/docs/reference/concepts/gui.md#osdu)).
- **A local start runs its work in workers, as a deployment does.** `dev.bat` and `./dev.sh` start the control plane
  with managed workers: worker processes it starts for queued runs and lets leave when idle, so Spawn, Always on and the
  target act on the Nodes page here too. `dev.bat single` (`./dev.sh single`) is the one-process start that ran by
  default before, and `managed` still names the default
  ([Managed workers on a developer's machine](osdu/docs/reference/guides/managed-workers.md#on-a-developers-machine-devbat)).
- **The Nodes page answers one question per tab.** A line of four facts (workers online, runs running, runs queued and
  how many could start, how workers start) opens on Workers (the nodes), Scaling (the pools and their controls, and the
  managed workers), Queue (what runs, what is queued and the gate holding it) and, with managed workers on, Activity
  (what the control plane started and stopped, and why); explanations sit behind an info mark instead of paragraphs
  ([Managed workers](osdu/docs/reference/guides/managed-workers.md#watching-it)).
- **The Nodes page says when nothing starts workers.** With managed workers off and the control plane running runs on
  its own node (`dev.bat single`, F5), Worker pools names that node and shows a pool short of its target as below target
  rather than starting, and Spawn and Always on say they only record a target
  ([The control plane](sqlflow/docs/reference/concepts/control-plane.md)).

### Removed
- **A flow reads no `duckdb` or `delta` source.** The product takes that reader of SQLFlow's out of its engine, so a flow
  naming either type is refused when it plans, before it reads or writes anything, and the editor, the language server
  and the MCP server no longer offer the types, the keys only that reader reads, or its page. No flow of the product
  used them ([the source readers](osdu/docs/reference/concepts/architecture.md#one-composition-in-every-host)).
- `POST /api/v1/delivery/ledger/prune` is gone: set a limit for, or clean up, the areas `osdu.attempts`,
  `osdu.activity-logs` and `osdu.assertion-runs` on the Maintenance page or through `/api/v1/maintenance/areas/{areaId}`,
  and retire any scheduled job that called the old route
  ([What the osdu schema stores](osdu/docs/reference/concepts/storage-and-retention.md)).
- The Maintenance page's Purge all buttons and the routes `GET /api/v1/maintenance/trace-storage`,
  `PUT /api/v1/maintenance/statement-retention`, `POST /api/v1/maintenance/statements/purge` and
  `POST /api/v1/maintenance/events/purge`; `/api/v1/maintenance/storage` and the storage-area routes replace them, and a
  limit set for the SQL statements carries over ([Maintenance](sqlflow/docs/reference/concepts/maintenance.md)).

- **The module's second database connection, `SQLFLOW_OSDU_DB`.** The `osdu` schema lives in the catalog's database and
  every tier reaches it through `SQLFLOW_CATALOG_DB`, worker nodes included: give each node `SQLFLOW_CATALOG_DB` in place
  of `SQLFLOW_OSDU_DB`. `SQLFLOW_OSDU_DB`, `Osdu:Database:Connection`, the Terraform's `osdu_database_name` and the Bicep's
  `osduDatabaseName` are no longer read, and a deployment that still sets them starts and deploys as before, ignoring
  them; an estate that kept the `osdu` schema in a database of its own brings it into the catalog's database before
  upgrading ([where the osdu schema lives](osdu/docs/reference/cli/db.md#where-it-lives)). A worker whose settings
  still give `SQLFLOW_OSDU_DB` and not `SQLFLOW_CATALOG_DB` reads the catalog's connection from it, with a warning, until
  its settings change ([the worker](osdu/docs/reference/cli/worker.md#the-module-database-sqlflow_catalog_db)).
- **The library of saved templates.** The Templates page's Saved and Import file tabs, **Save template** and **Delete**,
  `POST` and `DELETE /api/v1/delivery/templates`, and `sqlflow template list`, `show` and `delete` are gone, and the
  upgrade's migration drops `[osdu].[Template]` with every version saved in it. Make each version an estate's documents
  pin a file in a template folder before upgrading, as **Documents read their templates from the repository** above
  says ([Upgrading an estate](osdu/docs/reference/concepts/templates.md#upgrading-an-estate-that-saved-templates-in-the-database)).

### Fixed
- **A key opens the page that documents it for its document's kind.** Most pages named the keys they document in prose,
  so Open Docs for Key Under Cursor and `get_doc_by_yaml_path` reached no mapping key's page
  (`record.WellID.$redirect`), sent `target.protocolOptions.uploadBlockMiB` to the general target page, and gave a key
  two pages shared to the first one loaded. A page's `yamlPath` is now read in a grammar the manifest build checks, `get_doc_by_yaml_path` takes the
  document's `flowType` or `documentType` and a file flow's `sourceType`, and the editor passes them
  ([documentation and flow language](osdu/docs/reference/guides/mcp.md#documentation-and-flow-language)).
- **The editor reads YAML anchors and aliases.** A mapping that wrote its `$findBy` lines once (`$findBy: &curveType`)
  and used them again (`$findBy: *curveType`) ran, but the VS Code extension, the GUI's editor and the MCP server's
  `validate_flow` marked it `invalid YAML: an anchor (&name) is not read here`. They read an alias as the loader does,
  check what it brings in under the key it stands at, and mark a finding about it on the alias
  ([what the editor marks](osdu/docs/reference/guides/vscode-problems.md#as-you-type-the-language-engine)).
- **A node stops without an error from its compute usage recorder,** whichever order its host stops and disposes its
  services in: the recorder held a cancellation source that a host could dispose before telling it the services had stopped.
- **An incremental load that stops part way is finished by the next run.** A landing flow that stopped in the middle of a file,
  and a batched ingestion flow (`load.batchUpsert`), were read past by the next run, so the rows that had not arrived never
  did; the next run now reads from where the stopped one began
  ([a load that stops part way](sqlflow/docs/reference/flow/incremental.md#a-load-that-stops-part-way)).
- **A run no longer waits for, or fails on a deadlock with, another flow converting a column of another table.** To find what
  depends on its own table it looked at every table in the database; it asks about its own only.
- **Repository syncs running side by side no longer hold each other up or deadlock.** A sync locks its own rows alone, takes the
  objects it shares with others in one order, and settles what concerns the whole estate after it has committed.
- **A target column created as `bit` can follow a source that came to hold other numbers.** The run stopped and asked for a
  change by hand; `schema.allowTableRewrite: true` lets the column grow into the number
  ([tiers](sqlflow/docs/reference/concepts/column-type-changes.md#the-three-tiers)).
- **An export split by key (`export.by: key`) writes every key.** Keys below 0, and keys with a fraction between two ranges
  (99.5, with 100 to a file), were in no file, without a word; the first go to a `_NegativeKeys` file, the second to the
  range they fall in ([export.by](sqlflow/docs/reference/flow/exp.md#exportby)).
- **The inferred view over a column that landed with a type of its own reads it as it is.** One over a `float` rounded it to
  six digits, and one over a `datetimeoffset` failed when it was read; a view that already rounds a column keeps its type,
  and the run warns ([decision order](sqlflow/docs/reference/concepts/type-inference.md#decision-order)).
- **A first load (`initLoad`) reads every row unless the flow sets a bound.** It left out rows dated more than three years back
  or ahead of today, and keys below 0 or above 10,000,000, without a word
  ([initLoad](sqlflow/docs/reference/flow/ing-schema-incremental.md#initload-section)).
- **A time with no offset loads into a `datetimeoffset` column at `+00:00`,** not at the offset of the machine that ran the load
  ([times with and without an offset](sqlflow/docs/reference/flow/load.md#times-with-and-without-an-offset)).
- **A record found by two values of one cached record keeps both.** A log two of whose curves find one curve type by two
  of its aliases recorded only the first alias it was found by, so a refresh moving the second out of the curve type did
  not reach it; each value of one path of one cached record is now kept in the record's set
  ([from a cache change to OSDU](osdu/docs/reference/concepts/partition-cache.md#from-a-cache-change-to-osdu)).
- **A repository whose remote is a folder that is gone fails its sync at once.** On Windows a remote naming a drive path
  to a folder that was moved or removed was read as an ssh address with the host `C`, and the sync waited for good on an
  `ssh` that never returned: it recorded no outcome, held up every other repository's sync on that control plane, and a
  trigger request waiting on it said only "syncing". The sync now fails at once, saying the folder does not exist, and a
  trigger request says where its sync is while it waits and where it stopped when it times out
  ([managed sync](sqlflow/docs/reference/concepts/control-plane.md#managed-git-to-catalog-sync-repo-sources),
  [how a request moves](sqlflow/docs/reference/concepts/external-triggers.md#how-a-request-moves)).
- **A removal that names no interface finds the ledger of its delivery flow's only interface.** For a delivery flow that
  declares one interface by name, the removal's page counted nothing, its approval was refused or said nothing waited,
  and an approval of a key match did not run it, though its runs wrote to that interface's ledger; the page, the
  approvals and the runs now find the same ledger ([removal flows](osdu/docs/reference/flow/removal.md)).
- **`./dev.sh` on a Mac installs the .NET SDK the repository builds with.** It offered Homebrew's `dotnet-sdk` cask,
  which now installs .NET 11, which `global.json` refuses; it offers `dotnet-sdk@10`, as the setup's advice does
  ([run it locally](osdu/docs/reference/guides/run-locally.md#what-you-need)).
- **A file flow loads a field into a column the table spells in another case.** A field such as `NewValue` bound for a
  table whose column is `Newvalue` stopped the run at `target.load` with `The given ColumnName 'NewValue' does not match
  up with any column in data source.`: the schema step matched the two names ignoring case and added no column, while
  the bulk copy looked for the exact spelling. No row loaded, and a `truncate-load` flow left its target empty until its
  next good run. The field now loads into the table's column, and a field the table has no column for stops the load
  before any row is sent, naming the column and the table
  ([the SqlBulkCopy path](sqlflow/docs/reference/flow/load.md#the-sqlbulkcopy-path)).
- **Redeliver's check of what bringing records up to date would send stays on screen.** The dialog asked its plan run
  again each time one of the flow's runs moved on, that plan run among them, so each answer showed for a few seconds before
  the next plan run took its place, for as long as the dialog was open. It is asked once each time the dialog opens
  ([redelivering records](osdu/docs/reference/concepts/removal-and-reversal.md#redelivering-records)).
- **A run of a source brings each interface's records up to date, sends them again or reads their content back, as it
  asks.** A run of a source that named no interface passed `rerender`, `redeliver` and `content` to none of its
  interfaces, so it ran as an ordinary deliver or verify run and said nothing of it. Each interface now does what the run
  asks, in its own ledger, and the preflight refuses a `redeliver` part that one of the routes does not send before
  anything is sent ([running part of a source](osdu/docs/reference/flow/interfaces.md#running-part-of-a-source)).
- **A flow's Delivery tab counts its restricted records.** The records whose access in OSDU is restricted, by an operator
  or until complete, are counted beside the statuses as the Delivery page's card counts them, and open on the Records tab
  ([the GUI](osdu/docs/reference/concepts/gui.md)).
- **The run dialog says an ordinary deliver run renders only the rows that changed.** Its **Send again** and **Force**
  said such a run sends whatever renders differently, when a row that did not change is passed over without being
  rendered, so a fix to the engine reaches no record already delivered. They now say so, and point to bringing the
  records up to date ([change detection](osdu/docs/reference/concepts/change-detection.md)).
- **The assistant rides out Azure AI Foundry's passing failures.** A question failed at Foundry's first 500, dropped
  connection or streamed `server_error`, even when Foundry's message asked the caller to retry. A throttle or server error
  (429, 500, 502, 503, 504) and a request that got no answer are now sent again, up to four times with a backoff, and a
  stream that breaks before the answer starts is run again; once a tool call or answer text has reached the chat it is
  not, since a second run could repeat an action, and the error says so. A streamed error shows its message alone
  ([when the provider fails](sqlflow/docs/reference/guides/chat-assistant.md#when-the-provider-fails)).
- **A decimal column's value reaches OSDU as the number it states.** A value read from a high-scale decimal column, such
  as `decimal(38,20)`, could land one step off the nearest double, so a depth of `4656.2772` was delivered as
  `4656.2771999999995`; every decimal that becomes a number is now read as the nearest double, in a record, a mapping's
  literal, a proof value, an expression and an ETP array alike. A record delivered with such a value renders differently
  once, so its next run sends it again with the value corrected ([number](osdu/docs/reference/flow/mapping-modifiers.md#number)).
- **The editor knows every key the loaders read, and only those.** The key census the GUI's editor, VS Code and the MCP
  server check a flow against had fallen behind the loaders: it warned that 194 keys they read would be ignored (an
  ingestion flow's `target.desiredIndexes`, `transform:` and `healthCheck:`, an api flow's `items[]`, a translate flow's
  `invoke.auth`, a copy target's credentials, a stored procedure's `procedure.parameters`), accepted `connections:` and the
  pre/post hooks on kinds whose loader ignores them, listed providers a SQL-Server-only endpoint refuses and missed values
  and spellings the loaders accept, and did not know `flowType: ING`. Each kind's census now matches its loader, and a test
  holds them together ([what the editor marks](osdu/docs/reference/guides/vscode-problems.md)).
- **An api flow's CSV protection rule takes `delimiter` on the rule itself.** The key was documented beside the rule's other
  keys but only read from its `params`, so a delimiter written on the rule was ignored and the header's was guessed; a tab
  is kept as written ([landing data protection](sqlflow/docs/reference/concepts/landing-data-protection.md)).
- **A DSPDM whose rows are unique within a tenant takes the dspdm route's rows.** Every unique constraint of a
  multi-tenant DSPDM names `TENANT_ID`, which DSPDM fills itself, so the route refused every row: it asked the row for the
  key's tenant and refused a row that gave it. A key that names the tenant is now the constraint's other attributes within
  the flow's tenant (`target.dspdm.tenant`, else its `data-partition-id`): a row of another tenant is never found, taken
  over or deleted, a row of no tenant is never taken over, and a row DSPDM inserts under another tenant holds the record
  naming the tenant to set
  ([DSPDM](osdu/docs/reference/flow/ddms-services.md#production-ddms-core-service-dspdm)).
- **A dataset's mapping need not fill `DatasetProperties`.** The preflight refused the mapping of a dataset kind (such as
  `dataset--File.Generic`) on the `dataset` route, and on a workflow anchored on a dataset, for leaving out the
  `DatasetProperties` its template requires, although the Dataset service registration fills them; a run that got past it
  held each such record at render (`schema-required property data.DatasetProperties rendered empty`), and the record gate
  held such a workflow anchor for the same reason. All three now leave out what the route fills
  ([the preflight](osdu/docs/reference/concepts/preflight.md#the-preflight-gate)).
- **A SamplesAnalysis 2.0.0 goes to RAFS.** The RAFS route held every SamplesAnalysis that did not name its analysis type
  in `data.SampleAnalysisTypeIDs`, the list of the 1.x kinds, so a 2.0.0 record, which names it in
  `data.SampleAnalysisTypeID`, never reached the service. It now takes the field the kind's version has, and a RAFS that
  reads only the list holds the record with its own reason
  ([RAFS](osdu/docs/reference/flow/ddms-services.md#rock-and-fluid-sample-ddms-rafsv2)).
- **The ledger works on a catalog whose collation is not the server's.** The temporary tables the ledger stages through
  took `tempdb`'s collation, so on a database created with another (restored from another server, or made to a company's
  standard) a delivery that records artifacts (a file, a dataset, an ETP dataspace) failed every record with "Cannot
  resolve the collation conflict", and so did every dimension build. Every temporary table now names the collation of
  the columns it meets
  ([the database's collation](osdu/docs/reference/concepts/database.md#the-databases-collation)).
- **A list of values keeps a number or a boolean every time it is given.** A list read from several columns wrote a
  value given twice once, so the dimensions of a 4 by 4 array (`Dimensions: [{$from: rows}, {$from: columns}]`) came out
  as `[4]`, and a point with equal coordinates lost one. Only a text given twice is written once now, whatever its case;
  a list of text is still a set of groups, tags or ids
  ([lists of values](osdu/docs/reference/flow/mapping-values.md#lists-of-values)).
- **A YAML document keeps its colours in VS Code while it is typed.** The language server painted every key as a
  property, which a theme colours as a variable or not at all, over the YAML grammar's colour, and painted nothing
  while a line was half typed, so the colours came and went. It now colours only a value its key allows, and the
  grammar the rest. A syntax error is marked on its whole line, not on one character, and no longer hides every other
  finding of the document: the keys above it are still checked
  ([colours](osdu/docs/reference/guides/vscode-problems.md#colours)).
- **A mapping is drawn as its delivery's input on the lineage graph.** A mapping that reads what an earlier wave
  delivered (a record's parent, a searched kind) was drawn in that wave's band, under what it reads and after that wave's
  deliveries, so it read as theirs; it now sits right above the delivery rendering with it, in that delivery's wave. A
  trace drew a delivery without its mappings, counting them on the card; it now draws every delivery it draws with its
  mappings, enrichment mappings and mappings that read nothing included
  ([the mapping in lineage](osdu/docs/reference/concepts/lineage.md#the-mapping-is-a-node-between-the-cache-and-the-flow)).
- **A page refused for calling too often comes back by itself.** When the control plane refused the GUI with a 429,
  the page stopped polling for good and showed "HTTP 429" until it was reloaded, and with a dozen delivery flows Home
  and the Delivery page asked for more than the 120 calls a minute a person is allowed. A 429 now says how long its
  window has left (`Retry-After`, which a GUI on another origin can read) and why; the GUI waits exactly that long,
  shows **Rate limited** in the status bar, asks nothing meanwhile, then reads again what went stale and what was
  refused. A live trace refused for good says "not live" and why instead of asking every two seconds, and a page of the
  VS Code extension kept behind another tab asks nothing until it is shown
  ([rate limiting](sqlflow/docs/reference/concepts/control-plane.md#health-probes-and-rate-limiting)).
- A file collection's file on Azure is read once however many parts it goes in, where a file in Azure Storage was read from its start for
  every part, and each part is sent again by itself when the store fails it ([large files](osdu/docs/reference/flow/large-files.md)).
- An upload to an Azure account in a DNS zone (`*.blob.storage.azure.net`) carries the blob type Azure requires, as one to `*.blob.core.*` always did.
- **Saving an environment in a window that has not loaded the setting says what to do.** When the VS Code extension
  was installed or updated after the window opened, VS Code refused to save `sqlflow.environments` with "not a
  registered configuration". The side bar now says the window has not loaded the setting, and the notification
  offers **Reload Window**
  ([the setting](osdu/docs/reference/guides/vscode-environments.md#the-setting)).
- **A part of a split delivery no longer fails on a deadlock while it holds records.** Holding records, and recording a
  render that sent nothing, took them in an order of their own while a landing on another node released or asked for
  them again, so the database chose one as a deadlock victim and the part failed. Every write of named records now takes
  them in the order of the table's key, and a write that decides record by record locks its records before it decides
  ([writes at scale](osdu/docs/reference/concepts/ledger.md#writes-at-scale)).
- **Work queued where a run cannot read it is delivered in the same run.** A record a part, or a run on a lost node,
  queued in a work folder another node cannot open was passed over as already queued and then held until the flow's next
  run. The run that comes next renders it again into its own batches and sends it; the first run of a split delivery does
  so for every part that left records behind; and a record set aside for its missing document is read again by key and
  sent before the run ends, its timeline saying **Set aside** rather than **Held**
  ([work queued where a run cannot read it](osdu/docs/reference/concepts/submissions.md#work-queued-where-a-run-cannot-read-it)).
- **One scroll bar on a page.** A page that places something itself (the Home page's recent runs, whose status a
  screen reader reads) showed a second scroll bar beside its own, in the browser and in the VS Code extension, since
  what it placed scrolled the box around the page as well as the page.
- **A cache refresh reaches the records a `$findAll` read from a lookup table.** A row the table moved to another key,
  or a row it added under one, left the records built from that key as they were, so a log could keep an access group
  the table no longer listed for its field. They are now tagged `relisted`, as for a type of OSDU records
  ([from a cache change to OSDU](osdu/docs/reference/concepts/partition-cache.md#from-a-cache-change-to-osdu)).
- **A lookup that folds separators away reaches a record written another way.** A value a `$ignoreSeparators` lookup
  found no record by was noted as written, so a version holding the record written another way (`WB_Z_12` for
  `WB Z-12`) never reached the records built without it; every version of the type now asks for it again, of a lookup
  table as of a type of OSDU records ([how a value is matched](osdu/docs/reference/flow/mapping-lookups.md#how-a-value-is-matched)).
- **A findBy line tried before the one that found the record is recorded.** Where a later line won (a wellbore found by
  its alias), a version in which an earlier line finds exactly one record (a wellbore of that name) did not reach the
  record; it is now tagged `listed`, and an earlier line several records answered to notes each of them
  ([findBy lines](osdu/docs/reference/flow/mapping-lookups.md#findby-lines)).
- **A blank cached value is no value.** A `$cache` node reading blank text or an empty list wrote it into the record; it
  now holds the record, leaves the property out or restricts the record, as its `$required` and `$restrictWhenMissing`
  say, as for a field the record does not hold ([what a cache node gives](osdu/docs/reference/flow/mapping-lookups.md#what-a-cache-node-gives)).
- **A record built without a record the cache did not hold yet is reached when it arrives.** One held for it, where a
  cached field written to a relationship or a value that already is an OSDU id named it, is released, where it waited
  for an operator; one delivered without the property is tagged `found`. So is one whose `id` line looked for a code
  that differs from the record's `Code`, and one a `replace: $cache.<Type>` reading OSDU records found no record for
  is tagged `listed`. An id whose code holds colons (`...:Projected:EPSG::23031:`) is now found by its id
  ([a record held for a reference waits for it](osdu/docs/reference/concepts/partition-cache.md#a-record-held-for-a-reference-waits-for-it)).
- **An OSDU id that names a version is written as it is.** A value such as
  `dev:master-data--Wellbore:1234:1700000000000`, given to a `$cache: <Type>.id` node the cache does not hold it for, a
  `$search` node or an id modifier, was written with a `:` after the version, a reference to a record whose code is
  `1234:1700000000000`; an id modifier then held the record although the cache held record `1234`
  ([special values](osdu/docs/reference/flow/mapping-lookups.md#special-values)).
- **A hold or a refusal names the real cause.** A findBy value the node's modifiers turn into nothing says what the
  column held rather than that it is empty; an old-form condition joined by `and` or `or` is rewritten clause by clause;
  `- trim:` with an empty setting, an `otherwise` written as an item of its own, an unquoted `{$param.<name>}` and a
  legal list with `$value` items each say how to write them, and two keys of a literal object that name one property
  (`"a "` and `a`, `1.0` and `"1"`) are refused rather than failing the load with an internal error
  ([what a cache node gives](osdu/docs/reference/flow/mapping-lookups.md#what-a-cache-node-gives)).
- **A run's records include what its parts delivered.** A delivery split over several nodes writes its records under each
  part's run, so the Records tab narrowed to the run that split it, **Records of this run** on its page, the export of
  them and a removal of every record matching them found only what that run sent itself. They now find every record its
  parts touched too; a part's records are still its own alone
  ([records of a split run](osdu/docs/reference/concepts/submissions.md#many-nodes)).
- **Removing every record that matches the Records tab's filter keeps its Step held and Access filters.** With **Step
  held**, an **Access** choice or a set of missing values narrowing the list, **Select all N matching** and **Remove**
  queued a run that left those filters out, and so removed records the list had not shown. The run now removes exactly
  the records counted and confirmed ([a delivery flow's payload](osdu/docs/reference/cli/run.md)).
- **Picking several values in the run form keeps the list under the pointer.** A pick that wrapped the chips onto
  another line moved the list away from the pointer, so the next click dropped a value already picked or closed the
  list; the list now holds still while the pointer is on it, and a pick no longer scrolls the form
  ([run inputs](sqlflow/docs/reference/concepts/run-inputs.md#the-gui)).
- **A record held at its render follows the mapping.** A record held because its render failed (a value the mapping
  requires is empty, no `$coalesce` alternative gives one, a lookup finds nothing) is rendered again by the next run after
  its flow's mapping, template or parameters change: sent when it now renders, or held again with the error the new rules
  give. It used to keep the error of the mapping it was held under, so a renamed property left issues naming the old name.
  A record held keeping its document (an assertion's hold) stays as it was. Records held before this version are rendered
  again by the next run that reads their rows, such as a `replan`
  ([a record held at its render](osdu/docs/reference/concepts/record-lifecycle.md#a-record-held-at-its-render)).
- **`get_environment` reads as one text.** Two of its answers carried a run of spaces mid-sentence, where their source's
  lines were joined.
- **Asking `sqlflow` for its usage succeeds.** `sqlflow --help`, `sqlflow -h` and `sqlflow help` print the usage and exit 0,
  where they exited 1 unless a whole command came with `--help`, which a script or an assistant read as a failure; the
  usage shown because a command is missing what it needs still exits 1
  ([getting started](osdu/docs/reference/guides/getting-started.md)).
- **An autoscaler no longer stops a worker in the middle of a run.** The platform picks which worker a lower replica
  target stops, and the target fell as soon as some of a pool's work ended: when a split delivery's first parts
  finished, the platform could stop a worker still delivering another part. That part ran again on another worker, and
  the records it had queued were held until the flow's next run, saying their work batch was pruned or rewritten. While
  any worker of a pool runs work, the target now keeps every worker the pool has, and the Nodes page says so (**held
  while running**); the pool shrinks once its runs have ended
  ([scale-in](osdu/docs/reference/guides/deployment.md#scale-in-placement-and-the-modules-own-settings)).
- **A chat's MCP server takes the editor's sign-in rather than asking for its own.** A server started before the
  extension named the control plane (a Copilot chat's, Claude Code's) kept the address it started with and said no one was
  signed in; one told another address kept the token it held, for the control plane it was given by. A server now follows
  the control plane the extension or another server names, and takes the sign-in held for it, or none
  ([signing in](osdu/docs/reference/guides/vscode.md#signing-in)).
- **A right-click on a mapping's overview lights what its menu is on.** The light fell back to whatever had been
  clicked before as soon as the pointer moved onto the menu. A right-click on a part of the canvas now picks it, as a
  click does, and a right-click in the YAML keeps the lines its menu is over lit while it is open
  ([mapping overview](osdu/docs/reference/concepts/mapping-overview.md)).
- **A worker that stops cleanly leaves the Nodes page.** Every worker pod polls under a new name, and a stopped one was
  listed offline for a day, so each revision and each scale-in added a page of dead rows to purge. A worker now says it
  is leaving once its drain is over and its row goes on the next flush; one still listed offline went silent without
  leaving (killed, crashed or cut off) and is pruned after `Dispatch:NodeRetentionHours`, 24 by default
  ([the stopping node](sqlflow/docs/reference/concepts/control-plane.md#the-dispatcher)).
- **A deployment no longer leaves its old workers on the Nodes page.** A stopping worker gave up on its goodbye after
  seven seconds, sooner than the control plane hands dispatch over when both are swapped together, so the workers of
  each deployment stayed listed offline. It now keeps trying for a quarter of a minute, and the rows of nodes long gone
  are pruned as soon as a control plane takes dispatch over, where one restarted within the hour never reached the
  hourly prune ([shutdown and the drain](sqlflow/docs/reference/cli/worker.md#shutdown-and-the-drain)).
- **A managed worker that leaves is replaced at once, and is not listed as lost afterwards.** A worker stopped by
  something other than the control plane (the platform, an operator) held its pool's minimum for two minutes as a
  silent one, and every worker that had left came back on the Scaling tab as silent and then lost, for up to a day,
  once the platform stopped listing it. A worker that says it is leaving stops counting at once and is forgotten, and a
  fleet whose workers all left cleanly starts workers for queued runs instead of waiting as if it heard nobody
  ([managed workers](sqlflow/docs/reference/guides/deployment.md#managed-workers-the-control-plane-starts-its-own-workers)).
- **An autoscaler no longer takes a pool to zero under running runs.** The replica target counted a worker as busy
  from its last heartbeat alone. Nobody writes heartbeats while the control plane is away, and a heartbeat lags a
  hand-out by a few seconds, so the target could read zero while runs executed and the autoscaler stopped the workers
  under them. A worker now also counts as busy when the run journal says it holds a run
  ([the dispatcher](sqlflow/docs/reference/concepts/control-plane.md#the-dispatcher)).
- **A worker finishing its runs keeps its run slots on the Nodes page.** While it drained it reported none, so the page
  showed `2 / 0` and the run slots online dropped though the runs were still executing.
- **The explorer opens a record of a partition's own type that names no group.** An id such as `dev:site-note:3b9c...`
  was refused as no OSDU record id, though the search listed it: the explorer's reads, checks and mentions now take any
  id the storage service takes (`ValidationDoc.RECORD_ID_REGEX`), and the search field opens one of the partition read.
- **A partition's schema that names another kind than its registered id lays out as a template.** One registered as
  `acme:wells:Completion:1.0.0` naming itself `acme:wells--Completion:1.0.0` was refused as no record schema; the file
  Browse OSDU reads and downloads names the registered id, and the sheet says what the schema named.
- **The Schedules page names the schedule a chained schedule fires behind.** It showed a bare dash, so a schedule that
  ran after another, whoever started that one, looked like it had no trigger; the timeline called it "manual". A cron
  whose date never comes now shows a next fire of "never" ([Schedules](sqlflow/docs/reference/flow/schedule.md)).
- **A schedule whose cron date never comes no longer fires the schedules chained behind it on every sync.** A cron such
  as `30 0 31 2 *` (31 February) was armed at the sync time, the scheduler parked it while counting a fire that ran
  nothing, and a schedule declared `after:` it ran all its flows, once for every sync of the repository, automatic or
  from a merge. Such a schedule now stays parked: it never fires on its own, Run now still fires it, and its chain
  follows only a fire that ran ([Schedules](sqlflow/docs/reference/flow/schedule.md#chained-schedules-after)).
- **A source or dimension table database that cannot be opened says so, after its retries.** An open that failed on an
  error SQL Server raises while a database fails over (such as 4060) was tried four times and then surfaced as the
  retry logic's own message, every attempt's error listed and none of it redacted; it now fails the run as one line,
  naming the attempts and the last SQL error ([Dimension target](osdu/docs/reference/flow/dimension-target.md)).
- An id storage asks twice to have read again (`retryRecords`) is no longer taken for one it does not hold. A storage
  listing fails whole rather than mark the record gone, a missing check leaves it unasked for the next build, and a
  removal skips it rather than record it gone
  ([What a removal does](osdu/docs/reference/flow/inventory-removals.md#what-a-removal-does)).
- **An aggregate over each record's bulk data reads how many records meet it.** A run's report, a set's report and the
  dashboard showed the share of the records that held as what the check found (`0`, `100`); they show the finding
  itself, `2 of 3 record(s)' bulk data meet it` ([Assertions](osdu/docs/reference/flow/assertion.md#assertions)).
- Every open page stays within reach of the tab strip. A page opened past the strip's end was never scrolled into view,
  and the strip had no scrollbar, so its tab and its close could not be reached. Tabs now give up width before the strip
  scrolls, a chevron at each end and the mouse wheel scroll it, the page in view always has its tab in view, the arrow
  keys walk the tabs and Delete closes one, and each row of the Open pages menu closes its page
  ([the workbench layout](sqlflow/gui/DESIGN.md#6-the-workbench-layout)).
- The Runs page's Schedule filter offers every schedule. It read one page of them, so past the 200th a schedule could not
  be picked and the runs of its flows were grouped under Unscheduled
  ([Reading a schedule's plan](sqlflow/docs/reference/flow/schedule.md#reading-a-schedules-plan)).
- A look at a flow's table on a mapping's overview reads the rows under the table's `filter`, as a delivery does. The
  record table's and a child dataset's filters were left out, so the grid listed and counted rows a delivery never reads
  ([looking at a table's rows](osdu/docs/reference/concepts/mapping-overview.md#looking-at-a-tables-rows)).
- A schedule's fire keeps a disabled or manual member's place in the order: the flows after it in its chain wait for the
  flows before it, where they ran in the fire's first wave. A cache flow capturing what a disabled delivery delivers now
  runs at the end of its section, after the `ing` flow that delivery reads; a flow run with its descendants orders a
  disabled descendant's chain the same way ([lineage](osdu/docs/reference/concepts/lineage.md#how-the-nodes-order-flows)).
- A cache flow that leaves its partitions to the registry runs before the deliveries of a named partition that read what it
  holds, where lineage left the two unordered and a delivery could render against a cache its refresh had not yet
  brought up to date; a delivery to every partition likewise waits for the cache flows of each named partition it reads
  ([lineage](osdu/docs/reference/concepts/lineage.md#the-nodes-the-module-adds)).
- A document whose `flowType` is unknown is refused with a menu that names all fourteen of SQLFlow's built-in kinds, where it
  left out `sftp`; SQLFlow's flow overview counts the fourteen, gives `api` its three transports and the copy page its S3
  endpoint. The module's flow overview lists the inventory's `restore`, and its examples, repository layout and `sqlflow
  validate` output are the welldb sample as it stands ([the OSDU documents](osdu/docs/reference/flow/overview.md)).
- A cache refresh of a large type (a partition's hundred thousand wellbores) no longer fails with `Execution Timeout
  Expired`: a merge sends statements of at most 2,000 rows, compares records by a hash the database keeps rather than
  reading their values back, and writes only the holds that moved, and one that still times out names the step it stopped
  at; the Cache page reads a deep page of a large type from an index ([the cache merge](osdu/docs/reference/concepts/cache-merge.md)).
  The upgrade builds three indexes over `osdu.CacheItem`, which takes a while on a large cache, so a module migration's
  statements now have 30 minutes each.
- A removal that skips a record says why on the record's timeline and in the run log, where both gave only the count: the
  line names the first three records skipped, each with its reason, and how many more
  ([how a removal runs](osdu/docs/reference/concepts/removal-and-reversal.md#removing-records-from-osdu)).
- A mapping overview's table lists the columns the catalog holds of it through the flow's own connection, where a table
  catalogued through two connections listed whichever the catalog held first
  ([a mapping's overview](osdu/docs/reference/concepts/mapping-overview.md#the-outline)).
- A count or a distinct count of an aggregate assertion no longer says its values "are neither numbers nor dates and were left
  out": it counts every value, and only a sum, an average, a minimum or a maximum leaves such values out and says so
  ([assertion flow](osdu/docs/reference/flow/assertion.md#assertions)).
- A record a removal flow took out is delivered again by the delivery flow's next run once SQLFlow's key match finds its key back
  in the source: the key match now stamps `UpdatedDate_DW` on a row it un-tags, as it does a row it updates. It took the mark off
  and stamped nothing, so the delivery never read the row, and the ledger kept the record `deleted` until a removal run lifted it
  and a later delivery sent it ([a key that comes back](osdu/docs/reference/flow/removal-marks.md#a-key-that-comes-back)).
- A record that links its child with `$child` drops the link once the child is taken out of OSDU through **Remove**, a removal flow,
  an inventory or a reversal: the records linking it are planned again and sent without it. The link stayed on a child OSDU no longer
  held until the record's own row changed, and the record's **Render** tab showed the document without it beside a skip; that tab
  now says when the next run would skip a record that renders differently, and **read by** leaves out a removed child
  ([when a child is taken out](osdu/docs/reference/flow/mapping-child.md#when-a-child-is-taken-out)).
- A backfill reaches a child file flow dated from its file's name or path, on a schedule and on a flow with its descendants. Only
  the first flow took the window, and a re-landed file keeps such a date, so the child's watermark skipped the slice and the backfill
  stopped after the copy ([backfilling a whole source](sqlflow/docs/reference/guides/source-backfill.md)).
- The Assertions page no longer marks a test unfit because it holds records to a mapping. The page never read the mapping its
  run reads, so each such test showed "was not read" beside its passing result ([assertion flows](osdu/docs/reference/flow/assertion.md)).
- A number with more than about seven significant digits in a flow is compared as the document writes it. An unquoted decimal was
  read in single precision, so a right depth such as 2128.7232 failed an `equals`
  ([assertion](osdu/docs/reference/flow/assertion.md)).
- The sample's reference data lands on SQL Server: two of its landing flows failed on a value longer than their columns and on a row
  longer than the reader's buffer, which stopped `welldb-reference`. Its first log's header and MD row state what its curve file
  holds, 2127.504 to 2183.5872 m rather than 0 to 3003.5872 m, and its survey and tops follow
  ([the sample estate](osdu/docs/reference/guides/welldb-sample.md)).
- A delivery whose mapping's enrichment names the record's bulk data (`bulk: true`) without the column holding its hash
  passed its checks and failed when it was planned; it is now refused when the flow is bound to its mapping, naming
  `source.datasets.<name>.files.hashColumn`, and `change.payloadDetect: lastModified`, which the loader refused for such
  a flow, now takes the bulk data's files as its watermark instead ([an enrichment's bulk data](osdu/docs/reference/flow/enrich-bulk.md)).
- An unfinished delivery whose mapping's enrichment added several records undid only the last one written, leaving the
  others in OSDU: the ledger kept them all in one artifact. Each record an enrichment adds now has an artifact of its own,
  so the undo removes every one; an artifact a ledger already holds under the shared slot is still undone
  ([records a mapping's enrichments add](osdu/docs/reference/concepts/artifacts-and-undo.md#records-a-mappings-enrichments-add)).
- A command that reads the module's database, given no `--db` and no `SQLFLOW_CATALOG_DB`, failed with
  `Environment variable 'SQLFLOW_CATALOG_DB' is not set.` alone, from wherever it first read it. It now says the osdu
  schema is read through the catalog's connection and how to give it, from every command
  ([the module database](osdu/docs/reference/cli/db.md#where-it-lives)).
- After a redeploy, a flow's preview, a record's Render tab, a run form's value list and the explorer failed with "The
  flow file ... was not found where its repository was synced" until the repository synced again: the new container
  held none of the checkouts the old one made, and an operation read its flow's file only in the folder the last sync
  recorded. An operation now checks the commit that sync pulled out again from the repository's remote when that folder
  is gone, as a run and a template read already did ([what runs where](osdu/docs/reference/concepts/architecture.md#what-runs-where)).
- A record that was only ever held, such as a log held for a curve without a unit, showed **OSDU could not be read** in
  red on its Render tab, and its OSDU tab offered a **Read** that failed: the page read OSDU for any record with an id,
  and the control plane reads back only an id the record's flow wrote to. The record now says whether it claimed its id
  (`claimed`), its Render tab says OSDU holds nothing of it to set it beside, its OSDU tab says **Not sent yet**, and a
  record held before any try says so rather than "after 0 tries" ([a record's page](osdu/docs/reference/concepts/gui-ledger.md#a-records-page)).
- A record held for one reason in several items of a `$forEach` array (three curves with no unit) said the reason once an
  item, so its error repeated it, and records held for it fell into as many issues as there were counts of such items. The
  reason is now said once with how many items say it (`in 3 of 12 items`), and they are one issue; a record held before
  keeps its issue until it is released ([mapping values](osdu/docs/reference/flow/mapping-values.md#foreach-repeated-arrays-from-a-child-dataset)).
- A Records page search answered at most 200 records, so its pages past the 200th record came back empty and its export
  held 200 however many matched; it now answers every record the lookup reaches, up to 1,000
  ([finding records](osdu/docs/reference/concepts/ledger.md#finding-records)).
- A flow's Records tab (and `sqlflow records list --search`) found nothing for a value its rows show inside the label or
  the source key, such as the log number `LOG-0002` in `Wellbore B-1 / COMPOSITE / LOG-0002/1`, because it matched only the start
  of each whole value. It now also matches the start of any word or key value, as the Records page does
  ([finding records](osdu/docs/reference/concepts/ledger.md#finding-records)).
- A delivery flow's document hash, which pairs a renamed flow with its ledger, took in the render threads of the machine
  that synced it, so control planes on machines with different processor counts hashed one document differently; it now
  takes in the document alone, and each delivery flow's stored hash changes once, at the first sync after the upgrade
  ([Renaming a pipeline](osdu/docs/reference/concepts/renaming-a-pipeline.md#the-same-document-under-a-new-name)).
- East of UTC, a record's page said a lease its worker still renewed had run out, at a time still to come, and west of
  UTC it showed a stopped worker as still delivering; an assertion run's, a retrieval's and a release's times were off by
  the same offset. The GUI read the UTC times the control plane sends without a zone as local time, and now reads them
  as UTC ([Records are stuck in delivering](osdu/docs/reference/guides/operations-runbook.md#records-are-stuck-in-delivering)).
- Builds of two dimensions running at once could deadlock, failing one of them as the victim, or wait for each other:
  SQL Server locked the pages where one dimension's rows meet the next, and a check before each write
  read every dimension's row. Each build now locks only its own rows
  ([What a build does](osdu/docs/reference/flow/dimension-build.md#what-a-build-does)).

- **A dimension build no longer runs out of memory.** A build held everything it read until it wrote, so a large
  dimension (a wellbore dimension with nine attributes read through references) failed with an `OutOfMemoryException`
  however much memory its worker had. A build now stages what it reads in the module's database as it reads it, and reads
  labels and attributes a bounded batch of keys at a time, so what it holds no longer grows with its dimension; what it
  writes is unchanged ([What a build holds](osdu/docs/reference/flow/dimension-build.md#what-a-build-holds)).
- **A key no query can carry no longer fails its dimension.** A key, or a reference a label or an attribute reads,
  holding a control character failed the whole dimension; it now has no label (or no such attribute), and the build's
  notes say why ([Reading through steps](osdu/docs/reference/flow/dimension-attributes.md#reading-through-steps)).
- **A repository's folders stay shut until they are opened.** Opening a project on a repo's page or the Pipelines page
  unfolded every folder holding a flow, with every file beside it, so an estate keeping thousands of files beside its
  flows (a data drop, a folder per well) listed them all. A project now opens onto its top-level folders, each opening
  one level at a time; a search opens only the folders on the way to what it matched, and a project it matches by name
  opens with its folders shut
  ([What a repository holds, and its page](sqlflow/docs/reference/concepts/control-plane.md#what-a-repository-holds-and-its-page)).
- **A flow's dimensions build beside each other without deadlocking, and so does a dimension in two partitions.** A
  dimension building while others did could fail as a deadlock victim, most often in a new estate's first build; each
  dimension's rows are now kept together and a build reads only its own, and a dimension's own table keeps each
  partition's rows together. The upgrade rebuilds the dimension tables once, and each dimension's own table on its next
  build, taking time and log space in proportion to their size
  ([How the tables are keyed](osdu/docs/reference/concepts/database.md#how-the-tables-are-keyed),
  [the dimension's table](osdu/docs/reference/flow/dimension-table.md)).
- **The catalog's Databases branch shows each database once.** A database spelled two ways, or reached through two
  connection references, was two nodes; it is now one, in the spelling most of its objects carry, and each folder lists
  exactly the objects it counts. Objects whose database a sync could not work out are grouped under the connection
  reference they were reached through, saying how to give them one, where they used to be one "(unresolved)" node that
  listed every database's objects; `databaseUnknown` and `schemaUnknown` ask the lineage and semantic-layer object lists
  for them ([lineage read API](sqlflow/docs/reference/concepts/control-plane.md#lineage-read-api)).
- **The catalog no longer lists the platform's own tables as data.** A flow reading or writing the catalog's database
  (a dimension flow's views, say) made a connected sync list every table of the catalog and of the delivery ledger; they
  are left out, unless a flow reads one
  ([the derived tier](sqlflow/docs/reference/concepts/lineage-tiers.md#derived-connected-catalog-inventory-and-module-harvest)).
- **The catalog forgets objects nothing knows any more.** A dropped view, a renamed table, or the objects of a connection
  reference no flow names any more stayed listed for good; a sync now removes them once nothing references them, while
  what a flow, a report model or a person's curation refers to stays
  ([lineage projection](sqlflow/docs/reference/concepts/shadow-catalog.md#lineage-projection-global-objects-repo-scoped-edges-waves)).
- **The catalog's Flows branch lists only the flows still in their repositories.** A flow removed from its repository
  kept its row in the tree; its run history is still on its pipeline's page.
- **A dimension flow's pipeline names the connection it writes its tables and views on.** It showed `file` as its target,
  so the connections page did not count it among the connection's users
  ([lineage, the GUI and the cache](osdu/docs/reference/flow/dimension.md#lineage-the-gui-and-the-cache)).
- **Delivery, cache, dimension, assertion, inventory and ingestion runs say how long they took.** Their duration was
  never recorded, so their runs showed when they ran but not for how long; the catalog migration gives the runs already
  recorded theirs from their own start and end
  ([how long a run took](sqlflow/docs/reference/concepts/shadow-catalog.md#how-long-a-run-took)).
- **Removing every record of a listing narrowed to an issue removes only that issue's records.** **Select all N
  matching**, then **Remove**, on a Records tab opened from the Issues tab took out of OSDU every record the rest of the
  filter matched, not just those the issue keeps blocked; the removal now carries the whole filter, and refuses one that
  matches more than 25,000 records when it runs as well as when it is asked
  ([Removing records from OSDU](osdu/docs/reference/concepts/removal-and-reversal.md#removing-records-from-osdu)).
- **A run no longer fails when another stages records built from the same cached values at the same moment.** Two
  runs, or two parts of a split delivery, could both record the same combination of cached values, and the second
  failed on a duplicate key of `osdu.CacheSet`; it now uses the set the first recorded
  ([osdu.CacheSet](osdu/docs/reference/tables/cache-set.md#written-and-read-by)).
- **A split delivery never waits for ever on parts no worker starts, and survives one that fails.** A first run whose
  parts stay queued for three minutes on a pool with no place free stops them and delivers their rows itself, as it does
  the rows of a part that failed ([many nodes](osdu/docs/reference/concepts/submissions.md#many-nodes)).
- **A work batch file that is gone no longer fails the run.** A drain that cannot find a batch file, or finds a line of it
  that is no work item, sends the rest and leaves those records to be planned again by the flow's next run
  ([work batches](osdu/docs/reference/concepts/submissions.md#work-batches)).
- **A submission planned again no longer writes over the batch files its queued records read from.** A record retried
  after its submission was planned again could read another record's document from a rewritten batch file; a new plan
  now writes its batches after the old ones, and a record whose line is not its own is held and planned again from its
  row ([work batches](osdu/docs/reference/concepts/submissions.md#work-batches)).

- **A storage account reached only over its Data Lake endpoint works.** The landing storage, work and known-state
  locations and every other Azure Storage location are read and written over the account's Blob or Data Lake (`dfs`)
  endpoint, whichever the deployment's network reaches, so a network with a private endpoint for `dfs` alone no longer
  fails with `403 AuthorizationFailure`; `SQLFLOW_AZURE_STORAGE_ENDPOINT` fixes the choice
  ([Azure Storage endpoints](sqlflow/docs/reference/concepts/azure-storage-endpoints.md)).
- **A write OSDU skips as unchanged lands at the version OSDU holds.** With `skipDuplicates`, the ledger recorded the
  version it last knew for a skipped record, which another writer may have moved, and recorded a skipped record OSDU held
  soft-deleted as delivered while OSDU served nothing; the route now reads the version, and brings such a record back
  under its id ([routes, storage](osdu/docs/reference/flow/routes.md#storage)).
- **The audit trail narrows to inventory repairs and new OSDU ids.** Its action filter now offers `inventory-repair` and
  `reassign-id`, which the trail records, beside the new `adopt` ([Audit trail](osdu/docs/reference/concepts/gui-ledger.md#audit-trail)).
- **Shift+Tab leaves a tree.** In the catalog, a repository's folders, the AI context tables and a template's
  variables, Shift+Tab from a row sent focus straight back into the tree, so the keyboard could not leave it backwards;
  it now steps out, and the schema changes tree can be reached with Tab at all
  ([The menu](osdu/docs/reference/concepts/menu.md)).
- **Runs that finish together no longer deadlock in the catalog.** When a schedule's members ended at once, as a set
  of failing assertion flows does, each completion waited on the others and the control plane's log filled with failed
  commands and deadlock victims. Every read on a connection a catalog or ledger write had used also ran serializable,
  so the dispatcher's checks and the GUI's reads became victims too. Each connection now goes back to the pool at read
  committed, and a completion writes what follows from it once it has committed
  ([The control plane](sqlflow/docs/reference/concepts/control-plane.md#the-dispatcher)).
- **A page left while it loads is not logged as a failure.** A request the browser abandoned while its database read
  ran was logged as three errors, the first "A severe error occurred on the current command"; it now ends as the
  client's cancellation, logged at debug ([The control plane](sqlflow/docs/reference/concepts/control-plane.md)).
- **An inventory's grid keeps its footer in view when ids are picked.** The bar that says what is picked made the grid
  taller than the window, so its last rows and its footer went below the page's edge; the grid now shrinks to make room.
- **A cache flow's run dialog no longer offers Force,** which a cache run refuses: a refresh captures every type it is
  given in full ([Cache flow](osdu/docs/reference/flow/cache.md#operations-and-the-run-payload)).
- **A Radix environment delivers every flow.** The Radix application set only the LogType flow's access groups, so
  every other delivery flow, which reads `OSDU_ACL_OWNER` and `OSDU_ACL_VIEWER` unless it sets its own, could not
  resolve its groups; each partition now sets both, and the setup guide's SQL creates the `osdu` schema before it grants
  the worker's rights on it ([Setting up a Radix environment](osdu/docs/reference/guides/radix-setup.md)).

- **The Nodes page opens while managed workers run.** Each worker's state reached the page as a number rather than its
  name, so the page went blank as soon as a managed worker was listed, locally and on Radix; it now shows each worker
  as starting, ready, leaving and so on ([Managed workers](osdu/docs/reference/guides/managed-workers.md#watching-it)).
- **Local managed workers start when the osdu schema is in the catalog's database.** A setup with no `SQLFLOW_OSDU_DB`
  of its own, as `.sqlflow/env` usually is, started workers that exited at once ("exited with code 1 before its first
  poll"); each worker is now handed the module database the control plane uses, and no setting needs adding
  ([Managed workers on a developer's machine](osdu/docs/reference/guides/managed-workers.md#on-a-developers-machine-devbat)).
- **A tolerance is the number written.** A `tolerance` with few decimals, such as `0.0005`, was read as
  0.000500000024, which let a value a hair further off hold and showed that number in reports; it is now compared and
  shown as written. A test with such a tolerance is shown as changed once, until it runs again
  ([Conditions](osdu/docs/reference/flow/assertion.md#conditions)).
- **A worker pool asks only for workers that would get a run.** A schedule fire's members beyond its `maxConcurrency`,
  and a second queued run of a flow, counted as demand until the first started, so Azure and Kubernetes started workers
  that found nothing to run and were scaled away again. The target now counts what the pool's workers would start, and
  the Nodes page marks the members waiting their turn as at the group cap
  ([Deployment](sqlflow/docs/reference/guides/deployment.md)).

### Security
- **A YAML file can no longer stop the control plane.** A document whose mapping key is a list that holds itself
  overflowed the stack as it was read, which ends the process, so one such file in a repository took down the sync that
  read it. YamlDotNet is 18.1.2, past CVE-2026-142212. Nesting past 100 levels is refused as invalid YAML, in a
  dictionary file too, and a number written as a block (`|`) is the text it is written as
  ([the shadow catalog](sqlflow/docs/reference/concepts/shadow-catalog.md)).
- **A browser session Microsoft Entra ID stops confirming ends within one token lifetime.** An account blocked or
  removed in Entra keeps its browser session at most 12 hours (`ControlPlane:Jwt:AccessTokenMinutes`) after Entra last
  confirmed it, where it could roll for up to 30 days; deactivating the account in the product still ends every session
  and token at once
  ([sessions roll](sqlflow/docs/reference/concepts/authentication-and-identity.md#sessions-roll-they-do-not-expire-under-the-user)).
- **The control plane sees each caller's own address behind the Container Apps ingress.** The Terraform and the Bicep
  trust the ingress's `X-Forwarded-For` by default, reading only the entry the ingress writes, so the access audit records
  the caller's address, each address has a rate-limit window of its own, and a failed sign-in locks out only the
  address it came from ([each caller's address](osdu/docs/reference/guides/estate-security.md#each-callers-address)).
- **An AI client cannot lift a removal.** Lifting a removal, which delivers what it took out again, is refused to the
  MCP server and the assistant as restoring an inventory's removal is
  ([what an AI client cannot start](osdu/docs/reference/guides/mcp.md#what-an-ai-client-cannot-start)).
- **XML from outside is read without a document type declaration.** An ETP object a source supplies, a seismic store's
  answer and a landed payload a flow protects are refused when they declare one, so no entity they declare is expanded
  ([dspdm and etp](osdu/docs/reference/flow/routes.md#dspdm-and-etp)).
- **The MCP server's image runs on Debian 13 (trixie),** the current Debian release, built on the same release
  ([the MCP server](osdu/docs/reference/guides/mcp.md#where-it-lives)).
- **The images take their distribution's security fixes when they are built.** Each image's runtime stage installs the
  updates Ubuntu, Alpine or Debian has published since its base image was built, so a fix no longer waits for the base
  image to be rebuilt: the images now carry glibc's fix for CVE-2026-136270 and the fixes for brotli, musl, OpenSSL,
  curl, expat, zlib, util-linux and BusyBox that their base images lacked ([CONTRIBUTING](CONTRIBUTING.md#dependencies)).
- **A deactivated or demoted account's session stops at its next request.** A sign-in, device or assistant token is
  held to its account as it stands, as a personal access token is, rather than until its session next renews, up to
  12 hours later ([sessions roll](sqlflow/docs/reference/concepts/authentication-and-identity.md#sessions-roll-they-do-not-expire-under-the-user)).
- **`Microsoft.Bcl.Cryptography` resolves at 10.0.16** on .NET 10, past GHSA-jhxf-6qff-p2jg, where the IdentityModel
  stack asked for 10.0.2.
- **A token carrying only the node scope reaches the node protocol and nothing else,** so the configured node token
  can no longer act as the initial admin on other routes
  ([authentication and identity](sqlflow/docs/reference/concepts/authentication-and-identity.md#tokens-scopes-and-roles)).
- **Stored errors and log lines carry no bearer or Authorization credential, URL password, signed-URL signature or JSON
  secret field,** and an unexpected failure is logged as redacted text with its stack, never as the exception object
  ([secret hygiene](sqlflow/docs/reference/concepts/connections-and-secrets.md#secret-hygiene-warnings-and-redaction)).
- **Every answer carries browser hardening headers.** The control plane sends nosniff, no-referrer, frame-deny, a
  Content-Security-Policy and, over https, HSTS; the GUI image sends HSTS, nosniff, a strict referrer policy, same-origin
  framing and a Content-Security-Policy written at container start (`SQLFLOW_ENTRA_AUTHORITY`,
  `SQLFLOW_GUI_DESIGN_ORIGINS`), which blocks external images in assistant answers
  ([securing an Azure estate](osdu/docs/reference/guides/estate-security.md)).
- **An unzip stops a zip bomb.** An archive past 100,000 entries, 16 GiB extracted or 250 times its compressed size
  fails its run instead of exhausting the node ([Copy flow](sqlflow/docs/reference/flow/cpy.md#operations)).
- **The cache changes list leaves out the values before and after for an AI client,** at the control plane
  ([caches](osdu/docs/reference/concepts/api.md#caches)).
- Setting a limit and cleaning up on the Maintenance page need the admin scope; until now any signed-in user could change
  the SQL statements' retention and delete every statement and run event
  ([Maintenance](sqlflow/docs/reference/concepts/maintenance.md)).

- **A GitHub token quoted in an error is redacted before it is logged or shown,** in every format GitHub issues, and a
  resolved git credential never prints its secret.
- **An unzip cannot write outside its target.** An archive names its entries itself, and on an Azure Blob or S3 target
  an entry such as `../x` landed beside the target folder. A copy flow now fails with `escapes the target root` on any
  target when an archive entry, or a source object's key, would leave it
  ([Copy flow](sqlflow/docs/reference/flow/cpy.md#operations)).
- **No dependency with a known advisory.** The .NET 10 servicing packages resolve at 10.0.16: Microsoft.Extensions.Identity.Core
  past the ASP.NET Core denial of service advisory GHSA-47j5-f64q-w7xc, System.Text.Json past the .NET denial of service
  advisory GHSA-jhxf-6qff-p2jg, and System.Security.Cryptography.Pkcs past CVE-2026-84008 and CVE-2026-70162; the GUI's dompurify at 3.5.1, past its DOM XSS advisories
  and the SAFE_FOR_TEMPLATES bypasses GHSA-hrxw-jjj6-2g2j and GHSA-qm7q-q8h9-jg8q, and the VS Code extension bundles
  minimatch 11.0.10, past its globparts denial of service advisory GHSA-g3hv-75wg-m249 and its matcher cache advisory
  GHSA-3924-r96c-gp9w ([The VS Code extension](osdu/docs/reference/guides/vscode.md)).

## [1.0.1] - 2026-10-19

Module schema 1.46.0 and SQLFlow `fe87877c`, as in 1.0.0; the one change to `sqlflow/` since is to its tests
([docs/sqlflow-changes.md](docs/sqlflow-changes.md)).

### Changed

- **A local start installs the pre-push tests.** In a git clone with no hooks path set, a start of `dev.bat` or
  `./dev.sh` points git at `tools/git-hooks`, whose pre-push runs the unit tests (`bash tools/test.sh`) before every
  push; `git push --no-verify` skips it once and `git config --unset core.hooksPath` removes it
  ([CONTRIBUTING.md](CONTRIBUTING.md#tests)).
- **A start without .NET offers to install it, on every platform.** `dev.bat` offers winget, and `./dev.sh`
  Homebrew on a Mac and Microsoft's `dotnet-install.sh` into `~/.dotnet` on Linux; then the setup is built from the
  checkout as on any start ([osdu-delivery-setup](osdu/docs/reference/cli/dev.md)).

### Removed

- **The setup's binaries.** A release no longer carries `osdu-delivery-setup` for each platform, and the launchers
  no longer download one: they build it from the checkout, in seconds, once .NET is there. A release is its tag and
  its notes ([CONTRIBUTING.md](CONTRIBUTING.md#releases)).

## [1.0.0] - 2026-10-18

The first release of OSDU Delivery, powered by SQLFlow: subsurface data delivered into an OSDU platform by
configuration rather than code, with every record traceable in a ledger. The [README](README.md) says what it is and the
[reference documentation](osdu/docs/reference/README.md) describes what it does. This log starts at this release.

### Added

- **Delivery as configuration.** A pre-ingestion flow lands source files, an ingestion flow loads them into a table
  keyed by record with the source file and row of each row, and an OSDU flow delivers from that table; lineage orders
  the three. A mapping turns one row into one record of a saved OSDU template, with lookups, expressions, conditions and
  business rules ([flow/mapping.md](osdu/docs/reference/flow/mapping.md)).
- **Every OSDU write path.** The Storage, File and Dataset services, manifest and workflow ingestion, and the Wellbore,
  Seismic, Rock and Fluid Samples, Well Delivery, Production and Reservoir domain data stores, with their files and bulk
  data ([docs/osdu-coverage-plan.md](docs/osdu-coverage-plan.md)).
- **A cache per data partition.** Reference data captured from OSDU, lookup tables from files, databases and ingestion
  tables, and dictionaries kept in the repository, held as versions that mappings read
  ([concepts/partition-cache.md](osdu/docs/reference/concepts/partition-cache.md)).
- **Only what changed is sent.** The same source row always becomes the same OSDU record, a run sends only the records
  that render differently, and a change of mapping, template or cache sends exactly the records it affects
  ([concepts/change-detection.md](osdu/docs/reference/concepts/change-detection.md)).
- **The delivery ledger.** Each record's source row, the mapping, template and cache versions that rendered it, every
  attempt and what OSDU answered, the OSDU id and version it landed as, and every operator action with who and when;
  statistics count from it, and a record is found by its key, OSDU id or source file
  ([concepts/ledger.md](osdu/docs/reference/concepts/ledger.md)).
- **Checked before sending.** `sqlflow check`, `preview` and `plan`; mappings are checked against their schema, legal
  tags are confirmed with OSDU, and each document is validated before it goes out, its verdict recorded.
- **Safe when things fail, and correctable.** A run resumes from its last recorded step, problems that need a person are
  held for release, and a delivery that fails halfway is undone. Records are redelivered, removed, restored to their
  previous version, or a whole run reversed, each through the ledger
  ([concepts/removal-and-reversal.md](osdu/docs/reference/concepts/removal-and-reversal.md)).
- **After delivery.** Verify and reconcile against OSDU, inventory flows that find orphans and records OSDU lost,
  retrieval of OSDU records into files, dimension flows, data quality tests, and an explorer of what OSDU holds.
- **The GUI and the command line.** The workbench pages for records, flows, the cache, mappings, tests and the audit
  trail, a mapping builder and a YAML editor that documents and checks every document, and `sqlflow` verbs for the same.
- **A local run set up by answering questions.** `dev.bat` (Windows) and `./dev.sh` (macOS, Linux) set a machine up on
  its first start: `osdu-delivery-setup` asks for the SQL Server (starting SQL Server 2022 in Docker where there is
  none), the OSDU platform and its client, and a flow repository, writes `.sqlflow/env` from `dev.env.example`, creates
  the databases and registers the partition. Every start then reports each tool, setting and database with its fix,
  and stops only when a start would fail. The release carries the setup for Windows, macOS and Linux, so a machine
  without .NET runs it too and is offered the install ([Run it locally](osdu/docs/reference/guides/run-locally.md),
  [osdu-delivery-setup](osdu/docs/reference/cli/dev.md)).
- **An AI assistant.** `osdu-delivery-mcp` serves Claude, Cursor, VS Code, Codex, Slack and the GUI's chat from metadata
  and documentation, and answers questions over data only through AI contexts an admin approves
  ([guides/mcp.md](osdu/docs/reference/guides/mcp.md)).
- **Deployment.** A control plane, workers that fetch their work, the GUI and the MCP server, over two SQL Server
  databases, with Docker Compose, Kubernetes, Bicep, Terraform and Radix templates; dev, test and prod environments
  deployed from GitHub, each with its OSDU partitions in its configuration
  ([osdu/deploy/README.md](osdu/deploy/README.md)).
- **Ready to use when a deployment ends.** The Terraform (and its Bicep mirror) sets the whole Azure estate up from its
  configuration alone: the deployment generates the JWT signing key, the initial admin's password and the node
  credential into the vault, creates the apps' database users, and the control plane applies the partitions,
  databases, landing storage and flow repositories the configuration names at every start, in a start-up pass reported
  at `/health/startup`. A person puts in the vault only each partition's client secret and each private repository's
  token, and no secret reaches the Terraform. An environment's two files can be kept outside the repository, on a
  workstation (`OSDU_ENVIRONMENT_DIR`) or in its GitHub environment, so the committed ones stay placeholders.
- **Its own database schema.** Every OSDU table lives in the `osdu` schema under its own migrations: module schema
  1.46.0 (migration `20261014094057_PurgedRecordReadAgain`), requiring SQLFlow catalog migration
  `20261014215105_RunSuppliedReferences` or later. The hosts refuse to run against pending migrations.
- **Built on SQLFlow** `fe87877c` ([github.com/TahirRiaz/SQLFlow](https://github.com/TahirRiaz/SQLFlow)),
  vendored in `sqlflow/` with the extension points and fixes this project needed, each recorded with its reason
  ([docs/sqlflow-changes.md](docs/sqlflow-changes.md)). It runs on .NET 9, with every package on its newest release
  for it.

### Security

- Secrets are references only (`${env:NAME}`, `${keyvault:...}`): a document holding a literal secret is refused when it
  is read, and errors are redacted before they are stored or shown.
