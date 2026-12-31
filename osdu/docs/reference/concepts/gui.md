---
id: delivery-concept-gui
title: "The OSDU pages of the workbench: what each page and tab shows, and its actions"
type: concept
summary: "The pages OSDU Delivery adds to the workbench (Ledger, OSDU, Build), their tabs and buttons, the flow and run page additions, and who may use them."
keywords:
  - gui
  - workbench
  - osdu pages
  - flow page tabs
  - partition picker
  - share a link
  - copy link
  - flow does not deliver to this partition
  - tests board
  - partitions page
related:
  - delivery-concept-gui-ledger
  - delivery-concept-gui-build
  - concept-control-plane
  - concept-authentication-and-identity
  - delivery-concept-explorer
  - delivery-concept-search-terms
  - delivery-concept-ledger
  - delivery-concept-removal-and-reversal
  - delivery-concept-partition-cache
  - delivery-concept-menu
  - delivery-concept-gui-designs
  - delivery-guide-operations-runbook
sourceRefs:
  - osdu/gui/src/module.tsx
  - osdu/gui/src/features/delivery/runMeasures.ts
  - osdu/gui/src/features/delivery/PartitionSwitcher.tsx
  - osdu/gui/src/features/delivery/partitionAddress.ts
  - osdu/gui/src/features/delivery/useAddressPartition.ts
  - osdu/deploy/docker/link-previews.json
  - osdu/gui/src/features/delivery/DeliveryFlowPanel.tsx
  - osdu/gui/src/features/delivery/runStarted.tsx
  - osdu/gui/src/features/delivery/RunsUnderWay.tsx
  - osdu/gui/src/features/delivery/followRuns.ts
  - osdu/gui/src/features/delivery/DeliveryIssuesPanel.tsx
  - osdu/gui/src/features/delivery/DeliveryIssuePanel.tsx
  - osdu/gui/src/features/delivery/DeliveryFlowCheckView.tsx
  - osdu/gui/src/features/delivery/DeliveryPreviewPanel.tsx
  - osdu/gui/src/features/delivery/RecordPreviewView.tsx
  - osdu/gui/src/features/delivery/PartitionNotice.tsx
  - osdu/gui/src/features/delivery/useInterfaceChoice.ts
  - osdu/gui/src/features/delivery/DeliveryOpenUndos.tsx
  - osdu/gui/src/features/delivery/DeliveryRunHeader.tsx
  - osdu/gui/src/features/delivery/DeliveryTriggerFields.tsx
  - osdu/gui/src/features/delivery/RetrievalFlowPanel.tsx
  - osdu/gui/src/features/delivery/DeliveryCacheFlowVersions.tsx
  - osdu/gui/src/features/delivery/assertions/AssertionBoard.tsx
  - osdu/gui/src/features/delivery/assertions/AssertionBoardGrid.tsx
  - osdu/gui/src/features/delivery/assertions/AssertionTestSheet.tsx
  - osdu/gui/src/features/delivery/assertions/AssertionReportPage.tsx
  - osdu/gui/src/features/delivery/inventories/InventoryReport.tsx
  - osdu/gui/src/features/delivery/removals/DeliveryDeletionsPanel.tsx
  - osdu/gui/src/features/delivery/dimensions/DeliveryDimensionsPage.tsx
  - osdu/gui/src/features/delivery/dimensions/DimensionWorkspace.tsx
  - osdu/gui/src/features/delivery/DeliveryPartitionsPage.tsx
  - osdu/gui/src/features/delivery/AccessRestrictionsPage.tsx
  - osdu/gui/src/features/delivery/DeliveryHomeSection.tsx
  - osdu/gui/src/features/delivery/dimensions/DimensionViewWorkspace.tsx
  - osdu/gui/src/features/delivery/inventories/InventoryRecordsGrid.tsx
  - osdu/gui/src/features/delivery/inventories/duplicates/InventoryDuplicates.tsx
  - osdu/gui/src/features/delivery/downloads/DownloadFlowPanels.tsx
  - osdu/src/SqlFlow.Delivery.ControlPlane/DeliveryControlPlaneModule.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Stats.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Submissions.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Caches.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Direct.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryPartitionEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryConfigEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryDimensionEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/RecordSearchContributor.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/RunSearchContributor.cs
  - sqlflow/src/SqlFlow.ControlPlane/Hosting/ControlPlaneHost.cs
  - sqlflow/gui/src/auth/AuthContext.tsx
  - sqlflow/gui/src/components/TraceLog.tsx
  - sqlflow/gui/src/lib/traceText.ts
---

# The OSDU pages of the workbench

OSDU Delivery's GUI is SQLFlow's workbench with the OSDU Delivery module loaded. The workbench itself (Pipelines, runs,
schedules, lineage, the catalog, the trigger dialog, the assistant) is SQLFlow's and is documented there: the
[control plane](../../../../sqlflow/docs/reference/concepts/control-plane.md) behind it, [sign-in and
scopes](../../../../sqlflow/docs/reference/concepts/authentication-and-identity.md), and the
[assistant](../../../../sqlflow/docs/reference/guides/chat-assistant.md). This page covers what the module adds:

