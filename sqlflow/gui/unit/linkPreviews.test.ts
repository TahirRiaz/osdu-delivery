// The cards a chat or a mail shows for a link: every page the router serves is named by its sort, as the menu names it,
// and the settings the image's build writes for the web server name an address by the right one.

import assert from "node:assert/strict";
import { execFileSync, spawnSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { after, describe, it } from "node:test";
import { fileURLToPath } from "node:url";

const gui = fileURLToPath(new URL("..", import.meta.url));
const tool = join(gui, "docker", "link-previews.mjs");
const list = join(gui, "docker", "link-previews.json");
const pages = JSON.parse(readFileSync(list, "utf8")) as { path: string; title: string }[];
const folder = mkdtempSync(join(tmpdir(), "link-previews-"));
after(() => rmSync(folder, { recursive: true, force: true }));

describe("the pages a card names", () => {
  // Read as text: the router's file imports every page, which only a bundler resolves.
  const app = readFileSync(join(gui, "src", "App.tsx"), "utf8");
  const navigation = readFileSync(join(gui, "src", "layout", "nav.ts"), "utf8");

  it("are those the router serves, but for the ones that only lead elsewhere", () => {
    const routes = [...app.matchAll(/<Route\s+path="(\/[^"]*)"\s+element=\{[\s(]*<([A-Za-z]+)/g)];
    assert.ok(routes.length > 40, `the router's file lists ${routes.length} routes`);
    // The home page's card is the product's, and the sign-in pages are on the way to a page rather than one to share.
    const unnamed = new Set(["/", "/login", "/device"]);
    const served = routes
      .filter(([, path, element]) => element !== "Navigate" && !element.endsWith("Redirect") && !unnamed.has(path))
      .map(([, path]) => path);
    assert.deepEqual(pages.map((page) => page.path).sort(), served.sort());
  });

  it("are called what the menu calls them", () => {
    const entries = new Map([...navigation.matchAll(/\{ label: "([^"]+)", to: "([^"]+)"/g)].map(([, label, to]) => [to, label]));
    assert.ok(entries.size > 20, `the menu's file lists ${entries.size} entries`);
    for (const page of pages) {
      assert.equal(page.title, entries.get(page.path) ?? page.title, page.path);
    }
  });
});

describe("what the image's build writes for the web server", () => {
  execFileSync(process.execPath, [tool, join(gui, "index.html"), folder, list]);
  const http = readFileSync(join(folder, "link-previews.conf"), "utf8");
  const server = readFileSync(join(folder, "link-previews-server.conf"), "utf8");
  const titles = [...http.matchAll(/^ {4}"~(\^.*)" "(.*)";$/gm)].map(([, pattern, title]) => ({ pattern: new RegExp(pattern), title }));

  /** The title nginx gives a request: the first expression that matches, else the product's name. */
  const titleOf = (request: string) => titles.find((entry) => entry.pattern.test(request))?.title ?? "SQLFlow";

  it("names an address by the page it opens, whatever its query", () => {
    assert.equal(titleOf("/pipelines/306673b9-ef03-56f1-a6db-f90172d60462?tab=runs"), "Pipeline \u00b7 SQLFlow");
    assert.equal(titleOf("/pipelines"), "Pipelines \u00b7 SQLFlow");
    assert.equal(titleOf("/pipelines/"), "Pipelines \u00b7 SQLFlow");
    assert.equal(titleOf("/runs/groups/7?x=/runs"), "Run group \u00b7 SQLFlow");
    assert.equal(titleOf("/runs/7"), "Run \u00b7 SQLFlow");
  });

  it("names any other address by the product alone, and repeats nothing of it", () => {
    for (const request of ["/", "/login?returnTo=%2Fpipelines", "/pipelinesx", "/nowhere/<script>", "/runs/7/8"]) {
      assert.equal(titleOf(request), "SQLFlow", request);
    }
  });

  it("fills in the title and the card's title and picture", () => {
    assert.match(server, /'<title>SQLFlow<\/title>' '<title>\$link_preview_title<\/title>'/);
    assert.match(server, /'<meta property="og:title" content="SQLFlow"' '<meta property="og:title" content="\$link_preview_title"'/);
    assert.match(server, /content="\$link_preview_origin\/brand\/link-preview\.png"/);
    const picture = readFileSync(join(gui, "public", "brand", "link-preview.png"));
    assert.deepEqual([picture.readUInt32BE(16), picture.readUInt32BE(20)], [1200, 630]);
  });

  const refused = (file: string, content: string) => {
    const path = join(folder, file);
    writeFileSync(path, content);
    const arguments_ = file.endsWith(".html") ? [path, folder, list] : [join(gui, "index.html"), folder, path];
    const run = spawnSync(process.execPath, [tool, ...arguments_], { encoding: "utf8" });
    assert.equal(run.status, 1, run.stderr);
    return run.stderr;
  };

  it("refuses a page without the tags it fills in, and a list it cannot use", () => {
    assert.match(refused("bare.html", "<title>SQLFlow</title>"), /og:title.* 0 times/);
    assert.match(refused("nameless.html", "<title></title>"), /no <title>/);
    assert.match(refused("twice.json", '[{"path":"/runs","title":"Runs"},{"path":"/runs","title":"Runs"}]'), /listed twice/);
    assert.match(refused("markup.json", '[{"path":"/runs","title":"<b>Runs"}]'), /words of letters and digits/);
    assert.match(refused("path.json", '[{"path":"/runs$","title":"Runs"}]'), /not a path/);
    assert.match(refused("broken.json", "[{"), /is not JSON/);
    assert.match(refused("object.json", "{}"), /not a list of pages/);
  });
});
