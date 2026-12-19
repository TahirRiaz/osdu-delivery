// What the Delivery page says of each delivery flow (osdu/docs/reference/concepts/gui-ledger.md, Delivery): where its
// records stand, the one thing that most needs an operator (its verdict), and where to go to act on it; the ring that draws
// the shares; the order the cards take, by name whatever their state; and the line of totals heading the page. The
// shapes are the API's counts as far as these read them, so the unit suite can check the words without the client.

/** A tone of the status palette (DESIGN.md 3.2), or the quiet text tone for what asks nothing of anyone. */
export type HealthTone = "success" | "warning" | "destructive" | "info" | "muted";

/**
 * What a flow's removals wait on a person for, as the stats endpoint answers it (DeliveryRemovalAttention): the deletions a
 * removal's guard holds for approval, and the rows a key match left unmarked when a removal reads its marks.
 */
export interface RemovalAsk {
  awaiting: number;
  /** The removal whose latest run holds keys for an approval, which an Approve of those keys alone opens. */
  held?: { flow: string; entry: string } | null;
  keyMatch?: { flow: string; runId: string; withheld: number; rows: number; reason: string } | null;
  /** The deletions whose removal OSDU refused the flow's credentials, as no owner of the record; absent when none. */
  refused?: number;
}

/** A flow's counts, as the stats endpoint answers them (DeliveryFlowStats). */
export interface FlowCounts {
  total: number;
  pending: number;
  delivering: number;
  delivered: number;
  held: number;
  failed: number;
  deleted: number;
  waiting: number;
  drifted: number;
  reverted?: number;
  adoptable?: number;
  stranded?: number;
  restricted?: number;
  /** Records OSDU holds restricted until complete while values their mapping marks `$restrictWhenMissing` are missing. */
  restrictedUntilComplete?: number;
  /** Records whose access in OSDU is restricted either way, each once: the card's Restricted count. */
  accessRestricted?: number;
  stepsHeld?: number;
  /** What the flow's removals wait on a person for; absent or null when nothing does. */
  removals?: RemovalAsk | null;
  lastSubmission: { submissionId: string; status: string; error: string | null } | null;
}

/** Each status a record can be in, in the order a record moves through them, so the ring reads from done to stuck. */
export type StatusKey = "delivered" | "pending" | "waiting" | "held" | "failed" | "deleted" | "reverted";

/** One status's share of a flow's records: its word, its count and what it means. */
export interface StatusShare {
  key: StatusKey;
  label: string;
  count: number;
  meaning: string;
}

/**
 * Every status with its count, the ones holding no records included, in the order a record moves through them. The
 * Delivery page's ring and a flow's status bar both read it, so the two say a status the same way.
 */
export function statusShares(counts: FlowCounts): StatusShare[] {
  const sending = counts.pending + counts.delivering;
  return [
    { key: "delivered", label: "delivered", count: counts.delivered, meaning: "Delivered, as its latest version." },
    {
      key: "pending",
      label: "pending",
      count: sending,
      meaning: counts.delivering > 0
        ? `Planned and not yet delivered; ${counts.delivering.toLocaleString()} being sent now.`
        : "Planned and not yet delivered.",
    },
    { key: "waiting", label: "waiting", count: counts.waiting, meaning: "Waiting for a record it refers to." },
    { key: "held", label: "held", count: counts.held, meaning: "Held back until its row changes or someone releases it." },
    { key: "failed", label: "failed", count: counts.failed, meaning: "Failed on every try." },
    {
      key: "deleted",
      label: "deleted",
      count: counts.deleted,
      meaning: "Removed from OSDU: by an operator, sent again when its row is read; by a reversal, blocked until its row changes or it is released; by a removal flow, kept out until a row of its key newer than its removal arrives.",
    },
    {
      key: "reverted",
      label: "reverted",
      count: counts.reverted ?? 0,
      meaning: "Put back by a reversal to the version OSDU held before, and blocked until its source changes or it is released.",
    },
  ];
}

