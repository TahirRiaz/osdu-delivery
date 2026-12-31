import { useCallback, useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { isHostedPage, usePageAddress } from "../embed/hostState";
import { useActiveCard } from "../layout/workbench/TabsContext";
import { shownSearch } from "../layout/addressCard";
import { withLinkCard } from "../lib/linkCard";
import { sectionAddress } from "../lib/pageLink";
import { sectionTitle } from "../lib/pageTitle";
import { copyLink } from "./copyLink";

/** How long a control that copied says so, before it offers the link again. */
const SAID_FOR_MS = 1800;

/** A section of the page to link straight to: its name in the address, and its heading. */
export interface LinkedSection {
  id: string;
  name: string;
}

/**
 * A link to the page in view, or to one section of it, called what the page's title calls it. `available` is false where
 * the page has no address anyone else can open (an editor that knows no public address of the GUI), and nothing is
 * offered there. When the browser refuses the clipboard the address bar is where the link is: it already holds the
 * page's, and is given the section's.
 */
export function useCopyLink(): {
  available: boolean;
  copied: boolean;
  copy: (section?: LinkedSection) => void;
} {
  const address = usePageAddress();
  const card = useActiveCard();
  const navigate = useNavigate();
  const [copied, setCopied] = useState(false);
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);

  useEffect(() => () => {
    if (timer.current !== null) {
      clearTimeout(timer.current);
    }
  }, []);

  const copy = useCallback((section?: LinkedSection) => {
    if (address === null) {
      return;
    }

    const link = section === undefined
      ? { name: document.title, address: withLinkCard(address, card) }
      : {
        name: sectionTitle(section.name, document.title),
        address: sectionAddress(withLinkCard(address, { ...card, title: sectionTitle(section.name, card.title ?? "") }), section.id),
      };
    const hosted = isHostedPage();
    void copyLink(link, hosted ? "The editor refused the clipboard." : "Copy it from the address bar instead.").then((done) => {
      if (!done) {
        if (section !== undefined && !hosted) {
          navigate({ search: shownSearch(), hash: section.id }, { replace: true });
        }

        return;
      }

      setCopied(true);
      if (timer.current !== null) {
        clearTimeout(timer.current);
      }

      timer.current = setTimeout(() => setCopied(false), SAID_FOR_MS);
    });
  }, [address, card, navigate]);

  return { available: address !== null, copied, copy };
}
