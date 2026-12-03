import { useEffect, useMemo, useState, type CSSProperties } from "react";
import { Link as RouterLink, useSearchParams } from "react-router-dom";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ChevronDown, ChevronUp, CircleCheck, ListChecks, ListFilter, Loader2, OctagonAlert, RefreshCw, ScanSearch, ShieldAlert, type LucideIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import { isApiError } from "@/api/client";
import { CopyButton } from "@/components/CopyButton";
import { CorrelationError } from "@/components/CorrelationError";
import { DataTable, type Column } from "@/components/DataTable";
import { EmptyState } from "@/components/EmptyState";
import { IconAction } from "@/components/IconAction";
import { RichTooltip } from "@/components/RichTooltip";
import { SearchInput } from "@/components/SearchInput";
import { cn } from "@/lib/utils";
import { deliveryApi, deliveryRecordRoute, type DeliveryFinding, type DeliveryFindingList, type DeliveryFindingSample, type DeliveryFlowScope } from "../../api/delivery";
import { DimensionGrid } from "./dimensions/DimensionGrid";
import { ShapeMark } from "./DeliveryIssuePanel";
import { CodeText } from "./FindingExplanation";
import { findingsQuery } from "./findingsQuery";
import {
  FINDING_KINDS, findingAttribute, findingMatches, findingOrigin, findingRows, findingSamplesText, findingsSummaryText, findingText,
  type FindingRow, type FindingRowKind,
} from "./findingText";
import { IssueMessage, IssueSummary } from "./IssueMessage";
import { issueHeadline, issueHolds, issueParts } from "./issueText";
import { CompactTime, RecordIdentity } from "./RecordCells";
import { problemText } from "./problemText";
import { useSteppedPanel } from "./useSteppedPanel";

/** How often the findings are read again while the view is open. */
const REFRESH_MS = 30000;

/** The workbench's bottom panel content this view raises: a finding's id after this prefix. */
const PANEL = "delivery-finding:";

/** The row of the finding open in the panel. */
const OPEN_ROW: CSSProperties = { backgroundColor: "var(--accent)" };

/**
 * What the Issues tab shows: the records a delivery blocked, what the deliveries' checks found wrong with the records, or a
 * check of the flow's rows run now, attribute by attribute.
 */
export type IssuesView = "blocked" | "findings" | "check";

/** Each view as the switch offers it: its word and what it shows. */
const VIEWS: readonly { view: IssuesView; label: string; title: string }[] = [
  {
    view: "blocked",
    label: "Blocked",
    title: "The records a delivery holds or failed, grouped by the issue that keeps them blocked",
  },
  {
    view: "findings",
    label: "Findings",
    title: "What each delivery's check found wrong with the record it sent, delivered or not: rules of its schema broken, assertions of its mapping failed, and values missing for full access",
  },
  {
    view: "check",
    label: "Check",
    title: "Run the mapping's check on the flow's rows now, without sending anything: each attribute with the rows that fail it, why, and the source values behind them",
  },
];

const switchClass = (selected: boolean) => cn(
  "inline-flex h-6 items-center rounded px-2 text-[12px] font-medium outline-none transition-colors focus-visible:ring-2 focus-visible:ring-ring/50",
  selected ? "bg-background text-foreground shadow-sm" : "text-muted-foreground hover:text-foreground",
);

/**
 * The switch between the Issues tab's three views: Blocked, the records a delivery holds or failed, grouped by the issue that
 * keeps them blocked; Findings, what the last check of each record's document found wrong with it whether or not it held
 * the record; and Check, the mapping's own check of the flow's rows run from here, which explains each attribute's issues
 * from the source values behind them.
 */
export function IssuesViewSwitch({ view, onView }: { view: IssuesView; onView: (view: IssuesView) => void }) {
  return (
    <span className="inline-flex shrink-0 items-center gap-0.5 rounded-md bg-muted p-0.5" role="group" aria-label="View" data-testid="issues-views">
      {VIEWS.map((option) => (
        <button
          key={option.view}
          type="button"
          className={switchClass(view === option.view)}
          aria-pressed={view === option.view}
          onClick={() => onView(option.view)}
          title={option.title}
          data-testid={`issues-view-${option.view}`}
        >
          {option.label}
        </button>
      ))}
    </span>
  );
}

