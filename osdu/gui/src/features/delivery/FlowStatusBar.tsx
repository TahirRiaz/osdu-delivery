import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { AlertTriangle, Lock, ShieldAlert, ShieldCheck } from "lucide-react";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import { RelativeTime } from "@/components/RelativeTime";
import { RichTooltip } from "@/components/RichTooltip";
import { cn } from "@/lib/utils";
import type { DeliveryFlowStats } from "../../api/delivery";
import { percentOf, removalsRefused, removalsToApprove, removalVerdict, statusShares } from "./flowHealth";
import { restrictedExplanation, restrictedFigure } from "./recordAccess";
import { STATUS_LOOK } from "./statusLook";

/**
 * Where a flow's records stand, as one bar: the whole is every record the ledger holds for the flow, each segment a
 * status, drawn in the tone the record badges give it. The legend names the statuses that hold records, with their counts,
 * so a flow whose records are all delivered reads as one line rather than a row of zeros; the records whose access in OSDU
 * is restricted, which the Delivery page's card counts too, the removals that wait on a person, and drift since the last
 * verify sit beside them. The headline and the flow's actions ride on the first line.
 */
export function FlowStatusBar({ stats, actions, restrictedHref, removalsHref }: {
  stats: DeliveryFlowStats;
  actions: ReactNode;
  /** The Records tab narrowed to the restricted records, which the Restricted figure opens. */
  restrictedHref: string;
  /** The Deletions tab's removal runs, which the removals figure opens: what each removal found, and why it found nothing. */
  removalsHref: string;
}) {
  const parts = statusShares(stats).map((share) => ({ ...share, ...STATUS_LOOK[share.key] }));
  const shown = parts.filter((part) => part.count > 0);
  return (
    <div className="flex flex-col gap-2.5" data-testid="delivery-stats">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
        <div className="flex items-baseline gap-2">
          <span className="font-mono text-2xl font-semibold tabular-nums" data-testid="delivery-kpi-total">{stats.total.toLocaleString()}</span>
          <span className="text-[13px] text-muted-foreground">{stats.total === 1 ? "record" : "records"}</span>
          {stats.deliveredLast24h > 0 && (
            <span className="text-[12px] text-muted-foreground" data-testid="delivery-kpi-last24h">
              {`${stats.deliveredLast24h.toLocaleString()} delivered in the last 24h`}
            </span>
          )}
        </div>
        <div className="ml-auto flex flex-wrap items-center gap-2">{actions}</div>
      </div>

      {stats.total === 0
        ? <p className="text-[13px] text-muted-foreground">No records yet. A flow&apos;s records appear once its first submission has been planned.</p>
        : (
          <>
            <div className="flex h-2.5 w-full gap-0.5" role="img" aria-label={shown.map((part) => `${part.count} ${part.label}`).join(", ")} data-testid="delivery-status-bar">
              {shown.map((part) => (
                <Tooltip key={part.key}>
                  <TooltipTrigger asChild>
                    {/* A segment keeps a sliver of width however few records it holds, so a single failure is never invisible. */}
                    <span
                      className={cn("h-full min-w-1.5 first:rounded-l-full last:rounded-r-full", part.fill)}
                      style={{ flexGrow: part.count, flexBasis: 0 }}
                      data-testid={`delivery-status-segment-${part.key}`}
                    />
                  </TooltipTrigger>
                  <TooltipContent>
                    <span className="font-medium">{`${part.count.toLocaleString()} ${part.label}`}</span>
                    {` (${percentOf(part.count, stats.total)}). ${part.meaning}`}
                  </TooltipContent>
                </Tooltip>
              ))}
            </div>
            <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-[13px]" data-testid="delivery-status-legend">
              {shown.map((part) => {
                const Icon = part.icon;
                return (
                  <span key={part.key} className="inline-flex items-center gap-1.5" data-testid={`delivery-kpi-${part.key}`}>
                    <Icon className={cn("size-3.5", part.ink)} aria-hidden="true" />
                    <span className="font-mono tabular-nums">{part.count.toLocaleString()}</span>
                    <span className="text-muted-foreground">{part.label}</span>
                  </span>
                );
              })}
              <Restricted stats={stats} href={restrictedHref} />
              <Removals stats={stats} href={removalsHref} />
              <Refused stats={stats} href={removalsHref} />
              <Drift stats={stats} />
            </div>
          </>
        )}
    </div>
  );
}

