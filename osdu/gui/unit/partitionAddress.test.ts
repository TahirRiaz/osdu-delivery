// The partition in a page's address and the one in the title bar: which of the two gives way, and what the addresses of
// the tabs out of view become when another one is picked.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { inPartition, keepsItsPartition, partitionStep } from "../src/features/delivery/partitionAddress.ts";

describe("the partition an address names, beside the title bar's", () => {
  it("is taken from a link", () => {
    assert.equal(partitionStep("prod", "dev", null, true), "adopt");
    assert.equal(partitionStep("prod", null, null, true), "adopt");
    // Another link, on a page that named one already.
    assert.equal(partitionStep("test", "dev", "dev", true), "adopt");
  });

  it("gives way to one picked after the link was opened", () => {
    assert.equal(partitionStep("prod", "dev", "prod", true), "tell");
  });

  it("gives way when the catalog has no partition by that name", () => {
    assert.equal(partitionStep("gone", "dev", null, false), "tell");
    assert.equal(partitionStep("gone", null, null, false), "none");
  });

  it("is left alone where the two agree, or the address names none", () => {
    assert.equal(partitionStep("dev", "dev", null, true), "none");
    assert.equal(partitionStep(null, "dev", null, true), "none");
    assert.equal(partitionStep(null, null, null, true), "none");
  });
});

describe("a tab out of view, once another partition is picked", () => {
  it("goes back to the same page in that partition", () => {
    assert.equal(inPartition("/delivery/records?q=A-1&partition=dev", "prod"), "/delivery/records?q=A-1&partition=prod");
    assert.equal(inPartition("/runs/7?tab=log", "prod"), "/runs/7?tab=log");
  });

  it("keeps an inventory's report in the partition the inventory is of", () => {
    const report = "/delivery/inventories?partition=dev&inventory=3";
    assert.equal(keepsItsPartition(report), true);
    assert.equal(inPartition(report, "prod"), report);
    assert.equal(keepsItsPartition("/delivery/inventories?partition=dev"), false);
  });
});
