import { Info } from "lucide-react";
import { CopyButton } from "@/components/CopyButton";
import { RichTooltip } from "@/components/RichTooltip";
import { cn } from "@/lib/utils";

/**
 * The mark beside a value a dimension read out of a dataset its record holds (osdu/docs/reference/flow/dimension-lookups.md):
 * hovered, how the item it was read from was found (which item, by which line, how strictly, and any redirect), or, for a
 * value with none, why no item was; with the text to copy beside it. So a looked-up value can be checked against the record
 * where it is shown, without leaving the table.
 */
export function LookupHow({ how, found, name }: { how: string; found: boolean; name: string }) {
  return (
    <span className="inline-flex shrink-0 items-center" onClick={(event) => event.stopPropagation()}>
      <RichTooltip title={found ? `${name}: how it was found` : `${name}: why none was found`} body={how}>
        <span
          tabIndex={0}
          role="img"
          aria-label={found ? `How ${name} was found` : `Why no ${name} was found`}
          className={cn("inline-flex", found ? "text-muted-foreground" : "text-warning")}
          data-testid="dimension-lookup-how"
          data-found={found ? "true" : "false"}
        >
          <Info className="size-3.5" />
        </span>
      </RichTooltip>
      <CopyButton iconOnly label={found ? `Copy how ${name} was found` : `Copy why no ${name} was found`} text={how} testId="dimension-lookup-how-copy" />
    </span>
  );
}
