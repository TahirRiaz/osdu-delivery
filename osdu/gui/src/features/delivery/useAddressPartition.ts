import { useEffect } from "react";
import { useSearchParams } from "react-router-dom";
import { isPartitionId, useActivePartition } from "./activePartition";

/**
 * Puts the partition a page is read in into its address (`?partition=`), so a link to the page opens in the partition it
 * was copied in rather than in the one its reader last worked in. Called by every page and panel that reads the title
 * bar's partition. It writes only into an address that names none: what an address names is the title bar's to take or to
 * replace (PartitionSwitcher), one place for every page. `held` keeps it from writing while the page still works out which
 * partition a link is about, and where it shows something that is of no partition.
 */
export function useAddressPartition(held = false): void {
  const [params, setParams] = useSearchParams();
  const [active] = useActivePartition();
  const missing = active !== null && isPartitionId(active) && !held && !params.has("partition") ? active : null;

  useEffect(() => {
    if (missing === null) {
      return;
    }

    setParams((current) => {
      const next = new URLSearchParams(current);
      next.set("partition", missing);
      return next;
    }, { replace: true });
  }, [missing, setParams]);
}
