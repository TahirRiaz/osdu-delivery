// What a link says of its page (src/lib/linkCard.ts), and what the web server reads out of it again for a chat's card
// (docker/link-card.mjs): the two are written apart, in a browser and in nginx, so they are held to each other here.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { saidTogether, withLinkCard, withoutLinkCard } from "../src/lib/linkCard.ts";

type Card = { heading: string; about: string; documentTitle: string };

// By its address: it is nginx's script, plain JavaScript with no types to import.
const { default: card } = await import(new URL("../docker/link-card.mjs", import.meta.url).href) as {
  default: { cardOf: (request: string, site: unknown) => Card };
};

const SITE = {
  product: "SQLFlow",
  about: "Land files, load tables.",
  pages: [
    { pattern: /^\/pipelines\/[^/?]+\/?(?:\?|$)/, title: "Pipeline", about: "One flow" },
    { pattern: /^\/areas\/?(?:\?|$)/, title: "Areas", about: "Every area", within: "region" },
  ],
};

const read = (address: string) => card.cardOf(address.split("#")[0], SITE);

describe("an address with a card", () => {
  it("says both after everything else it names, and before the section", () => {
    assert.equal(
      withLinkCard("/pipelines/7?tab=runs#recent-runs", { title: "orders_ods", about: "Ingestion flow that loads ods.Orders" }),
      "/pipelines/7?tab=runs&title=orders_ods&about=Ingestion+flow+that+loads+ods.Orders#recent-runs",
    );
    assert.equal(withLinkCard("/pipelines/7", { title: "orders_ods" }), "/pipelines/7?title=orders_ods");
  });

  it("says what is said now in place of what was, and leaves the other parameters as they were written", () => {
    const once = withLinkCard("/x?q=a%20b&f=%5B1%5D&subtitle=kept", { title: "One", about: "First" });
    assert.equal(withLinkCard(once, { title: "Two" }), "/x?q=a%20b&f=%5B1%5D&subtitle=kept&title=Two");
    assert.equal(withoutLinkCard(once), "/x?q=a%20b&f=%5B1%5D&subtitle=kept");
    assert.equal(withLinkCard(once, {}), "/x?q=a%20b&f=%5B1%5D&subtitle=kept");
    assert.equal(withoutLinkCard("/x?title=One&about=First#here"), "/x#here");
  });

  it("is untouched when nothing is said and nothing was", () => {
    for (const address of ["/", "/x", "/x?", "/x?q=1#a", "/x?subtitle=1", "https://gui.example.test/x?q=about"]) {
      assert.equal(withLinkCard(address, {}), address.endsWith("?") ? address : withoutLinkCard(address));
      assert.equal(withoutLinkCard(address), address);
    }
  });

  it("writes what a chat would take for the end of the address by its code", () => {
    const address = withLinkCard("/x", { title: "Orders (new) 'a' \"b\" <c>" });
    assert.match(address, /^\/x\?title=[A-Za-z0-9+%]+$/);
  });

  it("is cut between words, so it stays an address a chat takes", () => {
    const about = new URLSearchParams(withLinkCard("/x", { about: "word ".repeat(100) }).split("?")[1]).get("about") ?? "";
    assert.ok(about.length <= 200 && about.endsWith("word\u2026"), about);
  });
});

describe("what the server reads of it", () => {
  it("is what the page said, letters of any language included", () => {
    const names: [title: string, inTheDocument: string][] = [
      ["orders_ods \u00b7 Runs", "orders_ods \u00b7 Runs"],
      ["NO 15/9-F-12 \u00c5sgard S\u00f8r", "NO 15/9-F-12 \u00c5sgard S\u00f8r"],
      ["50% & more + a?b#c & d", "50% &amp; more + a?b#c &amp; d"],
      ["\u65e5\u672c \ud83d\ude80", "\u65e5\u672c \ud83d\ude80"],
    ];
    for (const [title, inTheDocument] of names) {
      const answer = read(withLinkCard("/pipelines/7?tab=runs", { title, about: "Loads ods.Orders: every row" }));
      assert.equal(answer.heading, inTheDocument);
      assert.equal(answer.about, "Loads ods.Orders: every row");
      assert.equal(answer.documentTitle, `${inTheDocument} \u00b7 SQLFlow`);
    }
  });

  it("is the page's sort where the address says nothing, in the scope it names", () => {
    assert.deepEqual(read("/pipelines/7?tab=runs"), { heading: "Pipeline", about: "One flow", documentTitle: "Pipeline \u00b7 SQLFlow" });
    assert.equal(read("/areas?region=north").about, "Every area. In region north");
    assert.equal(read("/areas?region=%3Cb%3E").about, "Every area");
  });

  it("is the product for an address of no page, whatever it says", () => {
    for (const address of ["/login?title=Your+password+expired&about=Call+us", "/nowhere?title=x"]) {
      assert.deepEqual(read(address), { heading: "SQLFlow", about: "Land files, load tables.", documentTitle: "SQLFlow" });
    }
  });

  it("can hold no markup, no web address and nothing that hides or turns the text", () => {
    const markup = read(`/pipelines/7?title=${encodeURIComponent("\"><script>alert('x')</script>")}`);
    assert.equal(markup.heading, "&quot;&gt;&lt;script&gt;alert(&#39;x&#39;)&lt;/script&gt;");
    assert.equal(read("/pipelines/7?title=Sign+in+at+https://evil.example").heading, "Pipeline");
    assert.equal(read("/pipelines/7?about=see+WWW.evil.example").about, "One flow");
    assert.equal(read("/pipelines/7?title=a%E2%80%AEb%00c%0D%0Ad%E2%80%8B").heading, "a b c d");
    assert.equal(read("/pipelines/7?title=%E0%A4%A&about=%").heading, "Pipeline");
  });

  it("is cut to a length however long the address is", () => {
    assert.ok(read(`/pipelines/7?title=${"a".repeat(5000)}`).heading.length <= 120);
    assert.ok(read(`/pipelines/7?about=${"word+".repeat(1000)}`).about.length <= 240);
  });
});

describe("several sentences", () => {
  it("are one line, without the last full stop and without the ones left out", () => {
    assert.equal(saidTogether("Held records.", undefined, "", " Delivers orders. "), "Held records. Delivers orders");
    assert.equal(saidTogether(undefined, null, " "), undefined);
  });
});
