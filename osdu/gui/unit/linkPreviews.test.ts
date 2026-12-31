// The cards a chat or a mail shows for a link to one of this product's pages whose address says nothing of it: every page
// the module adds is told by its sort, called what the menu calls it, and SQLFlow's tool has the web server say so.

import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { after, describe, it } from "node:test";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = fileURLToPath(new URL("../../..", import.meta.url));
const list = join(root, "osdu", "deploy", "docker", "link-previews.json");
const pages = JSON.parse(readFileSync(list, "utf8")) as { path: string; title: string }[];
const module = readFileSync(join(root, "osdu", "gui", "src", "module.tsx"), "utf8");
const folder = mkdtempSync(join(tmpdir(), "osdu-link-previews-"));
after(() => rmSync(folder, { recursive: true, force: true }));

describe("the pages a card names", () => {
  it("are those the module adds", () => {
    const routes = [...module.matchAll(/\{ path: "(\/delivery[^"]*)", component: /g)].map(([, path]) => path);
    assert.ok(routes.length > 15, `the module lists ${routes.length} pages`);
    assert.deepEqual(pages.map((page) => page.path).sort(), routes.sort());
  });

  it("are called what the menu calls them", () => {
    const entries = new Map([...module.matchAll(/label: "([^"]+)",\s+to: "(\/[^"]+)"/g)].map(([, label, to]) => [to, label]));
    assert.ok(entries.size > 10, `the module lists ${entries.size} menu entries`);
    for (const page of pages) {
      assert.equal(page.title, entries.get(page.path) ?? page.title, page.path);
    }
  });
});

describe("what the image's build writes for the web server", async () => {
  execFileSync(process.execPath, [
    join(root, "sqlflow", "gui", "docker", "link-previews.mjs"), join(root, "osdu", "gui", "index.html"), folder,
    join(root, "sqlflow", "gui", "docker", "link-previews.json"), list,
  ]);
  const site = (await import(pathToFileURL(join(folder, "site.mjs")).href) as { default: Record<string, (request: unknown) => string> }).default;
  const said = (request_uri: string) => [site.heading({ variables: { request_uri } }), site.about({ variables: { request_uri } })];

  it("tells SQLFlow's pages and this product's, each in the partition its address names", () => {
    assert.equal(said("/pipelines/306673b9-ef03-56f1-a6db-f90172d60462?tab=records&partition=dev")[0], "Pipeline");
    assert.equal(said("/delivery/records/3/abc%2F1?tab=osdu")[0], "Record");
    assert.deepEqual(said("/delivery?partition=dev"), [
      "Delivery", "Every delivery flow: what it has delivered to OSDU and what needs someone. In partition dev",
    ]);
    assert.equal(said("/delivery/unknown")[0], "OSDU Delivery");
  });

  it("says what the page said of itself, before its sort", () => {
    assert.deepEqual(
      said("/pipelines/7?partition=dev&title=well_logs+%C2%B7+Records&about=Delivers+WellLog+records+to+OSDU,+partition+dev"),
      ["well_logs \u00b7 Records", "Delivers WellLog records to OSDU, partition dev"],
    );
  });

  it("shows no picture, which would be the same on every link", () => {
    assert.ok(!readFileSync(join(root, "osdu", "gui", "index.html"), "utf8").includes("og:image"));
  });
});
