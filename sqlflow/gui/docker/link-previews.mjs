// Writes what the web server needs to say, in the document it answers with, what a link opens. A chat or a mail that shows
// a card for a link reads that document without running it, so without this every link reads as the product's name alone.
// A page says what it shows in its own address (src/lib/linkCard.ts) and link-card.mjs reads it there; a page opened on
// an address that says nothing is told by its sort, from the lists given here.
//
//   node docker/link-previews.mjs dist/index.html <folder to write to> docker/link-previews.json [more lists]
//
// Each list is a JSON array of { "path": "/runs/:runId", "title": "Run", "about": "One run: ..." }, the paths as the
// router declares them. A page read in a scope its address names says so with "within": the parameter naming it. A
// module's build passes its own list after this one. The folder is served to nginx as /etc/nginx/link-previews, and the
// server's own configuration includes two of its files:
//
//   http.conf       for the http block: the script, and a variable for each thing it says
//   document.conf   for the location that answers with the document: where those are put in it
//
// It fails, naming what is wrong, when a list cannot be used or the built page lacks a tag the server is to fill in.
import { copyFileSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

/** Where the image keeps the folder this writes. */
const SERVED_FROM = "/etc/nginx/link-previews";

/** The script that reads a card from an address, copied beside the lists it is given. */
const SCRIPT = "link-card.mjs";

/** A path as the router declares it: the home page's, or segments of lower-case words and parameters. */
const PATH = /^\/$|^(?:\/(?:[a-z0-9]+(?:-[a-z0-9]+)*|:[A-Za-z]+))+$/;

/** The product's name and a page's: words of letters and digits. */
const TITLE = /^[A-Za-z0-9]+(?: [A-Za-z0-9]+)*$/;

/** What a page is for, on one line that ends without a full stop: what follows it is another sentence. */
const ABOUT = /^[A-Z][A-Za-z0-9 ,:;()/'-]{9,139}$/;

/** The product's own line, which the server's configuration holds in quotes to find it in the document. */
const PRODUCT_ABOUT = /^[A-Za-z0-9 ,.:;()-]+$/;

/** The parameter naming the scope a page is read in. */
const WITHIN = /^[a-z]+$/;

/** The pages of several lists as one, checked. */
export function previewPages(lists) {
  const pages = lists.flat();
  const seen = new Set();
  for (const page of pages) {
    if (typeof page?.path !== "string" || !PATH.test(page.path)) {
      throw new Error(`'${page?.path}' is not a path as the router declares one, such as /runs/:runId.`);
    }

    if (typeof page.title !== "string" || !TITLE.test(page.title)) {
      throw new Error(`the title of ${page.path} is '${page.title}'; it takes words of letters and digits.`);
    }

    if (typeof page.about !== "string" || !ABOUT.test(page.about)) {
      throw new Error(`what ${page.path} is for reads '${page.about}'; it takes one line of 10 to 140 characters, with no full stop.`);
    }

    if (page.within !== undefined && (typeof page.within !== "string" || !WITHIN.test(page.within))) {
      throw new Error(`the scope of ${page.path} is '${page.within}'; it takes the name of a parameter, in lower-case letters.`);
    }

    if (seen.has(page.path)) {
      throw new Error(`${page.path} is listed twice.`);
    }

    seen.add(page.path);
  }

  return pages;
}

/** The expression a request for a page's path matches, whatever its query. A fragment never reaches the server. */
export function pathPattern(path) {
  return path === "/" ? "^/(?:\\?|$)" : `^${path.replace(/:[A-Za-z]+/g, "[^/?]+")}/?(?:\\?|$)`;
}

const titleTag = (title) => `<title>${title}</title>`;
const headingTag = (heading) => `<meta property="og:title" content="${heading}"`;
const aboutTag = (about) => `<meta property="og:description" content="${about}"`;
const descriptionTag = (about) => `<meta name="description" content="${about}"`;

/** The product the built page names and the line it says of it, and proof that the page holds each tag the server fills in. */
export function productOf(html) {
  const product = /<title>([^<]+)<\/title>/.exec(html)?.[1];
  if (product === undefined || !TITLE.test(product)) {
    throw new Error("the built page has no <title> naming the product in words of letters and digits.");
  }

  const about = /<meta property="og:description" content="([^"]*)"/.exec(html)?.[1];
  if (about === undefined || !PRODUCT_ABOUT.test(about)) {
    throw new Error("the built page has no og:description saying what the product is for, in plain letters, digits and punctuation.");
  }

  for (const tag of [headingTag(product), descriptionTag(about)]) {
    if (html.split(tag).length !== 2) {
      throw new Error(`the built page holds ${tag} ${html.split(tag).length - 1} times; it takes exactly one.`);
    }
  }

  return { product, about };
}

