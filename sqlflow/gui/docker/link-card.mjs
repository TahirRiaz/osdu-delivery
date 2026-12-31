// What a chat or a mail is told a link shows: its card's heading and the line under it, read from the link's own address
// and from nothing else. Whatever draws a card fetches the page without signing in, so the pages say what they show in
// their address (`title` and `about`, src/lib/linkCard.ts), and an address that does not is told by its sort of page.
//
// nginx runs this (njs, link-previews.mjs writes what it reads), so it keeps to what njs takes: no default values of
// parameters, no spreading, no for...of. What an address says is anyone's to write, so it is decoded, cut to a length,
// rid of what draws nothing or turns the text round, refused when it holds a web address, and escaped for the document.

const TITLE_LIMIT = 120;
const ABOUT_LIMIT = 240;

/** Control characters, soft hyphens, zero-width characters and those that change the direction of the text after them. */
const UNSEEN = /[\u0000-\u001f\u007f-\u009f\u00ad\u061c\u200b-\u200f\u2028-\u202e\u2060-\u206f\ufeff]/g;

/** A web address, which a card would hand on as if the product had said it. */
const WEB_ADDRESS = /:\/\/|\bwww\./i;

/** The name of a scope a page is read in, as an address holds one: nothing that needs decoding. */
const PLAIN_NAME = /^[A-Za-z0-9][A-Za-z0-9._-]{0,62}$/;

/** A parameter of a request's address as it is written there; empty when it names none. The first one counts. */
function parameter(request, name) {
  const at = request.indexOf("?");
  const parts = at < 0 ? [] : request.slice(at + 1).split("&");
  const found = parts.find((part) => part.indexOf(`${name}=`) === 0);
  return found === undefined ? "" : found.slice(name.length + 1);
}

/** What a parameter says in words, at most `limit` characters of it; empty when it says nothing that can be shown. */
function words(raw, limit) {
  let text;
  try {
    text = decodeURIComponent(raw.replace(/\+/g, " "));
  } catch (error) {
    // Not an address a page wrote: the page's own sort is said instead.
    return "";
  }

  text = text.replace(UNSEEN, " ").replace(/\s+/g, " ").trim();
  if (WEB_ADDRESS.test(text)) {
    return "";
  }

  if (text.length <= limit) {
    return text;
  }

  const space = text.lastIndexOf(" ", limit - 1);
  return `${text.slice(0, space > 0 ? space : limit - 1)}\u2026`;
}

function escapeHtml(text) {
  return text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;").replace(/'/g, "&#39;");
}

/**
 * The card of a request, by its address: `heading`, `about`, and `documentTitle`, the page's title with the product
 * after it. `site` is `{ product, about, pages }`, a page being `{ pattern, title, about, within }`. Only a page of the
 * list is told by what its address says; any other address is the product's own card.
 */
function cardOf(request, site) {
  const page = site.pages.find((candidate) => candidate.pattern.test(request));
  if (page === undefined) {
    return { heading: escapeHtml(site.product), about: escapeHtml(site.about), documentTitle: escapeHtml(site.product) };
  }

  const heading = words(parameter(request, "title"), TITLE_LIMIT) || page.title;
  const scope = page.within === undefined ? "" : parameter(request, page.within);
  const sort = PLAIN_NAME.test(scope) ? `${page.about}. In ${page.within} ${scope}` : page.about;
  return {
    heading: escapeHtml(heading),
    about: escapeHtml(words(parameter(request, "about"), ABOUT_LIMIT) || sort),
    documentTitle: escapeHtml(`${heading} \u00b7 ${site.product}`),
  };
}

export default { cardOf };
