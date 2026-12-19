// What the Delivery page says of each delivery flow (osdu/docs/reference/concepts/gui-ledger.md, Delivery): the verdict a
// card leads with and where it sends a reader, the share in the ring's middle, the ring's arcs, the order the cards take,
// and the line of totals heading the page.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  cardOrder, deliveredPercent, flowVerdict, overviewSubtitle, percentOf, removalsRefused, removalsToApprove, removalVerdict, ringArcs, statusShares, type FlowCounts,
} from "../src/features/delivery/flowHealth.ts";

const NONE: FlowCounts = {
  total: 0, pending: 0, delivering: 0, delivered: 0, held: 0, failed: 0, deleted: 0, waiting: 0, drifted: 0, lastSubmission: null,
};

function counts(over: Partial<FlowCounts>): FlowCounts {
  return { ...NONE, ...over };
}

const COMPLETED = { submissionId: "s1", status: "completed", error: null };

describe("flowVerdict", () => {
  it("says a flow with no records has none yet, quietly", () => {
    const verdict = flowVerdict(NONE);
    assert.equal(verdict.kind, "empty");
    assert.equal(verdict.tone, "muted");
    assert.equal(verdict.headline, "No records yet");
    assert.equal(verdict.target, null);
  });

  it("says every record is delivered, with the count, and sends nowhere", () => {
    const verdict = flowVerdict(counts({ total: 98, delivered: 98, lastSubmission: COMPLETED }));
    assert.equal(verdict.kind, "delivered");
    assert.equal(verdict.tone, "success");
    assert.equal(verdict.headline, "All 98 delivered");
    assert.equal(verdict.target, null);
  });

  it("counts removed records beside the delivered ones", () => {
    const verdict = flowVerdict(counts({ total: 100, delivered: 98, deleted: 2 }));
    assert.equal(verdict.headline, "All 98 delivered, 2 removed");
    assert.match(verdict.explanation, /2 were removed/);
  });

  it("puts a failed submission before everything, linking the submission and quoting its error", () => {
    const verdict = flowVerdict(counts({
      total: 10, failed: 3, held: 2, lastSubmission: { submissionId: "abc", status: "failed", error: "The record table is missing" },
    }));
    assert.equal(verdict.kind, "submission-failed");
    assert.equal(verdict.tone, "destructive");
    assert.deepEqual(verdict.target, { submissionId: "abc" });
    assert.match(verdict.explanation, /: The record table is missing\. The submission's page/);
  });

  it("names failed and held records together and sends to the Issues tab", () => {
    const verdict = flowVerdict(counts({ total: 300, failed: 3, held: 254, delivered: 43, lastSubmission: COMPLETED }));
    assert.equal(verdict.kind, "failed");
    assert.equal(verdict.headline, "3 failed, 254 held");
    assert.deepEqual(verdict.target, { tab: "issues" });
  });

  it("says held records OSDU already holds are adoptable, and sends to the Delivery tab's Adopt when all are", () => {
    const all = flowVerdict(counts({ total: 254, held: 254, adoptable: 254 }));
    assert.equal(all.kind, "held");
    assert.equal(all.tone, "warning");
    assert.equal(all.headline, "254 held, all adoptable");
    assert.deepEqual(all.target, { tab: "delivery" });
    assert.match(all.explanation, /Every one is held because OSDU already holds a record/);

    const some = flowVerdict(counts({ total: 254, held: 254, adoptable: 4 }));
    assert.equal(some.headline, "254 held, 4 adoptable");
    assert.deepEqual(some.target, { tab: "issues" });
    assert.match(some.explanation, /4 of them are held/);

    const plain = flowVerdict(counts({ total: 10, held: 1, stranded: 1 }));
    assert.equal(plain.headline, "1 held");
    assert.match(plain.explanation, /1 record held back until its row changes/);
    assert.match(plain.explanation, /will not move by itself/);
  });

  it("puts drift after held records, sending to the drifted records", () => {
    const verdict = flowVerdict(counts({ total: 98, delivered: 98, drifted: 5 }));
    assert.equal(verdict.kind, "drifted");
    assert.equal(verdict.headline, "5 drifted since the last verify");
    assert.deepEqual(verdict.target, { tab: "records", drifted: true });
  });

  it("says a flow still delivering is moving, and how many are left", () => {
    const verdict = flowVerdict(counts({ total: 500, delivered: 160, pending: 300, delivering: 40 }));
    assert.equal(verdict.kind, "delivering");
    assert.equal(verdict.tone, "info");
    assert.equal(verdict.headline, "Delivering, 340 to go");
    assert.equal(verdict.moving, true);
    assert.deepEqual(verdict.target, { tab: "records", status: "pending" });

    const planning = flowVerdict(counts({ total: 0, lastSubmission: { submissionId: "s", status: "running", error: null } }));
    assert.equal(planning.headline, "Planning a submission");
    assert.equal(planning.moving, true);
    assert.equal(planning.target, null);
  });

  it("says what waits for the records it refers to", () => {
    const verdict = flowVerdict(counts({ total: 10, delivered: 8, waiting: 2 }));
    assert.equal(verdict.kind, "waiting");
    assert.equal(verdict.headline, "2 waiting for records they refer to");
    assert.deepEqual(verdict.target, { tab: "records", status: "waiting" });
  });

  it("says reverted records are blocked, without alarm", () => {
    const verdict = flowVerdict(counts({ total: 10, delivered: 9, reverted: 1 }));
    assert.equal(verdict.kind, "reverted");
    assert.equal(verdict.tone, "muted");
    assert.match(verdict.explanation, /It is blocked until its source changes/);
  });
});

describe("removalVerdict", () => {
  const WITHHELD = { flow: "welllog-02-ing", runId: "r1", withheld: 640, rows: 800, reason: "threshold" };

  it("says nothing when no removal waits on anyone", () => {
    assert.equal(removalVerdict(null), null);
    assert.equal(removalVerdict(undefined), null);
    assert.equal(removalVerdict({ awaiting: 0 }), null);
    assert.equal(removalVerdict({ awaiting: 0, keyMatch: { ...WITHHELD, withheld: 0 } }), null);
  });

  it("says rows a key match held left the source and wait for an approval, naming the flow and the share on hover", () => {
    const verdict = removalVerdict({ awaiting: 0, keyMatch: WITHHELD })!;
    assert.equal(verdict.kind, "removals");
    assert.equal(verdict.tone, "warning");
    assert.equal(verdict.headline, "640 rows left the source, held for approval");
    assert.match(verdict.explanation, /found 640 of 800 rows \(80%\) gone from its source/);
    assert.match(verdict.explanation, /no row is marked removed, so the removal flow finds nothing to take out/);
    assert.match(verdict.explanation, /Approve removals runs welllog-02-ing again letting through exactly these rows/);
    // The card says it; the flow's Delivery tab, where Approve removals sits beside Release blocked, acts on it.
    assert.deepEqual(verdict.target, { tab: "delivery" });
  });

  it("says the keys a removal holds go with an approval of the key match", () => {
    const verdict = removalVerdict({ awaiting: 12, keyMatch: WITHHELD })!;
    assert.match(verdict.explanation, /takes the 12 keys a removal already holds out with them/);
  });

  it("counts the keys a removal's guard holds when no key match held anything", () => {
    assert.equal(removalVerdict({ awaiting: 1 })!.headline, "1 removal held for approval");
    const verdict = removalVerdict({ awaiting: 640, keyMatch: null })!;
    assert.equal(verdict.headline, "640 removals held for approval");
    assert.match(verdict.explanation, /more than its guard lets through without a person/);
  });

  it("asks for the source to be checked, offering nothing to approve, when the key match read no key at all", () => {
    const verdict = removalVerdict({ awaiting: 3, keyMatch: { ...WITHHELD, reason: "empty-source" } })!;
    assert.equal(verdict.tone, "destructive");
    assert.equal(verdict.headline, "Source read no keys, nothing removed");
    assert.match(verdict.explanation, /Check what welllog-02-ing reads/);
    assert.deepEqual(verdict.target, { tab: "delivery" });
  });

  it("leads a card whose records are otherwise delivered, after failed and held ones", () => {
    const delivered = counts({ total: 800, delivered: 800, removals: { awaiting: 0, keyMatch: WITHHELD } });
    const verdict = flowVerdict(delivered);
    assert.equal(verdict.kind, "removals");
    assert.equal(flowVerdict(counts({ total: 800, failed: 1, removals: { awaiting: 5 } })).kind, "failed");
    assert.equal(flowVerdict(counts({ total: 800, held: 1, removals: { awaiting: 5 } })).kind, "held");
    assert.equal(flowVerdict(counts({ total: 800, delivered: 700, drifted: 2, removals: { awaiting: 5 } })).kind, "removals");
  });
});

describe("removals OSDU refused", () => {
  const WITHHELD = { flow: "welllog-02-ing", runId: "r1", withheld: 248, rows: 277, reason: "threshold" };

  it("says how many OSDU refused, why, and that the flow's Delivery tab leaves them in OSDU", () => {
    const verdict = removalVerdict({ awaiting: 0, refused: 248 })!;
    assert.equal(verdict.kind, "removals");
    assert.equal(verdict.tone, "warning");
    assert.equal(verdict.headline, "248 removals OSDU refused");
    assert.match(verdict.explanation, /no owner of them \(acl\.owners\), so they stay in OSDU and every removal run tries again/);
    assert.match(verdict.explanation, /Leave in OSDU on the flow's Delivery tab marks them removed in this ledger/);
    assert.deepEqual(verdict.target, { tab: "delivery" });
    assert.equal(removalVerdict({ awaiting: 0, refused: 1 })!.headline, "1 removal OSDU refused");
  });

  it("says what waits for an approval first, the refusals being a figure and an action of their own", () => {
    assert.equal(removalVerdict({ awaiting: 0, keyMatch: WITHHELD, refused: 5 })!.headline, "248 rows left the source, held for approval");
    assert.equal(removalVerdict({ awaiting: 3, held: { flow: "f", entry: "e" }, refused: 5 })!.headline, "3 removals held for approval");
  });

  it("counts none when OSDU refused none, or from a control plane that predates it", () => {
    assert.equal(removalsRefused(null), 0);
    assert.equal(removalsRefused({ awaiting: 4 }), 0);
    assert.equal(removalsRefused({ awaiting: 0, refused: -1 }), 0);
    assert.equal(removalsRefused({ awaiting: 0, refused: 7 }), 7);
    assert.equal(removalVerdict({ awaiting: 0, refused: 0 }), null);
  });

  it("is not counted among the removals an approval lets through", () => {
    assert.equal(removalsToApprove({ awaiting: 0, refused: 9 }), 0);
  });
});

describe("removalsToApprove", () => {
  const WITHHELD = { flow: "welllog-02-ing", runId: "r1", withheld: 248, rows: 277, reason: "threshold" };
  const HELD = { flow: "welllog-04-removal", entry: "WellLog" };

  it("counts the rows a key match held, with the keys a removal already holds, which the same approval takes out", () => {
    assert.equal(removalsToApprove({ awaiting: 0, keyMatch: WITHHELD }), 248);
    assert.equal(removalsToApprove({ awaiting: 12, held: HELD, keyMatch: WITHHELD }), 260);
  });

  it("counts the keys a removal's guard holds when no key match held rows", () => {
    assert.equal(removalsToApprove({ awaiting: 40, held: HELD }), 40);
    assert.equal(removalsToApprove({ awaiting: 40, held: HELD, keyMatch: { ...WITHHELD, withheld: 0 } }), 40);
  });

  it("counts none when nothing waits, when no removal holds the keys, and for a source read that landed no key", () => {
    assert.equal(removalsToApprove(null), 0);
    assert.equal(removalsToApprove(undefined), 0);
    assert.equal(removalsToApprove({ awaiting: 0 }), 0);
    assert.equal(removalsToApprove({ awaiting: 5, held: null }), 0);
    assert.equal(removalsToApprove({ awaiting: 0, keyMatch: { ...WITHHELD, reason: "empty-source" } }), 0);
  });
});

describe("deliveredPercent", () => {
  it("has no share for a flow with no records", () => {
    assert.equal(deliveredPercent({ total: 0, delivered: 0 }), null);
  });

  it("never says 100% while a record is not delivered, and says <1% for a sliver", () => {
    assert.equal(deliveredPercent({ total: 1000, delivered: 999 }), "99%");
    assert.equal(deliveredPercent({ total: 1000, delivered: 1000 }), "100%");
    assert.equal(deliveredPercent({ total: 1000, delivered: 3 }), "<1%");
    assert.equal(deliveredPercent({ total: 254, delivered: 0 }), "0%");
  });

  it("rounds a part's share in a tooltip, with <1% for a sliver", () => {
    assert.equal(percentOf(1, 3), "33%");
    assert.equal(percentOf(1, 1000), "<1%");
    assert.equal(percentOf(0, 0), "0%");
  });
});

describe("ringArcs", () => {
  const C = 100;

  it("draws one status as the whole circle", () => {
    assert.deepEqual(ringArcs(statusShares(counts({ total: 98, delivered: 98 })), C, 2, 3), [{ key: "delivered", start: 0, length: C }]);
  });

  it("draws nothing for a flow with no records", () => {
    assert.deepEqual(ringArcs(statusShares(NONE), C, 2, 3), []);
  });

  it("shares the circle by count, with a gap between arcs, in the order a record moves", () => {
    const arcs = ringArcs(statusShares(counts({ total: 100, delivered: 50, held: 50 })), C, 2, 3);
    assert.deepEqual(arcs.map((arc) => arc.key), ["delivered", "held"]);
    assert.equal(arcs[0]!.length, 48);
    assert.equal(arcs[1]!.length, 48);
    assert.equal(arcs[1]!.start, arcs[0]!.start + 48 + 2);
    const drawn = arcs.reduce((sum, arc) => sum + arc.length, 0) + 2 * arcs.length;
    assert.ok(Math.abs(drawn - C) < 1e-9);
  });

  it("keeps a single failure among thousands visible", () => {
    const arcs = ringArcs(statusShares(counts({ total: 10001, delivered: 10000, failed: 1 })), C, 2, 3);
    const failed = arcs.find((arc) => arc.key === "failed")!;
    assert.equal(failed.length, 3);
    const drawn = arcs.reduce((sum, arc) => sum + arc.length, 0) + 2 * arcs.length;
    assert.ok(Math.abs(drawn - C) < 1e-9);
  });
});

describe("cardOrder", () => {
  const flow = (name: string, elsewhere = false, relativePath = `${name}.flow.yaml`) => ({ name, relativePath, elsewhere });

  it("goes by name, case aside and the numbers in it by value, and puts the flows of other partitions last, by name too", () => {
    const flows = [
      flow("wellbore-delivery"),
      flow("Zeta-delivery", true),
      flow("well-10-delivery"),
      flow("Alpha-delivery"),
      flow("beta-delivery", true),
      flow("well-2-delivery"),
    ];
    assert.deepEqual(cardOrder(flows).map((index) => flows[index]!.name), [
      "Alpha-delivery", "well-2-delivery", "well-10-delivery", "wellbore-delivery", "beta-delivery", "Zeta-delivery",
    ]);
  });

  it("orders two flows of one name by their path, and keeps the order they came in when the path is the same too", () => {
    const flows = [flow("wells", false, "b/wells.flow.yaml"), flow("wells", false, "a/wells.flow.yaml"), flow("wells", false, "a/wells.flow.yaml")];
    assert.deepEqual(cardOrder(flows), [1, 2, 0]);
  });
});

describe("overviewSubtitle", () => {
  // Counts are grouped as the machine's locale groups them, as the page draws them.
  const n = (value: number) => value.toLocaleString();
  const totals = { total: 12901, delivered: 10231, pending: 0, held: 2670, failed: 0, drifted: 0 };

  it("says the share delivered and only the counts that ask for someone", () => {
    assert.equal(
      overviewSubtitle(10, "dev", totals, 1),
      `10 delivery flows in dev: 79% of ${n(12901)} records delivered; ${n(2670)} held. 1 flow needs attention.`,
    );
  });

  it("reads as one fact when everything is delivered", () => {
    assert.equal(
      overviewSubtitle(1, null, { ...totals, delivered: 12901, held: 0 }, 0),
      `1 delivery flow: all ${n(12901)} records delivered.`,
    );
  });

  it("says when the flows hold no records", () => {
    assert.equal(overviewSubtitle(2, "dev", { ...totals, total: 0, delivered: 0, held: 0 }, 0), "2 delivery flows in dev, holding no records yet.");
  });

  it("names the restricted records beside the delivered ones they are counted in, never adding them", () => {
    assert.equal(
      overviewSubtitle(1, null, { ...totals, delivered: 12901, held: 0, accessRestricted: 42 }, 0),
      `1 delivery flow: all ${n(12901)} records delivered; 42 restricted.`,
    );
    assert.equal(
      overviewSubtitle(10, "dev", { ...totals, drifted: 3, accessRestricted: 1200 }, 0),
      `10 delivery flows in dev: 79% of ${n(12901)} records delivered; ${n(2670)} held, 3 drifted, ${n(1200)} restricted.`,
    );
    assert.equal(overviewSubtitle(1, null, { ...totals, delivered: 12901, held: 0, accessRestricted: 0 }, 0), `1 delivery flow: all ${n(12901)} records delivered.`);
  });
});
