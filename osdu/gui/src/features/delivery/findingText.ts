// How a flow's findings read on its Issues tab (osdu/docs/reference/concepts/record-lifecycle.md, Findings): what the last
// check of each record found wrong with it, whether or not that held the record, by issue, beside the records restricted
// until complete, in one list the most records first.

/** What found a finding, or why records sit in the list without one: a schema rule, an assertion, or values missing for full access. */
export type FindingRowKind = "invalid" | "assertion" | "restricted";

/** One line of the findings list: an issue the checks found, or a group of records restricted until complete. */
export interface FindingRow {
  /** The issue's id, or for a restricted group what is missing as the records listing's `missing` filter takes it. */
  id: string;
  kind: FindingRowKind;
  /** What the row says, as an issue's text reads (`osdu.data.X: why`), so it heads with the property it is at. */
  text: string;
  /** The rule broken or the assertion failed; empty for a restricted group. */
  rule: string;
  records: number;
  /** When the most recently found record of it was found; null for a restricted group, which the ledger keeps no time of. */
  lastUtc: string | null;
}

/** An issue of the findings, as the API answers it. */
export interface FindingLike {
  finding: string;
  kind: "invalid" | "assertion";
  property: string;
  rule: string;
  records: number;
  lastFoundUtc: string;
  shared: string;
}

/** A group of records restricted until complete, as the API answers it. */
export interface RestrictedLike {
  missing: string;
  records: number;
  example: { incompleteMissing?: string[] | null };
}

/** What the list's words for each kind are, and what each means. */
export const FINDING_KINDS: Record<FindingRowKind, { label: string; meaning: string }> = {
  invalid: {
    label: "Invalid",
    meaning: "The record's document breaks a rule of its schema (a type, format, pattern, allowed value, length or range), or refers to a record that is not found. In the report mode a delivery sends it anyway.",
  },
  assertion: {
    label: "Assertion",
    meaning: "A value of the record fails an assertion of its mapping. An assertion that holds its record keeps it blocked as well; one that reports, or leaves the value out, lets it through.",
  },
  restricted: {
    label: "Restricted",
    meaning: "Delivered under the mapping's restricted access, because values it marks as needed for full access are missing. The record gets its own access back once a delivery finds them.",
  },
};

/**
 * An issue's text as the Issues tab reads one: the property it is at as a template path heads it (`osdu.data.X: why`), so
 * the list and the panel show it the way they show a blocked record's error; an issue of the document as a whole is its
 * words alone.
 */
export function findingText(property: string, said: string): string {
  return property === "" ? said : `osdu.${property}: ${said}`;
}

/**
 * The findings list's rows: the issues the checks found and the groups of records restricted until complete, the most
 * records first, ties in the order the API gives them.
 */
export function findingRows(findings: readonly FindingLike[], restricted: readonly RestrictedLike[]): FindingRow[] {
  const rows: FindingRow[] = [
    ...findings.map((finding) => ({
      id: finding.finding,
      kind: finding.kind,
      text: findingText(finding.property, finding.shared),
      rule: finding.rule,
      records: finding.records,
      lastUtc: finding.lastFoundUtc,
    })),
    ...restricted.map((group) => ({
      id: group.missing,
      kind: "restricted" as const,
      text: `Missing: ${(group.example.incompleteMissing ?? []).join("; ") || "values the mapping marks as needed for full access"}`,
      rule: "",
      records: group.records,
      lastUtc: null,
    })),
  ];
  return rows
    .map((row, index) => ({ row, index }))
    .sort((a, b) => b.row.records - a.row.records || a.index - b.index)
    .map(({ row }) => row);
}

/** Whether a row answers what a reader typed: its words, its rule or its id, ignoring case; blank matches every row. */
export function findingMatches(row: FindingRow, typed: string): boolean {
  const term = typed.trim().toLowerCase();
  return term === ""
    || row.text.toLowerCase().includes(term)
    || row.rule.toLowerCase().includes(term)
    || row.id.toLowerCase().startsWith(term)
    || FINDING_KINDS[row.kind].label.toLowerCase() === term;
}

/** What the findings list says first: how many records the checks found something wrong with, in how many issues. */
export function findingsSummaryText(totalRecords: number, totalFindings: number): string {
  const records = `${totalRecords.toLocaleString("en-US")} record${totalRecords === 1 ? "" : "s"}`;
  const issues = `${totalFindings.toLocaleString("en-US")} issue${totalFindings === 1 ? "" : "s"}`;
  return `${records} with findings in ${issues}`;
}

/**
 * What the blocked view says of the findings, so a reader who sees no blocked record learns there is more to look at: how
 * many records the checks found something wrong with, and how many are restricted until complete. Null when neither.
 */
export function findingsHintText(totalRecords: number, totalRestricted: number): string | null {
  const parts: string[] = [];
  if (totalRecords > 0) {
    parts.push(`${totalRecords.toLocaleString("en-US")} record${totalRecords === 1 ? "" : "s"} with findings`);
  }

  if (totalRestricted > 0) {
    parts.push(`${totalRestricted.toLocaleString("en-US")} restricted until complete`);
  }

  return parts.length === 0 ? null : parts.join(", ");
}

/** What a finding's samples say of it, by how many there are of its records and whether they say the same. */
export function findingSamplesText(count: number, records: number, shape: "set" | "rows"): string {
  if (count === 0) {
    return "none left: its records were checked again since";
  }

  if (count === 1) {
    return records === 1 ? "its one record" : `1 of its ${records.toLocaleString("en-US")} records`;
  }

  return shape === "rows"
    ? `${count.toLocaleString("en-US")} records naming values of their own, the most recently found first`
    : `the same in all ${count.toLocaleString("en-US")}, the most recently found first`;
}

/** What the Check view's address asks to check when it names no one attribute: every attribute, as a dry run. */
export const CHECK_ALL = "all";

/** The attribute a finding is at, as the mapping's check names it (`osdu.data.X`); null for the document as a whole. */
export function findingAttribute(property: string): string | null {
  return property === "" ? null : `osdu.${property}`;
}

/** What a finding's panel says of where it comes from: what found it, and what writes the value it is about. */
export interface FindingOrigin {
  /** What found it: the schema check every delivery makes, or an assertion of the mapping. */
  foundBy: string;
  /** What writes the value: the mapping, at the attribute; or the document as a whole. */
  writtenBy: string;
}

/**
 * Where a finding comes from, in words a reader new to the flow follows: a schema finding was found by the check a delivery
 * makes of each document it renders, against the schema of the kind it delivers, by the rule named; an assertion by the
 * mapping's own `$assert` on the attribute. The value is the mapping's, at the attribute, or the document as a whole.
 */
export function findingOrigin(finding: { kind: "invalid" | "assertion"; property: string; rule: string }, mapping: string, kind: string | null): FindingOrigin {
  const attribute = findingAttribute(finding.property);
  const rule = finding.rule === "" ? "" : ` \`${finding.rule}\``;
  const foundBy = finding.kind === "assertion"
    ? `An assertion of mapping ${mapping}${rule}, judged on each record a delivery renders.`
    : `The schema check every delivery makes of each record it renders, against the schema of ${kind ?? "the kind it delivers"}: rule${rule === "" ? " of that schema" : rule}.`;
  const writtenBy = attribute === null
    ? `The record's document as a whole, as mapping ${mapping} renders it.`
    : `Mapping ${mapping}, at \`${attribute}\`: the entry filling it, from the columns it reads.`;
  return { foundBy, writtenBy };
}
