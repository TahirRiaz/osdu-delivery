import type { ReactNode } from "react";
import { Check, Link2 } from "lucide-react";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import { cn } from "@/lib/utils";
import { useCopyLink } from "./useCopyLink";

/**
 * Makes the card or section whose heading it stands in one a link can open: it names the section in the page's address
 * (`#targets`), and copies that link. Opening the link scrolls to the card and marks it for a moment
 * (layout/SectionArrival.tsx), whichever card that is: the nearest one around this mark, or the element marked
 * `data-page-section`. Quiet until the pointer is over the card or the focus is on it, and always there on a touch
 * screen, so a page of cards is not a page of link signs.
 *
 * `id` is written once and kept: links people have sent hold it. It is lower-case words between hyphens, and no two
 * sections of a page share one. The heading is given as the children, and keeps its own name: the mark stands beside it.
 */
export function SectionLink({ id, name, children }: { id: string; name: string; children: ReactNode }) {
  return (
    <span className="inline-flex min-w-0 items-center gap-1">
      {children}
      <SectionMark id={id} name={name} />
    </span>
  );
}

function SectionMark({ id, name }: { id: string; name: string }) {
  const { available, copied, copy } = useCopyLink();
  if (!available) {
    // Still the section's mark, so a link opened here lands on it.
    return <span data-section-link={id} hidden />;
  }

  return (
    <Tooltip>
      <TooltipTrigger asChild>
        <button
          type="button"
          aria-label={`Copy a link to ${name}`}
          onClick={(event) => {
            // A heading that opens or folds its card must not do so for a copied link.
            event.stopPropagation();
            event.preventDefault();
            copy({ id, name });
          }}
          data-section-link={id}
          data-copied={copied ? "" : undefined}
          className={cn(
            "section-link inline-flex size-5 shrink-0 items-center justify-center rounded-sm align-middle text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring [&_svg]:size-3.5",
            copied && "text-success hover:text-success",
          )}
          data-testid={`section-link-${id}`}
        >
          {copied ? <Check /> : <Link2 />}
        </button>
      </TooltipTrigger>
      <TooltipContent>{copied ? "Link copied" : "Copy a link to this section"}</TooltipContent>
    </Tooltip>
  );
}
