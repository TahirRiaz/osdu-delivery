// Which text of a mapping a page's previews render with (osdu/docs/reference/guides/vscode.md, A mapping as you write it).
// The web GUI previews the estate as it was synced from the repository's main branch. The working copy's page in VS Code
// provides the file the editor holds, and every preview under it (Staged records, the Overview's rendered record) renders
// with that text in place of the mapping's synced file, the rest of the estate as synced: a mapping is validated before
// it is committed. Nothing is written either way.

import { createContext, useContext } from "react";
import type { DeliveryPreviewWorkingCopy } from "../../api/delivery";

/** The working copy a page's previews render with, and a short key that tells its texts apart in a query's key. */
export interface WorkingCopyRender {
  workingCopy: DeliveryPreviewWorkingCopy;
  /** A key of the text, never the text itself, so a query's key stays small. */
  key: string;
}

/** The working copy the previews under it render with; null, as on every page but the working copy's, renders what the estate synced. */
export const WorkingCopyRenderContext = createContext<WorkingCopyRender | null>(null);

/** The working copy this page's previews render with, or null when they render what the estate synced. */
export function useWorkingCopyRender(): WorkingCopyRender | null {
  return useContext(WorkingCopyRenderContext);
}
