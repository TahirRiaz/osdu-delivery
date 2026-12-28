// What a page is called outside itself: in the browser's tab, its history and its bookmarks, and as the text of a link
// to it, which a mail or a chat takes from the page's title when the address is pasted there.

/** What stands between the parts of a page's title. */
const BETWEEN = " · ";

/**
 * A page's title: what it shows, then the part of it in view when that is not the page itself (an open tab), then the
 * product, so the words that tell two links apart come first. A part that is empty is left out, and so is one that only
 * repeats the part before it (a home page named for the product).
 */
export function pageTitle(...parts: readonly (string | null | undefined)[]): string {
  const said: string[] = [];
  for (const part of parts) {
    const text = part?.replace(/\s+/g, " ").trim() ?? "";
    if (text !== "" && text.toLowerCase() !== said.at(-1)?.toLowerCase()) {
      said.push(text);
    }
  }

  return said.join(BETWEEN);
}

/** A page's title with one of its sections named first: what a link straight to that section is called. */
export function sectionTitle(section: string, title: string): string {
  return pageTitle(section, title);
}
