// The curves of a log's bulk data sent under another name than its source files give them
// (osdu/docs/reference/guides/bulk-data.md, Curves a redirect renames).

/** A curve sent under another name: the one in the source files, and the one in OSDU. */
export interface RenamedCurve {
  from: string;
  to: string;
}

/** The names the ledger keeps with a delivery, from the old name to the new one, as a list. */
export function renamedOf(names: Readonly<Record<string, string>>): RenamedCurve[] {
  return Object.entries(names).map(([from, to]) => ({ from, to }));
}

/** The renamed curves on one line: `AMP to CBL, TT to TTRA`. */
export function renamedText(renamed: readonly RenamedCurve[]): string {
  return renamed.map((curve) => `${curve.from} to ${curve.to}`).join(", ");
}
