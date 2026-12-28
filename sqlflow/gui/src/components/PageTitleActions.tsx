import { ExplainPageButton } from "../features/chat/ExplainPageButton";
import { CopyLinkButton } from "./CopyLinkButton";

/**
 * What every page offers beside its title: the assistant's explanation of it, and a link to it. The page headers carry
 * it (PageHeader, DetailHeaderCard), and a page drawing its own title row places it there itself.
 */
export function PageTitleActions({ size, className }: { size?: "icon-xs" | "icon-sm"; className?: string }) {
  return (
    <span className="inline-flex shrink-0 items-center">
      <ExplainPageButton size={size} className={className} />
      <CopyLinkButton size={size} />
    </span>
  );
}
