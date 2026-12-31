import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { useLocation, useNavigate } from "react-router-dom";
import { isHostedPage } from "../../embed/hostState";
import { saidTogether, type LinkCard } from "../../lib/linkCard";
import { pageTitle } from "../../lib/pageTitle";
import { branding } from "../../modules/branding";
import { useAddressCard } from "../addressCard";
import { routeTitle } from "../nav";

export interface WorkbenchTab {
  /** The tab's identity: one tab per pathname (query-string changes update the same tab). */
  path: string;
  /** The full URL (path + search) last seen for this tab, restored on activation. */
  url: string;
  title: string;
  /**
   * The part of the page in view when that is not the page itself (an open tab, the object picked in a tree), reported
   * through useTabSection. The strip shows the page's title alone; the browser's title and a link to the page name both.
   */
  section?: string;
  /** What the page shows, in one sentence without its full stop, reported through useTabAbout: what a link's card says. */
  about?: string;
  /** What is open or picked on the page, in the same way, reported through useOpenAbout: a card says it first. */
  openAbout?: string;
  /**
   * The flow kind of the pipeline the tab shows, reported by its page through useTabFlowKind, so the tab wears the
   * kind's icon: two pipelines of different kinds side by side read apart before either is opened again.
   */
  flowKind?: string;
}

interface TabsValue {
  tabs: WorkbenchTab[];
  /** The pathname of the routed page, i.e. the active tab. */
  activePath: string;
  activate: (tab: WorkbenchTab) => void;
  close: (path: string) => void;
  /** Closes every tab except the given one. */
  closeOthers: (path: string) => void;
  /** Closes every tab sitting to the left of the given one. */
  closeToLeft: (path: string) => void;
  /** Closes every tab sitting to the right of the given one. */
  closeToRight: (path: string) => void;
  closeAll: () => void;
  setTitle: (path: string, title: string) => void;
  /** Names the part of the page in view, until the function it answers is called. */
  setSection: (path: string, section: string) => () => void;
  /** Says what the page shows (`about`), or what is open on it (`openAbout`), until the function it answers is called. */
  setAbout: (path: string, part: AboutPart, about: string) => () => void;
  setFlowKind: (path: string, flowKind: string) => void;
  /**
   * Rewrites the address each tab out of view goes back to. For what every page is read in, such as the scope a module
   * has picked in the title bar: a tab whose address names the one picked before would otherwise bring it back.
   */
  rewriteAddresses: (rewrite: (address: string) => string) => void;
}

/** Whether a sentence is of the page or of what is open on it. */
type AboutPart = "about" | "openAbout";

const HOME_PATH = "/";

const TabsContext = createContext<TabsValue | null>(null);

const STORAGE_KEY = "sqlflow.workbench.tabs";

function loadStoredTabs(): WorkbenchTab[] {
  try {
    const raw = window.sessionStorage.getItem(STORAGE_KEY);
    if (raw === null) {
      return [];
    }

    const parsed: unknown = JSON.parse(raw);
    if (!Array.isArray(parsed)) {
      return [];
    }

    return parsed.filter((entry): entry is WorkbenchTab =>
      typeof entry === "object" && entry !== null
      && typeof (entry as WorkbenchTab).path === "string"
      && typeof (entry as WorkbenchTab).url === "string"
      && typeof (entry as WorkbenchTab).title === "string"
      && ((entry as WorkbenchTab).section === undefined || typeof (entry as WorkbenchTab).section === "string")
      && ((entry as WorkbenchTab).about === undefined || typeof (entry as WorkbenchTab).about === "string")
      && ((entry as WorkbenchTab).openAbout === undefined || typeof (entry as WorkbenchTab).openAbout === "string")
      && ((entry as WorkbenchTab).flowKind === undefined || typeof (entry as WorkbenchTab).flowKind === "string"));
  } catch {
    // A corrupt store (manual edit, quota weirdness) just means starting with no restored tabs.
    return [];
  }
}

/** What a tab's page is called outside the workbench: its title, the part of it in view, and the product. */
export function tabPageTitle(tab: WorkbenchTab): string {
  return pageTitle(tab.title, tab.section, branding().documentTitle);
}

/**
 * What a link to a tab's page says of it, for the card a chat draws. The title is left out while it is only the name of the
 * page's sort, which the address says by itself.
 */
export function tabCard(tab: WorkbenchTab): LinkCard {
  const title = pageTitle(tab.title, tab.section);
  return {
    title: title === routeTitle(tab.path).title ? undefined : title,
    about: saidTogether(tab.openAbout, tab.about),
  };
}

/**
 * VS Code-style editor tabs over the router: every visited route opens (or re-activates) a tab, closing a tab
 * navigates to its neighbor, and the set survives a refresh via sessionStorage. Detail pages refine their
 * tab's title through useTabTitle once they know the entity they show, and the browser's own title follows the tab in
 * view: it is what the browser's tabs, history and bookmarks show, and what a pasted link to the page reads as.
 */
