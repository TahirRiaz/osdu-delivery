import { useEffect, useRef } from "react";
import { useLocation, useNavigationType } from "react-router-dom";
import { sectionOfHash } from "../lib/pageLink";
import { arriveAtSection } from "./arriveAtSection";

/**
 * Opens the section a link names (`#targets`) on the page in view: every frame a page is shown in carries it, so a link
 * to a card works wherever the page does. A page may tidy its address as it opens, which drops the section from it; the
 * section asked for is still brought into view then, until the page is left or the person takes over.
 */
export function SectionArrival() {
  const { pathname, hash, key } = useLocation();
  const how = useNavigationType();
  const arrival = useRef<{ pathname: string; section: string | null; end: () => void } | null>(null);

  useEffect(() => {
    const section = sectionOfHash(hash);
    const last = arrival.current;
    const samePage = last !== null && last.pathname === pathname;
    if (samePage && (section === null || (section === last.section && how === "REPLACE"))) {
      return;
    }

    last?.end();
    arrival.current = { pathname, section, end: section === null ? () => undefined : arriveAtSection(section) };
  }, [pathname, hash, key, how]);

  useEffect(() => () => {
    arrival.current?.end();
    arrival.current = null;
  }, []);

  return null;
}
