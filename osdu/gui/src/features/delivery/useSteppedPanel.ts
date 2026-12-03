import { useCallback, useEffect, useRef, type ReactNode, type RefObject } from "react";
import { useSearchParams } from "react-router-dom";
import { useOwnedPanel } from "@/layout/workbench/useOwnedPanel";
import { arrowsKeptByTarget, typedInField } from "./panelKeys";

/** What a grid whose rows open in the workbench's bottom panel needs of that panel. */
export interface SteppedPanel {
  /** The row open, as the address names it; null for none. */
  openId: string | null;
  /** Opens a row (null closes the one open) by the address, so a link opens it too. */
  open: (id: string | null) => void;
  /** Where the row open is among the rows given, from 0; -1 when it is not among them. */
  at: number;
  canBack: boolean;
  canForward: boolean;
  /** Whether the panel shows this grid's row now. */
  showing: boolean;
  /** Raises the panel with a row's content, or closes it. */
  show: (id: string, title: string, content: ReactNode) => void;
  close: () => void;
  /** Whether the panel shows this grid's row at the moment it is asked: read, not followed, by an effect raising the panel. */
  isShowing: () => boolean;
  /** Steps to the row before or after the one last stepped to; stable, so a panel raised a while ago holds nothing stale. */
  step: (by: -1 | 1) => void;
  /** Lets go of the row open; stable, for the panel's own close. */
  dismiss: () => void;
  /** The grid's container, whose open row is kept in view. */
  grid: RefObject<HTMLDivElement | null>;
}

/**
 * The rows of a grid opening one at a time in the workbench's bottom panel, as a run's trace opens: the row open travels in
 * the address (`param`), so a link opens it; Up and Down step through the rows while it is open, unless they are for
 * something that moves by arrows of its own, and Escape closes it from anywhere but a field; the panel closed by its own
 * close, or taken by another surface, lets go of the row in the address; and the row open stays in view. The grid raises
 * the panel itself (with `show`, in an effect of its own), since only it knows what the panel says and when that changes.
 */
export function useSteppedPanel(param: string, prefix: string, ids: readonly string[]): SteppedPanel {
  const [searchParams, setSearchParams] = useSearchParams();

  // The row open in the address, which a click, a step, the panel's close and a link change. The rows asked for and not in
  // the address yet are kept in order, so the address catching up with one of them is told from a link.
  const openId = searchParams.get(param);
  const asked = useRef<(string | null)[]>([]);
  const open = useCallback((id: string | null) => {
    asked.current.push(id);
    setSearchParams((current) => {
      const next = new URLSearchParams(current);
      if (id === null) {
        next.delete(param);
      } else {
        next.set(param, id);
      }

      return next;
    }, { replace: true });
  }, [param, setSearchParams]);

  const at = openId === null ? -1 : ids.indexOf(openId);
  // The row stepped to last, ahead of the address that follows it, so keys pressed faster than the page renders (a key
  // held down) each step on from the one before rather than from the same row. The address reaching a row asked for with
  // later ones still on the way leaves it ahead; one that names a row nobody here asked for (a link, the back button) is
  // where the next step starts.
  const stepped = useRef(openId);
  useEffect(() => {
    const reached = asked.current.indexOf(openId);
    asked.current = reached < 0 ? [] : asked.current.slice(reached + 1);
    if (asked.current.length === 0) {
      stepped.current = openId;
    }
  }, [openId]);

  // What the panel's content and the keys reach for: the latest rows and the page's own way to open a row.
  const latest = useRef({ ids, open, openId });
  useEffect(() => {
    latest.current = { ids, open, openId };
  });
  const step = useCallback((by: -1 | 1) => {
    const rows = latest.current.ids;
    const from = stepped.current === null ? -1 : rows.indexOf(stepped.current);
    const next = from + by;
    if (from >= 0 && next >= 0 && next < rows.length) {
      stepped.current = rows[next];
      latest.current.open(rows[next]);
    }
  }, []);
  const dismiss = useCallback(() => latest.current.open(null), []);

  const { ownedId, show, close } = useOwnedPanel(prefix);
  const showing = ownedId !== null;
  const showingNow = useRef(showing);
  useEffect(() => {
    showingNow.current = showing;
  });
  const isShowing = useCallback(() => showingNow.current, []);

  // The panel closed by its own close, or taken by another surface (a run's trace), lets go of the row in the address.
  // Only a panel that showed this grid's row and no longer does counts, so the first raise is never mistaken for a close.
  const wasShowing = useRef(false);
  useEffect(() => {
    if (wasShowing.current && !showing && latest.current.openId !== null) {
      latest.current.open(null);
    }

    wasShowing.current = showing;
  }, [showing]);

  // The row open stays in view as the panel steps through the rows. A panel just opened takes its height from the page a
  // frame or two after it is shown, so the row is brought into view once the page has its new height.
  const grid = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const container = grid.current;
    if (at < 0 || !showing || container === null) {
      return undefined;
    }

    let frame = requestAnimationFrame(() => {
      frame = requestAnimationFrame(() => {
        container.querySelectorAll<HTMLTableRowElement>('[data-slot="table-container"] tbody tr')[at]?.scrollIntoView({ block: "nearest" });
      });
    });
    return () => cancelAnimationFrame(frame);
  }, [at, showing]);

  // Up and Down step while the panel shows a row; Escape closes it, once whatever it would close first (a menu, a dialog)
  // has taken it.
  useEffect(() => {
    if (!showing) {
      return undefined;
    }

    const keyed = (event: KeyboardEvent) => {
      if (event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey || typedInField(event.target)) {
        return;
      }

      if ((event.key === "ArrowDown" || event.key === "ArrowUp") && !arrowsKeptByTarget(event.target)) {
        event.preventDefault();
        step(event.key === "ArrowDown" ? 1 : -1);
      } else if (event.key === "Escape") {
        dismiss();
      }
    };
    window.addEventListener("keydown", keyed);
    return () => window.removeEventListener("keydown", keyed);
  }, [showing, step, dismiss]);

  return {
    openId,
    open,
    at,
    canBack: at > 0,
    canForward: at >= 0 && at < ids.length - 1,
    showing,
    show,
    close,
    isShowing,
    step,
    dismiss,
    grid,
  };
}
