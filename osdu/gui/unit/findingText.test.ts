// How a flow's findings read on its Issues tab (osdu/docs/reference/concepts/record-lifecycle.md, Findings).

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  findingAttribute, findingMatches, findingOrigin, findingRows, findingSamplesText, findingsHintText, findingsSummaryText, findingText,
} from "../src/features/delivery/findingText.ts";
import { issueHeadline, issueHolds } from "../src/features/delivery/issueText.ts";

const invalid = {
  finding: "00000000000000ab",
  kind: "invalid" as const,
  property: "data.Curves[].CurveUnit",
  rule: "pattern",
  records: 12,
  lastFoundUtc: "2026-12-03T10:00:00Z",
  shared: "'<value>' does not match ^[A-Z]+$",
};

const assertion = {
  finding: "00000000000000cd",
  kind: "assertion" as const,
  property: "",
  rule: "depth-ordered",
  records: 40,
  lastFoundUtc: "2026-12-02T10:00:00Z",
  shared: "the top is below the base",
};

const restricted = { missing: "00000000000000ef", records: 12, example: { incompleteMissing: ["osdu.data.SpudDate", "osdu.data.Operator"] } };

describe("a finding's text", () => {
  it("is headed by the property it is at, as a blocked record's error is", () => {
    const text = findingText("data.Curves[].CurveUnit", "'<value>' does not match");
    const { property, reason } = issueHeadline(issueHolds(text)[0]);
    assert.equal(property, "data.Curves[].CurveUnit");
    assert.equal(reason, "'<value>' does not match");
  });

  it("is its words alone for the document as a whole", () => {
    assert.equal(findingText("", "the record names no kind"), "the record names no kind");
  });
});

describe("the findings list", () => {
  it("holds the issues and the restricted groups together, the most records first, ties as the answer gives them", () => {
    const rows = findingRows([invalid, assertion], [restricted]);
    assert.deepEqual(rows.map((row) => [row.kind, row.records]), [["assertion", 40], ["invalid", 12], ["restricted", 12]]);
  });

  it("says what a restricted group misses, and keeps no time or rule for it", () => {
    const [row] = findingRows([], [restricted]);
    assert.equal(row.id, "00000000000000ef");
    assert.equal(row.text, "Missing: osdu.data.SpudDate; osdu.data.Operator");
    assert.equal(row.rule, "");
    assert.equal(row.lastUtc, null);
    assert.equal(findingRows([], [{ ...restricted, example: { incompleteMissing: null } }])[0].text, "Missing: values the mapping marks as needed for full access");
  });

  it("is filtered by words, rule, id start or kind, ignoring case", () => {
    const [row] = findingRows([invalid], []);
    assert.ok(findingMatches(row, ""));
    assert.ok(findingMatches(row, "curveunit"));
    assert.ok(findingMatches(row, "PATTERN"));
    assert.ok(findingMatches(row, "0000000000"));
    assert.ok(findingMatches(row, "invalid"));
    assert.ok(!findingMatches(row, "assertion"));
    assert.ok(!findingMatches(row, "ab"));
  });
});

describe("what the findings say of themselves", () => {
  it("counts records and issues", () => {
    assert.equal(findingsSummaryText(1, 1), "1 record with findings in 1 issue");
    assert.equal(findingsSummaryText(1234, 3), "1,234 records with findings in 3 issues");
  });

  it("tells the blocked view there is more to look at, or nothing", () => {
    assert.equal(findingsHintText(0, 0), null);
    assert.equal(findingsHintText(5, 0), "5 records with findings");
    assert.equal(findingsHintText(1, 2), "1 record with findings, 2 restricted until complete");
    assert.equal(findingsHintText(0, 1), "1 restricted until complete");
  });

  it("says what its samples show", () => {
    assert.equal(findingSamplesText(0, 4, "set"), "none left: its records were checked again since");
    assert.equal(findingSamplesText(1, 1, "set"), "its one record");
    assert.equal(findingSamplesText(1, 9, "rows"), "1 of its 9 records");
    assert.equal(findingSamplesText(3, 9, "rows"), "3 records naming values of their own, the most recently found first");
    assert.equal(findingSamplesText(3, 9, "set"), "the same in all 3, the most recently found first");
  });
});

describe("where a finding comes from", () => {
  it("names the attribute as the mapping's check names it, and none for the document as a whole", () => {
    assert.equal(findingAttribute("data.Curves[].CurveUnit"), "osdu.data.Curves[].CurveUnit");
    assert.equal(findingAttribute(""), null);
  });

  it("says a schema finding was found by the delivery's schema check, by its rule, at the mapping's attribute", () => {
    const origin = findingOrigin(invalid, "WellLog@1.4.0", "osdu:wks:work-product-component--WellLog:1.4.0");
    assert.equal(origin.foundBy, "The schema check every delivery makes of each record it renders, against the schema of osdu:wks:work-product-component--WellLog:1.4.0: rule `pattern`.");
    assert.equal(origin.writtenBy, "Mapping WellLog@1.4.0, at `osdu.data.Curves[].CurveUnit`: the entry filling it, from the columns it reads.");
  });

  it("says an assertion was found by the mapping's own assertion, of the document as a whole when it names no property", () => {
    const origin = findingOrigin(assertion, "WellLog@1.4.0", null);
    assert.equal(origin.foundBy, "An assertion of mapping WellLog@1.4.0 `depth-ordered`, judged on each record a delivery renders.");
    assert.equal(origin.writtenBy, "The record's document as a whole, as mapping WellLog@1.4.0 renders it.");
  });

  it("says the kind's schema without naming one the listing does not know", () => {
    assert.match(findingOrigin({ ...invalid, rule: "" }, "WellLog@1.4.0", null).foundBy, /against the schema of the kind it delivers: rule of that schema\.$/);
  });
});
