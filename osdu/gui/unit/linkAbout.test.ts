// What this product's pages say of the one thing they show, for the card of a link to them.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  assertionReportAbout, cacheAbout, deliveryAbout, dimensionAbout, explorerAbout, inventoryAbout, mappingAbout, namedTypes, osduRecordAbout,
  recordAbout, recordsAbout, removalAbout, submissionAbout, typeOfId, typeOfKind,
} from "../src/features/delivery/linkAbout.ts";

const WELL_LOG = "osdu:wks:work-product-component--WellLog:1.4.0";
const WELLBORE = "osdu:wks:master-data--Wellbore:1.3.0";
const row = (name: string | null, kind: string | null, recordObject = "[dw].[WellLog]") => ({ interface: name, kind, recordObject });

describe("a delivery flow", () => {
  it("says what it delivers, from where and to which partition", () => {
    assert.equal(deliveryAbout([row(null, WELL_LOG)], null, "dev"), "Delivers WellLog records from dw.WellLog to OSDU, partition dev");
    assert.equal(deliveryAbout([row(null, null, "${env:TABLE}")], null, null), "Delivers records to OSDU");
  });

  it("says what the interface in view delivers, and every type when none is picked", () => {
    const interfaces = [row("bores", WELLBORE, "dw.Wellbore"), row("logs", WELL_LOG)];
    assert.equal(deliveryAbout(interfaces, "logs", "dev"), "Delivers WellLog records from dw.WellLog to OSDU, partition dev");
    assert.equal(deliveryAbout(interfaces, null, "dev"), "Delivers Wellbore and WellLog records to OSDU, partition dev");
    assert.equal(deliveryAbout(interfaces, "gone", "dev"), "Delivers Wellbore and WellLog records to OSDU, partition dev");
  });

  it("names a few types and counts the rest", () => {
    assert.equal(namedTypes(["A", "B", "A", "C", "D"]), "A, B, C and D");
    assert.equal(namedTypes(["A", "B", "C", "D", "E"]), "A, B, C and 2 other types");
  });
});

describe("the records a page is narrowed to", () => {
  const every = { term: "", status: null, drifted: false };

  it("are said in words, and nothing when there are no bounds", () => {
    assert.equal(recordsAbout(every), undefined);
    assert.equal(recordsAbout({ ...every, status: "held", term: "F-12" }), "Held records, matching F-12");
    assert.equal(recordsAbout({ ...every, of: "issue" }), "Records that one issue keeps back");
    assert.equal(recordsAbout({ ...every, status: "delivered", drifted: true, flow: "well_logs" }), "Delivered and drifted records of well_logs");
  });
});

describe("a record", () => {
  it("is told by its type, its flow and its partition", () => {
    const targetId = "dev:work-product-component--WellLog:abc";
    assert.equal(recordAbout({ targetId, flowName: "well_logs", partition: "dev" }), "WellLog record that well_logs delivers to OSDU, partition dev");
    assert.equal(recordAbout({ targetId: null, flowName: null, partition: null }), "Record delivered to OSDU");
    assert.equal(osduRecordAbout(targetId, "dev"), "WellLog record as OSDU holds it, read live, partition dev");
  });
});

describe("what was sent and checked", () => {
  it("a submission says what came of it once it ended", () => {
    const sent = { flowName: "well_logs", status: "completed", receivedUtc: "2026-12-31T09:12:00Z", partition: "dev", delivered: 1200, held: 0, failed: 3 };
    assert.equal(submissionAbout(sent), "Records of well_logs sent to OSDU, 31 Dec 2026, 09:12 UTC, partition dev: 1,200 delivered, 3 failed");
    assert.equal(submissionAbout({ ...sent, status: "running" }), "Records of well_logs sent to OSDU, 31 Dec 2026, 09:12 UTC, partition dev");
  });

  it("an assertion report says what its checks came to", () => {
    const report = { flowName: "log_checks", status: "failed", startedUtc: "2026-12-31T09:12:00Z", partition: "dev", passed: 11, warned: 0, failed: 1, errored: 0 };
    assert.equal(assertionReportAbout(report), "Checks by log_checks of what OSDU holds, 31 Dec 2026, 09:12 UTC, partition dev: 11 passed, 1 failed");
    assert.ok(!assertionReportAbout({ ...report, status: "running" }).includes("passed"));
  });
});

describe("the explorer", () => {
  const start = { recordId: null, kind: null, group: null, text: "", values: 0, partition: "dev" };

  it("says what it shows, and nothing at its start", () => {
    assert.equal(explorerAbout(start), undefined);
    assert.equal(explorerAbout({ ...start, kind: "*:*:work-product-component--WellLog:*", text: "F-12", values: 2 }), "WellLog records OSDU holds, matching F-12, narrowed to 2 values, partition dev");
    assert.equal(explorerAbout({ ...start, group: "master-data", values: 1 }), "master-data records OSDU holds, narrowed to one value, partition dev");
    assert.equal(explorerAbout({ ...start, recordId: "dev:master-data--Wellbore:1", text: "x" }), "Wellbore record as OSDU holds it, read live, partition dev");
  });
});

describe("the other pages", () => {
  it("say what the one thing they show is for", () => {
    assert.equal(mappingAbout(WELL_LOG), "Turns source rows into WellLog 1.4.0 records for OSDU: which column fills each property");
    assert.equal(inventoryAbout(WELLBORE, "dev"), "Wellbore records OSDU holds, set against what was delivered, partition dev");
    assert.equal(dimensionAbout("The operators of the wells.", WELLBORE, "dev"), "The operators of the wells, partition dev");
    assert.match(dimensionAbout(null, WELLBORE, null), /^The distinct values found in Wellbore records/);
    assert.equal(removalAbout("well_logs", "dev"), "Takes the records of well_logs its source no longer holds out of OSDU, partition dev");
    assert.equal(cacheAbout("records", "Country", "dev"), "The Country values delivered records are looked up in, partition dev");
  });

  it("name no partition that is a reference nobody resolved", () => {
    assert.ok(!cacheAbout("setup", null, "${env:OSDU_DATA_PARTITION}").includes("env:"));
  });

  it("take a type from a kind and from an id, and none from a pattern", () => {
    assert.equal(typeOfKind(WELL_LOG), "WellLog");
    assert.equal(typeOfKind("*:*:master-data--*:*"), undefined);
    assert.equal(typeOfId("dev:master-data--Well:1"), "Well");
    assert.equal(typeOfId(null), undefined);
  });
});
