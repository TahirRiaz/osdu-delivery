import { Check, Link2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import { cn } from "@/lib/utils";
import { useCopyLink } from "./useCopyLink";

/**
 * Copies a link to the page in view, beside its title: pasted into a chat, a mail or a document it reads as the page's
 * name, and it opens the page as it stands now, on the same tab. Not drawn where the page has no address anyone else can
 * open.
 */
export function CopyLinkButton({ size = "icon-xs", className }: { size?: "icon-xs" | "icon-sm"; className?: string }) {
  const { available, copied, copy } = useCopyLink();
  if (!available) {
    return null;
  }

  return (
    <Tooltip>
      <TooltipTrigger asChild>
        <Button
          type="button"
          variant="ghost"
          size={size}
          aria-label="Copy a link to this page"
          onClick={() => copy()}
          className={cn("shrink-0 text-muted-foreground hover:text-foreground", copied && "text-success hover:text-success", className)}
          data-testid="copy-page-link"
        >
          {copied ? <Check /> : <Link2 />}
        </Button>
      </TooltipTrigger>
      <TooltipContent>{copied ? "Link copied" : "Copy a link to this page as it is shown now"}</TooltipContent>
    </Tooltip>
  );
}
