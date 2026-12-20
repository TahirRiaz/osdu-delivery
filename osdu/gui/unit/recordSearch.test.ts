// How records are searched on the Records page and on a flow's Records tab (osdu/docs/reference/concepts/ledger.md, Finding
// records): the address a search is kept in, what it asks the ledger for, and what an empty answer says. Both pages read
// one module, so the same term and filters find the same records on each.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { isNarrowed, noneFound, recordSearchOf, recordSearchQuery } from "../src/features/delivery/recordSearch.ts";

const STATUSES = ["pending", "delivered", "held"];

function searchOf(address: string) {
  const params = new URLSearchParams(address);
  return recordSearchOf((name) => params.get(name), STATUSES);
}

describe("the search an address holds", () => {
  it("is nothing typed and nothing narrowed when the address names none", () => {
    const search = searchOf("tab=records&interface=welllogs");
    assert.deepEqual(search, { term: "", anywhere: false, status: null, access: "any", drifted: false, stepHeld: false });
    assert.equal(isNarrowed(search), false);
    assert.deepEqual(recordSearchQuery(search), {});
  });

  it("asks the ledger for the term, how it matches and every filter beside it", () => {
    const search = searchOf("q=%20NO%2016/2-10%20&mode=contains&status=held&accessRestricted=true&drifted=true&stepHeld=true");
    assert.equal(search.term, "NO 16/2-10");
    assert.equal(isNarrowed(search), true);
    assert.deepEqual(recordSearchQuery(search), {
      search: "NO 16/2-10", mode: "contains", status: "held", drifted: true, stepHeld: true, accessRestricted: true,
    });
  });

  it("opens the links the Delivery page's counts are", () => {
    assert.deepEqual(recordSearchQuery(searchOf("status=held")), { status: "held" });
    assert.deepEqual(recordSearchQuery(searchOf("drifted=true")), { drifted: true });
    assert.deepEqual(recordSearchQuery(searchOf("stepHeld=true")), { stepHeld: true });
    assert.deepEqual(recordSearchQuery(searchOf("incomplete=true")), { incomplete: true });
  });

  it("reads a status it does not know as none, so an old link still opens", () => {
    assert.equal(searchOf("status=parked").status, null);
  });

  it("leaves the mode out with nothing typed, where it would match every record", () => {
    assert.deepEqual(recordSearchQuery(searchOf("mode=contains")), {});
    assert.equal(isNarrowed(searchOf("mode=contains&q=x")), false);
  });
});

describe("what a search that lists nothing says", () => {
  it("says how a term matched, and the way to a looser match", () => {
    assert.match(noneFound(false, false, false), /^No record starts with that\..*Match anywhere/);
    assert.match(noneFound(true, false, false), /^No record holds that in its source key, label, OSDU id or ingestion file\.$/);
  });

  it("says the filters had a part in it", () => {
    assert.match(noneFound(false, true, false), /^No record the filters leave starts with that/);
    assert.match(noneFound(true, true, false), /^No record the filters leave holds that/);
  });

  it("never says there is none when matches were left unread", () => {
    const unfinished = noneFound(false, true, true);
    assert.match(unfinished, /^More records start with that than were read/);
    assert.doesNotMatch(unfinished, /No record/);
  });
});
