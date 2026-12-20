import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";

/** The value of the choice that shows every interface together; no interface can be named it, since a name holds no space. */
const EVERY = "every interface";

/**
 * The interface picker a source's views show when it delivers more than one interface. With `onEvery`, a view that can
 * show every interface together offers that first, and shows it while `interfaceName` is null.
 */
export function InterfacePicker({ names, interfaceName, onSelect, onEvery, caption }: {
  names: string[];
  interfaceName: string | null;
  onSelect: (next: string) => void;
  onEvery?: () => void;
  caption: string;
}) {
  return (
    <div className="flex flex-wrap items-center gap-2" data-testid="delivery-interface-picker">
      <Label className="text-[13px] text-muted-foreground">Interface</Label>
      <Select
        value={interfaceName ?? (onEvery === undefined ? "" : EVERY)}
        onValueChange={(next) => (next === EVERY ? onEvery?.() : onSelect(next))}
      >
        <SelectTrigger size="sm" className="h-8 w-56" data-testid="delivery-interface-select">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          {onEvery !== undefined && <SelectItem value={EVERY}>All interfaces</SelectItem>}
          {names.map((name) => <SelectItem key={name} value={name}>{name}</SelectItem>)}
        </SelectContent>
      </Select>
      <span className="text-[13px] text-muted-foreground">{caption}</span>
    </div>
  );
}
