import { useEffect } from "react";
import { pageTitle } from "../lib/pageTitle";
import { branding } from "../modules/branding";

/**
 * Titles a page that has no workbench tab to be named by (the sign-in, a page in a window of its own) by what it shows,
 * with the product after it, as a tab's page is titled: what the browser's tabs and history, the task bar and a pasted
 * link read. Undefined parts are left out, so a page may call it before it knows what it shows.
 */
export function useWindowTitle(...parts: readonly (string | undefined)[]): void {
  const title = pageTitle(...parts, branding().documentTitle);
  const known = parts.some((part) => part !== undefined && part !== "");
  useEffect(() => {
    if (known) {
      document.title = title;
    }
  }, [title, known]);
}