/** What each kind of row wears: its glyph and tone. */
const KIND_LOOKS: Record<FindingRowKind, { icon: LucideIcon; tone: string }> = {
  invalid: { icon: OctagonAlert, tone: "text-destructive" },
  assertion: { icon: ListChecks, tone: "text-warning" },
  restricted: { icon: ShieldAlert, tone: "text-warning" },
};

/** What found a row, as a neutral chip led by its glyph in its tone, with what it means on hover. */
function KindMark({ kind }: { kind: FindingRowKind }) {
  const { label, meaning } = FINDING_KINDS[kind];
  const { icon: Icon, tone } = KIND_LOOKS[kind];
  return (
    <Tooltip>
      <TooltipTrigger asChild>
        <span
          className="inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-md border border-border bg-muted/60 px-1.5 py-px text-[11.5px] font-medium"
          data-testid="finding-kind"
          data-kind={kind}
        >
          <Icon className={cn("size-3.5 shrink-0", tone)} aria-hidden />
          {label}
        </span>
      </TooltipTrigger>
      <TooltipContent className="max-w-xs">{meaning}</TooltipContent>
    </Tooltip>
  );
}

/** What a flow's interface renders with: the mapping, its synced id (null while the estate holds none), and the kind it delivers. */
export interface FindingSource {
  mapping: string;
  mappingId: string | null;
  kind: string | null;
}

/** The way from the findings to the mapping's check of the flow's rows, run now over every attribute. */
function CheckRowsButton({ onCheck }: { onCheck: (attribute: string | null) => void }) {
  return (
    <RichTooltip body="Run the mapping's check on the flow's rows now, every attribute: the rows that fail each, why, and the source values behind them. Nothing is sent." delayDuration={300}>
      <span className="inline-flex">
        <Button type="button" variant="outline" size="sm" className="h-8" onClick={() => onCheck(null)} data-testid="findings-check-rows">
          <ScanSearch />
          Check the rows
        </Button>
      </span>
    </RichTooltip>
  );
}

/**
 * Where a finding comes from, under what is wrong in a finding's panel: what found it (the schema check every delivery makes,
 * by the rule named, or an assertion of the mapping) and what writes the value (the mapping, at its attribute).
 */
function FindingOriginView({ finding, source }: { finding: Pick<DeliveryFinding, "kind" | "property" | "rule">; source: FindingSource }) {
  const origin = findingOrigin(finding, source.mapping, source.kind);
  return (
    <section className="flex flex-col gap-1 rounded-md border border-border bg-muted/30 px-2.5 py-2" aria-label="Where it comes from" data-testid="finding-origin">
      <SectionHeading title="Where it comes from" />
      <dl className="grid grid-cols-[auto_minmax(0,1fr)] gap-x-3 gap-y-1 text-[12.5px]">
        <dt className="text-muted-foreground">Found by</dt>
        <dd data-testid="finding-found-by"><CodeText text={origin.foundBy} /></dd>
        <dt className="text-muted-foreground">Written by</dt>
        <dd data-testid="finding-written-by"><CodeText text={origin.writtenBy} /></dd>
      </dl>
    </section>
  );
}

/**
 * Check it now, in a finding's panel bar: opens the mapping's check of the flow's rows at the finding's attribute and checks
 * it (every attribute for a finding of the document as a whole): the rows that fail it now, why, the source values behind
 * them, and what to do. Nothing is sent.
 */
