// What a page is called outside the workbench: the browser's title, and the name a pasted link reads as.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { pageTitle, sectionTitle } from "../src/lib/pageTitle.ts";

describe("a page's title", () => {
  it("names the page, the part of it in view and the product, in that order", () => {
    assert.equal(pageTitle("orders_ods", "Runs", "SQLFlow"), "orders_ods \u00b7 Runs \u00b7 SQLFlow");
  });

  it("leaves out what is not known", () => {
    assert.equal(pageTitle("orders_ods", undefined, "SQLFlow"), "orders_ods \u00b7 SQLFlow");
    assert.equal(pageTitle("  ", "", "SQLFlow"), "SQLFlow");
    assert.equal(pageTitle(), "");
  });

  it("says a name once when two parts are the same", () => {
    assert.equal(pageTitle("SQLFlow", "SQLFlow"), "SQLFlow");
    assert.equal(pageTitle("Runs", "runs", "SQLFlow"), "Runs \u00b7 SQLFlow");
  });

  it("keeps a name of several lines on one", () => {
    assert.equal(pageTitle(" Daily\n  revenue ", "SQLFlow"), "Daily revenue \u00b7 SQLFlow");
  });
});

describe("a section's title", () => {
  it("leads with the section, then the page it is on", () => {
    assert.equal(sectionTitle("Recent runs", "Home \u00b7 SQLFlow"), "Recent runs \u00b7 Home \u00b7 SQLFlow");
  });
});
