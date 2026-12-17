import { useCallback, useState, useSyncExternalStore, type ReactNode } from "react";
import { Link as RouterLink } from "react-router-dom";
import {
  Archive, Ban, CircleAlert, Hourglass, KeyRound, Loader2, Lock, LockOpen, RotateCcw, Send, ShieldAlert, Trash2, Undo2, type LucideIcon,
} from "lucide-react";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { HoverCard, HoverCardContent, HoverCardTrigger } from "@/components/ui/hover-card";
import { cn } from "@/lib/utils";
import { CopyButton } from "@/components/CopyButton";
import { ExplainMark } from "@/components/ExplainTip";
import { RelativeTime } from "@/components/RelativeTime";
import { TruncatedText } from "@/components/TruncatedText";
import type { DeliveryRecord, DeliveryRecordIncomplete, DeliveryRecordLink, DeliveryRecordRestriction } from "../../api/delivery";
import type { RemovedKey } from "../../api/removals";
import { aclText } from "./accessRestrictionText";
import { IssueMessage, IssueSummary } from "./IssueMessage";
import { outcomeVisual, removalWhy } from "./removals/removalFormat";
import { shortId } from "./idTail";
import { stranded } from "./strandedRecord";
import { hasPassed } from "./utcInstant";

type Tone = "destructive" | "warning" | "info" | "muted";

const TONE: Record<Tone, string> = {
  destructive: "",
  warning: "border-warning/40 text-warning *:data-[slot=alert-description]:text-warning/90",
  info: "border-info/40 *:data-[slot=alert-description]:text-foreground [&>svg]:text-info",
  muted: "*:data-[slot=alert-description]:text-muted-foreground [&>svg]:text-muted-foreground",
};

function Line({ tone, icon: Icon, spin = false, testId, children }: { tone: Tone; icon: LucideIcon; spin?: boolean; testId: string; children: ReactNode }) {
  return (
    <Alert variant={tone === "destructive" ? "destructive" : "default"} className={cn("py-2", TONE[tone])} data-testid={testId}>
      <Icon className={spin ? "animate-spin" : undefined} />
      {/* One block for the whole line: the description lays its children out as rows, which would put every
          clipped value and time of the sentence on a row of its own. The block takes the line's width, so a value
          clipped to one line (an error's reason) ends at the line's edge rather than past it. */}
      <AlertDescription className="text-[13px]"><div className="w-full min-w-0 break-words">{children}</div></AlertDescription>
    </Alert>
  );
}

/** A link to another record's page, named as the ledger names the record, with its flow on hover. */
export function RecordLink({ link, testId }: { link: DeliveryRecordLink; testId?: string }) {
  const flow = link.flowName === null ? undefined : link.interface ? `${link.flowName} / ${link.interface}` : link.flowName;
  return (
    <RouterLink to={`/delivery/records/${link.flowId}/${link.deliveryKey}`} className="text-primary hover:underline" title={flow} data-testid={testId}>
      {link.label ?? link.sourceKey}
    </RouterLink>
  );
}

/**
 * Whether an instant has passed, kept current while the page stays open: a lease that runs out while the operator is
 * looking at the record turns into the "ran out" line without a reload. The clock is read in an effect, never in
 * render, so a render is the same whenever it happens.
 */
function useHasPassed(instantUtc: string | null): boolean {
  const subscribe = useCallback((onChange: () => void) => {
    const timer = window.setInterval(onChange, 15_000);
    return () => window.clearInterval(timer);
  }, []);
  return useSyncExternalStore(subscribe, () => hasPassed(instantUtc, Date.now()));
}

/**
 * The ledger's deletion of the record's key, when a removal flow found its source no longer holds it
 * (osdu/docs/reference/flow/removal.md): taken out, left in OSDU, about to be taken out, or waiting for an operator's approval,
 * with who found it and as of when (the whole of why on hover), and the way to lift it: a record taken out is delivered again
 * under its id. A deletion a try left pending says what that try came to, so a removal OSDU refused, or one that keeps failing,
 * never reads as about to happen; a refused one offers leaving the record in OSDU, which settles it.
 */