/** The script nginx asks: what each page is, and an answer for each variable http.conf declares. */
export function siteScript({ product, about }, pages) {
  const listed = pages.map((page) => (
    `    { pattern: new RegExp(${JSON.stringify(pathPattern(page.path))}), title: ${JSON.stringify(page.title)}, about: ${JSON.stringify(page.about)}`
    + `${page.within === undefined ? "" : `, within: ${JSON.stringify(page.within)}`} },`
  ));
  return `// Written by link-previews.mjs from the pages the GUI declares.
import card from "./${SCRIPT}";

const SITE = {
  product: ${JSON.stringify(product)},
  about: ${JSON.stringify(about)},
  pages: [
${listed.join("\n")}
  ],
};

function heading(request) {
  return card.cardOf(request.variables.request_uri, SITE).heading;
}

function about(request) {
  return card.cardOf(request.variables.request_uri, SITE).about;
}

function documentTitle(request) {
  return card.cardOf(request.variables.request_uri, SITE).documentTitle;
}

export default { heading, about, documentTitle };
`;
}

/** What the http block takes. */
export function httpSettings() {
  return `# Written by link-previews.mjs.
js_path ${SERVED_FROM}/;
js_import link_previews from site.mjs;
js_set $link_heading link_previews.heading;
js_set $link_about link_previews.about;
js_set $link_document_title link_previews.documentTitle;
`;
}

/** What the location answering with the document takes: the title it opens with, and what a card is drawn from. */
export function documentSettings({ product, about }) {
  return `# Written by link-previews.mjs from the built page.
sub_filter_once on;
sub_filter '${titleTag(product)}' '${titleTag("$link_document_title")}';
sub_filter '${headingTag(product)}' '${headingTag("$link_heading")}';
sub_filter '${aboutTag(about)}' '${aboutTag("$link_about")}';
sub_filter '${descriptionTag(about)}' '${descriptionTag("$link_about")}';
`;
}

function read(file) {
  try {
    return readFileSync(file, "utf8");
  } catch (error) {
    throw new Error(`cannot read ${file}: ${error.message}`, { cause: error });
  }
}

function readList(file) {
  const text = read(file);
  let list;
  try {
    list = JSON.parse(text);
  } catch (error) {
    throw new Error(`${file} is not JSON: ${error.message}`, { cause: error });
  }

  if (!Array.isArray(list)) {
    throw new Error(`${file} is not a list of pages.`);
  }

  return list;
}

function main([page, folder, ...lists]) {
  if (page === undefined || folder === undefined || lists.length === 0) {
    console.error("usage: node link-previews.mjs <built index.html> <folder to write to> <list of pages> [more lists]");
    process.exit(2);
  }

  try {
    const site = productOf(read(page));
    const pages = previewPages(lists.map(readList));
    mkdirSync(folder, { recursive: true });
    copyFileSync(fileURLToPath(new URL(SCRIPT, import.meta.url)), join(folder, SCRIPT));
    writeFileSync(join(folder, "site.mjs"), siteScript(site, pages));
    writeFileSync(join(folder, "http.conf"), httpSettings());
    writeFileSync(join(folder, "document.conf"), documentSettings(site));
    console.log(`link-previews: ${pages.length} pages of ${site.product}`);
  } catch (error) {
    console.error(`link-previews: ${error.message}`);
    process.exit(1);
  }
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href) {
  main(process.argv.slice(2));
}