export function TabsProvider({ children }: { children: ReactNode }) {
  const location = useLocation();
  const navigate = useNavigate();
  const [tabs, setTabs] = useState<WorkbenchTab[]>(loadStoredTabs);
  // The routed page, as an effect or its cleanup asks for it: set before any page's own effects of the same commit run.
  const pathInView = useRef(location.pathname);
  useLayoutEffect(() => {
    pathInView.current = location.pathname;
  }, [location.pathname]);

  // The routed location is the source of truth: it opens new tabs and refreshes the active tab's URL.
  useEffect(() => {
    const path = location.pathname;
    const url = path + location.search;
    setTabs((current) => {
      const index = current.findIndex((tab) => tab.path === path);
      if (index >= 0) {
        if (current[index].url === url) {
          return current;
        }

        const next = [...current];
        next[index] = { ...next[index], url };
        return next;
      }

      return [...current, { path, url, title: routeTitle(path).title }];
    });
  }, [location.pathname, location.search]);

  useEffect(() => {
    window.sessionStorage.setItem(STORAGE_KEY, JSON.stringify(tabs));
  }, [tabs]);

  const activeTab = tabs.find((tab) => tab.path === location.pathname);
  const documentTitle = activeTab === undefined
    ? pageTitle(routeTitle(location.pathname).title, branding().documentTitle)
    : tabPageTitle(activeTab);
  useEffect(() => {
    document.title = documentTitle;
  }, [documentTitle]);

  // The address says what the page in view shows, for whoever copies it from the browser's bar.
  useAddressCard(activeTab === undefined ? {} : tabCard(activeTab), !isHostedPage());

  const activate = useCallback((tab: WorkbenchTab) => {
    navigate(tab.url);
  }, [navigate]);

  /**
   * The one closing path: drops every tab the predicate selects, then keeps the routed page valid. Closing
   * the active tab focuses the nearest survivor to its right, else the one to its left; emptying the strip
   * falls back to the dashboard, so there is never a routed page without a tab.
   */
  const closeTabs = useCallback((shouldClose: (tab: WorkbenchTab, index: number) => boolean) => {
    const survivors = tabs.filter((tab, index) => !shouldClose(tab, index));
    if (survivors.length === tabs.length) {
      return;
    }

    if (survivors.length === 0) {
      const home: WorkbenchTab = { path: HOME_PATH, url: HOME_PATH, title: routeTitle(HOME_PATH).title };
      setTabs([home]);
      navigate(home.url);
      return;
    }

    setTabs(survivors);

    const activeIndex = tabs.findIndex((tab) => tab.path === location.pathname);
    if (activeIndex < 0 || !shouldClose(tabs[activeIndex], activeIndex)) {
      return;
    }

    const survivorsBefore = tabs
      .slice(0, activeIndex)
      .filter((tab, index) => !shouldClose(tab, index))
      .length;
    navigate(survivors[Math.min(survivorsBefore, survivors.length - 1)].url);
  }, [tabs, location.pathname, navigate]);

  const close = useCallback((path: string) => {
    closeTabs((tab) => tab.path === path);
  }, [closeTabs]);

  const closeOthers = useCallback((path: string) => {
    closeTabs((tab) => tab.path !== path);
  }, [closeTabs]);

  const closeToLeft = useCallback((path: string) => {
    const index = tabs.findIndex((tab) => tab.path === path);
    if (index < 0) {
      return;
    }

    closeTabs((_tab, position) => position < index);
  }, [tabs, closeTabs]);

  const closeToRight = useCallback((path: string) => {
    const index = tabs.findIndex((tab) => tab.path === path);
    if (index < 0) {
      return;
    }

    closeTabs((_tab, position) => position > index);
  }, [tabs, closeTabs]);

  const closeAll = useCallback(() => {
    closeTabs(() => true);
  }, [closeTabs]);

  /**
   * Records what a page says of itself on its tab. A page whose code is already loaded reports in the same commit that
   * routes to it, before the effect above has opened its tab, so the page in view gets its tab here; one no longer in
   * view and closed since stays closed.
   */
  const report = useCallback((path: string, said: Partial<Pick<WorkbenchTab, "title" | "section" | "about" | "openAbout" | "flowKind">>) => {
    const inView = pathInView.current === path;
    setTabs((current) => {
      const index = current.findIndex((tab) => tab.path === path);
      if (index < 0) {
        return inView ? [...current, { path, url: path, title: routeTitle(path).title, ...said }] : current;
      }

      const next = { ...current[index], ...said };
      if (next.title === current[index].title && next.section === current[index].section && next.about === current[index].about
        && next.openAbout === current[index].openAbout && next.flowKind === current[index].flowKind) {
        return current;
      }

      return current.map((tab, position) => (position === index ? next : tab));
    });
  }, []);

  const setTitle = useCallback((path: string, title: string) => report(path, { title }), [report]);
  const setFlowKind = useCallback((path: string, flowKind: string) => report(path, { flowKind }), [report]);
  const setSection = useCallback((path: string, section: string) => {
    report(path, { section });
    return () => {
      // A page left behind keeps the part it was left on, as its tab keeps the address; one still in view has moved on.
      if (pathInView.current === path) {
        report(path, { section: undefined });
      }
    };
  }, [report]);
  const setAbout = useCallback((path: string, part: AboutPart, about: string) => {
    report(path, { [part]: about });
    return () => {
      if (pathInView.current === path) {
        report(path, { [part]: undefined });
      }
    };
  }, [report]);

  const rewriteAddresses = useCallback((rewrite: (address: string) => string) => {
    // The tab in view follows the routed address, which its page keeps.
    const inView = pathInView.current;
    setTabs((current) => {
      const next = current.map((tab) => {
        const url = tab.path === inView ? tab.url : rewrite(tab.url);
        return url === tab.url ? tab : { ...tab, url };
      });
      return next.some((tab, index) => tab !== current[index]) ? next : current;
    });
  }, []);

  const value = useMemo<TabsValue>(() => ({
    tabs,
    activePath: location.pathname,
    activate,
    close,
    closeOthers,
    closeToLeft,
    closeToRight,
    closeAll,
    setTitle,
    setSection,
    setAbout,
    setFlowKind,
    rewriteAddresses,
  }), [
    tabs, location.pathname, activate, close, closeOthers, closeToLeft, closeToRight, closeAll, setTitle, setSection, setAbout,
    setFlowKind, rewriteAddresses,
  ]);

  return <TabsContext.Provider value={value}>{children}</TabsContext.Provider>;
}

