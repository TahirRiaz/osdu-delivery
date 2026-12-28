// Links to a page and to a section of it: what may name a section, how an address takes one, what a link is on the
// clipboard, and that a sign-in on the way loses none of it.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  isSectionId, linkHtml, sectionAddress, sectionIdOf, sectionOfHash, signInAddress, withParameter,
} from "../src/lib/pageLink.ts";

describe("a section's name", () => {
  it("is lower-case words and digits between hyphens, starting with a letter", () => {
    for (const name of ["targets", "recent-runs", "step2", "units-a-day"]) {
      assert.equal(isSectionId(name), true, name);
    }

    for (const name of ["", "Targets", "2-steps", "-a", "a-", "a--b", "a b", "a=b", "code=abc&state=1"]) {
      assert.equal(isSectionId(name), false, name);
    }
  });

  it("is read from an address's fragment, and from no other fragment", () => {
    assert.equal(sectionOfHash("#recent-runs"), "recent-runs");
    assert.equal(sectionOfHash(""), null);
    assert.equal(sectionOfHash("#"), null);
    // What Microsoft's sign-in answers with is a fragment too, and names no section.
    assert.equal(sectionOfHash("#code=0.AAA&state=xyz"), null);
  });

  it("is made from what a heading says", () => {
    assert.equal(sectionIdOf("Runs by state"), "runs-by-state");
    assert.equal(sectionIdOf("Search & replace"), "search-replace");
    assert.equal(sectionIdOf("  2 M\u00e5linger  "), "malinger");
    assert.equal(sectionIdOf("\u6cb9\u4e95"), null);
    assert.equal(sectionIdOf("42"), null);
  });
});

describe("a section's address", () => {
  it("is the page's own, the query kept and another section replaced", () => {
    assert.equal(sectionAddress("https://x.test/runs?tab=log", "steps"), "https://x.test/runs?tab=log#steps");
    assert.equal(sectionAddress("https://x.test/runs?tab=log#files", "steps"), "https://x.test/runs?tab=log#steps");
  });
});

describe("a parameter of an address", () => {
  it("is replaced where the address names it", () => {
    assert.equal(withParameter("/records?q=a%20b&scope=dev#x", "scope", "prod"), "/records?q=a+b&scope=prod#x");
  });

  it("leaves an address that does not name it, or already says so, as it is", () => {
    assert.equal(withParameter("/records", "scope", "prod"), "/records");
    assert.equal(withParameter("/records?q=a%20b", "scope", "prod"), "/records?q=a%20b");
    assert.equal(withParameter("/records?q=a%20b&scope=prod", "scope", "prod"), "/records?q=a%20b&scope=prod");
  });
});

describe("a link on the clipboard", () => {
  it("is the name, opening the address, with nothing of either read as markup", () => {
    assert.equal(
      linkHtml("<b>\"A\" & 'B'</b>", "https://x.test/?a=1&b=\"2\""),
      "<a href=\"https://x.test/?a=1&amp;b=&quot;2&quot;\">&lt;b&gt;&quot;A&quot; &amp; &#39;B&#39;&lt;/b&gt;</a>");
  });
});

describe("a sign-in on the way to a page", () => {
  it("goes back to the page with its query and its section", () => {
    const address = signInAddress({ pathname: "/pipelines/1", search: "?tab=runs&q=a%26b", hash: "#recent-runs" });
    assert.equal(new URL(address, "https://x.test").searchParams.get("returnTo"), "/pipelines/1?tab=runs&q=a%26b#recent-runs");
  });
});
