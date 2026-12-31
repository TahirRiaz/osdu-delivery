// The cards a chat or a mail shows for a link whose address says nothing of its page: every page the router serves is told
// by its sort, called what the menu calls it, and what the image's build writes has the web server say so.

import assert from "node:assert/strict";
import { execFileSync, spawnSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { after, describe, it } from "node:test";
import { fileURLToPath, pathToFileURL } from "node:url";

const gui = fileURLToPath(new URL("..", import.meta.url));
const tool = join(gui, "docker", "link-previews.mjs");
const list = join(gui, "docker", "link-previews.json");
const pages = JSON.parse(readFileSync(list, "utf8")) as { path: string; title: string; about: string }[];
const folder = mkdtempSync(join(tmpdir(), "link-previews-"));
after(() => rmSync(folder, { recursive: true, force: true }));

describe("the pages a card names", () => {
  // Read as text: the router's file imports every page, which only a bundler resolves.
  const app = readFileSync(join(gui, "src", "App.tsx"), "utf8");
  const navigation = readFileSync(join(gui, "src", "layout", "nav.ts"), "utf8");

  it("are those the router serves, but for the ones that only lead elsewhere", () => {
    const routes = [...app.matchAll(/<Route\s+path="(\/[^"]*)"\s+element=\{[\s(]*<([A-Za-z]+)/g)];
    assert.ok(routes.length > 40, `the router's file lists ${routes.length} routes`);
    // The sign-in pages are on the way to a page rather than one to share.
    const unnamed = new Set(["/login", "/device"]);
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

describe("what the image's build writes for the web server", async () => {
  execFileSync(process.execPath, [tool, join(gui, "index.html"), folder, list]);
  const http = readFileSync(join(folder, "http.conf"), "utf8");
  const page = readFileSync(join(folder, "document.conf"), "utf8");
  // The script nginx asks, asked as nginx asks it.
  const site = (await import(pathToFileURL(join(folder, "site.mjs")).href) as { default: Record<string, (request: unknown) => string> }).default;
  const said = (request_uri: string) => ({
    heading: site.heading({ variables: { request_uri } }),
    about: site.about({ variables: { request_uri } }),
    documentTitle: site.documentTitle({ variables: { request_uri } }),
  });

  it("tells an address by the page it opens, whatever its query", () => {
    assert.equal(said("/pipelines/306673b9-ef03-56f1-a6db-f90172d60462?tab=runs").documentTitle, "Pipeline \u00b7 SQLFlow");
    assert.equal(said("/pipelines").heading, "Pipelines");
    assert.equal(said("/pipelines/").heading, "Pipelines");
    assert.equal(said("/runs/groups/7?x=/runs").heading, "Run group");
    assert.equal(said("/runs/7").heading, "Run");
    assert.equal(said("/").heading, "Home");
    for (const listed of pages) {
      const answer = said(listed.path.replace(/:[A-Za-z]+/g, "7"));
      assert.deepEqual([answer.heading, answer.about], [listed.title, listed.about.replace(/'/g, "&#39;")], listed.path);
    }
  });

  it("says something else of every page", () => {
    assert.equal(new Set(pages.map((listed) => listed.about)).size, pages.length);
  });

  it("tells any other address by the product alone, and repeats nothing of it", () => {
    for (const request of ["/login?returnTo=%2Fpipelines", "/pipelinesx", "/nowhere/<script>", "/runs/7/8"]) {
      assert.equal(said(request).heading, "SQLFlow", request);
      assert.equal(said(request).documentTitle, "SQLFlow", request);
    }
  });

  it("fills in the title, the description and the card, and shows no picture", () => {
    for (const variable of ["$link_heading", "$link_about", "$link_document_title"]) {
      assert.ok(http.includes(`js_set ${variable} link_previews.`), variable);
      assert.ok(page.includes(variable), variable);
    }

    // Each line's first part is in the document as it is built, once: what nginx looks for is there to be found.
    const html = readFileSync(join(gui, "index.html"), "utf8");
    const looked = [...page.matchAll(/^sub_filter '([^']+)' /gm)].map(([, text]) => text);
    assert.equal(looked.length, 4);
    for (const text of looked) {
      assert.equal(html.split(text).length, 2, text);
    }

    assert.ok(!html.includes("og:image"));
  });

  const refused = (file: string, content: string) => {
    const path = join(folder, file);
    writeFileSync(path, content);
    const arguments_ = file.endsWith(".html") ? [path, folder, list] : [join(gui, "index.html"), folder, path];
    const run = spawnSync(process.execPath, [tool, ...arguments_], { encoding: "utf8" });
    assert.equal(run.status, 1, run.stderr);
    return run.stderr;
  };
  const listing = (...entries: Record<string, unknown>[]) => JSON.stringify(entries.map((entry) => ({ path: "/runs", title: "Runs", about: "Every run there is", ...entry })));

  it("refuses a page without the tags it fills in, and a list it cannot use", () => {
    const described = '<meta property="og:description" content="Loads tables." />';
    assert.match(refused("bare.html", `<title>SQLFlow</title>${described}`), /og:title.* 0 times/);
    assert.match(refused("nameless.html", "<title></title>"), /no <title>/);
    assert.match(refused("silent.html", "<title>SQLFlow</title>"), /no og:description/);
    assert.match(refused("twice.json", listing({}, {})), /listed twice/);
    assert.match(refused("markup.json", listing({ title: "<b>Runs" })), /words of letters and digits/);
    assert.match(refused("unsaid.json", listing({ about: undefined })), /one line of 10 to 140/);
    assert.match(refused("stopped.json", listing({ about: "Every run there is." })), /no full stop/);
    assert.match(refused("scope.json", listing({ within: "a b" })), /name of a parameter/);
    assert.match(refused("path.json", listing({ path: "/runs$" })), /not a path/);
    assert.match(refused("broken.json", "[{"), /is not JSON/);
    assert.match(refused("object.json", "{}"), /not a list of pages/);
  });
});
