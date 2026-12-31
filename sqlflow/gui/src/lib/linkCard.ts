// What a link says of the page it opens. A chat or a mail draws a card for a link by fetching it without signing in, so
// the page's own address carries the card: what the page is called (`title`) and what it shows (`about`). The web server
// puts the two into the document it answers with (docker/link-card.mjs), so a card says no more than its link does and
// nothing is looked up for whoever draws one. The page itself never reads them: they are off the address before the
// router sees it, and a page puts its own there once it knows them.

/** What a card says. A part left out is told by the page's sort instead. */
export interface LinkCard {
  title?: string;
  about?: string;
}

const PARAMETERS = ["title", "about"] as const;

/** What is said at most, so an address stays one a chat takes: the server cuts what is longer than its own bounds. */
const LONGEST: Readonly<Record<(typeof PARAMETERS)[number], number>> = { title: 100, about: 200 };

/** An address in its three parts: the page, its query without the `?`, and the section with its `#`. */
function parts(address: string): { page: string; query: string; section: string } {
  const hash = address.indexOf("#");
  const beforeHash = hash < 0 ? address : address.slice(0, hash);
  const mark = beforeHash.indexOf("?");
  return {
    page: mark < 0 ? beforeHash : beforeHash.slice(0, mark),
    query: mark < 0 ? "" : beforeHash.slice(mark + 1),
    section: hash < 0 ? "" : address.slice(hash),
  };
}

function join(page: string, query: readonly string[], section: string): string {
  return `${page}${query.length === 0 ? "" : `?${query.join("&")}`}${section}`;
}

/** The query's parameters as they are written, but for the card's. */
function without(query: string): string[] {
  return query.split("&").filter((part) => part !== "" && !PARAMETERS.some((name) => part === name || part.startsWith(`${name}=`)));
}

/** At most `limit` characters of a text on one line, cut between words. */
function shortened(text: string, limit: number): string {
  const line = text.replace(/\s+/g, " ").trim();
  if (line.length <= limit) {
    return line;
  }

  const space = line.lastIndexOf(" ", limit - 1);
  return `${line.slice(0, space > 0 ? space : limit - 1).replace(/[\s.,:;]+$/, "")}\u2026`;
}

/**
 * A text as a parameter's value that still reads: a space is a plus, and the marks that part words in a name stay as they
 * are. What a chat or a mail takes for the end of an address (a bracket, a quote) is written by its code.
 */
function written(text: string): string {
  return encodeURIComponent(text)
    .replace(/%20/g, "+")
    .replace(/%2C/g, ",")
    .replace(/%3A/g, ":")
    .replace(/%2F/g, "/")
    .replace(/[!'()*]/g, (character) => `%${character.charCodeAt(0).toString(16).toUpperCase()}`);
}

/** An address that says nothing of its page, and is otherwise as it was. */
export function withoutLinkCard(address: string): string {
  const { page, query, section } = parts(address);
  return PARAMETERS.some((name) => query.includes(name)) ? join(page, without(query), section) : address;
}

/** An address saying `card` of its page, after everything else it names, in place of whatever it said before. */
export function withLinkCard(address: string, card: LinkCard): string {
  const { page, query, section } = parts(address);
  const said = PARAMETERS
    .map((name) => ({ name, text: shortened(card[name] ?? "", LONGEST[name]) }))
    .filter(({ text }) => text !== "")
    .map(({ name, text }) => `${name}=${written(text)}`);
  return said.length === 0 ? withoutLinkCard(address) : join(page, [...without(query), ...said], section);
}

/** Several things said of one page as one line: each a sentence without its full stop, the ones left out skipped. */
export function saidTogether(...sentences: readonly (string | null | undefined)[]): string | undefined {
  const said = sentences.map((sentence) => sentence?.trim().replace(/\.+$/, "") ?? "").filter((sentence) => sentence !== "");
  return said.length === 0 ? undefined : said.join(". ");
}