function CheckItNowButton({ property, onCheck }: { property: string; onCheck: (attribute: string | null) => void }) {
  const attribute = findingAttribute(property);
  return (
    <RichTooltip
      title="Check it now"
      body={attribute === null
        ? "Runs the mapping's check of every attribute on the flow's rows as they are now: the rows that fail, why, and the source values behind them. Nothing is sent."
        : `Runs the mapping's check of ${attribute} on the flow's rows as they are now: the rows that fail it, why, the source values behind them, and what to do. Nothing is sent.`}
      delayDuration={300}
    >
      <span className="inline-flex">
        <Button type="button" size="sm" className="h-7" onClick={() => onCheck(attribute)} data-testid="finding-check-now">
          <ScanSearch />
          Check it now
        </Button>
      </span>
    </RichTooltip>
  );
}

/** A heading of the panel's sections, with what it shows beside it in a quieter voice. */
function SectionHeading({ title, note, testId }: { title: string; note?: string; testId?: string }) {
  return (
    <div className="flex min-w-0 items-baseline gap-2 pb-1.5">
      <span className="shrink-0 text-[11px] font-semibold uppercase tracking-wider text-muted-foreground">{title}</span>
      {note !== undefined && <span className="min-w-0 truncate text-[12px] text-muted-foreground" data-testid={testId}>{note}</span>}
    </div>
  );
}

/**
 * The Findings view of a flow's Issues tab (osdu/docs/reference/concepts/record-lifecycle.md, Findings): what the last check
 * of each record's document found wrong with it, whether or not that held the record, by issue, beside the records restricted
 * until complete by what they miss, the most records first, in a grid that fits the window. A delivery in the report mode
 * sends a record that breaks its schema, and an assertion that reports lets its record through, so these are what a
 * mapping's data check finds that the blocked records never show. A row opens in the workbench's bottom panel, where its
 * records are sampled and the Records tab is a click away; Up and Down step through the rows while it is open, and the row
 * open travels in the address (`finding`), so a link opens it.
 */
