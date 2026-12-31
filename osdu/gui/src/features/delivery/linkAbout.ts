// What this product's pages say of the one thing they show, to whoever is sent a link: SQLFlow's pageAbout.ts for a
// delivery flow, a record, a submission and what else has a page here. A sentence each, without its full stop, saying what
// stays true: what is delivered, from where to where, and how it ended. None names an endpoint or a connection.
import { plainTable, utcMoment } from "../../../../../sqlflow/gui/src/lib/pageAbout.ts";

/** The types a sentence names before it counts the rest. */
const TYPES_NAMED = 3;

/** The type of an entity as people say it: `WellLog` of `work-product-component--WellLog`. */
function typeOf(entity: string | undefined): string | undefined {
  const type = entity?.slice(entity.indexOf("--") < 0 ? 0 : entity.indexOf("--") + 2);
  return type !== undefined && /^[A-Za-z][\w.-]*$/.test(type) ? type : undefined;
}

/** The type a kind is of (`osdu:wks:work-product-component--WellLog:1.4.0`); undefined for a pattern. */
export function typeOfKind(kind: string | null | undefined): string | undefined {
  return typeOf(kind?.split(":")[2]);
}

/** The type of the record an OSDU id names (`dev:work-product-component--WellLog:abc`). */
export function typeOfId(id: string | null | undefined): string | undefined {
  return typeOf(id?.split(":")[1]);
}

/** `Wellbore`, `Wellbore and WellLog`, `Well, Wellbore, WellLog and 4 other types`. */
export function namedTypes(types: readonly string[]): string {
  const distinct = [...new Set(types)];
  const named = distinct.slice(0, distinct.length === TYPES_NAMED + 1 ? TYPES_NAMED + 1 : TYPES_NAMED);
  const rest = distinct.length - named.length;
  const items = rest === 0 ? named : [...named, `${rest} other types`];
  return items.length < 2 ? items.join("") : `${items.slice(0, -1).join(", ")} and ${items.at(-1)}`;
}

/** Where something is, when that is a partition by its name rather than a reference no one resolved. */
function inPartition(partition: string | null | undefined): string {
  return partition !== null && partition !== undefined && /^[A-Za-z0-9][\w.-]*$/.test(partition) ? `, partition ${partition}` : "";
}

/** One interface of a delivery flow, as much of it as is said. */
export interface DeliveredInterface {
  interface: string | null;
  kind: string | null;
  recordObject: string;
}

/**
 * What a delivery flow is for: which types of record it delivers, from which table when there is one, and to which
 * partition. With an interface picked it is that interface's.
 */
export function deliveryAbout(interfaces: readonly DeliveredInterface[], picked: string | null, partition: string | null): string {
  const shown = interfaces.filter((row) => row.interface === picked);
  const rows = shown.length > 0 ? shown : interfaces;
  const types = rows.map((row) => typeOfKind(row.kind)).filter((type): type is string => type !== undefined);
  const tables = new Set(rows.map((row) => row.recordObject));
  const table = tables.size === 1 ? plainTable([...tables][0]) : undefined;
  return `Delivers ${types.length === 0 ? "" : `${namedTypes(types)} `}records${table === undefined ? "" : ` from ${table}`} to OSDU${inPartition(partition)}`;
}

/** What records are listed when a search, a filter or a link narrows them; undefined for every one. */
export interface ListedRecords {
  term: string;
  status: string | null;
  drifted: boolean;
  /** What of the ledger they are narrowed to, when a link did: a run, a submission, an issue or a finding. */
  of?: "run" | "submission" | "issue" | "finding";
  /** The flow they are narrowed to, on a page that lists every flow's. */
  flow?: string | null;
}

const LISTED_OF: Readonly<Record<NonNullable<ListedRecords["of"]>, string>> = {
  run: "that one run delivered",
  submission: "of one submission",
  issue: "that one issue keeps back",
  finding: "that one finding was made on",
};

/** The records a list is narrowed to: `Held records that one run delivered, matching F-12`. */
export function recordsAbout({ term, status, drifted, of, flow }: ListedRecords): string | undefined {
  if (term === "" && status === null && !drifted && of === undefined && (flow === undefined || flow === null)) {
    return undefined;
  }

  const which = [...(status === null ? [] : [status]), ...(drifted ? ["drifted"] : [])].join(" and ");
  const records = which === "" ? "Records" : `${which.charAt(0).toUpperCase()}${which.slice(1)} records`;
  return `${records}${of === undefined ? "" : ` ${LISTED_OF[of]}`}${flow === undefined || flow === null ? "" : ` of ${flow}`}${term === "" ? "" : `, matching ${term}`}`;
}

/** A record: its type, the flow that delivers it, and where. */
export function recordAbout({ targetId, flowName, partition }: {
  targetId: string | null;
  flowName: string | null;
  partition: string | null | undefined;
}): string {
  const type = typeOfId(targetId);
  return `${type === undefined ? "Record" : `${type} record`}${flowName === null ? " delivered" : ` that ${flowName} delivers`} to OSDU${inPartition(partition)}`;
}

