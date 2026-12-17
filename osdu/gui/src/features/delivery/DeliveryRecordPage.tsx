import { useCallback, useMemo, useState } from "react";
import { Navigate, useParams, useSearchParams } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Eraser, Link2, RefreshCw, RotateCcw, Send, ShieldCheck, Trash2, Unlock } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { isApiError } from "@/api/client";
import { useAuth } from "@/auth/AuthContext";
import { deliveryApi, flowLedgerRoute, ledgerLabel, type DeliveryFlowScope, type DeliveryRecordRef } from "../../api/delivery";
import { artifactApi } from "../../api/artifacts";
import { ConfirmDialog } from "@/components/ConfirmDialog";
import { CorrelationError } from "@/components/CorrelationError";
import { EmptyState } from "@/components/EmptyState";
import { IdChip } from "@/components/IdChip";
import { ExplainPageButton } from "@/features/chat/ExplainPageButton";
import { Page } from "@/components/Page";
import { useTabTitle } from "@/layout/workbench/TabsContext";
import { BlockedBadge, RecordStatusBadge, RestrictedBadge, RestrictedUntilCompleteBadge } from "./DeliveryBadges";
import { RecordJourney, RecordMilestones } from "./RecordJourney";
import { RecordName } from "./RecordName";
import { RECORD_ARTIFACTS_SHOWN, RecordArtifacts, RecordUndoNotice } from "./RecordArtifacts";
import { RecordEnrichments } from "./RecordEnrichments";
import { RecordOsduView } from "./RecordOsduView";
import { RecordParentChips } from "./RecordParentChips";
import { readableInOsdu, wroteToOsdu } from "./recordTarget";
import { settle } from "./answers";
import { RecordRenderTab, type RenderResults } from "./RecordRenderTab";
import { RecordSituation } from "./RecordSituation";
import { removalApi, removedKeyOf } from "../../api/removals";
import { stranded } from "./strandedRecord";
import { RecordSourceTab } from "./RecordSourceTab";
import { RedeliverDialog } from "./RedeliverDialog";
import { ReleaseDialog } from "./ReleaseDialog";
import { RemovalDialog } from "./RemovalDialog";
import { removalQueuedText } from "./removalQueued";
import { useRecordOsduRead } from "./useRecordOsduRead";
import { useRunStarted } from "./runStarted";
import { shortId } from "./idTail";

/**
 * The record page's tabs, one question each: what happened to it, where it came from, what the mapping makes of it
 * (and whether OSDU holds that), what OSDU holds, and what its deliveries created there beside it. `?tab=` opens the page
 * on one of them, and `?tab=osdu` also reads the record from OSDU.
 */
const RECORD_TABS = ["timeline", "source", "render", "osdu", "enrichments", "artifacts"] as const;
type RecordTab = (typeof RECORD_TABS)[number];

/** The tabs the page's earlier tabs went by, and the tab each now lands on, so an old link still lands somewhere. */
const EARLIER_TABS = new Map<string, RecordTab>([
  ["history", "timeline"],
  ["activity", "timeline"],
  ["document", "render"],
  ["compare", "render"],
  ["context", "render"],
  // The records waiting for this one are a line of the header's situation, on every tab.
  ["references", "timeline"],
]);

/** The tab a `?tab=` names, or the one an earlier name of it went by; the timeline for anything else. */
function tabFromParam(value: string | null): RecordTab {
  if (value === null) {
    return "timeline";
  }

  return (RECORD_TABS as readonly string[]).includes(value) ? value as RecordTab : EARLIER_TABS.get(value) ?? "timeline";
}

/**
 * One record of the ledger, top down: who it is and where it stands (the header: identity, custody state, the
 * situation its state calls for, and the operations on it), how far it has come (the milestones), and the evidence
 * behind each answer, one tab per question.
 */
export default function DeliveryRecordPage() {
  const { flowId, key } = useParams<{ flowId: string; key: string }>();
  if (!flowId || !key) {
    return <Navigate to="/delivery" replace />;
  }

  return <DeliveryRecordContent flowId={flowId} deliveryKey={key} />;
}

