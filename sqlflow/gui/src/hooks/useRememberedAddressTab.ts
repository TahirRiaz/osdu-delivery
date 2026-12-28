import { useCallback, useEffect } from "react";
import { useSearchParams } from "react-router-dom";
import { useAddressTab, type AddressTab } from "./useAddressTab";
import { useLocalStorageState } from "./useLocalStorageState";

/**
 * The open tab of a page a person comes back to on the tab they last picked, kept under `key`. The address names the
 * tab all the same (useAddressTab): a tab taken from memory is written into it as the page opens, so a link copied then
 * opens that tab for someone who last picked another. A link's own tab wins over the remembered one and does not become
 * it, since following a link is not picking a tab.
 *
 * `meant` is the tab the address is about when it says so by something other than naming one (a link to an item that one
 * tab lists), and wins over the remembered one as well.
 */
export function useRememberedAddressTab<T extends string>(
  key: string,
  tabs: readonly AddressTab<T>[],
  fallback: T,
  meant?: T,
): [T, (next: string) => void] {
  const [params, setParams] = useSearchParams();
  const [stored, remember] = useLocalStorageState<string>(key, fallback);
  const [named, select] = useAddressTab(tabs, fallback);
  const remembered = tabs.find((tab) => tab.value === stored)?.value ?? fallback;
  const settled = params.has("tab");
  const open = settled ? named : meant ?? remembered;

  // An address that names no tab opens the fallback, for the person as for anyone they send it to, unless told here.
  const tell = !settled && (open !== fallback || remembered !== fallback);
  useEffect(() => {
    if (tell) {
      setParams((current) => {
        const next = new URLSearchParams(current);
        next.set("tab", open);
        return next;
      }, { replace: true });
    }
  }, [tell, open, setParams]);

  const pick = useCallback((next: string) => {
    remember(next);
    select(next);
  }, [remember, select]);

  return [open, pick];
}
