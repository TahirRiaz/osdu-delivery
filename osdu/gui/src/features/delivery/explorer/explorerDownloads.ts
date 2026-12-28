// What the explorer can download of a record it shows (osdu/docs/reference/concepts/explorer-downloads.md): the file of a dataset record, and the curves the Wellbore DDMS holds for one of its records. Pure, so the unit
// suite reads it; RecordDownloads.tsx asks for them.

import { withoutVersion } from "../osduDocument.ts";
import { idParts } from "../osduRecordModel.ts";

/** The types the Wellbore DDMS keeps curves for (DdmsCatalog.WellboreDdmsCollections), with what a reader calls them. */
const CURVE_TYPES: ReadonlyMap<string, string> = new Map([
  ["WellLog", "curves"],
  ["WellboreTrajectory", "stations"],
  ["PPFGDataset", "curves"],
  ["WellPressureTestRawMeasurement", "measurements"],
]);

/** The dataset of one file `value` names, without its version; null for any other value, a file collection included. */
export function fileDatasetOf(value: unknown): string | null {
  if (typeof value !== "string") {
    return null;
  }

  const parts = idParts(value);
  return parts.group === "dataset" && parts.type.startsWith("File.") && parts.type.length > "File.".length && parts.unique !== ""
    ? withoutVersion(value)
    : null;
}

/**
 * What the Wellbore DDMS holds beside the record, as a reader calls it (curves, stations, measurements); null for a record
 * it holds none for: one of another type, or one no curves were ever written to, which has no link to them.
 */
export function curvesOf(id: string, record: Readonly<Record<string, unknown>>): string | null {
  const parts = idParts(id);
  const called = parts.group === "work-product-component" ? CURVE_TYPES.get(parts.type) : undefined;
  const link = member(member(member(record.data, "ExtensionProperties"), "wdms"), "bulkURI");
  return called !== undefined && typeof link === "string" && link !== "" ? called : null;
}

function member(value: unknown, name: string): unknown {
  return typeof value === "object" && value !== null && !Array.isArray(value) ? (value as Record<string, unknown>)[name] : undefined;
}