export function useWorkbenchTabs(): TabsValue {
  const context = useContext(TabsContext);
  if (!context) {
    throw new Error("useWorkbenchTabs must be used inside TabsProvider.");
  }

  return context;
}

/** The title of the page in view, as its tab shows it; null outside the workbench (a page in a window of its own). */
export function useActiveTabTitle(): string | null {
  const context = useContext(TabsContext);
  return context?.tabs.find((tab) => tab.path === context.activePath)?.title ?? null;
}

/** What a link to the page in view says of it; nothing outside the workbench, where the address says the page's sort alone. */
export function useActiveCard(): LinkCard {
  const context = useContext(TabsContext);
  const tab = context?.tabs.find((candidate) => candidate.path === context.activePath);
  return useMemo(() => (tab === undefined ? {} : tabCard(tab)), [tab]);
}

/** Reported by detail pages once their data loads, so the tab reads "orders_ods" instead of "Pipeline". */
export function useTabTitle(title: string | undefined): void {
  const { setTitle } = useWorkbenchTabs();
  const { pathname } = useLocation();

  useEffect(() => {
    if (title !== undefined && title !== "") {
      setTitle(pathname, title);
    }
  }, [title, pathname, setTitle]);
}

/**
 * Reported by what shows a part of a page that has a name of its own (an open tab, the object picked in a tree) for as
 * long as it is shown, so the browser's title and a link to the page say which part of it they open. Undefined while the
 * page itself is what is in view, and does nothing on a page in a window of its own, which has no tab.
 */
export function useTabSection(section: string | undefined): void {
  const setSection = useContext(TabsContext)?.setSection;
  const { pathname } = useLocation();

  useEffect(() => (
    setSection === undefined || section === undefined || section === "" ? undefined : setSection(pathname, section)
  ), [section, pathname, setSection]);
}

function useAboutPart(part: AboutPart, about: string | undefined): void {
  const setAbout = useContext(TabsContext)?.setAbout;
  const { pathname } = useLocation();

  useEffect(() => (
    setAbout === undefined || about === undefined || about === "" ? undefined : setAbout(pathname, part, about)
  ), [about, part, pathname, setAbout]);
}

/**
 * Reported by a page that shows one thing, once it knows it: what that thing is and what it is for, in one sentence without
 * its full stop ("Loads ods.Orders from the files of the sales project"). A link's card says it, wherever the link is
 * pasted, so it says what stays true (which flow, which run, how it ended) and no count that moves on. Never a secret, a
 * connection or a server: a link goes further than the page. Undefined while the page knows nothing to say, and its sort
 * is said instead. Does nothing on a page in a window of its own.
 */
export function useTabAbout(about: string | undefined): void {
  useAboutPart("about", about);
}

/**
 * Reported for as long as it is shown by what is open, picked or narrowed on a page, in the way of useTabAbout: a link
 * opens the page on it, so the link's card says it first. One thing on a page reports it at a time.
 */
export function useOpenAbout(about: string | undefined): void {
  useAboutPart("openAbout", about);
}

/** Reported by a pipeline's page once its data loads, so the tab wears the icon of the pipeline's kind. */
export function useTabFlowKind(flowKind: string | undefined): void {
  const { setFlowKind } = useWorkbenchTabs();
  const { pathname } = useLocation();

  useEffect(() => {
    if (flowKind !== undefined && flowKind !== "") {
      setFlowKind(pathname, flowKind);
    }
  }, [flowKind, pathname, setFlowKind]);
}
