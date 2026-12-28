// Writes what the web server needs to say, in the document it answers with, which page a link opens. A chat or a mail
// that shows a card for a link reads that document without running it, so without this every link reads as the product's
// name alone. The page is named by its sort ("Pipeline"), from its address: whoever fetches the document is not signed
// in, so nothing of what the page holds is said.
//
//   node docker/link-previews.mjs dist/index.html <folder to write to> docker/link-previews.json [more lists]
//
// Each list is a JSON array of { "path": "/runs/:runId", "title": "Run" }, the paths as the router declares them. A
// module's build passes its own list after this one. Two files are written, both read by nginx.conf:
//
//   link-previews.conf          for the http block: the title of each address, and the origin the picture is read from
//   link-previews-server.conf   for the location that answers with the document: where those are put in it
//
// It fails, naming what is wrong, when a list cannot be used or the built page lacks a tag the server is to fill in.
import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { pathToFileURL } from "node:url";

/** The picture every card shows, a file of the GUI's public folder. */
const IMAGE = "/brand/link-preview.png";

/** A path as the router declares it: segments of lower-case words, or a parameter. */
const PATH = /^(?:\/(?:[a-z0-9]+(?:-[a-z0-9]+)*|:[A-Za-z]+))+$/;

/** A title goes into the document and the server's configuration as it is, so it holds nothing either would read. */
const TITLE = /^[A-Za-z0-9]+(?: [A-Za-z0-9]+)*$/;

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

    if (seen.has(page.path)) {
      throw new Error(`${page.path} is listed twice.`);
    }

    seen.add(page.path);
  }

  return pages;
}

/** The expression a request for a page's path matches, whatever its query. A fragment never reaches the server. */
export function pathPattern(path) {
  return `^${path.replace(/:[A-Za-z]+/g, "[^/?]+")}/?(?:\\?|$)`;
}

/** The product the built page names, and proof that it holds each tag the server fills in. */
export function productOf(html) {
  const product = /<title>([^<]+)<\/title>/.exec(html)?.[1];
  if (product === undefined || !TITLE.test(product)) {
    throw new Error("the built page has no <title> naming the product in words of letters and digits.");
  }

  for (const tag of [titleTag(product), imageTag(IMAGE)]) {
    if (html.split(tag).length !== 2) {
      throw new Error(`the built page holds ${tag} ${html.split(tag).length - 1} times; it takes exactly one.`);
    }
  }

  return product;
}

const titleTag = (title) => `<meta property="og:title" content="${title}"`;
const imageTag = (address) => `<meta property="og:image" content="${address}"`;

/** What the http block takes: the variables the document is filled in with. */
export function httpSettings(product, pages) {
  return `# Written by link-previews.mjs from the pages the GUI declares.
map $request_uri $link_preview_title {
    default "${product}";
${pages.map((page) => `    "~${pathPattern(page.path)}" "${page.title} \u00b7 ${product}";`).join("\n")}
}

# A card's picture is named by its whole address: the one the request came to, as the ingress in front says it. A host
# that is not a plain name and port is not repeated, and the picture is then named by its path alone.
map $http_x_forwarded_proto $link_preview_scheme {
    default $scheme;
    "~^https(?:,|$)" https;
}
map $http_host $link_preview_origin {
    default "";
    "~^[A-Za-z0-9.-]+(?::[0-9]{1,5})?$" "$link_preview_scheme://$http_host";
}
`;
}

/** What the location answering with the document takes: the title it opens with, and the card's title and picture. */
export function serverSettings(product) {
  return `# Written by link-previews.mjs from the built page.
sub_filter_once on;
sub_filter '<title>${product}</title>' '<title>$link_preview_title</title>';
sub_filter '${titleTag(product)}' '${titleTag("$link_preview_title")}';
sub_filter '${imageTag(IMAGE)}' '${imageTag(`$link_preview_origin${IMAGE}`)}';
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
    const product = productOf(read(page));
    const pages = previewPages(lists.map(readList));
    writeFileSync(join(folder, "link-previews.conf"), httpSettings(product, pages));
    writeFileSync(join(folder, "link-previews-server.conf"), serverSettings(product));
    console.log(`link-previews: ${pages.length} pages of ${product}`);
  } catch (error) {
    console.error(`link-previews: ${error.message}`);
    process.exit(1);
  }
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href) {
  main(process.argv.slice(2));
}