/** One flow's record: the same source row read by another flow is that flow's record, with a page of its own. */
function DeliveryRecordContent({ flowId, deliveryKey }: DeliveryRecordRef) {
  const queryClient = useQueryClient();
  const [confirm, setConfirm] = useState<"send-now" | null>(null);
  const [redeliverOpen, setRedeliverOpen] = useState(false);
  const [adoptOpen, setAdoptOpen] = useState(false);
  const [removeOpen, setRemoveOpen] = useState(false);
  // What the removal dialog opens on: removing the record, lifting its restriction as the restriction's line asks, or leaving it
  // in OSDU as the line of a removal OSDU refused asks.
  const [removeOpensOn, setRemoveOpensOn] = useState<"remove" | "lift" | "leave">("remove");
  // A render of the record from its current source row, with a read of what OSDU holds beside it, shown on the Render
  // tab where it was asked for; kept here so it is still there after a look at another tab.
  const [renderResults, setRenderResults] = useState<RenderResults | null>(null);
  const ref = useMemo<DeliveryRecordRef>(() => ({ flowId, deliveryKey }), [flowId, deliveryKey]);
  const { hasScope } = useAuth();
  const canOperate = hasScope("operate");
  const [searchParams] = useSearchParams();
  const askedTab = searchParams.get("tab");
  const [tab, setTab] = useState<RecordTab>(tabFromParam(askedTab));

  const query = useQuery({
    queryKey: ["delivery", "record", flowId, deliveryKey],
    queryFn: () => deliveryApi.record(ref),
    refetchInterval: (q) => {
      const status = q.state.data?.record.status;
      return status === "pending" || status === "delivering" || status === "waiting" ? 3000 : 15000;
    },
  });
  const attempts = useQuery({
    queryKey: ["delivery", "record", flowId, deliveryKey, "attempts"],
    queryFn: () => deliveryApi.attempts(ref, 200),
    refetchInterval: 10000,
  });
  const activities = useQuery({
    queryKey: ["delivery", "record", flowId, deliveryKey, "activities"],
    queryFn: () => deliveryApi.recordActivities(ref, 200),
    refetchInterval: 10000,
  });
  // The record's row through its ingestion table: its arrival and every change of it, each with the runs that made it.
  // A plan that records a change moves it, so it is read again with the record's history, if less often: the runs
  // behind a change are past runs, and one change is one read of the catalog.
  const chain = useQuery({
    queryKey: ["delivery", "record", flowId, deliveryKey, "chain"],
    queryFn: () => deliveryApi.recordChain(ref),
    refetchInterval: 30000,
  });
  // What the record's deliveries created in OSDU: its own tab, and the header's line while an undo still has some to take.
  const artifacts = useQuery({
    queryKey: ["delivery", "record", flowId, deliveryKey, "artifacts"],
    queryFn: () => artifactApi.recordArtifacts(ref, RECORD_ARTIFACTS_SHOWN),
    refetchInterval: 15000,
  });
  // What the mapping's enrichments added to the record, read from its ledger row: its own tab, shown when there are any.
  // A tab is named for the question it answers and carries no count; the tab's own summary line counts what it holds.
  const enrichments = useQuery({
    queryKey: ["delivery", "record", flowId, deliveryKey, "enrichments"],
    queryFn: () => artifactApi.recordEnrichments(ref),
    refetchInterval: 15000,
  });
  useTabTitle(query.data ? (query.data.record.label ?? query.data.record.sourceKey) : undefined);

  // A link to the Enrichments tab of a record its mapping adds nothing to opens on the Timeline: the tab is not shown.
  const shownTab: RecordTab = tab === "enrichments" && enrichments.data?.length === 0 ? "timeline" : tab;

  const refresh = useCallback(() => void queryClient.invalidateQueries({ queryKey: ["delivery"] }), [queryClient]);

  const fail = (error: unknown) => toast.error(isApiError(error) ? error.detail ?? error.title : String(error));
  // A run an action on the record queues opens its live trace here, under the record's name; the page stays, and reads the
  // record again as the run lands.
  const runStarted = useRunStarted();
  const recordName = query.data?.record.label ?? query.data?.record.sourceKey ?? deliveryKey;

  const verify = useMutation({
    mutationFn: () => deliveryApi.verify(ref),
    onSuccess: (accepted) => {
      runStarted({ message: "Verify run queued.", runId: accepted.runId, title: `Verify · ${recordName}` });
      refresh();
    },
    onError: fail,
  });
  // A sync reads the record's row from its ingestion table and consolidates the ledger with it; it sends nothing.
  const sync = useMutation({
    mutationFn: () => deliveryApi.syncRecord(ref),
    onSuccess: (accepted) => {
      runStarted({ message: "Timeline sync queued.", runId: accepted.runId, title: `Sync timeline · ${recordName}` });
      refresh();
    },
    onError: fail,
  });
  const release = useMutation({
    mutationFn: () => deliveryApi.release(ref),
    onSuccess: (result) => {
      setConfirm(null);
      toast.success(result.released > 0 ? "Record released." : "Nothing to release.");
      refresh();
    },
    onError: (error) => { setConfirm(null); fail(error); },
  });
  // Taking over the record OSDU already holds at the id this record's key makes: the record claims it, and the next run
  // (queued now when asked) writes this row there.
  const adopt = useMutation({
    mutationFn: (run: boolean) => deliveryApi.adopt(ref, run),
    onSuccess: (result) => {
      setAdoptOpen(false);
      runStarted({
        message: result.runId ? "Adoption asked: a deliver run takes the record over now." : "Adoption asked: the flow's next run takes the record over.",
        runId: result.runId,
        title: `Adopt · ${recordName}`,
      });
      refresh();
    },
    onError: (error) => { setAdoptOpen(false); fail(error); },
  });
  // Lifting the ledger's deletion of the record's key, which a removal flow found its source no longer holds: a record taken
  // out is delivered again at once by a deliver run scoped to it; one not taken out yet stays as it is.
  const lift = useMutation({
    mutationFn: () => removalApi.liftRecord(flowId, deliveryKey, true),
    onSuccess: (result) => {
      runStarted({
        message: result.runId ? "Removal lifted: a deliver run delivers the record again now." : "Removal lifted.",
        runId: result.runId,
        title: `Deliver again · ${recordName}`,
      });
      if (result.marksKept) {
        toast.warning(`Removal lifted, but ${result.marksKept}`);
      }
      refresh();
    },
    onError: fail,
  });
  // A read of the record from OSDU, shown on the OSDU tab and kept here so it is still there after a look at another
  // tab. A page opened with ?tab=osdu reads it once, as soon as the record is known to have an id its flow wrote to.
  const readable = query.data !== undefined && readableInOsdu(query.data.record) && canOperate;
  const osdu = useRecordOsduRead(ref, { readable, readAtOnce: askedTab === "osdu" });
  // Where the record came from: its rows as the ingestion tables hold them now, read with the flow's own connection, with
  // the origin file and row the ledger records against every delivered version. The Source tab shows the answer, or why
  // there is none.
  const readSource = useMutation({ mutationFn: () => deliveryApi.readSource(ref) });
  // What the mapping makes of the record now: rendered from its current source row, and, when OSDU may hold the record,
  // read from OSDU through its flow's route to set beside it, both at once. Neither sends nor writes anything; each says
  // what it found, or why it found nothing.
  const render = useMutation({
    mutationFn: async (readOsdu: boolean): Promise<RenderResults> => {
      const [preview, read] = await Promise.all([
        settle(deliveryApi.previewRecord(ref)),
        readOsdu ? settle(deliveryApi.read(ref)) : Promise.resolve(null),
      ]);
      return { preview, read, renderedUtc: new Date().toISOString() };
    },
    onSuccess: setRenderResults,
    onError: fail,
  });
  if (query.isError) {
    // A record deleted from the ledger after it was removed from OSDU: the line the ledger keeps of it says who and when.
    if (isApiError(query.error) && query.error.status === 404 && query.error.title === "Deleted from the ledger") {
      return (
        <Page data-testid="page-delivery-record">
          <EmptyState
            icon={<Eraser />}
            title="Deleted from the ledger"
            description={query.error.detail ?? undefined}
            data-testid="record-purged"
          />
        </Page>
      );
    }

    return (
      <Page data-testid="page-delivery-record">
        {isApiError(query.error) ? <CorrelationError error={query.error} /> : <p className="text-[13px] text-destructive">{String(query.error)}</p>}
      </Page>
    );
  }

  const detail = query.data;
  if (detail === undefined) {
    return (
      <Page data-testid="page-delivery-record">
        <Skeleton className="h-28 w-full rounded-lg" />
        <Skeleton className="h-16 w-full rounded-lg" />
        <Skeleton className="h-80 w-full rounded-lg" />
      </Page>
    );
  }

  const record = detail.record;
  const busy = verify.isPending || sync.isPending || release.isPending || adopt.isPending || osdu.pending || readSource.isPending
    || render.isPending;
  const canActOnTarget = wroteToOsdu(record);
  // A record whose access in OSDU is restricted is sent by nothing until the restriction is lifted.
  const restricted = record.restrictionId != null;
  // The record's ledger: the interface of its source and the partition it delivers to, which every view of it acts in.
  const flowScope: DeliveryFlowScope = { interfaceName: detail.interface ?? null, partition: detail.partition ?? null };
  const flowLabel = detail.flowName === null ? undefined : ledgerLabel(detail.flowName, { interfaceName: flowScope.interfaceName });

  return (
    <Page data-testid="page-delivery-record">
      <Card className="gap-2 rounded-lg p-3" data-testid="record-header">
        <div className="flex flex-wrap items-center gap-2">
          <h1 className="min-w-0 break-words text-lg font-semibold leading-7">{record.label ?? record.sourceKey}</h1>
          <ExplainPageButton />
          <RecordStatusBadge status={record.status} />
          {record.restrictionId != null && <RestrictedBadge asked={record.restrictedUtc == null} />}
          {record.incompleteRestrictionId != null && <RestrictedUntilCompleteBadge missing={record.incompleteMissing} />}
          {record.blocked && <BlockedBadge />}
          <div className="grow" />
          {/* Every action here is an operate action: a session without the operate scope reads the record without them. */}
          {canOperate && (
          <div className="flex flex-wrap items-center gap-2">
            <Button
              variant="outline"
              size="sm"
              onClick={() => sync.mutate()}
              disabled={busy || detail.pipelineId === null}
              title="Read the record's row from its ingestion table and consolidate the ledger with it: its arrival, a change the ledger never saw (planned by the next run), a row that is gone. Nothing is sent."
              data-testid="record-sync"
            >
              <RefreshCw />
              Sync timeline
            </Button>
            <Button
              variant="outline"
              size="sm"
              onClick={() => verify.mutate()}
              disabled={busy || !readableInOsdu(record)}
              title={record.status === "deleted"
                ? "Queue a verify run scoped to this record: checks that OSDU no longer holds it"
                : "Queue a verify run scoped to this record: compares what OSDU holds against the ledger"}
              data-testid="record-verify"
            >
              <ShieldCheck />
              Verify
            </Button>
            <Button
              variant="outline"
              size="sm"
              onClick={() => setRedeliverOpen(true)}
              disabled={busy || detail.pipelineId === null || restricted}
              title={restricted
                ? "Its access in OSDU is restricted: no run delivers it until the restriction is lifted"
                : "Bring the record up to date from its current source row, or send it again"}
              data-testid="record-redeliver"
            >
              <RotateCcw />
              Redeliver
            </Button>
            {(record.blocked || stranded(record)) && (
              <Button
                variant="outline"
                size="sm"
                onClick={() => release.mutate()}
                disabled={busy || restricted}
                title={restricted
                  ? "Its access in OSDU is restricted: no release sends it until the restriction is lifted"
                  : "Let the record go again: a document it kept is sent as it is; otherwise the next run plans it from its row"}
                data-testid="record-release"
              >
                <Unlock />
                Release
              </Button>
            )}
            {record.adoptable && (
              <Button
                variant="outline"
                size="sm"
                onClick={() => setAdoptOpen(true)}
                disabled={busy}
                title="Take over the record OSDU already holds at the id this record's key makes, written by another system or another instance of the delivery: the next run claims it and writes this row there. To adopt many, use Adopt on the flow's Delivery tab or Issues tab"
                data-testid="record-adopt"
              >
                <Link2 />
                Adopt
              </Button>
            )}
            {record.status === "waiting" && (
              <Button variant="outline" size="sm" onClick={() => setConfirm("send-now")} disabled={busy} data-testid="record-send-now">
                <Send />
                Send without waiting
              </Button>
            )}
            <Button
              variant="destructive-outline"
              size="sm"
              onClick={() => {
                setRemoveOpensOn("remove");
                setRemoveOpen(true);
              }}
              // A record removed from OSDU already is still the dialog's: deleting it from the ledger starts there.
              disabled={busy || record.targetId === null || detail.pipelineId === null}
              title={record.status === "deleted" ? "Removed from OSDU: delete it from the ledger" : "Remove from OSDU, and from the ledger if you choose"}
              data-testid="record-delete"
            >
              <Trash2 />
              Remove
            </Button>
          </div>
          )}
        </div>
        <div className="flex flex-wrap items-center gap-1.5">
          {record.targetId && (
            <IdChip
              label="osdu"
              value={record.targetId}
              display={<RecordName id={record.targetId} className="max-w-[260px]" />}
              testId="record-target"
              copyTestId="copy-record-target"
            />
          )}
          <RecordParentChips
            record={record}
            parent={detail.parent}
            readBy={detail.readBy ?? []}
            explorerPartition={record.partition ?? detail.partition ?? null}
            canExplore={canOperate}
          />
          {detail.pipelineId && <IdChip label="flow" value={detail.pipelineId} display={flowLabel} to={flowLedgerRoute(detail.pipelineId, flowScope)} testId="record-pipeline-link" copyTestId="copy-record-pipeline" />}
          {(detail.record.partition ?? detail.partition) && (
            <IdChip label="partition" value={(detail.record.partition ?? detail.partition)!} testId="record-partition" copyTestId="copy-record-partition" />
          )}
          {record.lastSubmissionId && <IdChip label="submission" value={record.lastSubmissionId} display={shortId(record.lastSubmissionId)} to={`/delivery/submissions/${record.lastSubmissionId}`} testId="record-submission-link" copyTestId="copy-record-submission" />}
        </div>
        <RecordSituation
          record={record}
          waitsOn={detail.waitsOn}
          waitedOnBy={detail.waitedOnBy ?? []}
          removedKey={removedKeyOf(detail.removedKey)}
          onLift={canOperate ? () => lift.mutate() : undefined}
          lifting={lift.isPending}
          restriction={detail.restriction}
          onLiftRestriction={canOperate && detail.pipelineId !== null
            ? () => {
              setRemoveOpensOn("lift");
              setRemoveOpen(true);
            }
            : undefined}
          onLeaveInOsdu={canOperate && detail.pipelineId !== null
            ? () => {
              setRemoveOpensOn("leave");
              setRemoveOpen(true);
            }
            : undefined}
          restrictedUntilComplete={detail.restrictedUntilComplete}
          missingHref={detail.pipelineId !== null && detail.restrictedUntilComplete?.group
            ? flowLedgerRoute(detail.pipelineId, flowScope, { tab: "records", missing: detail.restrictedUntilComplete.group })
            : undefined}
        />
        <RecordUndoNotice artifacts={artifacts.data} onOpen={() => setTab("artifacts")} />
      </Card>

      <RecordMilestones record={record} attempts={attempts.data} chain={chain.data} />

      <Tabs value={shownTab} onValueChange={(next) => setTab(tabFromParam(next))}>
        <TabsList data-testid="record-tabs">
          <TabsTrigger value="timeline" data-testid="record-tab-timeline">Timeline</TabsTrigger>
          <TabsTrigger value="source" data-testid="record-tab-source">Source</TabsTrigger>
          <TabsTrigger value="render" data-testid="record-tab-render">Render</TabsTrigger>
          <TabsTrigger value="osdu" data-testid="record-tab-osdu">OSDU</TabsTrigger>
          {(enrichments.data?.length ?? 0) > 0 && (
            <TabsTrigger value="enrichments" data-testid="record-tab-enrichments">Enrichments</TabsTrigger>
          )}
          <TabsTrigger value="artifacts" data-testid="record-tab-artifacts">Artifacts</TabsTrigger>
        </TabsList>
        <TabsContent value="timeline">
          <RecordJourney record={record} attempts={attempts.data} activities={activities.data} chain={chain.data} />
        </TabsContent>
        <TabsContent value="source">
          <RecordSourceTab
            record={record}
            keyColumns={detail.keyColumns ?? null}
            canRead={detail.pipelineId !== null && !busy}
            reading={readSource.isPending}
            onRead={() => readSource.mutate()}
            answer={readSource.isIdle || readSource.isPending ? null : { rows: readSource.data ?? null, error: readSource.error ?? undefined }}
          />
        </TabsContent>
        <TabsContent value="render">
          <RecordRenderTab
            record={record}
            canOperate={canOperate}
            canRender={detail.pipelineId !== null && !busy}
            rendering={render.isPending}
            onRender={() => render.mutate(canActOnTarget)}
            results={renderResults}
          />
        </TabsContent>
        <TabsContent value="osdu">
          <RecordOsduView
            record={record}
            deliveryRef={ref}
            pipelineId={detail.pipelineId}
            flowScope={flowScope}
            canOperate={canOperate}
            disabled={busy}
            osdu={osdu}
            popout
          />
        </TabsContent>
        <TabsContent value="enrichments">
          <RecordEnrichments query={enrichments} />
        </TabsContent>
        <TabsContent value="artifacts">
          <RecordArtifacts query={artifacts} />
        </TabsContent>
      </Tabs>

      <ConfirmDialog
        open={confirm === "send-now"}
        title="Send without waiting"
        message="Send this record on its next claim as it is, without waiting for the record it refers to. Until that record lands, the reference points at nothing, and a route that checks references can refuse it. The release is recorded under your name."
        confirmLabel="Send without waiting"
        busy={release.isPending}
        onConfirm={() => release.mutate()}
        onClose={() => setConfirm(null)}
      />
      {record.adoptable && (
        <ReleaseDialog
          open={adoptOpen}
          title="Adopt the record OSDU holds"
          message={`OSDU already holds a record at ${record.occupiedTargetId ?? "the id this record's key makes"}${record.occupiedTargetVersion == null ? "" : ` (version ${record.occupiedTargetVersion} when the record was held)`}, and no ledger claimed it. Adopting links this record to it: the flow's next run makes the id from the record's key, takes over the record OSDU holds there at the version it holds then, and writes this row there as an update of it. If OSDU holds nothing there by then, the row is delivered as a new record. The adoption is recorded under your name.`}
          confirmLabel="Adopt"
          busy={adopt.isPending}
          testId="record-adopt-dialog"
          onConfirm={(run) => adopt.mutate(run)}
          onClose={() => setAdoptOpen(false)}
        />
      )}
      {detail.pipelineId !== null && redeliverOpen && (
        <RedeliverDialog
          open
          onClose={() => setRedeliverOpen(false)}
          pipelineId={detail.pipelineId}
          flowId={ref.flowId}
          flowScope={flowScope}
          flowName={ledgerLabel(detail.flowName ?? "this flow", flowScope)}
          selection={{ kind: "keys", keys: [deliveryKey] }}
          singleLabel={record.label ?? record.sourceKey}
          startMode={record.status === "delivered" ? "uptodate" : "again"}
          onDone={(outcome) => {
            const what = outcome.mode === "uptodate" ? "Bringing the record up to date" : "Sending the record again";
            runStarted({
              message: outcome.runId ? `${what}: a deliver run is queued.` : `${what} is asked of the flow's next run.`,
              runId: outcome.runId,
              title: `Redeliver · ${recordName}`,
            });
            refresh();
          }}
        />
      )}
      {detail.pipelineId !== null && (
        <RemovalDialog
          open={removeOpen}
          onClose={() => setRemoveOpen(false)}
          pipelineId={detail.pipelineId}
          flowScope={flowScope}
          flowName={ledgerLabel(detail.flowName ?? "this flow", flowScope)}
          selection={{ kind: "keys", keys: [deliveryKey] }}
          singleLabel={record.label ?? record.sourceKey}
          // A restricted record is never deleted from the ledger, so one removed from OSDU opens on the choices that act on it.
          alreadyRemoved={record.status === "deleted" && record.restrictionId == null}
          opensOnLift={removeOpensOn === "lift"}
          opensOnLeave={removeOpensOn === "leave"}
          onPurged={(result) => {
            toast.success(result.summary);
            refresh();
          }}
          onLeft={(result) => {
            toast.success(result.summary);
            refresh();
          }}
          onQueued={(accepted) => {
            // A remove run of the flow: the record's own reads poll, so its state moves once the run has removed it.
            runStarted({ message: removalQueuedText(accepted, false), runId: accepted.runId, title: `Remove · ${recordName}` });
            refresh();
          }}
        />
      )}
    </Page>
  );
}