export function FindingsGrid({ pipelineId, scope, ready, source, onCheck }: {
  pipelineId: string;
  scope: DeliveryFlowScope;
  ready: boolean;
  /** The mapping the interface renders with and the kind it delivers, which a finding's panel names as where it comes from. */
  source: FindingSource | null;
  /** Opens the Check view at an attribute, checking it, or checking every attribute when null. */
  onCheck: (attribute: string | null) => void;
}) {
  const queryClient = useQueryClient();
  const [searchParams] = useSearchParams();
  const [filter, setFilter] = useState("");
  const listing = useQuery(findingsQuery(pipelineId, scope, ready));
  const data = listing.data;
  const all = useMemo(() => (data === undefined ? [] : findingRows(data.findings, data.restricted)), [data]);
  const rows = useMemo(() => all.filter((row) => findingMatches(row, filter)), [all, filter]);
  const ids = useMemo(() => rows.map((row) => row.id), [rows]);
  const {
    openId, open, at, canBack, canForward, showing, show, close, isShowing, step, grid,
  } = useSteppedPanel("finding", PANEL, ids);

  const wanted = ready ? openId : null;
  const openRow = wanted === null ? undefined : all.find((row) => row.id === wanted);
  const placeAt = at >= 0 ? at + 1 : null;
  const placeOf = rows.length;
  const recordsLink = useMemo(() => {
    if (wanted === null) {
      return null;
    }

    const params = new URLSearchParams(searchParams);
    params.set("tab", "records");
    params.delete("view");
    params.delete("finding");
    params.set(openRow?.kind === "restricted" ? "missing" : "finding", wanted);
    return `?${params.toString()}`;
  }, [wanted, openRow?.kind, searchParams]);
  const title = openRow === undefined
    ? "Finding"
    : openRow.kind === "restricted"
      ? "Restricted until complete"
      : `${FINDING_KINDS[openRow.kind].label} · ${issueHeadline(issueHolds(openRow.text)[0]).property ?? openRow.rule}`;
  useEffect(() => {
    if (wanted === null || recordsLink === null) {
      if (isShowing()) {
        close();
      }

      return;
    }

    show(wanted, title, (
      <FindingPanel
        pipelineId={pipelineId}
        scope={scope}
        findingId={wanted}
        row={openRow}
        place={placeAt === null ? null : { at: placeAt, of: placeOf }}
        canBack={canBack}
        canForward={canForward}
        onStep={step}
        recordsLink={recordsLink}
        source={source}
        onCheck={onCheck}
      />
    ));
  }, [wanted, recordsLink, openRow, title, pipelineId, scope, placeAt, placeOf, canBack, canForward, show, close, isShowing, step, source, onCheck]);

  const columns: Column<FindingRow>[] = [
    {
      id: "finding",
      header: "Finding",
      fill: true,
      floor: 280,
      render: (row) => (
        // The finding's words are the row's control: a reader moving by Tab opens it with Enter, as a click does.
        <button
          type="button"
          className="block w-full min-w-0 rounded-sm py-0.5 text-left outline-none focus-visible:ring-2 focus-visible:ring-ring/50"
          onClick={(event) => {
            event.stopPropagation();
            open(row.id);
          }}
          data-testid="finding-open"
        >
          <IssueSummary text={row.text} />
        </button>
      ),
    },
    { id: "kind", header: "Kind", render: (row) => <KindMark kind={row.kind} /> },
    {
      id: "rule",
      header: "Rule",
      render: (row) => row.rule === ""
        ? <span className="text-muted-foreground">-</span>
        : <span className="block max-w-[180px] truncate font-mono text-[12px]" title={row.rule} data-testid="finding-rule">{row.rule}</span>,
    },
    {
      id: "records",
      header: "Records",
      align: "right",
      render: (row) => <span className="font-mono text-[13px] font-medium tabular-nums" data-testid="finding-records">{row.records.toLocaleString()}</span>,
    },
    {
      id: "last",
      header: "Last found",
      render: (row) => row.lastUtc === null
        ? <span className="text-muted-foreground">-</span>
        : <CompactTime value={row.lastUtc} caption="The check that found it on its most recently found record was made" className="text-[12px]" />,
    },
  ];

  const toolbar = (
    <div className="flex min-w-0 flex-wrap items-center gap-x-3 gap-y-1.5 border-b border-border px-3 py-1.5" data-testid="findings-summary">
      {data === undefined ? <Skeleton className="h-4 w-56" /> : <FindingsSummary data={data} />}
      <span className="ml-auto flex items-center gap-1">
        <CheckRowsButton onCheck={onCheck} />
        <SearchInput value={filter} onChange={setFilter} placeholder="Filter by words, rule or id" label="Filter the findings by their words, rule or id" className="h-8 sm:w-60" testId="findings-filter" />
        <IconAction
          label={listing.isFetching ? "Reading the findings" : "Read the findings again"}
          icon={listing.isFetching ? <Loader2 className="animate-spin" /> : <RefreshCw />}
          onClick={() => void queryClient.invalidateQueries({ queryKey: ["delivery"] })}
          disabled={listing.isFetching}
          className="size-8"
          data-testid="findings-refresh"
        />
      </span>
    </div>
  );

  const foot = all.length === 0 ? null : (
    <div className="flex h-8 items-center border-t border-border px-3 text-xs text-muted-foreground" data-testid="findings-foot">
      <span className="font-mono tabular-nums">
        {filter.trim() === "" ? `${all.length.toLocaleString("en-US")} row${all.length === 1 ? "" : "s"}` : `${rows.length.toLocaleString("en-US")} of ${all.length.toLocaleString("en-US")} rows match`}
      </span>
      {showing && <span className="ml-auto hidden sm:inline">Up and Down step through the findings; Escape closes the panel</span>}
    </div>
  );

  if (listing.isError) {
    return isApiError(listing.error) ? <CorrelationError error={listing.error} /> : <p className="text-[13px] text-destructive">{problemText(listing.error)}</p>;
  }

  if (!ready || data === undefined) {
    return <Skeleton className="h-40 w-full rounded-lg" />;
  }

  if (all.length === 0) {
    return (
      <Card className="rounded-lg p-0">
        <EmptyState
          icon={<CircleCheck />}
          title={data.unsorted > 0 ? "No finding read yet" : "No findings"}
          description={data.unsorted > 0
            ? `${data.unsorted.toLocaleString()} record${data.unsorted === 1 ? " was" : "s were"} checked before the ledger kept findings; the control plane reads what was found from their attempts, a page at a time.`
            : "Every record's last checked document met its schema and the assertions of its mapping, and none is restricted until complete. A record's findings show here once a run checks its document."}
          action={<CheckRowsButton onCheck={onCheck} />}
          data-testid="findings-empty"
        />
      </Card>
    );
  }

  return (
    <div ref={grid} className="min-w-0">
      <DimensionGrid testId="findings-grid" className="[&_td]:align-top [&_td]:py-1.5">
        <DataTable
          toolbar={toolbar}
          columns={columns}
          rows={rows}
          rowKey={(row) => row.id}
          onRowClick={(row) => open(row.id)}
          rowSx={(row) => (showing && row.id === openId ? OPEN_ROW : undefined)}
          footer={foot}
          emptyMessage="No finding matches the filter."
          data-testid="findings-table"
        />
      </DimensionGrid>
    </div>
  );
}

