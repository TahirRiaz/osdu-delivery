// How records are searched, on the Records page over every flow and on a flow's Records tab over its interfaces or one of
// them (osdu/docs/reference/concepts/ledger.md, Finding records): the term and the filters an address holds, what they ask
// the ledger for, and what an empty answer means. Both pages read them from here, so one search means the same on each.

import { accessFilterOf, accessQuery, type AccessFilter } from "./recordAccess.ts";

/** A search of records, as an address holds it. */
export interface RecordSearch {
  /** What was typed, trimmed; empty when nothing is searched for. */
  term: string;
  /** The term matches anywhere in a value, not only at the start of one. */
  anywhere: boolean;
  /** One custody state; null for every one. */
  status: string | null;
  /** The access OSDU holds the records under, beside their status. */
  access: AccessFilter;
  drifted: boolean;
  stepHeld: boolean;
}

/** The address parameters of a search, named as the API names them where it takes the same thing. */
export const SEARCH_PARAMS = { term: "q", mode: "mode", status: "status", drifted: "drifted", stepHeld: "stepHeld" } as const;

/** The search an address holds. A status that is none of `statuses` is read as no status, so an old link still opens. */
export function recordSearchOf(get: (name: string) => string | null, statuses: readonly string[]): RecordSearch {
  const status = get(SEARCH_PARAMS.status);
  return {
    term: get(SEARCH_PARAMS.term)?.trim() ?? "",
    anywhere: get(SEARCH_PARAMS.mode) === "contains",
    status: status !== null && statuses.includes(status) ? status : null,
    access: accessFilterOf(get),
    drifted: get(SEARCH_PARAMS.drifted) === "true",
    stepHeld: get(SEARCH_PARAMS.stepHeld) === "true",
  };
}

/** What a search asks the ledger for: the parameters a flow's listing and the lookup across flows both take. */
export interface RecordSearchQuery {
  search?: string;
  mode?: "contains";
  status?: string;
  drifted?: true;
  stepHeld?: true;
  accessRestricted?: true;
  incomplete?: true;
  restricted?: true;
}

/** The query of a search, with only what narrows it: the mode means nothing without a term, so it is left out. */
export function recordSearchQuery(search: RecordSearch): RecordSearchQuery {
  const searching = search.term !== "";
  return {
    ...(searching ? { search: search.term } : {}),
    ...(searching && search.anywhere ? { mode: "contains" as const } : {}),
    ...(search.status === null ? {} : { status: search.status }),
    ...(search.drifted ? { drifted: true as const } : {}),
    ...(search.stepHeld ? { stepHeld: true as const } : {}),
    ...accessQuery(search.access),
  };
}

/** Whether a filter narrows the records besides the term. */
export function isNarrowed(search: RecordSearch): boolean {
  return search.status !== null || search.access !== "any" || search.drifted || search.stepHeld;
}

/**
 * Why a search for a term lists nothing, and what to do about it. `narrowed` is whether anything besides the term narrows
 * the list, and `unfinished` whether more values start with the term than the ledger read: then a record the filters would
 * keep may be among those left out, so the answer is not that there is none.
 */
export function noneFound(anywhere: boolean, narrowed: boolean, unfinished: boolean): string {
  const left = narrowed ? " the filters leave" : "";
  if (anywhere) {
    return `No record${left} holds that in its source key, label, OSDU id or ingestion file.`;
  }

  return unfinished
    ? `More records start with that than were read, and none of those read is one${left}. Type more of the term, or turn on Match anywhere, which reads every record the filters leave.`
    : `No record${left} starts with that. A term matches the start of a value the record is known by, or of a word in its label; try a shorter one, or turn on Match anywhere.`;
}