/** A count's share of the whole, as a reader takes it in: whole percents, and "<1%" for a share too small to round up to one. */
export function percentOf(count: number, total: number): string {
  if (total <= 0) {
    return "0%";
  }

  const share = (count / total) * 100;
  return share > 0 && share < 1 ? "<1%" : `${Math.round(share)}%`;
}

/**
 * How much of a flow is delivered, for the ring's middle: never 100% while one record is not, however many there are, and
 * "<1%" while some are and too few to make one percent. Null for a flow that holds no records, which has no share.
 */
export function deliveredPercent(counts: Pick<FlowCounts, "total" | "delivered">): string | null {
  if (counts.total <= 0) {
    return null;
  }

  if (counts.delivered >= counts.total) {
    return "100%";
  }

  const share = (counts.delivered / counts.total) * 100;
  return share > 0 && share < 1 ? "<1%" : `${Math.floor(share)}%`;
}

/** Where a verdict sends a reader to act on it: one of the flow's tabs, narrowed as its address allows, or a submission. */
export type VerdictTarget =
  | { tab: "delivery" | "issues" | "records"; status?: StatusKey; drifted?: boolean }
  | { submissionId: string };

/** The one thing a flow's card says first: what most needs someone, in a line, and why at more length on hover. */
export interface Verdict {
  kind: "empty" | "submission-failed" | "failed" | "held" | "removals" | "drifted" | "delivering" | "waiting" | "reverted" | "delivered";
  tone: HealthTone;
  /** The line under the flow's name: a few words a reader takes in at a glance. */
  headline: string;
  /** What the line means and what to do about it, for its hover; plain words, whole sentences. */
  explanation: string;
  /** Whether the work is moving now (records being sent, a submission being planned), so its glyph turns. */
  moving: boolean;
  /** Where acting on it starts; null when there is nothing to act on, and the card itself opens the flow. */
  target: VerdictTarget | null;
}

const MOVING_SUBMISSION = new Set(["received", "planned", "running"]);

function records(count: number): string {
  return `${count.toLocaleString()} record${count === 1 ? "" : "s"}`;
}

function these(count: number): string {
  return count === 1 ? "It is" : "They are";
}

/**
 * What a flow's removals wait on a person for, as a line of its card (osdu/docs/reference/flow/removal-guard.md): rows a key
 * match found gone from the source and held, since a loss that large is more often a broken read, and keys a removal's guard
 * held. Their records stay in OSDU until someone approves them with Approve removals, beside Release blocked on the flow's
 * Delivery tab, where the line leads. A key match that held because the source read no key at all asks for the source to be
 * checked instead, and offers nothing to approve. Null when nothing waits.
 */