/** The findings' first line: how many records the checks found something wrong with, and the rest kept apart. */
function FindingsSummary({ data }: { data: DeliveryFindingList }) {
  return (
    <span className="flex min-w-0 flex-wrap items-baseline gap-x-2 text-[13px]">
      <span data-testid="findings-count">{findingsSummaryText(data.totalRecords, data.totalFindings)}</span>
      {data.totalRestricted > 0 && (
        <span className="text-muted-foreground" data-testid="findings-restricted-count">
          {`· ${data.totalRestricted.toLocaleString()} restricted until complete`}
        </span>
      )}
      {data.unsorted > 0 && (
        <RichTooltip
          title="Not read yet"
          body="Checked before the ledger kept findings. The control plane reads what each check found from the attempt that made it, a page at a time, in the background; a record checked from now on keeps its findings as it is checked."
        >
          <span className="text-[12.5px] text-muted-foreground underline decoration-dotted underline-offset-2" data-testid="findings-unsorted">
            {`and ${data.unsorted.toLocaleString()} checked before findings were kept, not read yet`}
          </span>
        </RichTooltip>
      )}
    </span>
  );
}

/**
 * One row of the findings, in the workbench's bottom panel over the Issues tab. Its bar says what found it, how many records
 * it was found on and when, where it is among the rows with the way to the one before and after, and the way to its records
 * on the Records tab. Below, what is wrong as its records share it, and samples spread across them, each to check (rendered
 * as it would be now, which sends nothing). A group of records restricted until complete says what they miss.
 */
