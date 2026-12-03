import { useCallback, useEffect, useMemo, useState, type CSSProperties } from "react";
import { useSearchParams } from "react-router-dom";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { CircleCheck, Loader2, RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import { isApiError } from "@/api/client";
import { CorrelationError } from "@/components/CorrelationError";
import { DataTable, type Column } from "@/components/DataTable";
import { EmptyState } from "@/components/EmptyState";
import { IconAction } from "@/components/IconAction";
import { RichTooltip } from "@/components/RichTooltip";
import { SearchInput } from "@/components/SearchInput";
import { deliveryApi, ledgerLabel, type DeliveryFlowScope, type DeliveryIssue } from "../../api/delivery";
import { DimensionGrid } from "./dimensions/DimensionGrid";
import { FlowCheckView } from "./DeliveryFlowCheckView";
import { FindingsGrid, IssuesViewSwitch, type IssuesView } from "./DeliveryFindingsView";
import { IssuePanel, IssueStates, ShapeMark } from "./DeliveryIssuePanel";
import { CHECK_ALL, findingsHintText } from "./findingText";
import { findingsQuery } from "./findingsQuery";
import { IssueSummary } from "./IssueMessage";
import { InterfacePicker } from "./InterfacePicker";
import { issueHeadline, issueHolds, issueMatches, issuesFootText } from "./issueText";
import { OutsidePartition } from "./PartitionNotice";
import { CompactTime } from "./RecordCells";
import { problemText } from "./problemText";
import { useInterfaceChoice } from "./useInterfaceChoice";
import { useSteppedPanel } from "./useSteppedPanel";
import { useValueCheckSession } from "./useValueCheck";
import { flowKey } from "./valueCheck";

/** How often the counts are read again while the tab is open: each read counts the blocked records of the ledger in view. */
const REFRESH_MS = 30000;

/** The workbench's bottom panel content this tab raises: an issue's id after this prefix. */
const PANEL = "delivery-issue:";

/** The row of the issue open in the panel. */
const OPEN_ROW: CSSProperties = { backgroundColor: "var(--accent)" };

/**
 * A flow's Issues tab (osdu/docs/reference/concepts/record-lifecycle.md, Issues and Findings), in three views a switch at its
 * top picks, held in the address (`view=findings`, `view=check`): Blocked, the records a delivery holds or failed grouped by
 * the issue that keeps them blocked; Findings, what the last check of each record's document found wrong with it whether or
 * not that held the record; and Check, the mapping's own check of the flow's rows, run from here, which says of each
 * attribute the rows that fail it, why, and the source values behind them. A finding opens Check at its attribute
 * (`check=<attribute>`, or `check=all` for every attribute), which checks it once the rows can be read. The check's results
 * are kept while the reader moves between the views. One interface's ledger in the title bar's partition, as the Records
 * tab is.
 */
export function DeliveryIssuesPanel({ pipelineId, flowName }: { pipelineId: string; flowName: string }) {
  const [searchParams, setSearchParams] = useSearchParams();
  const {
    names, many, interfaceName, current, partitions, partition, headerPartition, outside, unplaced, active, scope, ready, selectInterface,
  } = useInterfaceChoice(pipelineId, ["issue", "finding", "check"]);
  const asked = searchParams.get("view");
  const view: IssuesView = asked === "findings" || asked === "check" ? asked : "blocked";
  const showView = (next: IssuesView) => setSearchParams((existing) => {
    const params = new URLSearchParams(existing);
    if (next === "blocked") {
      params.delete("view");
    } else {
      params.set("view", next);
    }

    // What was open belongs to the view it was open in.
    params.delete("issue");
    params.delete("finding");
    params.delete("check");
    return params;
  }, { replace: true });

  // A finding's way to its cause: the Check view, at its attribute (or every attribute), checked once the rows can be read.
  // A step the reader can go Back from.
  const openCheck = (attribute: string | null) => setSearchParams((existing) => {
    const params = new URLSearchParams(existing);
    params.set("view", "check");
    params.set("check", attribute ?? CHECK_ALL);
    params.delete("issue");
    params.delete("finding");
    return params;
  });
  const checkAsked = view === "check" ? searchParams.get("check") : null;
  const consumeCheck = useCallback(() => setSearchParams((existing) => {
    const params = new URLSearchParams(existing);
    params.delete("check");
    return params;
  }, { replace: true }), [setSearchParams]);

  // The check reads nothing until the Check view is first opened, then keeps what it found while the reader moves between
  // the views; another interface is other rows, and starts afresh.
  const [checkOpened, setCheckOpened] = useState(view === "check");
  if (view === "check" && !checkOpened) {
    setCheckOpened(true);
  }

  const pinned = current === undefined ? null : flowKey({ pipelineId, interface: current.interface, partition: current.partition ?? null });
  const session = useValueCheckSession(checkOpened ? current?.mappingId ?? null : null, current?.mapping ?? "", pinned);

  if (outside !== null || unplaced) {
    return (
      <div className="flex flex-col gap-4" data-testid="delivery-panel-issues">
        <OutsidePartition flowName={flowName} active={active} partitions={partitions} headerPartition={headerPartition} />
      </div>
    );
  }

  return (
    <div className="flex min-w-0 flex-col gap-3" data-testid="delivery-panel-issues">
      <div className="flex min-w-0 flex-wrap items-center gap-x-3 gap-y-2">
        <IssuesViewSwitch view={view} onView={showView} />
        {many && (
          <InterfacePicker names={names} interfaceName={interfaceName} onSelect={selectInterface} caption={`of ${names.length} interfaces of ${flowName}`} />
        )}
      </div>
      {view === "check" && (
        <FlowCheckView session={session} row={current} ready={ready} asked={checkAsked} onAsked={consumeCheck} />
      )}
      {view === "findings" && (
        <FindingsGrid
          pipelineId={pipelineId}
          scope={scope}
          ready={ready}
          source={current === undefined ? null : { mapping: current.mapping, mappingId: current.mappingId ?? null, kind: current.kind }}
          onCheck={openCheck}
        />
      )}
      {view === "blocked" && (
        <BlockedGrid
          pipelineId={pipelineId}
          flowName={flowName}
          scope={scope}
          partition={partition}
          ready={ready}
          onFindings={() => showView("findings")}
        />
      )}
    </div>
  );
}

/**
 * The Blocked view: a flow's blocked records grouped by the issue that keeps them blocked, a million held records read as
 * the handful of issues they share, the most records first, in a grid that fits the window and scrolls in place. Each issue
 * is the error its records share, headed by the property it names, where it lies (a set error, fixed once for the whole set,
 * or row errors, each its row's), how many records it keeps blocked and how they stand, and when they last changed; a
 * filter finds one by its words or id. An issue opens in the workbench's bottom panel, over the grid as a run's trace does,
 * where its records are checked and released together; Up and Down step through the issues while it is open, and the issue
 * open travels in the address (`issue`), so a link opens it. What the checks found wrong with records a delivery let through
 * is said beside the counts, as the way to the Findings view.
 */
function BlockedGrid({ pipelineId, flowName, scope, partition, ready, onFindings }: {
  pipelineId: string;
  flowName: string;
  scope: DeliveryFlowScope;
  partition: string | null;
  ready: boolean;
  onFindings: () => void;
}) {
  const queryClient = useQueryClient();
  const [searchParams] = useSearchParams();
  const [filter, setFilter] = useState("");

  const listing = useQuery({
    queryKey: ["delivery", "issues", pipelineId, scope.interfaceName ?? null, partition],
    queryFn: () => deliveryApi.issues(pipelineId, scope),
    enabled: ready,
    refetchInterval: REFRESH_MS,
  });
  const findings = useQuery(findingsQuery(pipelineId, scope, ready));
  const data = listing.data;
  const issues = useMemo(() => data?.issues.filter((issue) => issueMatches(issue, filter)), [data, filter]);
  const rows = useMemo(() => issues ?? [], [issues]);
  const ids = useMemo(() => rows.map((row) => row.issue), [rows]);
  const {
    openId, open, at, canBack, canForward, showing, show, close, isShowing, step, dismiss, grid,
  } = useSteppedPanel("issue", PANEL, ids);

  const ledgerName = ledgerLabel(flowName, scope);
  const wanted = ready ? openId : null;
  const listed = wanted === null ? undefined : data?.issues.find((row) => row.issue === wanted);
  const placeAt = at >= 0 ? at + 1 : null;
  const placeOf = rows.length;
  const wantedRecords = useMemo(() => {
    if (wanted === null) {
      return null;
    }

    const params = new URLSearchParams(searchParams);
    params.set("tab", "records");
    params.set("issue", wanted);
    return `?${params.toString()}`;
  }, [wanted, searchParams]);
  const panelTitle = listed === undefined ? "Issue" : `Issue · ${issueHeadline(issueHolds(listed.shared)[0]).property ?? listed.issue}`;

  // The issue open in the address is raised in the panel, and raised again as what the panel says of it changes (the
  // listing read again, the issues around it, a step to another); with none open, the panel is closed when it shows this
  // tab's. Whether it does is read, not followed: a panel closed by its own close must not be raised again on the way to
  // the address letting go of the issue.
  useEffect(() => {
    if (wanted === null || wantedRecords === null) {
      if (isShowing()) {
        close();
      }

      return;
    }

    show(wanted, panelTitle, (
      <IssuePanel
        pipelineId={pipelineId}
        scope={scope}
        issueId={wanted}
        listed={listed}
        ledgerName={ledgerName}
        partition={partition}
        place={placeAt === null ? null : { at: placeAt, of: placeOf }}
        canBack={canBack}
        canForward={canForward}
        onStep={step}
        onClose={dismiss}
        recordsLink={wantedRecords}
      />
    ));
  }, [wanted, wantedRecords, listed, panelTitle, pipelineId, scope, ledgerName, partition, placeAt, placeOf, canBack, canForward, show, close, isShowing, step, dismiss]);

  // What the checks found wrong with records a delivery let through, as the way to the Findings view.
  const hint = findings.data === undefined ? null : findingsHintText(findings.data.totalRecords, findings.data.totalRestricted);
  const toFindings = hint === null ? null : (
    <Button variant="link" size="sm" className="h-auto p-0 text-[12.5px]" onClick={onFindings} data-testid="issues-findings-hint">
      {`${hint}: see Findings`}
    </Button>
  );

  const columns: Column<DeliveryIssue>[] = [
    {
      id: "issue",
      header: "Issue",
      fill: true,
      floor: 280,
      render: (row) => (
        // The issue's words are the row's control: a reader moving by Tab opens the issue with Enter, as a click does.
        <button
          type="button"
          className="block w-full min-w-0 rounded-sm py-0.5 text-left outline-none focus-visible:ring-2 focus-visible:ring-ring/50"
          onClick={(event) => {
            event.stopPropagation();
            open(row.issue);
          }}
          data-testid="issue-open"
        >
          <IssueSummary text={row.shared} />
        </button>
      ),
    },
    { id: "shape", header: "Kind", render: (row) => <ShapeMark shape={row.shape} /> },
    {
      id: "records",
      header: "Records",
      align: "right",
      render: (row) => <span className="font-mono text-[13px] font-medium tabular-nums" data-testid="issue-records">{row.records.toLocaleString()}</span>,
    },
    { id: "states", header: "State", render: (row) => <IssueStates held={row.held} failed={row.failed} /> },
    {
      id: "newest",
      header: "Last changed",
      render: (row) => <CompactTime value={row.newestUtc} caption="A record of this issue last changed" className="text-[12px]" />,
    },
  ];

  const toolbar = (
    <div className="flex min-w-0 flex-wrap items-center gap-x-3 gap-y-1.5 border-b border-border px-3 py-1.5" data-testid="issues-summary">
      {data === undefined ? <Skeleton className="h-4 w-56" /> : (
        <span className="text-[13px]">
          <span className="font-mono font-medium tabular-nums">{data.totalRecords.toLocaleString()}</span>
          {` blocked record${data.totalRecords === 1 ? "" : "s"} in `}
          <span className="font-mono font-medium tabular-nums">{data.totalIssues.toLocaleString()}</span>
          {` issue${data.totalIssues === 1 ? "" : "s"}`}
        </span>
      )}
      {data !== undefined && data.unsorted > 0 && (
        <RichTooltip
          title="Not sorted yet"
          body="Held or failed before the ledger kept issues. The control plane sorts them into theirs in the background, a page at a time; records blocked from now on are sorted as they are blocked. Releasing every blocked record from the Delivery tab reaches them too."
        >
          <span className="text-[12.5px] text-muted-foreground underline decoration-dotted underline-offset-2" data-testid="issues-unsorted">
            {`and ${data.unsorted.toLocaleString()} not sorted into an issue yet`}
          </span>
        </RichTooltip>
      )}
      {toFindings}
      <span className="ml-auto flex items-center gap-1">
        <SearchInput value={filter} onChange={setFilter} placeholder="Filter by words or id" label="Filter the issues by their words or id" className="h-8 sm:w-60" testId="issues-filter" />
        <IconAction
          label={listing.isFetching ? "Reading the issues" : "Read the issues again"}
          icon={listing.isFetching ? <Loader2 className="animate-spin" /> : <RefreshCw />}
          onClick={() => void queryClient.invalidateQueries({ queryKey: ["delivery"] })}
          disabled={listing.isFetching}
          className="size-8"
          data-testid="issues-refresh"
        />
      </span>
    </div>
  );

  const foot = data === undefined || data.issues.length === 0 ? null : (
    <div className="flex h-8 items-center border-t border-border px-3 text-xs text-muted-foreground" data-testid="issues-foot">
      <span className="font-mono tabular-nums">{issuesFootText(data.issues.length, data.totalIssues, rows.length, filter.trim() !== "")}</span>
      {showing && <span className="ml-auto hidden sm:inline">Up and Down step through the issues; Escape closes the panel</span>}
    </div>
  );

  if (listing.isError) {
    return isApiError(listing.error) ? <CorrelationError error={listing.error} /> : <p className="text-[13px] text-destructive">{problemText(listing.error)}</p>;
  }

  if (!ready) {
    return <Skeleton className="h-40 w-full rounded-lg" />;
  }

  if (data !== undefined && data.totalIssues === 0) {
    return (
      <Card className="rounded-lg p-0">
        <EmptyState
          icon={<CircleCheck />}
          title={data.unsorted > 0 ? "No issue sorted yet" : "No blocked records"}
          description={data.unsorted > 0
            ? `${data.unsorted.toLocaleString()} blocked record${data.unsorted === 1 ? " is" : "s are"} still being sorted into issues, a page at a time.`
            : "A record that is held or fails shows here, grouped with the others blocked for the same reason, until its row changes or it is released."}
          action={toFindings ?? undefined}
          data-testid="issues-empty"
        />
      </Card>
    );
  }

  return (
    <div ref={grid} className="min-w-0">
      <DimensionGrid testId="issues-grid" className="[&_td]:align-top [&_td]:py-1.5">
        <DataTable
          toolbar={toolbar}
          columns={columns}
          rows={issues}
          rowKey={(row) => row.issue}
          onRowClick={(row) => open(row.issue)}
          rowSx={(row) => (showing && row.issue === openId ? OPEN_ROW : undefined)}
          footer={foot}
          emptyMessage={filter.trim() === "" ? "No issue keeps a record of this ledger blocked." : "No issue matches the filter."}
          data-testid="issues-table"
        />
      </DimensionGrid>
    </div>
  );
}
