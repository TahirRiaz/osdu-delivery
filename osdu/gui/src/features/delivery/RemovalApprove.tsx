import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Loader2, ShieldCheck } from "lucide-react";
import { toast } from "sonner";
import { useAuth } from "@/auth/AuthContext";
import { Button } from "@/components/ui/button";
import { isApiError } from "@/api/client";
import { KeyMatchApprovalDialog } from "@/features/runs/KeyMatchApprovalDialog";
import type { DeliveryRemovalAttention, DeliveryRemovalHolder } from "../../api/delivery/flows";
import { removalApi } from "../../api/removals";
import { ApproveDialog } from "./removals/RemovalDialogs";
import { FLOW_COUNTS_KEY } from "./followRuns";
import { useRunStarted } from "./runStarted";

/**
 * Approve, where a flow's removals wait on a person (its card on the Delivery page): the one button for both gates a large
 * removal of source rows meets (osdu/docs/reference/flow/removal-guard.md). When a key match held the rows a removal reads, it
 * opens the approval of that key match, which runs the ingestion flow again letting through exactly those rows and then the
 * removal, with what the removal already holds; when only a removal's guard held keys, it opens that removal's approval. Either
 * dialog says what it runs before anything is queued, and the run it starts opens. Shown to an operator only.
 */
export function RemovalApprove({ removals, testId }: { removals: DeliveryRemovalAttention; testId: string }) {
  const canOperate = useAuth().hasScope("operate");
  const [open, setOpen] = useState(false);
  const runStarted = useRunStarted();
  const queryClient = useQueryClient();
  const keyMatch = removals.keyMatch ?? null;
  const approvesKeyMatch = keyMatch !== null && keyMatch.reason === "threshold" && keyMatch.withheld > 0;
  const held = approvesKeyMatch ? null : removals.held ?? null;
  if (!canOperate || (!approvesKeyMatch && (held === null || removals.awaiting <= 0))) {
    return null;
  }

  // The card's counts and the removal pages read what waits again, so the line goes once the approval has run.
  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: FLOW_COUNTS_KEY });
    void queryClient.invalidateQueries({ queryKey: ["delivery", "removals"] });
  };

  return (
    <>
      <Button
        variant="outline"
        size="xs"
        className="shrink-0 border-warning/60"
        onClick={(event) => {
          event.stopPropagation();
          setOpen(true);
        }}
        data-testid={`${testId}-approve`}
      >
        <ShieldCheck />
        Approve
      </Button>
      {approvesKeyMatch && keyMatch !== null && (
        <KeyMatchApprovalDialog
          runId={keyMatch.runId}
          open={open}
          onClose={() => setOpen(false)}
          onApproved={(accepted, plan) => {
            runStarted({
              message: `Approval queued: ${plan.flowName} runs again letting through ${plan.rows.toLocaleString("en-US")} rows${plan.followers.length > 0 ? `, then ${plan.followers.map((f) => f.flowName).join(", ")} takes their records out of OSDU` : ""}.`,
              runId: accepted.runId,
              title: `Approve key match · ${plan.flowName}`,
            });
            refresh();
          }}
        />
      )}
      {held !== null && <HeldApproval holder={held} open={open} onClose={() => setOpen(false)} onQueued={refresh} />}
    </>
  );
}

/** The approval of the keys a removal's guard held, opened from the card: the removal flow is read when the dialog opens. */
function HeldApproval({ holder, open, onClose, onQueued }: { holder: DeliveryRemovalHolder; open: boolean; onClose: () => void; onQueued: () => void }) {
  const navigate = useNavigate();
  const runStarted = useRunStarted();
  const flow = useQuery({
    queryKey: ["delivery", "removals", "flow", holder.pipelineId],
    queryFn: () => removalApi.flow(holder.pipelineId),
    enabled: open,
    staleTime: 0,
  });
  const entry = flow.data?.removals.find((e) => e.name === holder.entry) ?? null;
  const partition = flow.data?.partition ?? null;
  // Read while the card was polling, the keys may have been approved or lifted since: the dialog opens only on what waits now.
  const nothing = flow.isSuccess && (entry === null || partition === null || entry.awaitingApproval <= 0);
  const failed = flow.isError ? (isApiError(flow.error) ? flow.error.detail ?? flow.error.title : String(flow.error)) : null;
  useEffect(() => {
    if (!open) {
      return;
    }

    if (failed !== null) {
      toast.error(failed);
      onClose();
    } else if (nothing) {
      toast.info(`Nothing of ${holder.flow} (${holder.entry}) waits for approval any more.`);
      onQueued();
      onClose();
    }
  }, [open, failed, nothing, holder.flow, holder.entry, onClose, onQueued]);

  if (!open || failed !== null || nothing || entry === null || partition === null) {
    return flow.isPending && open ? <Loader2 className="size-3.5 animate-spin text-muted-foreground" aria-label="Reading the removal" /> : null;
  }

  return (
    <ApproveDialog
      open={open}
      onClose={onClose}
      pipelineId={holder.pipelineId}
      partition={partition}
      entry={entry}
      onReview={() => navigate(`/pipelines/${holder.pipelineId}`)}
      onQueued={(accepted) => {
        runStarted({
          message: `Approval of ${accepted.expected.toLocaleString("en-US")} removed key${accepted.expected === 1 ? "" : "s"} queued as a run; it takes them out of OSDU.`,
          runId: accepted.runId,
          title: `Approve removal · ${entry.name}`,
        });
        onQueued();
      }}
    />
  );
}
