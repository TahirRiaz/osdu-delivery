// Links to a page and to a section of it. A page's address says what it shows; a section is named by the address's
// fragment (`#targets`), which the browser never sends to the server and a sign-in on the way carries along.

/** What a section is named by: lower-case words and digits between hyphens, starting with a letter. */
const SECTION_ID = /^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$/;

/** Whether `value` can name a section of a page. */
export function isSectionId(value: string): boolean {
  return SECTION_ID.test(value);
}

/** The section an address's fragment names, or null: no fragment, or one that is not a section's name. */
export function sectionOfHash(hash: string): string | null {
  const name = hash.startsWith("#") ? hash.slice(1) : hash;
  return isSectionId(name) ? name : null;
}

/** An address without its fragment, and the fragment with its `#`, empty when it has none. */
function splitSection(address: string): [string, string] {
  const at = address.indexOf("#");
  return at < 0 ? [address, ""] : [address.slice(0, at), address.slice(at)];
}

/** The address of one section of the page at `address`, whichever section that address named before. */
export function sectionAddress(address: string, section: string): string {
  return `${splitSection(address)[0]}#${section}`;
}

/** An address that names the parameter `name`, with `value` in its place; any other address as it is. */
export function withParameter(address: string, name: string, value: string): string {
  const [page, section] = splitSection(address);
  const at = page.indexOf("?");
  if (at < 0) {
    return address;
  }

  const parameters = new URLSearchParams(page.slice(at + 1));
  if (!parameters.has(name) || parameters.get(name) === value) {
    return address;
  }

  parameters.set(name, value);
  return `${page.slice(0, at)}?${parameters.toString()}${section}`;
}

/** A name written as a section's: "Search & replace" is `search-replace`; null when nothing of it can be. */
export function sectionIdOf(name: string): string | null {
  const id = name
    .normalize("NFKD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^[^a-z]+|-+$/g, "");
  return isSectionId(id) ? id : null;
}

const ESCAPES: Readonly<Record<string, string>> = { "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;", "'": "&#39;" };

function escapeHtml(text: string): string {
  return text.replace(/[&<>"']/g, (character) => ESCAPES[character]);
}

/** A link as a mail, a document or a chat takes it from the clipboard: the name, opening the address. */
export function linkHtml(name: string, address: string): string {
  return `<a href="${escapeHtml(address)}">${escapeHtml(name)}</a>`;
}

/**
 * Where a sign-in goes back to: the page asked for with everything its address says, the section it names included, as
 * the `returnTo` of the sign-in page's own address.
 */
export function signInAddress(page: { pathname: string; search: string; hash: string }): string {
  return `/login?returnTo=${encodeURIComponent(`${page.pathname}${page.search}${page.hash}`)}`;
}
