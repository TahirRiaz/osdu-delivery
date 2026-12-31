import { useSearchParams } from "react-router-dom";
import { useOpenAbout } from "@/layout/workbench/TabsContext";
import { DELIVERY_RECORD_STATUSES, type DeliveryInterface } from "../../api/delivery";
import { useActivePartition } from "./activePartition";
import { deliveryAbout, recordsAbout, type ListedRecords } from "./linkAbout";
import { recordSearchOf } from "./recordSearch";

/** What of a flow's ledger an address narrows its records to, first the one a reader would name. */
const NARROWED_TO: readonly (readonly [string, NonNullable<ListedRecords["of"]>])[] = [
  ["issue", "issue"], ["finding", "finding"], ["submission", "submission"], ["delivered", "submission"], ["run", "run"],
];

/**
 * Has a link to a delivery flow's page say what the page is opened on (useOpenAbout): the records a search or a link
 * narrowed its Records tab to, then what the flow is for, in the interface picked and the partition in view. Read from the
 * address, as the tabs read it, so it says the same whichever of them is open.
 */
export function useDeliveryAbout(interfaces: readonly DeliveryInterface[] | undefined): void {
  const [searchParams] = useSearchParams();
  const [active] = useActivePartition();
  const partitions = new Set((interfaces ?? []).map((row) => row.partition ?? null).filter((name) => name !== null));
  const asked = searchParams.get("partition");
  const named = [asked, active].find((name) => name !== null && partitions.has(name)) ?? null;
  const partition = partitions.size > 0
    ? named
    : (interfaces ?? []).map((row) => row.stats.headerPartition ?? null).find((name) => name !== null) ?? null;
  const rows = (interfaces ?? []).filter((row) => named === null || row.partition === named);

  const search = recordSearchOf((name) => searchParams.get(name), DELIVERY_RECORD_STATUSES);
  const listed = searchParams.get("tab") !== "records" ? undefined : recordsAbout({
    term: search.term,
    status: search.status,
    drifted: search.drifted,
    of: NARROWED_TO.find(([parameter]) => searchParams.has(parameter))?.[1],
  });
  const about = rows.length === 0 ? undefined : deliveryAbout(rows, searchParams.get("interface"), partition);
  useOpenAbout(about === undefined ? undefined : listed === undefined ? about : `${listed}. ${about}`);
}