export function removalVerdict(removals: RemovalAsk | null | undefined): Verdict | null {
  const awaiting = removals?.awaiting ?? 0;
  const keyMatch = removals?.keyMatch ?? null;
  if (keyMatch !== null && keyMatch.reason === "empty-source") {
    return {
      kind: "removals",
      tone: "destructive",
      headline: "Source read no keys, nothing removed",
      explanation: `The key match of ${keyMatch.flow} read no key at all from its source, so it marked nothing and no record left OSDU: an empty read is more often a broken one (a wrong folder, an expired share) than a source that removed everything. Check what ${keyMatch.flow} reads, then run it again.`,
      moving: false,
      target: { tab: "delivery" },
    };
  }

  if (keyMatch !== null && keyMatch.withheld > 0) {
    const share = keyMatch.rows > 0 ? `${Math.round((keyMatch.withheld * 1000) / keyMatch.rows) / 10}%` : "all";
    const alsoHeld = awaiting > 0 ? ` Approving takes the ${awaiting.toLocaleString()} key${awaiting === 1 ? "" : "s"} a removal already holds out with them.` : "";
    return {
      kind: "removals",
      tone: "warning",
      headline: `${keyMatch.withheld.toLocaleString()} row${keyMatch.withheld === 1 ? "" : "s"} left the source, held for approval`,
      explanation: `The key match of ${keyMatch.flow} found ${keyMatch.withheld.toLocaleString()} of ${keyMatch.rows.toLocaleString()} rows (${share}) gone from its source and held them, since a sudden loss that large is more often a broken read than real removals: no row is marked removed, so the removal flow finds nothing to take out and their records stay in OSDU. If the source did lose them, Approve removals runs ${keyMatch.flow} again letting through exactly these rows, then the removal that takes their records out of OSDU.${alsoHeld}`,
      moving: false,
      target: { tab: "delivery" },
    };
  }

  if (awaiting > 0) {
    return {
      kind: "removals",
      tone: "warning",
      headline: `${awaiting.toLocaleString()} removal${awaiting === 1 ? "" : "s"} held for approval`,
      explanation: `A removal found ${awaiting.toLocaleString()} key${awaiting === 1 ? "" : "s"} gone from the source, more than its guard lets through without a person, since a sudden loss is more often a broken read: ${awaiting === 1 ? "its record stays" : "their records stay"} in OSDU until approved. Approve removals takes ${awaiting === 1 ? "it" : "them"} out with a soft delete OSDU can undo; the Deletions tab lists ${awaiting === 1 ? "it" : "them"} under Awaiting approval.`,
      moving: false,
      target: { tab: "delivery" },
    };
  }

  const refused = removalsRefused(removals);
  if (refused > 0) {
    const one = refused === 1;
    return {
      kind: "removals",
      tone: "warning",
      headline: `${refused.toLocaleString()} removal${one ? "" : "s"} OSDU refused`,
      explanation: `OSDU refused the flow's credentials the removal of ${refused.toLocaleString()} record${one ? "" : "s"} the source no longer holds (403): they are no owner of ${one ? "it" : "them"} (acl.owners), so ${one ? "it stays" : "they stay"} in OSDU and every removal run tries again. If ${one ? "its" : "their"} owners keep ${one ? "it" : "them"}, Leave in OSDU on the flow's Delivery tab marks ${one ? "it" : "them"} removed in this ledger and keeps ${one ? "it" : "them"} out of every delivery, asking nothing of OSDU; otherwise make the flow's credentials an owner, and the next removal takes ${one ? "it" : "them"} out.`,
      moving: false,
      target: { tab: "delivery" },
    };
  }

  return null;
}

/**
 * How many of a flow's deletions OSDU refused the flow's credentials, as no owner of the record: what Leave in OSDU, beside
 * Release blocked on its Delivery tab, leaves there. None when nothing was refused, or from a control plane that predates it.
 */
export function removalsRefused(removals: RemovalAsk | null | undefined): number {
  return Math.max(0, removals?.refused ?? 0);
}

/**
 * How many removals one Approve lets through, as the button that approves them counts them (beside Release blocked on a flow's
 * Delivery tab): the rows a key match held, with the keys a removal's guard already holds, which the same approval takes out
 * after them; or those keys alone. None when nothing waits, and none for a key match whose source read no key at all, since
 * that is checked rather than approved.
 */
export function removalsToApprove(removals: RemovalAsk | null | undefined): number {
  const awaiting = Math.max(0, removals?.awaiting ?? 0);
  const keyMatch = removals?.keyMatch ?? null;
  if (keyMatch !== null && keyMatch.reason === "threshold" && keyMatch.withheld > 0) {
    return keyMatch.withheld + awaiting;
  }

  return removals?.held !== null && removals?.held !== undefined ? awaiting : 0;
}

/**
 * The verdict on a flow's records, worst first: a failed submission or failed records, then held ones, then removals waiting
 * for an approval, then drift, then work still moving, and last a flow whose records are all delivered. Each says what it is in
 * a few words and, on hover, what it means and where to act on it.
 */