function RemovalLine({ removedKey, onLift, lifting, onLeave }: { removedKey: RemovedKey; onLift?: () => void; lifting: boolean; onLeave?: () => void }) {
  const who = `removal flow ${removedKey.removalFlow} (${removedKey.entry})`;
  const why = removedKey.reason === "listed" ? "its source listed the key as removed" : "its source's keys no longer held it";
  const done = removedKey.state === "removed";
  const held = removedKey.state === "awaiting-approval";
  const left = done && removedKey.outcome === "left";
  const pending = !done && !held;
  const refused = pending && removedKey.outcome === "refused";
  // A try that left the deletion pending for another reason: other records name it, another ledger holds it, a worker held it,
  // or the call failed. The next run tries again; what it came to is said, not a promise of what the next run does.
  const retried = pending && !refused && removedKey.outcome !== undefined && removedKey.tries > 0;
  const leaveAction = refused && onLeave !== undefined
    ? (
      <Button variant="outline" size="xs" className="ml-2 align-middle" onClick={onLeave} data-testid="record-removal-leave">
        <Archive />
        Leave in OSDU
      </Button>
    )
    : null;
  const action = onLift === undefined
    ? null
    : (
      <Button
        variant="outline"
        size="xs"
        className="ml-2 align-middle"
        onClick={onLift}
        disabled={lifting}
        title={done
          ? "Stop keeping the key out and deliver the record again under its id now. While the source still lacks the key, the removal flow's next run removes it again."
          : "Stop keeping the key out: the record stays in OSDU. While the source still lacks the key, the removal flow's next run finds it removed again."}
        data-testid="record-removal-lift"
      >
        {lifting ? <Loader2 className="animate-spin" /> : <RotateCcw />}
        {done ? "Deliver again" : "Lift removal"}
      </Button>
    );
  const tries = `${removedKey.tries} ${removedKey.tries === 1 ? "try" : "tries"}`;
  return (
    <Line
      key="removal"
      tone={done ? "muted" : "warning"}
      icon={left ? Archive : done ? Trash2 : held ? ShieldAlert : refused ? Lock : Hourglass}
      testId="record-removal"
    >
      <span>
        {left
          ? <>{`Found removed by ${who}: ${why} `}<RelativeTime value={removedKey.removedUtc} />{". Left in OSDU as it is, with nothing asked of OSDU: the key is kept out, and a row of it newer than that is delivered again."}</>
          : done
            ? <>{`Removed by ${who}: ${why} `}<RelativeTime value={removedKey.removedUtc} />{". A row of the key newer than that is delivered again."}</>
            : held
              ? <>{`Found removed by ${who}: ${why} `}<RelativeTime value={removedKey.removedUtc} />{", with more keys than its guard allows, so nothing is done until an operator approves them on its Removals tab."}</>
              : refused
                ? <>{`Found removed by ${who}: ${why} `}<RelativeTime value={removedKey.removedUtc} />{`. OSDU refused its removal (${tries}): the flow's credentials are no owner of the record, so it stays in OSDU and every run of the removal asks again. Leave it in OSDU to settle it here.`}</>
                : retried
                  ? <>{`Found removed by ${who}: ${why} `}<RelativeTime value={removedKey.removedUtc} />{`. Not taken out yet: ${outcomeVisual(removedKey.outcome!).label.toLowerCase()} after ${tries}${removedKey.detail === undefined ? "" : ` (${removedKey.detail})`}. The removal's next run tries again.`}</>
                  : <>{`Found removed by ${who}: ${why} `}<RelativeTime value={removedKey.removedUtc} />{". Its next run takes the record out of OSDU; no row of the key older than that is delivered."}</>}
      </span>
      <ExplainMark title="Why removed" text={removalWhy(removedKey)} testId="record-removal-why" />
      {leaveAction}
      {action}
    </Line>
  );
}