- the product name, "OSDU Delivery, powered by SQLFlow", on the login page and the title bar;
- the **Equinor** design beside SQLFlow's, each light or dark, picked in the title bar or on the sign-in page and kept in
  the browser, a first visit opening in Equinor dark ([the designs](gui-designs.md));
- the whole menu, laid out by what a person does there, SQLFlow's pages and the ones below side by side, with the side
  bar closed and the menu folded the first time the workbench opens ([the menu](menu.md)), each entry of its own pages
  saying what the page is for, which a page's
  [Explain](../../../../sqlflow/docs/reference/guides/chat-assistant.md#explain) gives the assistant;
- a **Partition** picker in the title bar, which every OSDU page reads in, beside SQLFlow's **Environment** menu, which
  names the deployment (dev, test, prod) and opens the others when the deployment lists them
  ([environments](../../../../sqlflow/docs/reference/concepts/environments.md));
- tabs and header actions on the pipeline and run pages of the eight kinds it adds (delivery, retrieval, cache, assertion,
  dimension, inventory, removal, download), and their fields in the trigger dialog;
- **records** and **runs** categories in the workbench's search: a run id, or a correlation id copied from a platform's log,
  lists the run with every run of its execution ([from a log line to the run](request-correlation.md#from-a-log-line-to-the-run)).

The pages it adds sit in four of the menu's groups, and the sections below follow them: **Ledger**, **OSDU**, the
**Delivery** section of **Build**, and **Admin**. No flow is configured on them. Flows of every kind, these included, are written in
their repository, synced and scheduled under **Build**, **Flows**, and a flow's own page is reached through
**Pipelines** like any other. On these kinds' pipeline pages,
SQLFlow's Transforms, Files and Definition tabs are hidden, and on their run pages its Files, Statements, Surrogate keys,
Assertions and Health metrics tabs.

## Who may use what

The control plane puts every OSDU endpoint in one of SQLFlow's authorization groups:

| Group | What it covers |
| --- | --- |
| read | every page's reads: the ledger, records, submissions, the audit trail, mappings, templates, caches, partitions, search terms, boards and reports |
| operate | anything that runs or reaches OSDU: the trigger dialog, release, redeliver, verify, sync, probe, read back, render, preview, value checks, removals, Delete ledger, reversals, cache approvals, inventory removals and restores, every explorer read, syncing the data definitions |
| author | refining, deleting and restoring search terms, proposing a mapping from the builder (SQLFlow's proposal endpoint) |
| admin | describing, making default and removing the partitions the control plane's configuration does not name (registering is the configuration's, or the API's and `sqlflow partition add`'s, never a page's); setting and removing central configuration; removing a dimension or a view its flow no longer declares; purging a partition cache's history |

Each group checks its scope on the token, and the GUI asks the session for the same scope before it offers an action:
**a viewer reads every page, an operator also uses every operate and author action, and an admin also the admin ones**
(see [authentication and identity](authentication-and-identity.md)). An action a session's role does not hold is left
out; a page whose every use reaches OSDU, such as the explorer, says which scope it needs and which roles hold it. Every
intervention is recorded in the ledger under the name of who asked.

## The partition picker

The title bar's **Partition** chip names the OSDU partition every OSDU page is read in, with a count beside it when
cache changes wait for a decision there. Its menu lists each partition: **default**, **not registered** (a flow
hard-codes it, or something is kept under it from before it was removed), the cache changes waiting, its cache's
current version, and how many delivery flows deliver there; **Partitions** opens the registry. Every OSDU request
carries the choice (as the `X-Osdu-Partition` header), so a flow that names its partitions is read in the picked one.
See [partitions](partitions.md).

Every page read in a partition names it in its address (`?partition=`), so a link opens in the partition it was copied in:
the title bar takes the link's, and another one picked there goes into the address, and into those of the pages open in
other tabs. A link that names a partition nothing is kept under opens in the default. An inventory's report stays in the
partition the inventory is of, whichever one is picked.

## Sharing a page

The link sign beside a page's title copies a link to the page as it is shown, and the one in a card's heading a link that
opens the page on that card. Pasted into Teams or a mail it reads as what it opens, `welllog_01_osdu · Records · OSDU
Delivery`, and it keeps the tab, the partition and the page's own search.

Where a chat draws a card for the link, the card says what the link shows. A delivery flow's Records tab, narrowed to one
well and to what is held, reads:

> **welllog_01_osdu · Records**
> Held records, matching F-12. Delivers WellLog records from dw.WellLog to OSDU, partition dev

A record's card says its type, its flow and its partition, a mapping's what it renders from which table, an assertion
report's which records it judges, and the explorer's which kind is being looked at. Nothing is looked up for a card: the
page writes the two lines into its own address, so whoever is sent the link reads them, signed in or not. How that works,
and how to send a link without them, is in
[SQLFlow's guide](../../../../sqlflow/docs/reference/guides/share-a-page.md#the-card-a-chat-shows).

## The home page

The workbench opens on **Home**: SQLFlow's home page, with what this product adds to it. Under SQLFlow's headline
counts, on the brand's navy, a greeting, the product's line and **Ask the assistant**: a question typed there, or one of the three offered,
opens the **Assistant** asking it in a fresh conversation
([the chat assistant](../../../../sqlflow/docs/reference/guides/chat-assistant.md#asking-from-the-home-page)). The questions
offered are about deliveries, and the assistant's delivery tools answer them: which delivery flows have held or failed
records and why, what changed in the partition's cache since yesterday, and which mappings deliver well logs and what
they read from the source. When the assistant is not configured, the box says so.

Under the question box, **Delivery** says what the delivery flows hold in the title bar's partition: how much of
it is delivered, a bar of the records by where they stand, and their counts (delivered, pending, held, failed, drifted,
restricted, delivered in the last 24 hours), added up exactly as the [Delivery](gui-ledger.md#delivery) page adds them.
Restricted counts the records restricted either way, each once, which are counted under their status too. **Find a record** looks a
record up by any of its keys, and **Open Delivery** opens the page. The newest runs and the runs by state follow.

## Ledger

**Delivery**, **Records**, **Removals**, **Audit trail** and **Orphaned ledgers**, with a record's page, a
submission's page and the dialogs they open, have [a page of their own](gui-ledger.md).

## A delivery flow's page

A delivery flow's pipeline page (Pipelines) gains six tabs, Delivery first, and sets them among the page's own by what
they are about: what the ledger holds (**Delivery**, **Records**, **Issues**, **Deletions**), then when and how the flow
ran (**Runs**, **Submissions**, **Schedules**; a run coordinates the submissions it plans), then what the flow is and
renders (**Preview**, **YAML**). A source that delivers several interfaces is read one interface at a time, through an
interface picker whose choice is in the address, except that its records are searched in all of them until one is picked; a flow that names its partitions is read in the title bar's partition.

- **Delivery**: the source's counts and status bar, the records whose access in OSDU is restricted beside the statuses
  (each once, as the [Delivery page's cards](gui-ledger.md#delivery) count them; a count of some opens them on the Records
  tab), with **Probe target**, **Release blocked (N)** (N counts the blocked
  records and the held ones nothing moves, what the release reaches), **Approve removals (N)** while removals wait on a
  person (the rows a key match held and the keys a removal's guard holds, which the legend counts as `N removals held`
  and opens the removal runs; [approving them](../flow/removal-marks.md#approving-the-rows-a-key-match-held)), **Leave in
  OSDU (N)** while removals OSDU refused wait (counted as `N refused by OSDU`; [leaving them](../flow/removal-refused.md)),
  **Adopt (N)** while records are held because OSDU
  already holds a record at the ids their keys make (N counts them over every interface; it asks them all to adopt those
  records once the partition is typed back, and can queue a deliver run of the source straight after,
  [Adopting a record OSDU already holds](record-lifecycle.md#adopting-a-record-osdu-already-holds)), **Redeliver**,
  **Sync timelines**, **Undo unfinished** (runs the `undo` operation now rather than at the end of the next deliver run)
  and **Delete ledger**; the last submission; for a source, the **Interfaces** in the order a run takes them (each with
  its mapping, wave, route, kind, what it waits for and its counts, in a table that fits its panel rather than scrolling
  sideways: why an interface goes by its route is on the route's hover, the kind clips from the left and keeps its
  entity and version in view, a long mapping name or list of interfaces waited for clips with the whole on hover, and
  the kind and the route's reason each have a copy beside them); the target probe's answer; and unfinished deliveries
  left to undo. The tab follows the
  flow's newest run as the Delivery page does: its counts and submissions move with a run, and every view of the flow is
  read again within seconds of a run ending.
- **Records**: the ledger's records, searched as the [Records](gui-ledger.md#records) page searches every flow's: by
  delivery key, or by the start of the label, source key, OSDU id, ingestion file or an identity the mapping declares, or of
  a word or key value a row shows inside them (`LOG-0002` finds `Wellbore B-1 / COMPOSITE / LOG-0002/1`), each hit saying
  which value matched. A source of several interfaces is searched in **All interfaces** together until one is picked, so a
  record is found whichever interface delivers it; each row names its interface, which narrows the list to it and keeps the
  search. Records are selected and acted on in one interface, and a link that names a run, a submission, an issue or a
  finding is read in one. Beside the search are a status picker, an **Access** picker beside it while any record is restricted (**Any access**, **restricted**
  either way, **restricted until complete**, [records OSDU holds under their mapping's restricted access while values are
  missing](../flow/mapping-restricted-access.md), and **restricted by an operator**, [restricting access](access-restriction.md),
  each with its count), **Drifted only**, **Step held** (while an enrichment is set aside on any record,
  [an enrichment set aside on its hold](../flow/enrich-holds.md)) and **Match anywhere**, a picker set to anything but
  all wearing the tint of a filter in use. The search and the filters are in the address under the Records page's own names
  (`q`, `mode`, `status`), so coming back from a record finds them as they were left; an **Access** column beside the
  status marks each restricted record, and one restricted until complete lists what it goes without on hover. Links from
  elsewhere narrow it to the records one run touched (`?run=`: those an attempt of the run names, and of the parts it
  split its delivery into, [Many nodes](submissions.md#many-nodes)), what a submission last planned (`?submission=`) or
  delivered (`?delivered=`), what either delivered for one cause (`?trigger=` beside `?delivered=` or `?run=`, chip
  **Delivered for**, [delivery reasons](delivery-reasons.md)), one issue (`?issue=`), or one group of missing values
  (`?missing=`), or one finding (`?finding=`, chip **Found with**). Each is a chip at the
  top of the list, read as a sentence (**Touched by run …1a2b3c**, **Last planned by submission …**, **Kept blocked by
  issue …**) whose id opens what it names and whose cross drops it, with what it means on hover and **Clear all** when
  there are several. The run's chip says its operation, how it ended and when; a part of a split delivery says which part
  it is and offers **Show the whole run**; and a run that worked in another interface or partition than the one in view
  says which, with **show its records**. A run keeps narrowing the list when another interface is picked, since a run of
  a source works through every interface's ledger. A link can also start the filters set,
  as the [Delivery](gui-ledger.md#delivery) page's counts do (`?status=held`, `?drifted=true`, `?stepHeld=true`,
  `?accessRestricted=true`, `?incomplete=true`, `?restricted=true`). **Export** downloads every record the
  filter matches, not the page in view, as an Excel workbook to work through where the records come from
  ([records export](../cli/records.md#records-export)); it says on hover why it cannot when nothing matches or more than
  25,000 records do. Rows tick; the selection bar offers
  **Select all N matching**, **Redeliver**, **Adopt** (when the selection holds a record held for an id OSDU holds; the
  others selected are left), **Sync timelines** and **Remove**.
- **Issues**: three views a switch at its top picks, kept in the address (`?view=findings`, `?view=check`), beside the
  interface picker.
  **Blocked**, the first, is the blocked records grouped by the issue that keeps them blocked, the most records first, in a
  grid that fits the window; its first line also says how many records the checks found something wrong with, and how many
  are restricted until complete, as the way to **Findings**, which shows even when nothing is blocked. **Findings** is what
  the last check of each record's document found wrong with it whether or not it held the record
  ([Findings](record-lifecycle.md#findings)): the issues found (**Invalid**, a rule of the schema broken; **Assertion**, an
  assertion of the mapping failed) and the groups of records **Restricted** until complete, in one grid, the most records
  first, each headed by the property it is at with what its records share, its rule, its records and when it was last
  found, and a filter by words, rule or id. A finding opens in the bottom panel as an issue does (`?finding=`), with what
  is wrong, the rule, samples spread across its records each with **Check**, and **Records** (the Records tab narrowed to
  it, or for a restricted group to what it misses); Up and Down step through them. The panel also says **Where it comes
  from**: what found it (the schema check every delivery makes, by its rule, or an assertion of the mapping) and what
  writes the value (the mapping, at its attribute), with **Check it now**, which opens **Check** at that attribute and
  checks it (`?check=osdu.data.X`). **Check** is the mapping's own check of the flow's rows, run from the tab and pinned
  to the interface in view ([a dry run](dry-run.md)): the toolbar of the mapping's **Properties** (the scope's values,
  how many rows, **Dry run**), the line saying what came of it, and the template's attributes, each with the rows that
  fail it, why, the source values behind them and the queries that prove it ([why an attribute fails](value-proof.md));
  nothing is sent. What it found is kept while the reader moves between the views, and the Findings toolbar's **Check the
  rows** opens it and runs the dry run (`?check=all`). In the Blocked view, each issue is
  headed by the property its error names (`data.Curves[].CurveUnit`) over what it says,
  with whether it is a **Set error** or **Row errors**, its records, held or failed, and when they last changed; the
  filter finds one by its words or id. The error reads as its records share it, with a chip (`n`, `value`) only where
  each says something of its own ([issues](record-lifecycle.md#issues)). A click on an issue, or Enter on it, opens it in
  the workbench's bottom panel over the grid, as a run's trace opens, and the address names it (`?issue=`), so a link
  opens it too; Up and Down step through the issues and Escape closes it. The panel shows the whole error, each reason it
  joins on its own and a `$coalesce`'s alternatives as a list; samples, each with **Check** (opens it on its Render tab)
  and **Try** (releases it alone and queues a deliver run); the files its records came from; **Records** (the Records tab
  narrowed to it) and **Release N**, which can queue a deliver run straight after. An issue of records held because OSDU
  already holds a record at the ids their keys make also offers **Adopt N**, which asks every record of it to adopt the
  record OSDU holds once the partition is typed back, and can queue a deliver run straight after.
- **Runs**: SQLFlow's list of the flow's runs, a row opening its run. A delivery run counts records, not rows, so in
  place of SQLFlow's **Rows loaded**, **Inserted**, **Updated**, **Deleted** and **Files** each run shows the records it
  **Delivered** (on hover, what sent them, each cause opening its records), found **Unchanged** (rows read and found as
  they were, and records OSDU already held when it came to
  send them), **Held** and **Failed**, as its page counts them, with a dash for a count it does not report (a `plan`
  sends nothing; an `intake` plans what its `drain` delivers). A delivery split over nodes counts the whole submission on
  the run that split it and each part's own share on the part ([Many nodes](submissions.md#many-nodes)). After them come
  the run's **Operation** and a **Records** icon that opens the Records tab narrowed to what the run touched (a dash for
  a `plan` run, which changes nothing, and for a `delete-ledger` run, which leaves no record). The runs board filtered to
  delivery flows carries the same columns.
- **Submissions**: every submission with what it read, when it was received and its counts, one line each, in a grid
  that fits the window; a row opens its page. The **Run** icon opens the run that coordinated it (its id on hover), and a
  submission that stopped wears a mark under **Error** whose card holds the whole reason with a copy. **Received** reads
  as the Records tab's times do: the clock alone today, the whole instant on hover.
- **Preview**: renders one record exactly as a delivery would and sends nothing. The bar is one line: the key (empty for
  the first record of the scope, or a source key, delivery key, OSDU id or the key's parts), a field for each parameter
  the flow declares, and **Preview**, which says on hover why it cannot run; what a preview does and what the key takes
  are on the bar's info mark, and a value the scope still needs is said on the line under it. The answer opens on its
  verdict: what the next run would do with the record and why, its OSDU id, how the ledger holds it (and whether that is
  the document rendered now), the file and row it came from and how it was picked, with **Open record** and
  **Download JSON**. Under it, a line for each thing to know before trusting it, only when there is one: what the
  partition's Schema service says of the document, the preflight's warnings, rows before it passed over, assertions that
  failed without holding it and references the cache does not hold, each in full on hover with a copy (the last two lead to
  the Render tab). When a delivery would hold the record, **Held for** says why, as a record's Render tab does. Five tabs
  follow, the first filling the window: **Document** (as the route sends it, or as the mapping renders it), **Schema
  service** (the document held to the schema the partition holds, [a dry run](dry-run.md#the-schema-service) says how, with
  how to meet each rule and where the template disagrees), **Render** (the mapping, kind, cache version and hash, what the
  mapping's assertions found, the platform searches, where each `$coalesce` took its value and what each enrichment
  added), **Delivery** (the route, its requests in order with each body on demand, the files it would upload and the
  records it refers to) and **Source** (its keys, where and how it was picked, the record row and its child rows).

A parameter the flow's `source.record.scope` binds to a column lists the values that column holds, with their row counts,
wherever a scope is given values (the Preview tab, the value check, the trigger dialog), and takes several: a value picked
from the list, or typed and added with Enter, joins the field, picking it again drops it, and Backspace in an empty field
drops the last. The value being typed counts as one of them as it stands. A form shows every value picked; the value
check's line shows the first and how many more, each named on hover. A value the column holds no row of is marked once
the list closes. The run reads the rows holding any of the values
([several values of a scope parameter](../flow/delivery.md#several-values-of-a-scope-parameter)).

### When the title bar's partition is not the flow's

The title bar decides which partition every page is about, so a flow's own tabs never show another partition's ledger
under the picked one's name. When the flow does not deliver to the partition picked, the **Delivery**, **Records**,
**Issues**, **Deletions**, **Submissions** and **Preview** tabs read nothing (no counts, records, issues, deletions,
submissions or preview) and show a notice in their place:

| The flow | The title bar | The notice |
| --- | --- | --- |
| names its partitions, or follows the registry | a partition the flow does not serve | `<flow> does not deliver to <partition>, the partition picked in the title bar.` and `It delivers to <its partitions>. Pick one of them in the title bar to see this flow there and act on it.` (`Pick it` when it serves one) |
| names its partitions, or follows the registry | no partition picked | `No partition is picked in the title bar.`, then where it delivers, as above |
| delivers through its `data-partition-id` header, and has run | a partition other than the one its ledger is kept under | `<flow> does not deliver to <partition>, ...` and `It delivers to <partition>, the partition its data-partition-id header names. Pick it in the title bar ...` |

The partitions a flow serves are the ones its interfaces are listed in: those it names, in its order, or every registered
partition for a flow that follows the registry ([three ways a flow names its partitions](partitions.md#three-ways-a-flow-names-its-partitions)).
A header flow's partition is known from its ledger once it has run; until then, and while no partition is picked, its
tabs show its ledger as they always do. The notice changes nothing: the switch is the title bar's. A link that names a
partition (`?partition=`) makes it the title bar's, so a link lands on the ledger it was copied on.

## A run an action starts

Every action on these pages that queues a run shows the run at once, wherever it was asked from: **Delete ledger**,
**Redeliver**, **Sync timelines**, **Release blocked**, **Adopt** and **Remove** on a flow's page, an issue's **Release**
and **Adopt**, a record's **Verify**, **Sync timeline**, **Adopt**, **Redeliver**, **Remove** and **Deliver again** (a
removal lifted), a reversal, a removal's approval and its **Deliver again**, and an inventory's removal and restore. The run's live trace opens in the bottom
panel under the action and what it acts on (`DELETE LEDGER · wells in dev`), with **Open run** to the run's page, and
stays behind the title bar's trace indicator once the panel is closed, which marks its end; the toast says what was
queued, with **Open run** too. It is the run's own trace, the one its page shows. An issue's **Try** leaves the issue in
the panel and holds the trace behind the indicator alone. An action that queues no run (a release left to the flow's
next run) says so in the toast.

The panel's header counts the trace's warnings and errors, and a click on the count, or on the band that names the
first of them, shows those lines alone. While it does, **Copy trace** is **Copy problems** and puts only the lines shown
on the clipboard, each with its time, level, step and message and its SQL and error under it, the way the whole trace's
text writes a line; **Download** still saves the whole trace, and with every line shown Copy takes the whole trace too.

While a run of the flow is queued or running, whatever started it (an action here, the trigger dialog, a schedule), the
flow's **Delivery** tab names it in its status card, under the actions, and the **Records** and **Submissions** tabs
above their content: what it performs (**Delete ledger**, **Sync timelines**, **Deliver**), how long it has run or that
it waits for a node, what it is doing now, **Trace** and **Open run**, and how many more runs are under way (the parts of
a delivery split over nodes, a run queued behind another), leading to the **Runs** tab. Nothing is shown while no run is.

## What the lineage graph says the module's flows moved

SQLFlow's lineage graph has a data view (**What moved**) in which every flow's card leads with what the
flow did in the day looked at and every line is weighed by it
([following data on the lineage graph](../../../../sqlflow/docs/reference/guides/follow-a-data-stream.md)). The
module's kinds count something other than rows, so each says what a run of it moved, read from the counts its result
reports (`runMeasures.ts`):

| Kind | Its card leads with | Beside it |
| --- | --- | --- |
| `delivery` | The records it delivered. | What failed; otherwise what it planned, when that is more. |
| `dimension` | The rows it built. | Dimensions or views that failed. |
| `cache` | The items it cached. | |
| `assertion` | The checks that passed. | Checks that failed or could not run; otherwise how many ran. |
| `inventory` | The inventories it completed. | Inventories that failed. |

A node's panel lists the kind's other counts for the day (a delivery flow's unchanged, held, blocked and waiting
records). A flow of a kind with no measure of its own (`retrieval`, `download`, `removal`) is said to have moved the
rows its run loaded. A selected flow's panel also holds its own days, each with what the kind counted that day.

## Runs and the trigger dialog

The trigger dialog of these kinds shows the flow's **Flow parameters** and **Run settings** as its document declares
them ([parameters](../flow/parameters.md#in-the-gui-and-on-a-schedule)): each parameter with its description and
default, a list to pick from for its choices or the values its column holds, and for a deliver, plan, intake or replan
run **Records at most** (the first 1 to 1,000 records of the scope, or 0 for the whole, `maxRecords`: a smoke test before
the whole scope goes; the document's `source.record.maxRecords` is its default, and the run's page shows it as a chip),
and for a removal flow's remove or plan run its **Guard** (`guardPercent` and `guardRecords`: how much each removal may
take out without an approval, the document's `guard` its default; [a run's own guard](../flow/removal-guard.md#a-runs-own-guard)).
An ingestion flow that runs SQLFlow's key match shows **Key match threshold, %** under its Run settings, with the flow's
`matchKeys.thresholdPercent` beside it: the share of the table the run's key match may mark before it withholds the marks
([the key match's threshold](../../../../sqlflow/docs/reference/flow/ing-match-keys-threshold.md)); a removal of the marks
alone reads what it marked.
The control plane checks the run as the fields are filled in. The kind adds the **Partition** a run writes to (the title
bar's), and per operation: **Force** and **Send again** (Nothing, What renders differently, or a part) for a deliver run,
**Redeliver these records** (delivery keys), a submission to work on or drain, and the **Interfaces** of a source a run
takes. A removal flow adds nothing to fill in: its run carries out every removal its document declares, each on the
delivery flow the document names for it, in the title bar's partition ([a removal flow's run](../flow/removal.md#a-run)). See [running an OSDU flow](../cli/run.md) for the
operations.

A run page gains, by kind:

| Kind | Header actions | Counts |
| --- | --- | --- |
| delivery | **Records of this run** (the Records tab narrowed to it, in the interface and partition it ran in); **Reverse this run** once a `deliver`, `replan`, `drain` or `intake` run has ended | Planned, Delivered, Held, Failed, Unchanged (a deliver run's rows found as they were and records OSDU already held when it came to send them; a drain's records OSDU already held), Waiting; the submission as a chip. A `remove` run: Selected, Removed (Restored for a step back), Already gone, Skipped, Failed, and Deleted from the ledger when it was asked to, with what it was asked to take and its summary line |
| cache | **Open the cache** | |
| assertion | **Open the report** | Assertions, Passed, Failed, Warned, Errored, Skipped |
| dimension | **Open dimensions** | Built, Failed, Skipped, Values, Keys, and Views when the run reported any |
| inventory | **Open inventories** | Inventories, Would read, Completed, Failed, Listed, Raised |
| removal | **Open removals** | Found removed, Removed, Held, Left (a plan: Would find, Would hold) |

The other kinds' pipeline pages gain one tab each, which they open on: a retrieval flow **Retrievals** (every run with
how long it took, its window, location, counts and outcome); a cache flow **Cache versions** (the partition it fills and every version of
its cache, with a **Cache page** link); an assertion flow **Assertions**, **History** (its assertions against recent
runs, each with its pass rate and how often it flipped) and **Reports**; a dimension flow **Dimensions**; an inventory flow
**Inventories**; a removal flow **Removals** (each removal with its delivery flow, that ledger's deletions by state and its
last run, a warning mark and count beside the run when the key match withheld the marks a removal of the marks alone
reads (the removal opened names the ingestion flow's run, with **Open its run**), **Approve** for what a guard held, and
**Open** to the Removals page); a download flow **Downloads** (each download
with its kind, its records by state, the bytes its files hold and its last run, its folder on hover of its name; a row opens
the download in place, on its records in a grid that fills the window, one tab per state with its count, found by any part
of an id or file name, and on its runs, each with what its listing changed, the files it wrote and why it wrote every record
again; the download open, its tab and its state live in the address). A download flow's trigger fields pick the downloads a
run takes and whether it writes every record again. A delivery flow also gains **Deletions**:
the keys removal flows found its source no longer holds, as the Removals page's grid shows them, with **Deliver again** for
picked records, and the removal runs that wrote to its ledger, a run whose key match held the rows with their count under
**Found**. What the removals wait on comes first, with **Approve removals (N)** or **Leave in OSDU (N)**.

## OSDU

- **Explorer**: what the partition holds, read live from OSDU. See [the explorer](explorer.md).
- **Search terms**: the source columns the explorer searches by. See [search terms](search-terms.md).
- **Assertions**: the dashboard of every assertion in the partition, each by where it stands now, its latest result of
  the assertion as its document states it. The GUI calls each entry of a flow's `tests:` an assertion, and each item of
  its `assert:` a check. From the top: the title with one pill per set beside it (one picked narrows the page, kept in
  the address as `?set=`, with **Run the set**); the summary, a ring of how the assertions stand with the health figure
  in its middle, the verdict in one sentence, the **Largest gaps** named in words, each opening its assertion, and the
  counts of **Failing**, **Could not be checked**, **Warnings**, **Not yet checked** and **Passing**, each a filter
  whose hover says what it means; a map of where the data stands, a row per value of one dimension and a column per
  value of another (the reader picks them), each square a mark per assertion and the filter to them; and the assertions
  grouped by what they need, ten at a time, a search narrowing them, what needs attention listed with the most that does
  not hold first. A row says what does not hold of the assertion (`172 short of 812 (21.2%)`), the check that is of, and
  the measure, drawn. One opens at a time on [its brief](../flow/assertion-sets.md#an-open-assertion): each check that
  does not hold as a card with its figures in a row (**Expected**, **Found**, **Short by**), the bar that draws them and,
  under **Where it does not hold**, the records that fail it gathered by why; the checks that hold a line each, the
  mark beside what the check tests, whole, and the value it found; a click on any check opening what it did (what it
  tested, how, what it found and the values it read); and beside them its dimensions, how it was checked, its report,
  its flow and **Run again**. Disabled assertions are left
  out until **Include disabled**, then listed with the reason their document gives;
  one changed since its last result is not yet checked, and one whose proof values are past their day warns. **Present**
  shows it full screen, and **Download** saves it as one HTML page that works offline, and with a set picked the set's
  report as Markdown, JSON or JUnit XML. An assertion flow's **Assertions** tab is the same dashboard of its assertions,
  with **Run all**. See [assertion sets, titles and dimensions](../flow/assertion-sets.md). A report (`/delivery/assertions/runs/{n}`) shows one run's assertions by
  outcome, with **Run the N assertions not passing again**, **Run again**, and the report as HTML, Markdown, JSON or
  JUnit XML. See [assertion flows](../flow/assertion.md).
- **Inventories**: every inventory flow's inventories in the partition (kind, findings raised, when reconciled). One
  opens its report: the findings (Orphan, Foreign, Stale, Forgotten and the rest), tabs **Ids**, **Runs** and
  **Removals**, **Run pipeline**, **Export the ids as CSV**, and **Remove from OSDU** for picked ids where the flow allows
  it, through the removal dialog; picked gone ids offer **Restore in OSDU** (where the flow declares a removal) and
  **Remove from inventory** (nothing changes in OSDU) instead, and a soft-delete removal under Removals offers **Restore
  what it removed**; picked missing ids offer **Deliver again**, through the flows that delivered them, under their own ids
  or new ones ([inventory removals](../flow/inventory-removals.md)). An id opens as OSDU holds it in the workbench's bottom panel. **Filter** selects the ids
  by what OSDU holds, as the explorer's conditions: the tabs then count the matching ids of each finding, the grid lists
  them with the values the conditions ask, and every matching id of a removable finding can be removed at once. The
  **Duplicates** tab finds the records OSDU holds more than once: a key of the properties their copies hold equal, picked
  by clicking the values of one of its records shown as JSON; **Find duplicates**, which downloads them for every id and
  groups them; a chip for each property downloaded, which groups again at once by a click; the groups by size and outcome;
  **Pick the copies to keep**, which reads each group's copies; **Keep** and **Compare** on them; and **Select the copies to
  remove**, which opens them on the Ids tab for a removal. See [inventory flows](../flow/inventory.md),
  [selecting ids by what OSDU holds](../flow/inventory-selections.md) and
  [finding duplicate records](../flow/inventory-duplicates.md).
- **Dimensions**: a strip of facts (dimensions, values, what needs a look, when last built), then each dimension flow's
  dimensions as cards, with **Run pipeline** per flow and **Build a search**. One dimension opens on the page's width
  with **Export** (the table, values or keys as CSV or JSON Lines), **Run pipeline**, and tabs **Table**, **Values**,
  **Keys**, **Changes**, **Builds** and **Definition**. A dimension its flow no longer declares can be removed for good
  by an admin with **Remove**. A dimension flow's views are listed on its pipeline page's Dimensions tab, with
  **Suggest joins**; a view opens on this page, with tabs **Columns**, **Joins**, **Checks**, **SQL** and **Definition**,
  and one no flow declares any more can be removed by an admin. See [dimension flows](../flow/dimension.md) and
  [dimension views](../flow/dimension-views.md).

## Build

The **Delivery** section of Build holds what a delivered record is built from and the order records reach OSDU in:
**Mappings**, the **Mapping builder**, **Templates**, **Cache** and **Order**, on
[a page of their own](gui-build.md). Its **Flows** and **Sources** sections are SQLFlow's pages.

## Admin

The **Admin** group, shown to an admin only, holds every page an admin runs: SQLFlow's Users, External triggers and AI
context, and the three below. Anyone signed in can still open the first two by their address, and Partitions from the
[partition picker](#the-partition-picker); only an admin changes what they hold.

- **Partitions**: the registry, as the control plane's configuration names it. Each partition with its description,
  whether it is the default, its cache, the flows that serve it, and when and by whom it was registered. The page
  registers nothing: the configuration names the partitions, and the control plane registers them when it starts. A
  configured partition carries a **configured** badge, whose tooltip names its setting (`Osdu:Partitions:<name>`), and has
  no actions. A registered partition the configuration does not name keeps, for an admin, **Make default** (hidden while
  the configuration names the default), **Describe** and **Remove**; removing deletes nothing kept under the partition
  (caches, ledgers and runs stay). The **Actions** column shows only when some row has one. With no partition at all
  the page says **No partition to work against** and how to name one in the configuration. See
  [configured partitions](partitions.md#configured-partitions).
- **Access restrictions**: the restrictions registered for the partition in the title bar, each with what it is for, its
  viewers and owners, how many records carry it, and who registered it, searched by name, purpose or group. An admin
  **Register**s one (a name, what it is for, and the groups as one email per line, checked to be data groups before
  anything is sent), **Describe**s it, or **Remove**s one no record carries; while records carry it, **Remove** says so on
  hover. A restriction's groups stay as registered. See [restricting access](access-restriction.md#the-registry).
- **Compute usage**: what the nodes' work came to in a period, in compute units (one core held for one hour): four
  figures, a bar per day, and the **Division** over the teams the repositories name, their repositories, project folders
  and flows, each with its share, searched by name and downloaded as CSV. Every row opens the **Work** behind it, piece
  by piece, with the node, who started it, its wall-clock time and the cores it held; **Team tags** lists which folder
  names which team. The control plane answers its reads to an admin only. See [compute usage](compute-usage.md).

## Records in the workbench's search

The module adds a **records** category to the workbench's search: a delivery key lands on its record, and an OSDU id, a
source key, a label or an ingestion file name lists the records that start with it, across every flow of the title bar's
partition, from the ledger's indexed lookup, the same one the Records page reads.