export function flowVerdict(counts: FlowCounts): Verdict {
  const submission = counts.lastSubmission;
  const sending = counts.pending + counts.delivering;
  const reverted = counts.reverted ?? 0;
  const adoptable = counts.adoptable ?? 0;
  const stranded = counts.stranded ?? 0;

  if (submission !== null && submission.status === "failed") {
    return {
      kind: "submission-failed",
      tone: "destructive",
      headline: "Last submission failed",
      explanation: `The flow's last submission failed before its records were planned${submission.error ? `: ${submission.error}` : "."}`
        + `${submission.error && !/[.!?]$/.test(submission.error) ? "." : ""} The submission's page has its trace; the next run plans the records again.`,
      moving: false,
      target: { submissionId: submission.submissionId },
    };
  }

  if (counts.failed > 0) {
    const alsoHeld = counts.held > 0 ? ` and ${counts.held.toLocaleString()} held` : "";
    return {
      kind: "failed",
      tone: "destructive",
      headline: `${counts.failed.toLocaleString()} failed${counts.held > 0 ? `, ${counts.held.toLocaleString()} held` : ""}`,
      explanation: `${records(counts.failed)} failed on every try${alsoHeld}. The flow's Issues tab groups them by why, says what to fix, and releases each issue's records to be sent again.`,
      moving: false,
      target: { tab: "issues" },
    };
  }

  if (counts.held > 0) {
    const allAdoptable = adoptable >= counts.held;
    const headline = allAdoptable
      ? `${counts.held.toLocaleString()} held, ${counts.held === 1 ? "adoptable" : "all adoptable"}`
      : adoptable > 0
        ? `${counts.held.toLocaleString()} held, ${adoptable.toLocaleString()} adoptable`
        : `${counts.held.toLocaleString()} held`;
    const adopt = adoptable > 0
      ? ` ${allAdoptable ? (counts.held === 1 ? "It is" : "Every one is") : `${adoptable.toLocaleString()} of them are`} held because OSDU already holds a record at the id ${adoptable === 1 ? "its key makes" : "their keys make"}, written by another system or another instance of the delivery: Adopt, on the flow's Delivery tab, takes ${adoptable === 1 ? "it" : "them"} over, and the next run delivers ${adoptable === 1 ? "it" : "them"}.`
      : "";
    const still = stranded > 0
      ? ` ${stranded.toLocaleString()} will not move by ${stranded === 1 ? "itself" : "themselves"}: nothing plans ${stranded === 1 ? "it" : "them"} again until ${stranded === 1 ? "it is" : "they are"} released.`
      : "";
    const why = allAdoptable ? "" : " The flow's Issues tab groups them by why and releases each issue's records.";
    return {
      kind: "held",
      tone: "warning",
      headline,
      explanation: `${records(counts.held)} held back until ${counts.held === 1 ? "its row changes or someone releases it" : "their rows change or someone releases them"}.${adopt}${still}${why}`,
      moving: false,
      target: allAdoptable ? { tab: "delivery" } : { tab: "issues" },
    };
  }

  const removals = removalVerdict(counts.removals);
  if (removals !== null) {
    return removals;
  }

  if (counts.drifted > 0) {
    return {
      kind: "drifted",
      tone: "warning",
      headline: `${counts.drifted.toLocaleString()} drifted since the last verify`,
      explanation: `The last verify found OSDU holding another version, other content, or nothing, for ${records(counts.drifted)} the ledger says ${counts.drifted === 1 ? "is" : "are"} delivered, or still holding ${counts.drifted === 1 ? "one" : "some"} the ledger removed. Redeliver, on the flow's Delivery tab, sends the ledger's version again.`,
      moving: false,
      target: { tab: "records", drifted: true },
    };
  }

  const submitting = submission !== null && MOVING_SUBMISSION.has(submission.status);
  if (sending > 0 || submitting) {
    return {
      kind: "delivering",
      tone: "info",
      headline: sending > 0 ? `Delivering, ${sending.toLocaleString()} to go` : "Planning a submission",
      explanation: sending > 0
        ? `${records(sending)} planned and not yet delivered${counts.delivering > 0 ? `, ${counts.delivering.toLocaleString()} being sent now` : ""}. The counts follow the run within seconds.`
        : `The flow's last submission is ${submission?.status ?? "received"}: its records are counted once it has planned them.`,
      moving: counts.delivering > 0 || submitting,
      target: sending > 0 ? { tab: "records", status: "pending" } : null,
    };
  }

  if (counts.waiting > 0) {
    return {
      kind: "waiting",
      tone: "info",
      headline: `${counts.waiting.toLocaleString()} waiting for records they refer to`,
      explanation: `${records(counts.waiting)} wait for a record ${counts.waiting === 1 ? "it refers" : "they refer"} to that has not landed. ${these(counts.waiting)} sent once it does.`,
      moving: false,
      target: { tab: "records", status: "waiting" },
    };
  }

  if (counts.total === 0) {
    return {
      kind: "empty",
      tone: "muted",
      headline: "No records yet",
      explanation: "The ledger holds no records for this flow yet: they appear once its first submission has been planned, when the flow next runs.",
      moving: false,
      target: null,
    };
  }

  if (reverted > 0) {
    return {
      kind: "reverted",
      tone: "muted",
      headline: `${reverted.toLocaleString()} reverted`,
      explanation: `${records(reverted)} put back by a reversal to the version OSDU held before. ${these(reverted)} blocked until ${reverted === 1 ? "its" : "their"} source changes or someone releases ${reverted === 1 ? "it" : "them"}.`,
      moving: false,
      target: { tab: "records", status: "reverted" },
    };
  }

  const removed = counts.deleted > 0 ? `, ${counts.deleted.toLocaleString()} removed` : "";
  return {
    kind: "delivered",
    tone: "success",
    headline: counts.delivered === 1 && counts.deleted === 0 ? "Delivered" : `All ${counts.delivered.toLocaleString()} delivered${removed}`,
    explanation: `Every record the ledger holds for this flow is delivered as its latest version${counts.deleted > 0 ? `, and ${counts.deleted.toLocaleString()} ${counts.deleted === 1 ? "was" : "were"} removed` : ""}. Nothing waits on anyone.`,
    moving: false,
    target: null,
  };
}