/**
 * The access restriction the record carries (osdu/docs/reference/concepts/access-restriction.md): under which registered
 * restriction, readable by whom, since when, or asked and not answered yet, what that keeps from the record, and the way to
 * lift it, with the access lifting gives back on hover.
 */
function RestrictionLine({ restriction, onLift }: { restriction: DeliveryRecordRestriction; onLift?: () => void }) {
  const name = restriction.name ?? `restriction #${restriction.restrictionId}, no longer registered`;
  const groups = restriction.viewers !== null && restriction.owners !== null ? aclText(restriction.viewers, restriction.owners) : null;
  const beside = restriction.beside?.length ?? 0;
  const besideText = beside === 0
    ? ""
    : ` The ${beside === 1 ? "record" : `${beside.toLocaleString()} records`} its enrichments add beside it ${beside === 1 ? "is" : "are"} restricted with it and given back the access each had: ${restriction.beside!.join(", ")}.`;
  const former = restriction.formerViewers !== null && restriction.formerOwners !== null
    ? `Lifting the restriction writes back the access the record had: ${aclText(restriction.formerViewers, restriction.formerOwners)}.${besideText} No new version is written; the record then follows its source again.`
    : "The ledger keeps no access the record had before, so lifting the restriction cannot give it back: set the record's ACL in OSDU, then lift it.";
  const asked = restriction.restrictedUtc === null;
  return (
    <Line tone={asked ? "warning" : "muted"} icon={Lock} testId="record-restriction">
      {asked
        ? (
          <span>
            {`Restricting its access under ${name} was asked, and OSDU's answer is not known. No run delivers it meanwhile; ask again to finish (Remove, Restrict access), or lift the restriction.`}
          </span>
        )
        : (
          <span>
            {`Restricted by an operator under ${name} since `}
            <RelativeTime value={restriction.restrictedUtc} />
            {groups !== null
              ? `: readable in OSDU only by ${groups}${beside === 0 ? "" : `, with the ${beside === 1 ? "record" : `${beside.toLocaleString()} records`} its enrichments add beside it`}. `
              : ". "}
            No run delivers it, no release sends it and the ledger keeps it until the restriction is lifted.
          </span>
        )}
      <ExplainMark title="What lifting gives back" text={former} testId="record-restriction-former" />
      {onLift !== undefined && (
        <Button variant="outline" size="xs" className="ml-2 align-middle" onClick={onLift} data-testid="record-restriction-lift">
          <LockOpen />
          Lift the restriction
        </Button>
      )}
    </Line>
  );
}

/**
 * The access OSDU holds the record under while it is restricted until complete (osdu/docs/reference/flow/mapping-restricted-access.md):
 * under which registered restriction and since when, the first value it goes without, and the way to every record missing the
 * same. Who may read it, every missing value and how it gets its own access back are on hover, with a copy.
 */
function IncompleteLine({ incomplete, missingHref }: { incomplete: DeliveryRecordIncomplete; missingHref?: string }) {
  const name = incomplete.name ?? `restriction #${incomplete.restrictionId}, no longer registered`;
  const groups = incomplete.viewers !== null && incomplete.owners !== null ? aclText(incomplete.viewers, incomplete.owners) : null;
  const count = incomplete.missing.length;
  const first = incomplete.missing[0];
  const explained = [
    `OSDU holds the record ${groups !== null ? `readable only by ${groups}` : `under access restriction ${name}`}, because ${count === 1 ? "a value" : `${count.toLocaleString()} values`} its mapping marks $restrictWhenMissing ${count === 1 ? "is" : "are"} missing from the document it holds:`,
    ...incomplete.missing.map((value) => `- ${value}`),
    "Every run plans it as any other. Once its source gives every such value, the next delivery writes it with the access its mapping gives, and the records its enrichments add with it; nothing needs releasing.",
  ].join("\n");
  return (
    <Line tone="warning" icon={Lock} testId="record-restricted-until-complete">
      <span>
        {`Restricted until complete under ${name} since `}
        <RelativeTime value={incomplete.sinceUtc} />
        {first !== undefined ? `: ${first}${count > 1 ? `, and ${(count - 1).toLocaleString()} more` : ""}.` : "."}
      </span>
      <ExplainMark title="What it waits for" text={explained} testId="record-restricted-until-complete-why" />
      {missingHref !== undefined && (
        <RouterLink to={missingHref} className="ml-2 text-[12px] underline-offset-2 hover:underline" data-testid="record-restricted-until-complete-same">
          Every record missing the same
        </RouterLink>
      )}
    </Line>
  );
}

