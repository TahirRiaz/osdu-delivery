// The cards a chat or a mail shows for a link to one of this product's pages: every page the module adds is named by its
// sort, as the menu names it, and SQLFlow's tool writes the web server's settings from both lists.

import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { after, describe, it } from "node:test";
import { fileURLToPath } from "node:url";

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

describe("what the image's build writes for the web server", () => {
  execFileSync(process.execPath, [
    join(root, "sqlflow", "gui", "docker", "link-previews.mjs"), join(root, "osdu", "gui", "index.html"), folder,
    join(root, "sqlflow", "gui", "docker", "link-previews.json"), list,
  ]);
  const http = readFileSync(join(folder, "link-previews.conf"), "utf8");
  const titles = [...http.matchAll(/^ {4}"~(\^.*)" "(.*)";$/gm)].map(([, pattern, title]) => ({ pattern: new RegExp(pattern), title }));
  const titleOf = (request: string) => titles.find((entry) => entry.pattern.test(request))?.title ?? "OSDU Delivery";

  it("names SQLFlow's pages and this product's, each under the product's name", () => {
    assert.equal(titleOf("/pipelines/306673b9-ef03-56f1-a6db-f90172d60462?tab=records&partition=dev"), "Pipeline \u00b7 OSDU Delivery");
    assert.equal(titleOf("/delivery/records/3/abc%2F1?tab=osdu"), "Record \u00b7 OSDU Delivery");
    assert.equal(titleOf("/delivery"), "Delivery \u00b7 OSDU Delivery");
    assert.equal(titleOf("/delivery/unknown"), "OSDU Delivery");
  });

  it("draws the card with a picture of the size its tags name", () => {
    const picture = readFileSync(join(root, "osdu", "gui", "public", "brand", "link-preview.png"));
    assert.deepEqual([picture.readUInt32BE(16), picture.readUInt32BE(20)], [1200, 630]);
  });
});
