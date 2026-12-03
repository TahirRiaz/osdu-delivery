import { deliveryApi, type DeliveryFlowScope } from "../../api/delivery";

/** How often a ledger's findings are read again while they are in view. */
const REFRESH_MS = 30000;

/**
 * The query of a ledger's findings (osdu/docs/reference/concepts/record-lifecycle.md, Findings): the Issues tab's Findings
 * view and the Blocked view's word of them read the same answer.
 */
export function findingsQuery(pipelineId: string, scope: DeliveryFlowScope, ready: boolean) {
  return {
    queryKey: ["delivery", "findings", pipelineId, scope.interfaceName ?? null, scope.partition ?? null],
    queryFn: () => deliveryApi.findings(pipelineId, scope),
    enabled: ready,
    refetchInterval: REFRESH_MS,
  };
}