/** When the record was held or failed, by the tries made for its pending work: after them, or before any. */
function afterTries(count: number): string {
  return count === 0 ? "before any try" : `after ${count} ${count === 1 ? "try" : "tries"}`;
}

/**
 * A held or failed record's error as its line says it: the property it names and how far through a list it reaches, over
 * what it says of it on one line (an error naming no property, on two). The whole of it is on hover, each reason under
 * its property and a `$coalesce`'s alternatives as a numbered list, with a copy of the text.
 */
function ErrorSummary({ text, testId }: { text: string; testId: string }) {
  return (
    <HoverCard openDelay={350} closeDelay={150}>
      <HoverCardTrigger asChild>
        <div className="mt-1 min-w-0 cursor-default" tabIndex={0} data-testid={testId}>
          <IssueSummary text={text} />
        </div>
      </HoverCardTrigger>
      <HoverCardContent side="bottom" align="start" className="w-[min(44rem,90vw)] p-3" data-testid={`${testId}-tip`}>
        <div className="mb-1.5 flex items-start justify-between gap-2">
          <span className="text-[11px] font-medium uppercase tracking-wider text-muted-foreground">The error</span>
          <CopyButton iconOnly label="Copy the error" text={text} testId={`${testId}-copy`} />
        </div>
        <IssueMessage text={text} />
      </HoverCardContent>
    </HoverCard>
  );
}

/** What is waiting to go: the metadata, the payload, or both. */
function pendingWhat(record: DeliveryRecord): string {
  return record.pendingMetadata && record.pendingPayload ? "metadata and payload" : record.pendingPayload ? "payload" : "metadata";
}

function NextTry({ record }: { record: DeliveryRecord }) {
  return record.nextAttemptUtc === null ? null : <span>{" Next try "}<RelativeTime value={record.nextAttemptUtc} />.</span>;
}

/**
 * The steps of the waiting delivery an earlier try completed (a file uploaded, a dataset registered) before it stopped,
 * which the next try resumes after rather than doing again; what each returned is on hover.
 */
function StepsDone({ record }: { record: DeliveryRecord }) {
  const steps = record.pendingSteps === null ? [] : Object.keys(record.pendingSteps);
  if (steps.length === 0) {
    return null;
  }

  return (
    <span title={JSON.stringify(record.pendingSteps, null, 2)} data-testid="record-steps-done">
      {" An earlier try completed "}
      <span className="font-mono">{steps.join(", ")}</span>
      {"; the next try resumes after them."}
    </span>
  );
}

/** The most records waiting for this one the record's page is given (the control plane's `MaxWaitersShown`). */
const MAX_WAITERS_SHOWN = 50;

/** How many of the records waiting for this one the line names before it offers the rest. */
const WAITERS_NAMED = 5;

/**
 * The records whose waiting document refers to this one: what this record's state costs beyond itself. A record that
 * failed, is held or is blocked keeps them waiting, so the line warns then. The first few are named, the rest one click
 * away, each a link to its own page with its flow on hover.
 */