/** A record as OSDU holds it: its type and where. */
export function osduRecordAbout(id: string | null, partition: string | null | undefined): string {
  const type = typeOfId(id);
  return `${type === undefined ? "Record" : `${type} record`} as OSDU holds it, read live${inPartition(partition)}`;
}

/** The counts of an outcome that are not zero, in words; empty when every one is. */
function outcomes(counts: readonly (readonly [number, string])[]): string {
  const said = counts.filter(([count]) => count > 0).map(([count, outcome]) => `${count.toLocaleString("en-US")} ${outcome}`);
  return said.length === 0 ? "" : `: ${said.join(", ")}`;
}

/** A submission: whose, from when, where, and what came of it once it has ended. */
export function submissionAbout({ flowName, status, receivedUtc, partition, delivered, held, failed }: {
  flowName: string;
  status: string;
  receivedUtc: string;
  partition: string | null | undefined;
  delivered: number;
  held: number;
  failed: number;
}): string {
  const ended = status === "completed" || status === "failed";
  return `Records of ${flowName} sent to OSDU, ${utcMoment(receivedUtc)}${inPartition(partition)}`
    + (ended ? outcomes([[delivered, "delivered"], [held, "held"], [failed, "failed"]]) : "");
}

/** An assertion report: whose checks, from when, where, and what they came to once they have ended. */
export function assertionReportAbout({ flowName, status, startedUtc, partition, passed, warned, failed, errored }: {
  flowName: string;
  status: string;
  startedUtc: string;
  partition: string | null;
  passed: number;
  warned: number;
  failed: number;
  errored: number;
}): string {
  return `Checks by ${flowName} of what OSDU holds, ${utcMoment(startedUtc)}${inPartition(partition)}`
    + (status === "running" ? "" : outcomes([[passed, "passed"], [warned, "warned"], [failed, "failed"], [errored, "errored"]]));
}

/** A mapping: what it makes. */
export function mappingAbout(kind: string): string {
  const type = typeOfKind(kind);
  const version = kind.split(":")[3];
  return type === undefined
    ? "Turns source rows into OSDU records: which column fills each property"
    : `Turns source rows into ${type}${version === undefined || !/^[\d.]+$/.test(version) ? "" : ` ${version}`} records for OSDU: which column fills each property`;
}

/** The cache, on one of its tabs and with a type picked on it: what of it is listed, and whose it is. */
export function cacheAbout(tab: "records" | "history" | "deliveries" | "setup", type: string | null, partition: string): string {
  const of = type === null ? "" : `${type} `;
  const listed = {
    records: `The ${of}values delivered records are looked up in`,
    history: `The versions of the ${of}cache and what each changed`,
    deliveries: "What a change of the cache means for the records already in OSDU",
    setup: "The flows that fill the cache, the types it holds and the partition's feature flags",
  }[tab];
  return `${listed}${inPartition(partition)}`;
}

/** A template: the kind it is the schema of. */
export function templateAbout(kind: string): string {
  return `The OSDU record schema of ${kind}`;
}

/** An inventory: what it lists, set against what. */
export function inventoryAbout(kind: string, partition: string): string {
  const type = typeOfKind(kind);
  return `${type === undefined ? "Records" : `${type} records`} OSDU holds, set against what was delivered${inPartition(partition)}`;
}

/** A dimension: what its flow says it is for, else what it lists. */
export function dimensionAbout(description: string | null, kind: string, partition: string | null): string {
  const type = typeOfKind(kind);
  const what = description === null || description.trim() === ""
    ? `The distinct values found in ${type === undefined ? "OSDU" : type} records, each with a readable name`
    : description.trim().replace(/\.+$/, "");
  return `${what}${inPartition(partition)}`;
}

/** A removal: whose records it takes out of OSDU, and where. */
export function removalAbout(deliveryFlow: string, partition: string | undefined): string {
  return `Takes the records of ${deliveryFlow} its source no longer holds out of OSDU${inPartition(partition)}`;
}

/** What the explorer shows: one record, or the records of a type or a search. Undefined at its start. */
export function explorerAbout({ recordId, kind, group, text, values, partition }: {
  recordId: string | null;
  /** The kind or type picked, as a kind; null for none. */
  kind: string | null;
  /** The group of types picked; null for none. */
  group: string | null;
  text: string;
  /** How many values the records are narrowed to. */
  values: number;
  partition: string | null;
}): string | undefined {
  if (recordId !== null) {
    return osduRecordAbout(recordId, partition);
  }

  const type = typeOfKind(kind);
  if (type === undefined && group === null && text === "" && values === 0) {
    return undefined;
  }

  const what = type ?? group;
  return `${what === null || what === undefined ? "Records" : `${what} records`} OSDU holds${text === "" ? "" : `, matching ${text}`}`
    + `${values === 0 ? "" : `, narrowed to ${values === 1 ? "one value" : `${values} values`}`}${inPartition(partition)}`;
}
