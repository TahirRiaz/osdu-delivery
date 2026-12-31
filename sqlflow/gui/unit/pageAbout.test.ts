// What a page says of the one thing it shows, for the card of a link to it: what stays true, and no place or connection.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { pipelineAbout, plainTable, repositoryAbout, runAbout, runGroupAbout, utcMoment } from "../src/lib/pageAbout.ts";

const pipeline = { kindLabel: "Ingestion", runs: true, target: "[ods].[Orders]", relativePath: "sales/orders.flow.yaml", lifecycle: "production" };

describe("a pipeline", () => {
  it("is told by its kind, the table it loads and its project", () => {
    assert.equal(pipelineAbout(pipeline), "Ingestion flow that loads ods.Orders, project sales");
    assert.equal(pipelineAbout({ ...pipeline, lifecycle: "test" }), "Ingestion flow that loads ods.Orders, project sales, in test");
    assert.equal(pipelineAbout({ ...pipeline, target: null, relativePath: "orders.flow.yaml" }), "Ingestion flow");
    assert.equal(pipelineAbout({ ...pipeline, kindLabel: "Report", runs: false, target: null }), "Report, project sales");
  });

  it("names a target that is a table, and never a place or a reference", () => {
    assert.equal(plainTable("dw.Order Lines"), "dw.Order Lines");
    assert.equal(plainTable("[db].[dw].[Order-Line]"), "dw.Order-Line");
    assert.equal(plainTable("db.dw.Orders"), "dw.Orders");
    assert.equal(plainTable("[db].[dw].[Orders.2026]"), "dw.Orders.2026");
    for (const target of ["abfss://raw@account.dfs.core.windows.net/orders", "${env:TARGET}.dbo.Orders", "C:\\data\\out.csv", "/mnt/raw", "", null, undefined]) {
      assert.equal(plainTable(target), undefined, String(target));
    }
  });
});

describe("a run", () => {
  const run = { kindLabel: "Ingestion", status: "succeeded", askedUtc: "2026-12-31T09:12:44", rowsLoaded: 1204, resultJson: null };

  it("is told by when it was asked for, how it ended and what it loaded", () => {
    assert.equal(runAbout(run), "Ingestion run of 31 Dec 2026, 09:12 UTC: succeeded, 1,204 rows loaded");
    assert.equal(runAbout({ ...run, rowsLoaded: 1 }), "Ingestion run of 31 Dec 2026, 09:12 UTC: succeeded, 1 row loaded");
    assert.equal(runAbout({ ...run, rowsLoaded: null }), "Ingestion run of 31 Dec 2026, 09:12 UTC: succeeded");
    assert.equal(runAbout({ ...run, status: "failed" }), "Ingestion run of 31 Dec 2026, 09:12 UTC: failed");
  });

  it("of a kind that counts something else says that, in the kind's words", () => {
    const measure = (counts: Readonly<Record<string, number>>) => ({ moved: counts.sent ?? 0, label: "messages sent", problems: counts.lost ?? 0, problemsLabel: "lost" });
    const about = (resultJson: string | null) => runAbout({ ...run, kindLabel: "Mail", rowsLoaded: 7, resultJson, measure }).split("UTC: ")[1];
    assert.equal(about('{"sent":1200,"lost":3,"note":"x","share":0.5}'), "succeeded, 1,200 messages sent, 3 lost");
    assert.equal(about('{"sent":0}'), "succeeded");
    for (const result of [null, "[]", "7", "not json"]) {
      assert.equal(about(result), "succeeded", String(result));
    }
  });

  it("is not said to be under way, which a card in a chat would go on saying", () => {
    for (const status of ["queued", "running"]) {
      assert.equal(runAbout({ kindLabel: "Copy", status, askedUtc: "2026-01-02T23:05:00Z", rowsLoaded: 12, resultJson: null }), "Copy run of 2 Jan 2026, 23:05 UTC");
    }
  });
});

describe("runs started together", () => {
  const group = { split: false, memberCount: 12, askedUtc: "2026-12-31T06:00:00Z", endedUtc: "2026-12-31T06:20:00Z", succeeded: 12, failed: 0 };

  it("say how many, from when, and how they ended", () => {
    assert.equal(runGroupAbout(group), "12 flows run together, 31 Dec 2026, 06:00 UTC: all succeeded");
    assert.equal(runGroupAbout({ ...group, succeeded: 10, failed: 2 }), "12 flows run together, 31 Dec 2026, 06:00 UTC: 2 failed");
    assert.equal(runGroupAbout({ ...group, succeeded: 11 }), "12 flows run together, 31 Dec 2026, 06:00 UTC");
    assert.equal(runGroupAbout({ ...group, endedUtc: null, succeeded: 3 }), "12 flows run together, 31 Dec 2026, 06:00 UTC");
    assert.equal(runGroupAbout({ ...group, split: true, memberCount: 4, succeeded: 4 }), "One run's work split in 4, 31 Dec 2026, 06:00 UTC: all succeeded");
  });
});

describe("a repository", () => {
  it("says which flows this environment takes, when not every one", () => {
    assert.match(repositoryAbout(null), /^Repository of flows: /);
    assert.match(repositoryAbout("production"), /those that have reached production/);
  });
});

describe("an instant", () => {
  it("is in UTC, whether or not it says so", () => {
    assert.equal(utcMoment("2026-03-29T00:30:00"), "29 Mar 2026, 00:30 UTC");
    assert.equal(utcMoment("2026-03-29T01:30:00+02:00"), "28 Mar 2026, 23:30 UTC");
  });
});