function Waiters({ record, waiters }: { record: DeliveryRecord; waiters: DeliveryRecordLink[] }) {
  const [all, setAll] = useState(false);
  const named = all ? waiters : waiters.slice(0, WAITERS_NAMED);
  const stuck = record.blocked || record.status === "failed" || record.status === "held";
  const count = waiters.length >= MAX_WAITERS_SHOWN
    ? `${MAX_WAITERS_SHOWN} or more records wait`
    : waiters.length === 1 ? "1 record waits" : `${waiters.length} records wait`;
  return (
    <Line tone={stuck ? "warning" : "info"} icon={Hourglass} testId="record-waited-on-by">
      {record.status === "delivered" ? `${count} for this one still: ` : `${count} for this one to be delivered: `}
      {named.map((waiter, i) => (
        <span key={`${waiter.flowId}:${waiter.deliveryKey}`}>
          {i > 0 && ", "}
          <RecordLink link={waiter} testId="record-waiter-link" />
        </span>
      ))}
      {waiters.length > named.length
        ? (
          // Kept on one line: the button is a box of its own, and the full stop after it wrapped alone.
          <span className="whitespace-nowrap">
            {" and "}
            <Button variant="link" className="h-auto p-0 text-[13px]" onClick={() => setAll(true)} data-testid="record-waiters-more">
              {`${waiters.length - named.length} more`}
            </Button>
            .
          </span>
        )
        : "."}
    </Line>
  );
}

/**
 * Where the record stands right now and why, said once, in the lines its state calls for and in no others: blocked,
 * held or failed with its error, waiting for another record, mid-delivery under a lease (or a lease that ran out), a
 * rendered document waiting to go (with the steps an earlier try of it completed), removed, and the records waiting for
 * this one. A delivered record with nothing wrong has no situation and gets no lines: the status pill and the milestones
 * say everything there is.
 */