/** One arc of the ring: where along the circle it starts and how long it is, both in the circle's own length. */
export interface RingArc {
  key: StatusKey;
  start: number;
  length: number;
}

/**
 * The ring's arcs, one per status holding records, laid around a circle of the given length with a gap between two arcs.
 * Every arc keeps at least `minLength`, so one failed record among thousands still shows, and the others share what is
 * left by their counts. A single status is the whole circle, with no gap.
 */
export function ringArcs(shares: readonly StatusShare[], circumference: number, gap: number, minLength: number): RingArc[] {
  const shown = shares.filter((share) => share.count > 0);
  const total = shown.reduce((sum, share) => sum + share.count, 0);
  if (total === 0 || circumference <= 0) {
    return [];
  }

  if (shown.length === 1) {
    return [{ key: shown[0]!.key, start: 0, length: circumference }];
  }

  const room = Math.max(0, circumference - gap * shown.length);
  // Arcs below the floor take the floor; the rest share what the floors leave, in proportion, until no share falls short.
  let floored = new Set<StatusKey>();
  for (;;) {
    const free = room - floored.size * minLength;
    const sharing = shown.filter((share) => !floored.has(share.key));
    const counted = sharing.reduce((sum, share) => sum + share.count, 0);
    const short = sharing.filter((share) => (share.count / counted) * free < minLength);
    if (short.length === 0 || short.length === sharing.length) {
      break;
    }

    floored = new Set([...floored, ...short.map((share) => share.key)]);
  }

  const free = Math.max(0, room - floored.size * minLength);
  const counted = shown.filter((share) => !floored.has(share.key)).reduce((sum, share) => sum + share.count, 0);
  const arcs: RingArc[] = [];
  let start = gap / 2;
  for (const share of shown) {
    const length = floored.has(share.key) || counted === 0 ? Math.min(minLength, room / shown.length) : (share.count / counted) * free;
    arcs.push({ key: share.key, start, length });
    start += length + gap;
  }

  return arcs;
}