/**
 * The removals that wait on a person, as the Delivery page's card says them, beside the held records: how many Approve removals
 * lets through (in the row of actions above), or that the source read no keys, which is checked rather than approved. It opens
 * the removal runs, which say what each found. Named only while something waits.
 */
function Removals({ stats, href }: { stats: DeliveryFlowStats; href: string }) {
  // The removals OSDU refused are a figure of their own beside this one, with their own action.
  const verdict = removalVerdict(stats.removals === undefined || stats.removals === null ? stats.removals : { ...stats.removals, refused: 0 });
  if (verdict === null) {
    return null;
  }

  const count = removalsToApprove(stats.removals);
  return (
    <RichTooltip title={verdict.headline} body={`${verdict.explanation} Click for the removal runs.`}>
      <Link
        to={href}
        className="inline-flex items-center gap-1.5 rounded-sm outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring/60"
        data-testid="delivery-kpi-removals"
      >
        <ShieldAlert className={cn("size-3.5", verdict.tone === "destructive" ? "text-destructive" : "text-warning")} aria-hidden="true" />
        {count > 0
          ? (
            <>
              <span className="font-mono tabular-nums">{count.toLocaleString()}</span>
              <span className="text-muted-foreground">{count === 1 ? "removal held" : "removals held"}</span>
            </>
          )
          : <span className="text-muted-foreground">source read no keys</span>}
      </Link>
    </RichTooltip>
  );
}

/**
 * The removals OSDU refused the flow's credentials, as no owner of the records, beside the removals held: they stay in OSDU and
 * every removal run tries them again, until Leave in OSDU (in the row of actions above) leaves them there. It opens the removal
 * runs. Named only while some wait.
 */
function Refused({ stats, href }: { stats: DeliveryFlowStats; href: string }) {
  const refused = removalsRefused(stats.removals);
  const verdict = refused > 0 ? removalVerdict({ awaiting: 0, refused }) : null;
  if (verdict === null) {
    return null;
  }

  return (
    <RichTooltip title={verdict.headline} body={`${verdict.explanation} Click for the removal runs.`}>
      <Link
        to={href}
        className="inline-flex items-center gap-1.5 rounded-sm outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring/60"
        data-testid="delivery-kpi-refused"
      >
        <Lock className="size-3.5 text-warning" aria-hidden="true" />
        <span className="font-mono tabular-nums">{refused.toLocaleString()}</span>
        <span className="text-muted-foreground">refused by OSDU</span>
      </Link>
    </RichTooltip>
  );
}

/**
 * The records whose access in OSDU is restricted, by an operator or until complete, each once, as the Delivery page's card
 * counts them. Each is counted under its status too, so the figure stands beside the statuses rather than among them, and
 * like them it is named only when it counts any. It opens the records on the Records tab.
 */
function Restricted({ stats, href }: { stats: DeliveryFlowStats; href: string }) {
  const figure = restrictedFigure(stats);
  if (figure.total === 0) {
    return null;
  }

  return (
    <RichTooltip title="Restricted" body={`${restrictedExplanation(figure)} Click to list them.`}>
      <Link
        to={href}
        className="inline-flex items-center gap-1.5 rounded-sm outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring/60"
        data-testid="delivery-kpi-restricted"
      >
        <Lock className="size-3.5 text-muted-foreground" aria-hidden="true" />
        <span className="font-mono tabular-nums">{figure.total.toLocaleString()}</span>
        <span className="text-muted-foreground">restricted</span>
      </Link>
    </RichTooltip>
  );
}

/** Drift since the last verify: a warning when there is any, a quiet line saying when it was last looked for when not. */
function Drift({ stats }: { stats: DeliveryFlowStats }) {
  if (stats.drifted > 0) {
    return (
      <span className="inline-flex items-center gap-1.5 text-warning" data-testid="delivery-kpi-drifted">
        <AlertTriangle className="size-3.5" aria-hidden="true" />
        <span className="font-mono tabular-nums">{stats.drifted.toLocaleString()}</span>
        <span>drifted since the last verify</span>
      </span>
    );
  }

  return (
    <span className="inline-flex items-center gap-1.5 text-muted-foreground" data-testid="delivery-kpi-drifted">
      <ShieldCheck className="size-3.5" aria-hidden="true" />
      {stats.lastVerifiedUtc === null ? "never verified" : <span>none drifted, verified <RelativeTime value={stats.lastVerifiedUtc} /></span>}
    </span>
  );
}
