import { useEffect, useRef } from "react";
import { Link as RouterLink } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { ScanSearch } from "lucide-react";
import { Card } from "@/components/ui/card";
import { Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/components/EmptyState";
import { deliveryApi, type DeliveryInterface } from "../../api/delivery";
import { CHECK_ALL } from "./findingText";
import { MappingCoverageView } from "./MappingCoverageView";
import { mappingRoute } from "./mappingSearch";
import { MappingStatus } from "./MappingStatus";
import { ProblemView } from "./TemplateSheet";
import { ValueCheckContext, type ValueCheckSession } from "./useValueCheck";
import { DryRunButton, ValueCheckControls } from "./ValueCheckBar";
import { WindowFrame } from "./WindowFrame";

/**
 * The Check view of a flow's Issues tab: the mapping's own check of the flow's rows, run from here and pinned to the
 * interface in view, as its mapping's Properties tab runs it. One toolbar says which rows are read and runs the dry run over
 * them, one line says what came of it, and under them the template's attributes, each with the rows that fail it, why, and
 * the source values behind them on its Data and Failing records tabs. Nothing is sent. A finding opens it at its attribute
 * (`asked`), which is shown and checked once the rows can be read, and the address forgets the request then, so coming
 * back to the view does not check it again.
 */
export function FlowCheckView({ session, row, ready, asked, onAsked }: {
  /** The check of the interface's rows, which the Issues tab keeps while the reader moves between its views. */
  session: ValueCheckSession;
  /** The interface in view, which names the mapping it renders with. */
  row: DeliveryInterface | undefined;
  ready: boolean;
  /** What the address asks to check: an attribute, or every attribute (`all`); null for nothing. */
  asked: string | null;
  onAsked: () => void;
}) {
  const mappingId = row?.mappingId ?? null;
  const detail = useQuery({
    queryKey: ["delivery", "mapping", mappingId],
    queryFn: () => deliveryApi.mapping(mappingId!),
    enabled: mappingId !== null,
  });

  // What the address asks for is done once, when the rows can be read, or said not to be once it is known they cannot: a
  // reason given while the flows and the scope's values are still being read may pass, so it waits for them.
  const { ready: canCheck, blocked, settled, check, requestFocus } = session;
  const decided = canCheck || (settled && blocked !== null);
  const done = useRef<string | null>(null);
  useEffect(() => {
    if (asked === null) {
      done.current = null;
      return;
    }

    if (done.current === asked || mappingId === null || !decided) {
      return;
    }

    done.current = asked;
    if (asked !== CHECK_ALL) {
      requestFocus(asked);
    }

    if (canCheck) {
      check(asked === CHECK_ALL ? null : [asked]);
    }

    onAsked();
  }, [asked, mappingId, decided, canCheck, check, requestFocus, onAsked]);

  if (!ready || row === undefined) {
    return <Skeleton className="h-40 w-full rounded-lg" />;
  }

  if (mappingId === null) {
    return (
      <Card className="rounded-lg p-0">
        <EmptyState
          icon={<ScanSearch />}
          title="Nothing to check the rows against yet"
          description={`The flow renders with mapping ${row.mapping}, which the repository's last sync does not hold. Sync the repository, then check the rows here.`}
          data-testid="flow-check-no-mapping"
        />
      </Card>
    );
  }

  if (detail.isError) {
    return <ProblemView error={detail.error} testId="flow-check-error" />;
  }

  if (detail.data === undefined) {
    return <Skeleton className="h-40 w-full rounded-lg" />;
  }

  const { mapping, yaml } = detail.data;
  return (
    <ValueCheckContext.Provider value={session}>
      <WindowFrame testId="flow-check">
        <div className="flex shrink-0 flex-col gap-2 pb-2">
          <div className="flex min-w-0 flex-wrap items-center gap-2" data-testid="flow-check-controls">
            <span className="shrink-0 text-[12.5px] text-muted-foreground" data-testid="flow-check-mapping">
              {"Mapping "}
              <RouterLink
                to={mappingRoute(mapping.id)}
                className="font-mono text-foreground hover:underline"
                title="The mapping on its own page, where it is checked against any flow that renders with it"
              >
                {mapping.reference}
              </RouterLink>
            </span>
            <ValueCheckControls session={session} rowsLabel="How many rows the check reads" />
            <DryRunButton session={session} />
          </div>
          <MappingStatus session={session} />
          {session.summary === null && session.running === 0 && session.failure === null && session.blocked === null && (
            <p className="flex items-start gap-1.5 text-[12px] text-muted-foreground" data-testid="flow-check-unchecked">
              <ScanSearch className="mt-0.5 size-3.5 shrink-0" aria-hidden />
              Not checked yet. Dry run takes the rows picked through everything a delivery does and says, attribute by attribute,
              the rows that fail, why, and the source values behind them. A finding's Check it now checks its attribute alone.
              Nothing is sent.
            </p>
          )}
        </div>
        <MappingCoverageView
          yaml={yaml}
          path={mapping.relativePath}
          contentHash={mapping.contentHash}
          repoId={mapping.repoId}
          templatePath={mapping.templatePath === "" ? null : mapping.templatePath}
        />
      </WindowFrame>
    </ValueCheckContext.Provider>
  );
}