/** What a flow's card is placed by. */
export interface PlacedFlow {
  name: string;
  /** The flow document's path in its repository: the order of two flows of one name. */
  relativePath: string;
  /** True for a flow that delivers only to other partitions, whose card follows those of the page's partition. */
  elsewhere: boolean;
}

/** Names compared as a reader expects: case and accents aside, and the numbers in them by value, so flow-2 precedes flow-10. */
const BY_NAME = new Intl.Collator("en", { sensitivity: "base", numeric: true });

/**
 * The order the cards take: by name, whatever the flows' records do, so a card stays where the reader last saw it while
 * its counts move; the flows that deliver only to other partitions follow, by name too. Two flows of one name go by their
 * path, and two alike in both keep the order they came in. Returns the flows' indexes in that order.
 */
export function cardOrder(flows: readonly PlacedFlow[]): number[] {
  return flows
    .map((flow, index) => ({ flow, index }))
    .sort((a, b) => Number(a.flow.elsewhere) - Number(b.flow.elsewhere)
      || BY_NAME.compare(a.flow.name, b.flow.name)
      || BY_NAME.compare(a.flow.relativePath, b.flow.relativePath)
      || a.index - b.index)
    .map((entry) => entry.index);
}

/** What the page's flows hold in its partition, added up (DeliveryTotals). */
export interface OverviewTotals {
  total: number;
  delivered: number;
  pending: number;
  held: number;
  failed: number;
  drifted: number;
  /** Records whose access in OSDU is restricted either way, each once; counted under their status too. */
  accessRestricted?: number;
}

/** The line under the name of a flow that delivers only to other partitions, in place of a verdict: where it delivers instead. */
export function elsewhereLine(partitions: readonly string[], active: string | null): string {
  return `Delivers to ${partitions.join(", ")}${active === null ? "" : `, not ${active}`}`;
}

/**
 * The page's line of totals: how many flows deliver here, how much of what they hold is delivered, and only the counts
 * that ask for someone (failed, held, drifted, restricted, pending), so a partition where everything is delivered and
 * nothing restricted reads as one fact. Restricted records are counted under their status too, so they are named, never added.
 */
export function overviewSubtitle(flows: number, active: string | null, totals: OverviewTotals, needing: number): string {
  const where = active === null ? "" : ` in ${active}`;
  const head = `${flows.toLocaleString()} delivery flow${flows === 1 ? "" : "s"}${where}`;
  if (totals.total === 0) {
    return `${head}, holding no records yet.`;
  }

  const share = deliveredPercent(totals) ?? "0%";
  const delivered = totals.delivered >= totals.total
    ? `all ${totals.total.toLocaleString()} records delivered`
    : `${share} of ${totals.total.toLocaleString()} records delivered`;
  const asks = [
    totals.failed > 0 ? `${totals.failed.toLocaleString()} failed` : null,
    totals.held > 0 ? `${totals.held.toLocaleString()} held` : null,
    totals.drifted > 0 ? `${totals.drifted.toLocaleString()} drifted` : null,
    (totals.accessRestricted ?? 0) > 0 ? `${(totals.accessRestricted ?? 0).toLocaleString()} restricted` : null,
    totals.pending > 0 ? `${totals.pending.toLocaleString()} pending` : null,
  ].filter((part): part is string => part !== null);
  const attention = needing > 0 ? ` ${needing.toLocaleString()} flow${needing === 1 ? " needs" : "s need"} attention.` : "";
  return `${head}: ${delivered}${asks.length > 0 ? `; ${asks.join(", ")}` : ""}.${attention}`;
}
