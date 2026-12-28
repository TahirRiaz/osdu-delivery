import { useCallback } from "react";
import { useSearchParams } from "react-router-dom";
import { useTabSection } from "../layout/workbench/TabsContext";
import { pageTitle } from "../lib/pageTitle";

/** One tab of a page, as its strip lists it. */
export interface AddressTab<T extends string> {
  /** What the address names it by. */
  value: T;
  /** What its trigger says. */
  label: string;
}

export interface AddressTabOptions<T extends string> {
  /** The parameter that names the tab. `tab` unless the page has another strip that is named so. */
  parameter?: string;
  /** What the tabs are of, when that is not the page itself but something picked on it (an object in a tree). */
  of?: string;
  /** What the tabs were named before, each with the tab it now opens, so a link sent then still opens it. */
  earlier?: ReadonlyMap<string, T>;
}

/**
 * The open tab of a page, kept in its address (`?tab=`), so a link opens the page on the tab it was copied on, a reload
 * stays there, and the workbench tab reopens where it was left. The tab is part of what the page is called, too: the
 * browser's title and a copied link read "orders_ods · Runs", and the page's own name alone on the tab it opens on.
 * Picking a tab replaces the address rather than adding a step to the browser's history: Back leaves the page.
 *
 * `fallback` is the tab open when the address names none, or one the page does not have. `tabs` is empty while the page
 * does not know them yet; the tab asked for is answered meanwhile, so what it needs can be read already.
 */
export function useAddressTab<T extends string>(
  tabs: readonly AddressTab<T>[],
  fallback: T,
  { parameter = "tab", of, earlier }: AddressTabOptions<T> = {},
): [T, (next: string) => void] {
  const [params, setParams] = useSearchParams();
  const asked = params.get(parameter);
  const named = asked === null ? undefined : earlier?.get(asked) ?? asked;
  const open = tabs.length === 0 && named !== undefined
    ? named as T
    : tabs.find((tab) => tab.value === named)?.value ?? fallback;
  useTabSection(pageTitle(of, open === fallback ? undefined : tabs.find((tab) => tab.value === open)?.label));

  const select = useCallback((next: string) => {
    setParams((current) => {
      const following = new URLSearchParams(current);
      following.set(parameter, next);
      return following;
    }, { replace: true });
  }, [setParams, parameter]);

  return [open, select];
}
