// What a page showing one thing says of it to whoever is sent a link: which thing it is, and what it is for or how it
// ended, in one sentence without its full stop (useTabAbout). Each says what stays true, so a card drawn in a chat last
// week is still right, and none names a connection, a server or a place files are kept.
import { ROOT_PROJECT, projectOf } from "../features/repos/project.ts";
import type { RunMeasureOf } from "../modules/runMeasure.ts";
import { parseUtc } from "./time.ts";

const DAY = new Intl.DateTimeFormat("en-GB", { day: "numeric", month: "short", year: "numeric", timeZone: "UTC" });
const MINUTE = new Intl.DateTimeFormat("en-GB", { hour: "2-digit", minute: "2-digit", hourCycle: "h23", timeZone: "UTC" });

/** An instant as a reader anywhere takes it: `31 Dec 2026, 09:12 UTC`. */
export function utcMoment(value: string): string {
  const at = parseUtc(value);
  return `${DAY.format(at)}, ${MINUTE.format(at)} UTC`;
}

/** A table's name in up to three parts, bracketed or not, and nothing that could be an address or a reference. */
const TABLE = /^(?:\[[^\][/:$]+\]|[\w -]+)(?:\.(?:\[[^\][/:$]+\]|[\w -]+)){1,2}$/;

/** A table as people say it: its schema and name, without brackets or its database; undefined for anything else. */
export function plainTable(name: string | null | undefined): string | undefined {
  if (name === null || name === undefined || !TABLE.test(name)) {
    return undefined;
  }

  // A bracketed part may hold a dot of its own, so the parts are read rather than split at every one.
  const parts = name.match(/\[[^\]]+\]|[^.[\]]+/g) ?? [];
  return parts.slice(-2).map((part) => part.replace(/[[\]]/g, "")).join(".");
}

/** A pipeline: the kind of flow it is, the table it loads when it loads one, and whose it is. */
export function pipelineAbout({ kindLabel, runs, target, relativePath, lifecycle }: {
  kindLabel: string;
  /** Whether it is a flow that runs, rather than a document that describes something. */
  runs: boolean;
  target: string | null;
  relativePath: string;
  lifecycle: string;
}): string {
  const table = plainTable(target);
  const project = projectOf(relativePath);
  return [
    `${kindLabel}${runs ? " flow" : ""}${table === undefined ? "" : ` that loads ${table}`}`,
    ...(project === ROOT_PROJECT ? [] : [`project ${project}`]),
    ...(lifecycle === "production" ? [] : [`in ${lifecycle}`]),
  ].join(", ");
}

/** How a run ended, for one that has; a run under way is not said to be, since a card outlives it. */
const ENDED: Readonly<Record<string, string>> = { succeeded: "succeeded", failed: "failed", cancelled: "cancelled", skipped: "skipped" };

/** The whole numbers at the top of a run's result, by their names, as the control plane's lists of runs give them. */
function resultCounts(resultJson: string | null): Record<string, number> {
  if (resultJson === null) {
    return {};
  }

  try {
    const result: unknown = JSON.parse(resultJson);
    return typeof result === "object" && result !== null && !Array.isArray(result)
      ? Object.fromEntries(Object.entries(result).filter((entry): entry is [string, number] => Number.isInteger(entry[1])))
      : {};
  } catch {
    // A result is recorded as the run wrote it, and its page shows text that does not parse whole: it counts nothing.
    return {};
  }
}

/**
 * What a run moved: the rows it loaded, or what its kind counts instead (`measure`), with how many it could not move.
 * Undefined for a run that counted nothing, and for one that did something its kind has no figure for.
 */
function runMoved(rowsLoaded: number | null, resultJson: string | null, measure: RunMeasureOf | undefined): string | undefined {
  if (measure === undefined) {
    return rowsLoaded === null ? undefined : `${rowsLoaded.toLocaleString("en-US")} ${rowsLoaded === 1 ? "row" : "rows"} loaded`;
  }

  const { moved, label, problems = 0, problemsLabel = "failed" } = measure(resultCounts(resultJson));
  const said = ([[moved, label], [problems, problemsLabel]] as const)
    .filter(([count]) => count > 0)
    .map(([count, words]) => `${count.toLocaleString("en-US")} ${words}`);
  return said.length === 0 ? undefined : said.join(", ");
}

/** A run: of what kind of flow, from when, how it ended, and what it moved when it succeeded. */
export function runAbout({ kindLabel, status, askedUtc, rowsLoaded, resultJson, measure }: {
  kindLabel: string;
  status: string;
  askedUtc: string;
  rowsLoaded: number | null;
  resultJson: string | null;
  /** How the run's kind reads its counts, for a kind that counts something other than rows. */
  measure?: RunMeasureOf;
}): string {
  const ended = ENDED[status];
  const moved = status === "succeeded" ? runMoved(rowsLoaded, resultJson, measure) : undefined;
  return `${kindLabel} run of ${utcMoment(askedUtc)}${ended === undefined ? "" : `: ${ended}`}${moved === undefined ? "" : `, ${moved}`}`;
}

/** Runs started together: how many, from when, and how they ended once every one has. */
export function runGroupAbout({ split, memberCount, askedUtc, endedUtc, succeeded, failed }: {
  /** Whether the members share one run's work, rather than being flows of their own. */
  split: boolean;
  memberCount: number;
  askedUtc: string;
  endedUtc: string | null;
  succeeded: number;
  failed: number;
}): string {
  const what = split
    ? `One run's work split in ${memberCount}`
    : `${memberCount} ${memberCount === 1 ? "flow" : "flows"} run together`;
  const ended = endedUtc === null ? "" : failed > 0 ? `: ${failed} failed` : succeeded === memberCount ? ": all succeeded" : "";
  return `${what}, ${utcMoment(askedUtc)}${ended}`;
}

/** A repository: that it holds flows, and which of them this environment takes when not every one. */
export function repositoryAbout(requiredLifecycle: string | null | undefined): string {
  return requiredLifecycle === null || requiredLifecycle === undefined
    ? "Repository of flows: its pipelines, lineage and last sync"
    : `Repository of flows, those that have reached ${requiredLifecycle}: its pipelines, lineage and last sync`;
}
