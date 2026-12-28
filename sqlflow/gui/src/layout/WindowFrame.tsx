import { useLayoutEffect } from "react";
import { Outlet, useLocation } from "react-router-dom";
import { ExplainDrawer, ExplainProvider } from "../features/chat/ExplainContext";
import { RepoFileDrawer, RepoFileWindowProvider } from "../features/repos/RepoFileWindow";
import { pageTitle } from "../lib/pageTitle";
import { branding } from "../modules/branding";
import { routeTitle } from "./nav";
import { SectionArrival } from "./SectionArrival";

/**
 * The frame of a page a module opens in a window of its own: the whole viewport in the workbench's colours, and nothing
 * else of the workbench (no title bar, activity bar, side bar, tabs or status bar) but a repository file's code and an
 * explanation, which slide in over the page as they do in the workbench. The page is a flex column child, so a page that
 * fills the window gives its root `min-h-0 flex-1`; one taller than the window scrolls here.
 *
 * The window is titled by its route until the page knows better: useWindowTitle (layout/useWindowTitle.ts) names what a
 * page shows.
 */
export default function WindowFrame() {
  const { pathname } = useLocation();
  // Ahead of the page's own effects, so a page that names itself at once is not named over.
  useLayoutEffect(() => {
    document.title = pageTitle(routeTitle(pathname).title, branding().documentTitle);
  }, [pathname]);

  return (
    <ExplainProvider>
      <RepoFileWindowProvider>
        <div className="relative flex h-screen flex-col bg-background text-foreground" data-testid="window-frame">
          {/* Positioned, so what a page positions itself (a screen reader's label) scrolls with the page:
              placed in the box around instead, it made that box scroll too, a second scroll bar. */}
          <div className="relative flex min-h-0 flex-1 flex-col overflow-y-auto" data-explain-scope>
            <Outlet />
            <SectionArrival />
          </div>
          <RepoFileDrawer maximizedClassName="inset-0" />
          <ExplainDrawer maximizedClassName="inset-0" />
        </div>
      </RepoFileWindowProvider>
    </ExplainProvider>
  );
}
