// The partition a page's address names (`?partition=`), kept in step with the one picked in the title bar.
import { withParameter } from "../../../../../sqlflow/gui/src/lib/pageLink.ts";

/** What an address calls for, next to the partition the title bar holds. */
export type PartitionStep =
  /** A link brought it: the title bar takes the address's. */
  | "adopt"
  /** Another one was picked since: the address takes the title bar's. */
  | "tell"
  /** They agree, or one of them names none. */
  | "none";

/**
 * Which way a partition goes between an address that names one and the title bar. A link brings its partition once:
 * `seen` is the one the address named when it was last looked at, so what the title bar holds after that (another one
 * picked) goes into the address instead of being undone by it. `known` is false for a name the catalog has no partition
 * by, which no link makes the title bar's.
 */
export function partitionStep(linked: string | null, active: string | null, seen: string | null, known: boolean): PartitionStep {
  if (linked === null || linked === active) {
    return "none";
  }

  if (linked !== seen && known) {
    return "adopt";
  }

  return active === null ? "none" : "tell";
}

/**
 * Whether the page at an address keeps the partition it names whichever one the title bar holds: an inventory is
 * numbered within its partition, so its report is that partition's and says so when the title bar is in another.
 */
export function keepsItsPartition(address: string): boolean {
  return /[?&]inventory=/.test(address);
}

/** The address an open tab goes back to once another partition is picked: the same page, in that one. */
export function inPartition(address: string, partition: string): string {
  return keepsItsPartition(address) ? address : withParameter(address, "partition", partition);
}