function FindingPanel({ pipelineId, scope, findingId, row, place, canBack, canForward, onStep, recordsLink, source, onCheck }: {
  pipelineId: string;
  scope: DeliveryFlowScope;
  findingId: string;
  /** The row as the listing has it; undefined for one the listing does not name (a link to a finding beyond its largest). */
  row: FindingRow | undefined;
  place: { at: number; of: number } | null;
  canBack: boolean;
  canForward: boolean;
  onStep: (by: -1 | 1) => void;
  /** The Records tab narrowed to the row's records. */
  recordsLink: string;
  source: FindingSource | null;
  onCheck: (attribute: string | null) => void;
}) {
  const restricted = row?.kind === "restricted";
  const detail = useQuery({
    queryKey: ["delivery", "finding", pipelineId, scope.interfaceName ?? null, scope.partition ?? null, findingId],
    queryFn: () => deliveryApi.finding(pipelineId, findingId, scope),
    enabled: !restricted,
    refetchInterval: REFRESH_MS,
  });
  const finding = detail.data?.finding;
  const samples = detail.data?.samples;
  // The samples know more of where the finding lies, and of what its records share, than the listing's newest and oldest.
  const text = finding === undefined ? row?.text : findingText(finding.property, finding.shared);
  const kind: FindingRowKind | undefined = finding?.kind ?? row?.kind;
  const records = finding?.records ?? row?.records;

  if (text === undefined || kind === undefined || records === undefined) {
    return (
      <div className="flex h-full min-h-0 flex-col" data-testid="finding-panel" data-finding={findingId}>
        <div className="p-3">
          {detail.isError
            ? isApiError(detail.error) ? <CorrelationError error={detail.error} /> : <p className="text-[13px] text-destructive">{problemText(detail.error)}</p>
            : <Skeleton className="h-24 w-full" />}
        </div>
      </div>
    );
  }

  const count = records.toLocaleString();
  return (
    <div className="flex h-full min-h-0 flex-col" data-testid="finding-panel" data-finding={findingId}>
      <div className="flex h-10 shrink-0 items-center gap-2 border-b border-border px-3" data-testid="finding-panel-header">
        <KindMark kind={kind} />
        {finding !== undefined && <ShapeMark shape={finding.shape} />}
        <span className="flex min-w-0 items-center gap-2 overflow-hidden whitespace-nowrap text-[12.5px] text-muted-foreground" data-testid="finding-facts">
          <span>
            <span className="font-mono font-medium tabular-nums text-foreground" data-testid="finding-panel-records">{count}</span>
            {` record${records === 1 ? "" : "s"}`}
          </span>
          {finding !== undefined && (
            <span className="inline-flex items-center gap-1">
              <span className="text-muted-foreground/60" aria-hidden>·</span>
              found
              {finding.firstFoundUtc !== finding.lastFoundUtc && (
                <>
                  <CompactTime value={finding.firstFoundUtc} caption="The check that found it on the record it was found on longest ago was made" />
                  <span aria-hidden>to</span>
                </>
              )}
              <CompactTime value={finding.lastFoundUtc} caption="The check that found it on its most recently found record was made" />
            </span>
          )}
        </span>
        <div className="ml-auto flex shrink-0 items-center gap-1">
          {place !== null && (
            <span className="mr-0.5 font-mono text-[11.5px] tabular-nums text-muted-foreground" data-testid="finding-panel-place">
              {`${place.at.toLocaleString("en-US")} of ${place.of.toLocaleString("en-US")}`}
            </span>
          )}
          <IconAction label="The finding before (Up)" icon={<ChevronUp />} disabled={!canBack} onClick={() => onStep(-1)} className="size-7" data-testid="finding-panel-back" />
          <IconAction label="The finding after (Down)" icon={<ChevronDown />} disabled={!canForward} onClick={() => onStep(1)} className="size-7" data-testid="finding-panel-forward" />
          <span className="mx-1 h-4 w-px bg-border" aria-hidden />
          {finding !== undefined && <CheckItNowButton property={finding.property} onCheck={onCheck} />}
          <Button asChild variant="ghost" size="sm" className="h-7" data-testid="finding-records-link">
            <RouterLink to={recordsLink} title={restricted ? "Every record restricted until complete for these missing values, on the Records tab" : "Every record this was found on, on the Records tab"}>
              <ListFilter />
              Records
            </RouterLink>
          </Button>
        </div>
      </div>

      <div className="grid min-h-0 flex-1 grid-cols-1 overflow-auto lg:grid-cols-2 lg:overflow-hidden">
        <section className="flex min-w-0 flex-col gap-3 p-3 lg:overflow-auto" aria-label="What is wrong">
          <div className="flex min-w-0 items-start gap-2">
            <div className="min-w-0 flex-1"><IssueMessage text={text} /></div>
            <CopyButton iconOnly label="Copy what is wrong as its records share it" text={text} testId="copy-finding-text" />
          </div>
          {finding !== undefined && source !== null && <FindingOriginView finding={finding} source={source} />}
          <p className="text-[12px] text-muted-foreground" data-testid="finding-meaning">{FINDING_KINDS[kind].meaning}</p>
          <div className="mt-auto flex min-w-0 flex-wrap items-center gap-x-3 gap-y-1 border-t border-border pt-2 text-[11.5px] text-muted-foreground">
            <span
              className="inline-flex items-center gap-1"
              title={restricted ? "What is missing, which the Records tab and the records verb of the command line take as --missing" : "The finding's id, which the Records tab and the records verb of the command line take"}
              data-testid="finding-id"
            >
              {restricted ? "Missing" : "Finding"}
              <span className="font-mono text-foreground">{findingId}</span>
              <CopyButton iconOnly label="Copy the id" text={findingId} testId="copy-finding-id" />
            </span>
            {finding !== undefined && finding.rule !== "" && (
              <span className="inline-flex items-center gap-1" data-testid="finding-panel-rule">
                {finding.kind === "assertion" ? "Assertion" : "Rule"}
                <span className="font-mono text-foreground">{finding.rule}</span>
              </span>
            )}
            {issueParts(text).some((part) => part.kind === "placeholder") && (
              <span className="inline-flex items-center gap-1">
                <span className="rounded border border-border bg-muted px-1 font-mono text-[10.5px]">value</span>
                marks what each record says of its own
              </span>
            )}
          </div>
        </section>

        {!restricted && (
          <div className="flex min-w-0 flex-col gap-4 border-t border-border p-3 lg:overflow-auto lg:border-l lg:border-t-0">
            <section aria-label="Samples" data-testid="finding-samples">
              <SectionHeading
                title="Samples"
                note={samples === undefined || finding === undefined ? "spread across its records" : findingSamplesText(samples.length, finding.records, finding.shape)}
                testId="finding-samples-say"
              />
              {samples === undefined ? <Skeleton className="h-24 w-full" /> : samples.length > 0 && (
                <ul className="flex flex-col divide-y divide-border rounded-md border border-border">
                  {samples.map((sample) => <FindingSampleRow key={sample.record.deliveryKey} sample={sample} rows={finding?.shape === "rows"} />)}
                </ul>
              )}
            </section>
          </div>
        )}
      </div>
    </div>
  );
}