export function RecordSituation({
  record, waitsOn, waitedOnBy, removedKey, onLift, lifting = false, onLeaveInOsdu, restriction, onLiftRestriction, restrictedUntilComplete, missingHref,
}: {
  record: DeliveryRecord;
  waitsOn: DeliveryRecordLink | null | undefined;
  /** The records whose waiting document refers to this one, the first `MAX_WAITERS_SHOWN`. */
  waitedOnBy: DeliveryRecordLink[];
  /** The ledger's deletion of the record's key, when a removal flow found its source no longer holds it. */
  removedKey?: RemovedKey;
  /** Lifts that deletion; absent where the reader cannot. */
  onLift?: () => void;
  lifting?: boolean;
  /** Opens leaving the record in OSDU, which a deletion OSDU refused offers; absent where the reader cannot. */
  onLeaveInOsdu?: () => void;
  /** The access restriction the record carries, while its access in OSDU is restricted. */
  restriction?: DeliveryRecordRestriction | null;
  /** Opens the lift of that restriction; absent where the reader cannot. */
  onLiftRestriction?: () => void;
  /** The access OSDU holds the record under while it is restricted until complete. */
  restrictedUntilComplete?: DeliveryRecordIncomplete | null;
  /** The flow's records listing narrowed to every record missing the same values; absent where none can be linked. */
  missingHref?: string;
}) {
  const leaseExpired = useHasPassed(record.leaseExpiresUtc);
  const lines: ReactNode[] = [];
  // A restriction keeps the record out of everything below, so it says so first.
  if (restriction != null) {
    lines.push(<RestrictionLine key="restriction" restriction={restriction} onLift={onLiftRestriction} />);
  }

  // Who may read the record in OSDU while values are missing comes next: it moves by itself once they arrive.
  if (restrictedUntilComplete != null) {
    lines.push(<IncompleteLine key="incomplete" incomplete={restrictedUntilComplete} missingHref={missingHref} />);
  }
  if (removedKey !== undefined) {
    lines.push(<RemovalLine key="removal" removedKey={removedKey} onLift={onLift} lifting={lifting} onLeave={onLeaveInOsdu} />);
  }

  // A held or failed record says it is blocked in the line that says why it is held, so one state takes one line.
  const heldOrFailed = record.status === "held" || record.status === "failed";
  if (record.blocked && !heldOrFailed) {
    lines.push(
      <Line key="blocked" tone="warning" icon={Ban} testId="record-blocked-note">
        Blocked: nothing is sent until its row changes or the record is released.
      </Line>,
    );
  }

  // Released and asked to be planned again from its row: nothing is wrong to show, only what comes next. The run that
  // plans it holds it again, sends it, or finds OSDU already holding it and settles it as delivered.
  const released = heldOrFailed && !record.blocked && !record.hasPendingDocument && record.planRequestedUtc !== null;

  switch (record.status) {
    case "held":
    case "failed":
      if (released) {
        lines.push(
          <Line key="released" tone="info" icon={Hourglass} testId="record-released">
            {"Asked to be planned again "}
            <RelativeTime value={record.planRequestedUtc} />
            {": the flow's next deliver run plans it from its ingestion row."}
            {record.lastError !== null && <ErrorSummary text={record.lastError} testId="record-error-summary" />}
          </Line>,
        );
        break;
      }

      if (stranded(record)) {
        lines.push(
          <Line key="stranded" tone="warning" icon={CircleAlert} testId="record-stranded">
            Nothing will move this record: it is not blocked, no run is asked to plan it, and it keeps no document to send.
            Release it, and the flow&apos;s next deliver run plans it from its ingestion row.
            {record.lastError !== null && <ErrorSummary text={record.lastError} testId="record-error-summary" />}
          </Line>,
        );
        break;
      }

      lines.push(
        <Line key="error" tone="destructive" icon={CircleAlert} testId="record-error">
          <span className="font-medium">{record.status === "held" ? "Held back" : "Failed"}</span>
          {` ${afterTries(record.attemptCount)}.`}
          <NextTry record={record} />
          {record.hasPendingDocument && (
            <span>
              {` The rendered ${pendingWhat(record)} waits`}
              {record.workBatch !== null && ` in work batch ${record.workBatch}`}
              {record.blocked ? "." : " for the next try."}
              <StepsDone record={record} />
            </span>
          )}
          {record.blocked && <span data-testid="record-blocked-note">{" Blocked: nothing is sent until its row changes or the record is released."}</span>}
          {record.lastError !== null && <ErrorSummary text={record.lastError} testId="record-error-summary" />}
        </Line>,
      );
      break;
    case "waiting":
      lines.push(
        <Line key="waiting" tone="info" icon={Hourglass} testId="record-waiting">
          <span>{record.lastError ?? `Waits for ${record.waitingFor ?? "a record it refers to"}.`}</span>
          {waitsOn && (
            <span>
              {" It goes out on its own once "}
              <RecordLink link={waitsOn} testId="record-waits-on-link" />
              {" is delivered."}
            </span>
          )}
          {record.planRequestedUtc !== null && <span>{" A plan last asked for it "}<RelativeTime value={record.planRequestedUtc} />.</span>}
        </Line>,
      );
      break;
    case "delivering":
      lines.push(
        leaseExpired
          ? (
            <Line key="lease" tone="warning" icon={KeyRound} testId="record-lease">
              {"The lease "}
              <TruncatedText text={record.leaseOwner ?? "a worker"} mono maxWidth={220} />
              {" held ran out "}
              <RelativeTime value={record.leaseExpiresUtc} />
              {": the worker stopped mid-delivery. The flow's next deliver run recovers the record and sends it."}
            </Line>
          )
          : (
            <Line key="lease" tone="info" icon={Loader2} spin testId="record-lease">
              {"Being delivered by "}
              <TruncatedText text={record.leaseOwner ?? "a worker"} mono maxWidth={220} />
              {record.leaseExpiresUtc !== null && <span>{"; the lease runs until "}<RelativeTime value={record.leaseExpiresUtc} /></span>}
              .
            </Line>
          ),
      );
      break;
    case "pending":
      lines.push(
        <Line key="pending" tone="info" icon={Send} testId="record-pending">
          {record.hasPendingDocument
            ? (
              <span>
                {`A rendered document (${pendingWhat(record)}) waits to be dispatched`}
                {record.workBatch !== null && ` in work batch ${record.workBatch}`}
                {record.lastSubmissionId !== null && <span>{" of submission "}<span className="font-mono" title={record.lastSubmissionId}>{shortId(record.lastSubmissionId)}</span></span>}
                .
              </span>
            )
            : "Pending: the flow's next deliver run renders the record from its source row and sends it."}
          <NextTry record={record} />
          {record.hasPendingDocument && <StepsDone record={record} />}
        </Line>,
      );
      break;
    case "delivered":
      // Asked to be planned again with nothing queued: a released reverted record, a redelivery, a sync that found its row
      // moved, a cache change. The next run plans it from its row.
      if (!record.hasPendingDocument && record.planRequestedUtc !== null) {
        lines.push(
          <Line key="asked" tone="info" icon={Hourglass} testId="record-asked">
            {"Asked to be planned again "}
            <RelativeTime value={record.planRequestedUtc} />
            {": the flow's next deliver run plans it from its ingestion row and sends what differs from what OSDU holds."}
          </Line>,
        );
      }

      if (record.hasPendingDocument) {
        lines.push(
          <Line key="newer" tone="info" icon={Send} testId="record-pending">
            {`A newer document (${pendingWhat(record)}) is rendered and waits to go`}
            {record.workBatch !== null && ` in work batch ${record.workBatch}`}
            .
            <NextTry record={record} />
            <StepsDone record={record} />
          </Line>,
        );
      }
      break;
    case "deleted":
      // A record a removal flow took out says so in its own line, with the way to deliver it again.
      if (removedKey?.state === "removed") {
        break;
      }

      // Removed while an operator's restriction holds it: nothing delivers it again until the restriction is lifted.
      if (restriction != null) {
        lines.push(
          <Line key="deleted" tone="muted" icon={Trash2} testId="record-deleted">
            Removed from OSDU while restricted by an operator: no run delivers it again until the restriction is lifted.
          </Line>,
        );
        break;
      }

      lines.push(
        <Line key="deleted" tone="muted" icon={Trash2} testId="record-deleted">
          {record.blocked
            ? "Removed from OSDU by a reversal: nothing of this flow's is there under its id. It stays removed until its row changes or the record is released."
            : record.planRequestedUtc !== null
              ? "Removed from OSDU: nothing of this flow's is there under its id. The flow's next run reads its row again and sends it; Redeliver sends it now."
              : "Removed from OSDU: nothing of this flow's is there under its id. The next run that reads its row sends it again; Redeliver sends it now."}
        </Line>,
      );
      break;
    case "reverted":
      lines.push(
        <Line key="reverted" tone="muted" icon={Undo2} testId="record-reverted">
          {`Reverted: an earlier version was written back${record.targetVersion !== null ? ` as version ${record.targetVersion}` : ""}, by a reversal or by restoring the previous version. `}
          A release plans it again from the current source; a changed source plans it on its own.
        </Line>,
      );
      break;
  }

  if (waitedOnBy.length > 0) {
    lines.push(<Waiters key="waiters" record={record} waiters={waitedOnBy} />);
  }

  if (record.status !== "delivering" && record.leaseOwner !== null) {
    lines.push(
      <Line key="stale-lease" tone="muted" icon={KeyRound} testId="record-lease">
        {"A lease is still recorded for "}
        <TruncatedText text={record.leaseOwner} mono maxWidth={220} />
        {record.leaseExpiresUtc !== null && <span>{leaseExpired ? ", which ran out " : ", which runs until "}<RelativeTime value={record.leaseExpiresUtc} /></span>}
        .
      </Line>,
    );
  }

  if (lines.length === 0) {
    return null;
  }

  return <div className="flex flex-col gap-2" data-testid="record-situation">{lines}</div>;
}
