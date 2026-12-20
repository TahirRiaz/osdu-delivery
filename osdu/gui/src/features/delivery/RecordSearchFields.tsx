import type { ReactNode } from "react";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Switch } from "@/components/ui/switch";
import { SearchInput } from "@/components/SearchInput";
import { DELIVERY_RECORD_STATUSES } from "../../api/delivery";
import { AccessFilterSelect } from "./AccessFilterSelect";
import type { RestrictedFigure } from "./recordAccess";
import type { RecordSearchControls } from "./useRecordSearch";

const ALL = "all";

/**
 * The search field and the filters of records, the same on the Records page and on a flow's Records tab. `narrowBy` names
 * what a search anywhere asks for first when too many records are left to read.
 */
export function RecordSearchFields({ controls, narrowBy, accessFigure, showAccess = true, showStepHeld = true, picker, testId }: {
  controls: RecordSearchControls;
  narrowBy: string;
  /** How many records each choice of the Access filter lists, when the page counts them. */
  accessFigure: RestrictedFigure | null;
  /** Whether the Access filter is offered: a flow offers it while any of its records is restricted. */
  showAccess?: boolean;
  /** Whether Step held is offered: a flow offers it while an enrichment is set aside on any of its records. */
  showStepHeld?: boolean;
  /** A filter of the page's own, after the status and access it stands beside. */
  picker?: ReactNode;
  testId: string;
}) {
  const { search } = controls;
  return (
    <>
      <SearchInput
        value={controls.typed}
        onChange={controls.setTyped}
        placeholder="Well name, source key, label, OSDU id, delivery key or file"
        label="Search records"
        testId={`${testId}-search`}
        className="sm:w-[28rem]"
      />
      <Select value={search.status ?? ALL} onValueChange={(next) => controls.setStatus(next === ALL ? null : next)}>
        <SelectTrigger size="sm" active={search.status !== null} className="h-8 w-52" data-testid={`${testId}-status`}>
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value={ALL}>All statuses</SelectItem>
          {DELIVERY_RECORD_STATUSES.map((value) => <SelectItem key={value} value={value}>{value}</SelectItem>)}
        </SelectContent>
      </Select>
      {/* A link can ask for a filter the page would not offer: it stays in view, so it can be taken off. */}
      {(showAccess || search.access !== "any") && (
        <AccessFilterSelect value={search.access} onChange={controls.setAccess} figure={accessFigure} testId={`${testId}-access`} />
      )}
      {picker}
      <Label className="flex items-center gap-2 text-[13px] font-normal" title="Records whose last verify found OSDU holding something else, or nothing">
        <Switch checked={search.drifted} onCheckedChange={controls.setDrifted} data-testid={`${testId}-drifted`} />
        Drifted only
      </Label>
      {(showStepHeld || search.stepHeld) && (
        <Label className="flex items-center gap-2 text-[13px] font-normal" title="Records an enrichment held in and was set aside on: each went ahead with what the enrichment added to its last delivery">
          <Switch checked={search.stepHeld} onCheckedChange={controls.setStepHeld} data-testid={`${testId}-step-held`} />
          Step held
        </Label>
      )}
      <Label
        className="flex items-center gap-2 text-[13px] font-normal"
        title={`Match the term anywhere in the source key, the label, the OSDU id or the ingestion file, not only at the start of a value or of a word in it. It reads every record the other filters leave, so with more than 100,000 of them it asks for ${narrowBy} first.`}
      >
        <Switch checked={search.anywhere} onCheckedChange={controls.setAnywhere} data-testid={`${testId}-contains`} />
        Match anywhere
      </Label>
    </>
  );
}
