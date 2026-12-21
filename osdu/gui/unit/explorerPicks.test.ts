// How the explorer's condition editor checks the values listed under a property: one checked is the value compared, a
// second checked turns the condition into one on several, text typed is replaced rather than kept, and a condition on
// several left with one is applied as one.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { askedAs, checksSeveral, pickValue, type PickCondition, type PickState } from "../src/features/delivery/explorer/explorerPicks.ts";

const keyword: PickCondition[] = ["is", "isNot", "anyOf", "noneOf", "startsWith", "exists", "missing"];
const text: PickCondition[] = ["contains", ...keyword];
const boolean: PickCondition[] = ["is", "exists", "missing"];
const listed = ["COMPOSITE", "CORE", "WIRELINE"];

const state = (condition: PickCondition, value = "", values: string[] = []): PickState => ({ condition, value, values });

describe("pickValue", () => {
  it("checks the first value as the one compared", () => {
    assert.deepEqual(pickValue(state("is"), "CORE", listed, keyword), state("is", "CORE"));
  });

  it("turns is into is one of when a second value is checked beside one listed", () => {
    assert.deepEqual(pickValue(state("is", "CORE"), "WIRELINE", listed, keyword), state("anyOf", "", ["CORE", "WIRELINE"]));
  });

  it("turns is not into is none of when a second value is checked", () => {
    assert.deepEqual(pickValue(state("isNot", "CORE"), "COMPOSITE", listed, keyword), state("noneOf", "", ["CORE", "COMPOSITE"]));
  });

  it("checks and unchecks under a condition on several values", () => {
    const two = state("anyOf", "", ["CORE", "WIRELINE"]);
    assert.deepEqual(pickValue(two, "COMPOSITE", listed, keyword).values, ["CORE", "WIRELINE", "COMPOSITE"]);
    assert.deepEqual(pickValue(two, "CORE", listed, keyword), state("anyOf", "", ["WIRELINE"]));
  });

  it("unchecks the one value compared when it is clicked again", () => {
    assert.deepEqual(pickValue(state("is", "CORE"), "CORE", listed, keyword), state("is"));
  });

  it("replaces text being typed that is not a value listed", () => {
    assert.deepEqual(pickValue(state("is", "COR"), "CORE", listed, keyword), state("is", "CORE"));
  });

  it("asks a value picked under words or a start whole, and replaces the words", () => {
    assert.deepEqual(pickValue(state("contains", "b-2"), "Wellbore B-2 B", ["Wellbore B-2 A", "Wellbore B-2 B"], text), state("is", "Wellbore B-2 B"));
    assert.deepEqual(pickValue(state("startsWith", "CO"), "CORE", listed, keyword), state("is", "CORE"));
  });

  it("replaces the value where the property takes one only, as a boolean does", () => {
    assert.deepEqual(pickValue(state("is", "true"), "false", ["true", "false"], boolean), state("is", "false"));
  });
});

describe("checksSeveral", () => {
  it("offers a box to tick where a second value can be checked", () => {
    assert.equal(checksSeveral("is", keyword), true);
    assert.equal(checksSeveral("contains", text), true);
    assert.equal(checksSeveral("noneOf", keyword), true);
    assert.equal(checksSeveral("is", boolean), false);
    assert.equal(checksSeveral("range", ["range", "is", "anyOf"]), false);
  });
});

describe("askedAs", () => {
  it("applies a condition on several left with one value as is, or is not", () => {
    assert.deepEqual(askedAs(state("anyOf", "", ["CORE"]), keyword), state("is", "CORE"));
    assert.deepEqual(askedAs(state("noneOf", "", ["CORE"]), keyword), state("isNot", "CORE"));
  });

  it("keeps a condition on several values, none, or one the property cannot ask as is", () => {
    assert.deepEqual(askedAs(state("anyOf", "", ["CORE", "WIRELINE"]), keyword), state("anyOf", "", ["CORE", "WIRELINE"]));
    assert.deepEqual(askedAs(state("anyOf"), keyword), state("anyOf"));
    assert.deepEqual(askedAs(state("anyOf", "", ["CORE"]), ["anyOf"]), state("anyOf", "", ["CORE"]));
  });
});
