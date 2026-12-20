import { useCallback, useMemo, useState, type ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import { CloudUpload, History, TextSearch } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import type { Column } from "@/components/DataTable";
import { PagedTable } from "@/components/PagedTable";
import {
  deliveryApi, deliveryRecordRoute, type DeliveryRecordHit, type DeliveryRecordLookupQuery, type DeliveryRecordMatch, type DeliveryRecordStatus,
} from "../../api/delivery";
import { AccessBadges, RecordStatusBadge } from "./DeliveryBadges";
import { CompactTime, OsduTarget, RecordIdentity } from "./RecordCells";
import { noneFound } from "./recordSearch";

/** What each kind of matched value is, in the operator's terms; the badge's tooltip says it. */
const MATCH_KINDS: Record<string, string> = {
  identity: "an identity the mapping declares (a wellbore id, a well name)",
  key: "the record's key, or one of its columns",
  label: "the record's label, or a word of it",
  osdu: "the OSDU id, or its own part",
  file: "the ingestion file the record came from",
  added: "the OSDU id of a record an enrichment adds to it",
};

/** How often the newest-first listing refreshes itself: a page left open is a view of what is arriving now. */
const RECENT_POLL_MS = 10_000;

/** How many records a lookup reaches, as its last page counted them; capped when more match than it reaches. */
export interface LookupReach {
  total: number;
  capped: boolean;
}

/** Why a row is a hit, under the record it explains: the values the term matched, each captioned by what it is on hover. */
export function MatchedValues({ matched }: { matched: readonly DeliveryRecordMatch[] | null | undefined }) {
  if (!matched || matched.length === 0) {
    return null;
  }

  return (
    <span className="inline-flex flex-wrap items-center gap-1" data-testid="lookup-matched">
      <TextSearch className="size-3 shrink-0 text-muted-foreground" aria-label="Matched" />
      {matched.map((match) => (
        <Badge key={`${match.kind}:${match.value}`} variant="outline" className="max-w-full truncate font-mono text-[10px]" title={MATCH_KINDS[match.kind] ?? match.kind}>
          {match.value}
        </Badge>
      ))}
    </span>
  );
}

const statusColumn: Column<DeliveryRecordHit> = {
  id: "status", header: "Status", render: (row) => <RecordStatusBadge status={row.status as DeliveryRecordStatus} />,
};

/** Who may read the record in OSDU when it is not its mapping's ACL, beside its custody state; empty for its own access. */
const accessColumn: Column<DeliveryRecordHit> = {
  id: "access",
  header: "Access",
  render: (row) => (
    <AccessBadges restricted={row.restricted === true} restrictedUntilComplete={row.restrictedUntilComplete === true} missing={row.incompleteMissing} />
  ),
};

/**
 * The record as the operator knows it, whole, with the ingestion file and row it came from, why it stands where it does
 * and, for a search, what it matched: the one column that takes the width the others leave.
 */
const recordColumn: Column<DeliveryRecordHit> = {
  id: "record",
  header: "Record",
  fill: true,
  floor: 200,
  render: (row) => (
    <div className="flex min-w-0 flex-col gap-0.5 whitespace-normal">
      <RecordIdentity
        label={row.label}
        sourceKey={row.sourceKey}
        origin={{ fileName: row.sourceFileName ?? null, rowNumber: row.sourceRowNumber ?? null }}
        error={row.lastError}
      />
      <MatchedValues matched={row.matched} />
    </div>
  ),
};

/**
 * The flow that delivers the record, named in full: which pipeline delivered a record is what an operator reads a row
 * by, next to the record itself. A source's interfaces share the flow's name, so an interface is named under it, and so
 * is the partition of a flow that works in partitions, which keeps a ledger per partition.
 */
const flowColumn: Column<DeliveryRecordHit> = {
  id: "flow",
  header: "Flow",
  render: (row) => (
    row.flowName === null
      ? <span className="text-[12px] text-muted-foreground" title={row.flowId}>no longer synced</span>
      : (
        <div className="flex flex-col">
          <span className="font-mono text-[12px]">{row.flowName}</span>
          {(row.interface || row.partition) && (
            <span className="flex flex-wrap gap-1">
              {row.interface && <Badge variant="outline" className="w-fit font-mono text-[10px]">{row.interface}</Badge>}
              {row.partition && (
                <Badge variant="secondary" className="w-fit font-mono text-[10px]" title="The OSDU partition this record's ledger delivers to">
                  {row.partition}
                </Badge>
              )}
            </span>
          )}
        </div>
      )
  ),
};

/** The interface of the flow in view that delivers the record, which narrows the list to it: where its records are acted on. */
const interfaceColumn = (onInterface: (name: string) => void): Column<DeliveryRecordHit> => ({
  id: "interface",
  header: "Interface",
  render: (row) => {
    const name = row.interface;
    return name
      ? (
        <button
          type="button"
          className="rounded-sm font-mono text-[12px] text-primary outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring/60"
          title={`Show ${name} alone, with this search`}
          onClick={(event) => {
            event.stopPropagation();
            onInterface(name);
          }}
          data-testid="hit-interface"
        >
          {name}
        </button>
      )
      : null;
  },
});

/** The instant the listing is ordered by, and under it the one that matters most: when the record last landed in OSDU. */
const whenColumn: Column<DeliveryRecordHit> = {
  id: "when",
  header: "When",
  render: (row) => (
    <div className="flex flex-col text-[12px]">
      <CompactTime value={row.updatedUtc} caption="Updated" icon={History} />
      <CompactTime value={row.lastDeliveredUtc} caption="Delivered" icon={CloudUpload} absent="not yet" className="text-muted-foreground" />
    </div>
  ),
};

/** Where the record stands in OSDU, last: the row's way to what OSDU holds. */
const osduColumn: Column<DeliveryRecordHit> = {
  id: "osdu", header: "OSDU", render: (row) => <OsduTarget record={row} copyTestId="copy-hit-target" />,
};

/**
 * The records a lookup across ledgers finds, newest first: every flow's on the Records page, and every interface's of one
 * flow on its Records tab. A row opens the record's page with its whole history, and a search's rows say what matched.
 * Each row names the flow that delivers it, or, with `onInterface` (the flow is the page's), the interface, which narrows
 * the list to it.
 */
export function RecordLookupTable({ lookup, narrowed, onInterface, toolbar, onReach, testId }: {
  lookup: Omit<DeliveryRecordLookupQuery, "page" | "pageSize">;
  /** Whether anything besides the term narrows the lookup, as an empty answer then says. */
  narrowed: boolean;
  onInterface?: (name: string) => void;
  /** What stands above the table, inside its surface. */
  toolbar?: ReactNode;
  onReach: (reach: LookupReach) => void;
  testId: string;
}) {
  const navigate = useNavigate();
  const searching = lookup.search !== undefined;
  const columns = useMemo(
    () => [statusColumn, accessColumn, recordColumn, onInterface === undefined ? flowColumn : interfaceColumn(onInterface), whenColumn, osduColumn],
    [onInterface]);
  const [capped, setCapped] = useState(false);
  const onPageLoaded = useCallback((_rows: DeliveryRecordHit[], total: number, more: boolean) => {
    setCapped(more);
    onReach({ total, capped: more });
  }, [onReach]);

  return (
    <PagedTable
      queryKey={["delivery", "lookup", lookup]}
      fetchPage={(page, pageSize) => deliveryApi.lookupRecords({ ...lookup, page, pageSize })}
      onPageLoaded={onPageLoaded}
      columns={columns}
      rowKey={(row) => `${row.flowId}/${row.deliveryKey}`}
      onRowClick={(row) => navigate(deliveryRecordRoute(row))}
      pollMs={searching ? undefined : RECENT_POLL_MS}
      toolbar={toolbar}
      emptyMessage={searching
        ? noneFound(lookup.mode === "contains", narrowed, capped)
        : narrowed
          ? "No records match the filters."
          : "No records yet. A delivery flow takes its records into the ledger on its first run, and they appear here as they arrive."}
      data-testid={testId}
    />
  );
}
