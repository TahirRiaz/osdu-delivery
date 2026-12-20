import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { DELIVERY_RECORD_STATUSES } from "../../api/delivery";
import { ACCESS_PARAMS, accessAddress, type AccessFilter } from "./recordAccess";
import { recordSearchOf, SEARCH_PARAMS, type RecordSearch } from "./recordSearch";

/** How long the field waits after the last keystroke before the term becomes the search: a search per keystroke is noise. */
const DEBOUNCE_MS = 300;

/** A page's search of records, and the controls that change it. */
export interface RecordSearchControls {
  /** The search in the address: what the page lists. */
  search: RecordSearch;
  /** What the field holds, which becomes the search's term a moment after the last keystroke. */
  typed: string;
  setTyped: (next: string) => void;
  setAnywhere: (on: boolean) => void;
  setStatus: (next: string | null) => void;
  setAccess: (next: AccessFilter) => void;
  setDrifted: (on: boolean) => void;
  setStepHeld: (on: boolean) => void;
  /** Sets or clears another parameter of the same address, so a page's own filter never undoes a change of these. */
  setParam: (name: string, next: string | null) => void;
}

/**
 * The search of the Records page and of a flow's Records tab, kept in the address: a search is a link that can be sent on,
 * and coming back from a record finds it as it was left.
 */
export function useRecordSearch(): RecordSearchControls {
  const [searchParams, setSearchParams] = useSearchParams();
  const search = useMemo(() => recordSearchOf((name) => searchParams.get(name), DELIVERY_RECORD_STATUSES), [searchParams]);
  const { term } = search;
  const [typed, setTyped] = useState(term);

  // The address as last asked. It is drawn a render after each change, so every change builds on this rather than on the
  // address last drawn, and filters changed closer together than a render all stick.
  const asked = useRef(searchParams);
  useEffect(() => {
    asked.current = searchParams;
  }, [searchParams]);
  const setParam = useCallback((name: string, next: string | null) => {
    const params = new URLSearchParams(asked.current);
    if (next === null) {
      params.delete(name);
    } else {
      params.set(name, next);
    }

    asked.current = params;
    setSearchParams(params, { replace: true });
  }, [setSearchParams]);

  // The field is what the operator types; the address is what is searched, a moment after they stop.
  useEffect(() => {
    if (typed.trim() === term) {
      return;
    }

    const handle = window.setTimeout(() => setParam(SEARCH_PARAMS.term, typed.trim() === "" ? null : typed.trim()), DEBOUNCE_MS);
    return () => window.clearTimeout(handle);
  }, [typed, term, setParam]);

  // A link that arrives with a term fills the field it would have been typed in.
  const [shownTerm, setShownTerm] = useState(term);
  if (term !== shownTerm) {
    setShownTerm(term);
    if (typed.trim() !== term) {
      setTyped(term);
    }
  }

  return {
    search,
    typed,
    setTyped,
    setAnywhere: (on) => setParam(SEARCH_PARAMS.mode, on ? "contains" : null),
    setStatus: (next) => setParam(SEARCH_PARAMS.status, next),
    setAccess: (next) => {
      const address = accessAddress(next);
      for (const name of ACCESS_PARAMS) {
        setParam(name, address[name]);
      }
    },
    setDrifted: (on) => setParam(SEARCH_PARAMS.drifted, on ? "true" : null),
    setStepHeld: (on) => setParam(SEARCH_PARAMS.stepHeld, on ? "true" : null),
    setParam,
  };
}
