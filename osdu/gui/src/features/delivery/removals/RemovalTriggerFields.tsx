import { useEffect, useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import type { TriggerBodyContribution, TriggerFieldsProps } from "@/modules/registry";
import { removalApi, type RemovalFlow } from "../../../api/removals";
import { useActivePartition } from "../activePartition";
import type { RunValue } from "@/api/types";

/** The run value naming the partition a run removes in (osdu/docs/reference/concepts/partitions.md, The partition a run targets). */
const PARTITION = "partition";

/**
 * The payload keys a run from the dialog never carries over from a repeated run. A run from the dialog carries out every
 * removal the flow's document declares, so the removals a repeated run named (entries) are not carried. An approval is
 * given on the Removals tab, for the count shown there, and repeating one would approve whatever waits now, unseen. The
 * run's own guard (guardPercent, guardRecords) is the dialog's Run settings, which open with what the repeated run gave
 * it, in view.
 */
const NEVER_CARRIED = new Set(["entries", "approve", "confirm", "guardPercent", "guardRecords"]);

/** The partition a run of the flow removes in, and why it cannot run while the title bar is where it is. */
function partitionOf(flow: RemovalFlow | undefined, active: string | null): { partition: string | null; error: string | null } {
  if (flow === undefined) {
    return { partition: null, error: "Reading the flow's removals." };
  }

  if (flow.partition === undefined) {
    return { partition: null, error: flow.problem ?? "Pick a partition in the title bar: a run removes in the partition picked there." };
  }

  return active !== null && flow.partition.toLowerCase() !== active.toLowerCase()
    ? { partition: null, error: `The flow removes in ${flow.partition}, and the title bar is on ${active}. Pick ${flow.partition} in the title bar to run it.` }
    : { partition: flow.partition, error: null };
}

/**
 * What a removal flow adds to the trigger dialog: nothing to fill in. A run carries out every removal the flow's document
 * declares, each taking out the records of the delivery flow the document names for it, so the dialog asks for none of
 * them. The run's partition is the title bar's, sent as the run's partition value; a flow that cannot run there says why
 * as the dialog's error. Its parameters are the dialog's Flow parameters and its guard the dialog's Run settings, both read
 * from the document.
 */
export function RemovalTriggerFields({ pipelineId, initialPayload, onChange }: TriggerFieldsProps) {
  const [active] = useActivePartition();
  const board = useQuery({
    queryKey: ["delivery", "removals", "flow", pipelineId, active],
    queryFn: () => removalApi.flow(pipelineId!),
    enabled: pipelineId !== null,
    staleTime: 15000,
  });
  const [carried] = useState<Record<string, unknown>>(
    () => Object.fromEntries(Object.entries(initialPayload ?? {}).filter(([key]) => !NEVER_CARRIED.has(key))),
  );
  const { partition, error } = partitionOf(board.data, active);

  const body = useMemo<TriggerBodyContribution>(() => {
    const values: Record<string, RunValue> = {};
    if (partition !== null) {
      values[PARTITION] = partition;
    }

    return {
      values: Object.keys(values).length > 0 ? values : undefined,
      payload: Object.keys(carried).length > 0 ? carried : undefined,
      error,
    };
  }, [carried, error, partition]);

  useEffect(() => {
    onChange(body);
  }, [body, onChange]);

  return null;
}
