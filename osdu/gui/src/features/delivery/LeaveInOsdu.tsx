import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Archive, Loader2 } from "lucide-react";
import { toast } from "sonner";
import { useAuth } from "@/auth/AuthContext";
import { isApiError } from "@/api/client";
import {
  AlertDialog, AlertDialogContent, AlertDialogDescription, AlertDialogFooter, AlertDialogHeader, AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { deliveryApi, type DeliveryFlowScope } from "../../api/delivery";
import { removalApi } from "../../api/removals";
import { removalsRefused } from "./flowHealth";
import { FLOW_COUNTS_KEY } from "./followRuns";

/** A failure as a person reads it: the problem's detail, or the error's message. */
function failure(error: unknown): string {
  return isApiError(error) ? error.detail ?? error.title : String(error);
}

/**
 * Leave in OSDU (N), beside Approve removals on a flow's Delivery tab and on its Deletions tab
 * (osdu/docs/reference/flow/removal-refused.md): for the removals OSDU refused the flow's credentials, as no owner of the
 * records, which stay in OSDU and which every removal run tries again. Its dialog reads the count of the ledger in view (one interface's, in the
 * partition picked), so what the person decides on is what is left, and says what leaving does before anything is done. Shown
 * to an operator only, while some wait; for a source of several interfaces it waits for one to be picked, since a ledger is one
 * interface's.
 */
export function LeaveInOsdu({ pipelineId, scope, refused, needsInterface, testId }: {
  pipelineId: string;
  /** The ledger in view: the interface picked and the partition in the title bar. */
  scope: DeliveryFlowScope;
  /** How many the counts in view hold, for the button. */
  refused: number;
  /** True for a source of several interfaces with none picked: leaving acts on one interface's ledger. */
  needsInterface: boolean;
  testId: string;
}) {
  const canOperate = useAuth().hasScope("operate");
  const [open, setOpen] = useState(false);
  const queryClient = useQueryClient();
  const ledger = useQuery({
    queryKey: ["delivery", "stats", pipelineId, scope.interfaceName ?? null, scope.partition ?? null],
    queryFn: () => deliveryApi.stats(pipelineId, { interfaceName: scope.interfaceName ?? null, partition: scope.partition ?? null }),
    enabled: open,
    staleTime: 0,
  });
  const count = removalsRefused(ledger.data?.removals);
  const leave = useMutation({
    mutationFn: (expected: number) => removalApi.leaveInOsdu(pipelineId, expected, scope),
    onSuccess: (result) => {
      toast.success(`Left ${result.left.toLocaleString("en-US")} record${result.left === 1 ? "" : "s"} in OSDU: their deletions are done in the ledger and no run delivers them. Nothing was asked of OSDU.`);
      if (result.passed > 0) {
        toast.info(`${result.passed.toLocaleString("en-US")} passed over, since a worker or a removal held them: leave them again once it ends.`);
      }

      void queryClient.invalidateQueries({ queryKey: FLOW_COUNTS_KEY });
      void queryClient.invalidateQueries({ queryKey: ["delivery", "stats"] });
      void queryClient.invalidateQueries({ queryKey: ["delivery", "removals"] });
      setOpen(false);
    },
    onError: (error) => {
      toast.error(failure(error));
      void ledger.refetch();
    },
  });

  if (!canOperate || refused <= 0) {
    return null;
  }

  const busy = leave.isPending;
  const one = count === 1;
  return (
    <>
      <Button
        variant="outline"
        size="sm"
        onClick={() => setOpen(true)}
        disabled={needsInterface}
        title={needsInterface
          ? "Pick an interface first: leaving acts on one interface's ledger."
          : "Records whose removal OSDU refused the flow's credentials, as no owner of them: leave them in OSDU for their owners, kept out of every delivery"}
        data-testid={`${testId}-leave`}
      >
        <Archive />
        {`Leave in OSDU (${refused.toLocaleString("en-US")})`}
      </Button>
      <AlertDialog open={open} onOpenChange={(next) => !next && !busy && setOpen(false)}>
        <AlertDialogContent className="max-w-lg" data-testid={`${testId}-leave-dialog`}>
          <AlertDialogHeader className="text-left">
            <AlertDialogTitle>Leave in OSDU the removals OSDU refused</AlertDialogTitle>
            <AlertDialogDescription data-testid={`${testId}-leave-subject`}>
              {ledger.isPending
                ? "Reading what OSDU refused."
                : count > 0
                  ? `OSDU refused the flow's credentials the removal of ${count.toLocaleString("en-US")} record${one ? "" : "s"} the source no longer holds: they are no owner of ${one ? "it" : "them"} (acl.owners).`
                  : "OSDU refused none of this ledger's removals any more: a removal took them out, or they were lifted."}
            </AlertDialogDescription>
          </AlertDialogHeader>
          {ledger.isPending && <Skeleton className="h-20 w-full rounded-md" />}
          {ledger.isError && <p className="text-[13px] text-destructive" data-testid={`${testId}-leave-error`}>{failure(ledger.error)}</p>}
          {count > 0 && (
            <div className="flex flex-col gap-2 text-[13px] leading-snug" data-testid={`${testId}-leave-effect`}>
              <p>Leaving {one ? "it" : "them"} in OSDU:</p>
              <ul className="ml-4 list-disc space-y-1">
                <li>marks {one ? "its deletion" : "their deletions"} done in this ledger, under your name, and keeps {one ? "the record" : "the records"} out of every delivery, so {one ? "it is" : "they are"} no longer held or sent;</li>
                <li>asks nothing of OSDU: {one ? "it stays" : "they stay"} there for {one ? "its" : "their"} owners, and records that name {one ? "it" : "them"} keep their links;</li>
                <li>is undone record by record with Deliver again, on the Deletions tab.</li>
              </ul>
              <p className="text-muted-foreground">
                {`Leave ${one ? "it" : "them"} only when ${one ? "its" : "their"} owners keep ${one ? "it" : "them"}. If this flow should remove ${one ? "it" : "them"}, make its credentials an owner instead, and the next removal run takes ${one ? "it" : "them"} out.`}
              </p>
            </div>
          )}
          <AlertDialogFooter>
            <Button variant="ghost" size="sm" onClick={() => setOpen(false)} disabled={busy} data-testid={`${testId}-leave-cancel`}>
              {count > 0 ? "Cancel" : "Close"}
            </Button>
            {count > 0 && (
              <Button size="sm" onClick={() => leave.mutate(count)} disabled={busy || ledger.isFetching} data-testid={`${testId}-leave-confirm`}>
                {busy && <Loader2 className="animate-spin" />}
                {`Leave ${count.toLocaleString("en-US")} in OSDU`}
              </Button>
            )}
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  );
}
