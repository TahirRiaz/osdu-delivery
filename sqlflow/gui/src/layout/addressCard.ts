import { useEffect } from "react";
import { useLocation } from "react-router-dom";
import { withLinkCard, withoutLinkCard, type LinkCard } from "../lib/linkCard";

/** The page's address in the browser's bar, from its path on. */
function shownAddress(): string {
  return `${window.location.pathname}${window.location.search}${window.location.hash}`;
}

function show(address: string): void {
  if (address !== shownAddress()) {
    // The state is the router's, which finds its place in the history by it.
    window.history.replaceState(window.history.state, "", address);
  }
}

/** The query of the page's address as the browser shows it now, without what it says of the page for a link's card. */
export function shownSearch(): string {
  const address = withoutLinkCard(`${window.location.pathname}${window.location.search}`);
  return address.slice(window.location.pathname.length);
}

/**
 * Keeps what an address says for its card (lib/linkCard.ts) out of the router: off the address the page was opened at, and
 * off one the browser goes back or forward to. Called once, before the router is made, so it hears the browser first;
 * a page is then identified by what its address asks for, and what it says of itself is never taken for a parameter.
 */
export function keepCardsFromRouter(): void {
  show(withoutLinkCard(shownAddress()));
  window.addEventListener("popstate", () => show(withoutLinkCard(shownAddress())));
}

/**
 * Has the browser's address say what the page in view is called and what it shows, so a link copied from the address bar
 * has a card that says so. Written past the router, which it changes nothing for, and again after each address the router
 * writes. `inBrowser` is false under a host, whose page has no address bar.
 */
export function useAddressCard({ title, about }: LinkCard, inBrowser: boolean): void {
  const location = useLocation();
  useEffect(() => {
    if (inBrowser) {
      show(withLinkCard(shownAddress(), { title, about }));
    }
  }, [location, title, about, inBrowser]);
}