/**
 * One sample: the record as it is known (its label, source key, and the file and row it came from), its state, the values
 * what is wrong names when they differ from record to record, and Check, which renders it as it would be now and sends nothing.
 */
function FindingSampleRow({ sample, rows }: { sample: DeliveryFindingSample; rows: boolean }) {
  const record = sample.record;
  const origin = { fileName: record.sourceFileName, rowNumber: record.sourceRowNumber };
  return (
    <li className="flex min-w-0 items-start gap-2 px-2.5 py-1.5" data-testid="finding-sample">
      <RouterLink to={deliveryRecordRoute(record)} className="min-w-0 flex-1 rounded text-[13px] outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring/50" data-testid="finding-sample-record">
        <RecordIdentity label={record.label} sourceKey={record.sourceKey} origin={origin} />
        {rows && sample.values.length > 0 && (
          <span className="mt-0.5 flex flex-wrap gap-1" data-testid="finding-sample-values">
            {sample.values.map((value, index) => (
              <span key={`${index}-${value}`} className="rounded border border-border bg-muted/60 px-1 font-mono text-[11px]">{value === "" ? "(empty)" : value}</span>
            ))}
          </span>
        )}
      </RouterLink>
      <span className="shrink-0 pt-0.5 text-[11.5px] text-muted-foreground" data-testid="finding-sample-status">{record.status}</span>
      <Tooltip>
        <TooltipTrigger asChild>
          <Button asChild variant="ghost" size="icon" className="size-7 shrink-0 text-muted-foreground hover:text-foreground" data-testid="finding-sample-check">
            <RouterLink to={`${deliveryRecordRoute(record)}?tab=render`} aria-label="Check: render it as it would be now">
              <ScanSearch />
            </RouterLink>
          </Button>
        </TooltipTrigger>
        <TooltipContent className="max-w-xs">
          Check: opens the record on its Render tab, which builds it from its current row with the mapping and the cache as they are now and sends nothing. Whether the finding is still there says whether the cause is fixed.
        </TooltipContent>
      </Tooltip>
    </li>
  );
}
