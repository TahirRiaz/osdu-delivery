import { useMemo, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { History } from "lucide-react";
import { deliveryApi, type DeliveryRecordStatus } from "../../api/delivery";
import { FilterBar } from "@/components/FilterBar";
import { FilterCombobox, type FilterOption } from "@/components/FilterCombobox";
import { Page } from "@/components/Page";
import { PageHeader } from "@/components/PageHeader";
import { downloadFileName } from "@/lib/download";
import { useOpenAbout } from "@/layout/workbench/TabsContext";
import { useActivePartition } from "./activePartition";
import { useAddressPartition } from "./useAddressPartition";
import { ExportRecordsButton } from "./ExportRecordsButton";
import { ledgerFlowOptions } from "./ledgerFlowOptions";
import { recordsAbout } from "./linkAbout";
import { RecordLookupTable, type LookupReach } from "./RecordLookupTable";
import { isNarrowed, recordSearchQuery } from "./recordSearch";
import { RecordSearchFields } from "./RecordSearchFields";
import { useRecordSearch } from "./useRecordSearch";

/**
 * Where an operator starts from what they hold, not from a flow: a well name, an OSDU id, a delivery key or the file a
 * record came from finds the record across every flow, and its row opens the record's page with its whole history.
 * With nothing typed it opens on the records the ledger last took in or sent, so the page answers "what has come in?"
 * before it is asked anything. It narrows as a flow's Records tab does (a state, drift, a held step, a term matched
 * anywhere), and by flow. The term and the filters travel in the URL, so a lookup is a link that can be sent on; a link
 * that names a partition opens it in that one.
 */
export default function DeliveryRecordsPage() {
  useAddressPartition();
  const [searchParams] = useSearchParams();
  const controls = useRecordSearch();
  const { search } = controls;
  const searching = search.term !== "";

  // The flow is a ledger identity holding records, named as `ledgerFlowOptions` names a ledger. Every read here is the
  // workbench partition's: the flows to narrow to are the ledgers it keeps, and the records are its. With no partition
  // picked (a catalog that knows none), every partition's, each flow naming its own.
  const [active] = useActivePartition();
  const flow = searchParams.get("flow") ?? "";
  const flows = useQuery({ queryKey: ["delivery", "record-flows", active], queryFn: () => deliveryApi.recordFlows(active) });
  // A link can name a flow the list leaves out, because it holds no records or no synced pipeline names it any more.
  const flowOptions = useMemo<FilterOption[]>(
    () => ledgerFlowOptions(flows.data, active, flow, flows.isSuccess, `${flow}: no records${active === null ? "" : ` in ${active}`}, or no longer synced`),
    [flows.data, flows.isSuccess, flow, active],
  );

  // The lookup the table pages through and the export writes whole: the same one, so the file is what the page lists.
  const lookup = useMemo(() => ({
    ...recordSearchQuery(search),
    status: (search.status ?? undefined) as DeliveryRecordStatus | undefined,
    flowId: flow === "" ? undefined : flow,
    partition: active ?? undefined,
  }), [search, flow, active]);
  const narrowed = isNarrowed(search) || flow !== "";
  const [reached, setReached] = useState<LookupReach | null>(null);
  const flowLabel = flow === "" ? null : flowOptions.find((option) => option.value === flow)?.label ?? flow;
  const listed = recordsAbout({ term: search.term, status: search.status, drifted: search.drifted, flow: flowLabel });
  useOpenAbout(listed === undefined || active === null ? listed : `${listed}, partition ${active}`);

  return (
    <Page data-testid="page-delivery-records">
      <PageHeader
        title="Records"
        subtitle={`The records of every flow${active === null ? "" : ` in ${active}`}, newest first, and a way back to any one of them: a wellbore id or well name the mapping declares, a source key or label, an OSDU id, a delivery key, or the ingestion file it came from. A term matches the start of a value, or anywhere in one with Match anywhere. Every flow is searched unless one is chosen, and each hit says which value matched.`}
        // What the lookup lists, every record it reaches rather than the page in view: a page-wide action, so it stays in
        // the header at any width rather than wrapping the filters.
        actions={(
          <ExportRecordsButton
            fetchWorkbook={() => deliveryApi.exportLookup(lookup)}
            fileName={downloadFileName(["records", active, flowLabel, search.status], "xlsx", "records")}
            unavailable={reached === null
              ? "The lookup has not answered yet."
              : reached.total === 0 ? "No records match, so there is nothing to export." : null}
            title={reached?.capped
              ? `Download the first ${reached.total.toLocaleString()} records the lookup reaches as an Excel workbook, with the flow of each; more match, and the workbook says so. A flow's Records tab exports every record its filter matches.`
              : `Download the ${(reached?.total ?? 0).toLocaleString()} record${reached?.total === 1 ? "" : "s"} the lookup finds as an Excel workbook: a row each with its flow, status, issue, problem, source file and row, and OSDU id`}
            testId="delivery-lookup-export"
          />
        )}
      />
      <FilterBar>
        <RecordSearchFields
          controls={controls}
          narrowBy="a flow or a status"
          accessFigure={null}
          picker={(
            <FilterCombobox
              options={flowOptions}
              value={flow}
              onChange={(next) => controls.setParam("flow", next === "" ? null : next)}
              placeholder="All flows"
              searchPlaceholder="Search flows"
              emptyText="No flow matches."
              ariaLabel="Filter by flow"
              testId="delivery-lookup-flow"
              className="w-64"
            />
          )}
          testId="delivery-lookup"
        />
      </FilterBar>
      {!searching && (
        <p className="flex items-center gap-1.5 text-[12px] text-muted-foreground" data-testid="delivery-lookup-caption">
          <History className="size-3.5 shrink-0 text-primary" aria-hidden="true" />
          <span>
            The latest records the delivery system took in or sent, newest first. Type above to find one by what you
            hold; open a row for its journey through pre-ingestion, ingestion and delivery.
          </span>
        </p>
      )}
      <RecordLookupTable lookup={lookup} narrowed={narrowed} onReach={setReached} testId="delivery-lookup-table" />
    </Page>
  );
}
