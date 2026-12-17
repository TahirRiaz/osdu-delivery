import { useEffect, useState, type ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Loader2, ShieldAlert, ShieldCheck } from "lucide-react";
import { toast } from "sonner";
import { useAuth } from "@/auth/AuthContext";
import { Button } from "@/components/ui/button";
import { ExplainTip } from "@/components/ExplainTip";
import { isApiError } from "@/api/client";
import { cn } from "@/lib/utils";
import { KeyMatchApprovalDialog } from "@/features/runs/KeyMatchApprovalDialog";
import type { DeliveryFlowScope, DeliveryRemovalAttention, DeliveryRemovalHolder } from "../../api/delivery/flows";
import { removalApi } from "../../api/removals";
import { ApproveDialog } from "./removals/RemovalDialogs";
import { FLOW_COUNTS_KEY } from "./followRuns";
import { removalsRefused, removalsToApprove, removalVerdict, type Verdict } from "./flowHealth";
import { LeaveInOsdu } from "./LeaveInOsdu";
import { useRunStarted } from "./runStarted";

/**
 * Approve removals (N), where a flow's removals are acted on: beside Release blocked on its Delivery tab, and on its Deletions
 * tab. The one button for both gates a large removal of source rows meets (osdu/docs/reference/flow/removal-guard.md), counting
 * what it lets through. When a key match held the rows a removal reads, it opens the approval of that key match, which runs the
 * ingestion flow again letting through exactly those rows and then the removal, with what the removal already holds; when only
 * a removal's guard held keys, it opens that removal's approval. Either dialog says what it runs before anything is queued, and
 * the run it starts opens. Shown to an operator only, and only while something waits.
 */
export function RemovalApprove({ removals, testId }: { removals: DeliveryRemovalAttention | null | undefined; testId: string }) {
  const canOperate = useAuth().hasScope("operate");
  const [open, setOpen] = useState(false);
  const runStarted = useRunStarted();
  const queryClient = useQueryClient();
  const count = removalsToApprove(removals);
  if (!canOperate || removals === null || removals === undefined || count === 0) {
    return null;
  }

  const keyMatch = removals.keyMatch ?? null;
  const approvesKeyMatch = keyMatch !== null && keyMatch.reason === "threshold" && keyMatch.withheld > 0;
  const held = approvesKeyMatch ? null : removals.held ?? null;
  // The flow's counts and the removal pages read what waits again, so the button goes once the approval has run.
  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: FLOW_COUNTS_KEY });
    void queryClient.invalidateQueries({ queryKey: ["delivery", "stats"] });
    void queryClient.invalidateQueries({ queryKey: ["delivery", "removals"] });
  };

  return (
    <>
      <Button
        variant="outline"
        size="sm"
        onClick={() => setOpen(true)}
        title={removalVerdict(removals)?.explanation}
        data-testid={`${testId}-approve`}
      >
        <ShieldCheck />
        {`Approve removals (${count.toLocaleString()})`}
      </Button>
      {approvesKeyMatch && keyMatch !== null && (
        <KeyMatchApprovalDialog
          runId={keyMatch.runId}
          open={open}
          onClose={() => setOpen(false)}
          onApproved={(accepted, plan) => {
            const followers = plan.followers.map((f) => f.flowName).join(", ");
            runStarted({
              // Rows the key match already marked need none of it again: the approval is what follows it alone.
              message: plan.marked === true
                ? `Approval queued: ${followers} takes the records of the ${plan.rows.toLocaleString("en-US")} rows ${plan.flowName} marked out of OSDU.`
                : `Approval queued: ${plan.flowName} runs again letting through ${plan.rows.toLocaleString("en-US")} rows${followers !== "" ? `, then ${followers} takes their records out of OSDU` : ""}.`,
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

/**
 * What a flow's removals wait on a person for, said first where its deletions are listed (its Deletions tab): the lines the
 * Delivery page's card says, why on hover, each with its action beside it: Approve removals for what a key match or a guard
 * held, Leave in OSDU for what OSDU refused. A removal run that found nothing because a key match held the rows reads as what it
 * is. Nothing when no removal waits.
 */
export function RemovalNotice({ removals, pipelineId, scope, needsInterface, testId }: {
  removals: DeliveryRemovalAttention | null | undefined;
  pipelineId: string;
  /** The ledger in view, which Leave in OSDU acts on. */
  scope: DeliveryFlowScope;
  /** True for a source of several interfaces with none picked. */
  needsInterface: boolean;
  testId: string;
}) {
  if (removals === null || removals === undefined) {
    return null;
  }

  const held = removalVerdict({ ...removals, refused: 0 });
  const refused = removalsRefused(removals);
  const refusedLine = refused > 0 ? removalVerdict({ awaiting: 0, refused }) : null;
  if (held === null && refusedLine === null) {
    return null;
  }

  return (
    <div className="flex flex-col gap-2" data-testid={testId}>
      {held !== null && (
        <NoticeLine verdict={held} testId={`${testId}-held`}>
          <RemovalApprove removals={removals} testId={testId} />
        </NoticeLine>
      )}
      {refusedLine !== null && (
        <NoticeLine verdict={refusedLine} testId={`${testId}-refused`}>
          <LeaveInOsdu pipelineId={pipelineId} scope={scope} refused={refused} needsInterface={needsInterface} testId={testId} />
        </NoticeLine>
      )}
    </div>
  );
}

/** One line of the notice: the verdict's glyph in its tone, its words with why on hover, and its action at the end. */
function NoticeLine({ verdict, testId, children }: { verdict: Verdict; testId: string; children: ReactNode }) {
  const destructive = verdict.tone === "destructive";
  return (
    <div
      className={cn("flex flex-wrap items-center gap-x-3 gap-y-2 rounded-md border px-3 py-2", destructive ? "border-destructive/50" : "border-warning/50")}
      data-testid={testId}
    >
      <ShieldAlert className={cn("size-4 shrink-0", destructive ? "text-destructive" : "text-warning")} aria-hidden />
      <ExplainTip title={verdict.headline} text={verdict.explanation} testId={`${testId}-why`} side="bottom">
        <span tabIndex={0} className="min-w-0 flex-1 rounded-sm text-[13px] font-medium outline-none focus-visible:ring-2 focus-visible:ring-ring/60">
          {verdict.headline}
        </span>
      </ExplainTip>
      <span className="ml-auto flex shrink-0 items-center">{children}</span>
    </div>
  );
}

/** The approval of the keys a removal's guard held, opened from Approve removals: the removal flow is read when the dialog opens. */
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
