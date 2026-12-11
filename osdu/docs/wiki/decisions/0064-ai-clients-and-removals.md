---
id: delivery-wiki-0064-ai-clients-and-removals
title: "Decision 0064: an AI client starts no removal, reversal or ledger deletion of its own, and a scheduled removal still fires"
type: decision
summary: "Which delivery operations and routes are marked destructive, why approving held removals is one of them, and why a scheduled removal fires for an AI client."
keywords:
  - ai client
  - destructive operation
  - removal flow
  - reverse
  - delete ledger
  - approve removals
  - run_schedule
  - removal guard
  - prompt injection
updated: 2026-12-11
sourceRefs:
  - osdu/src/SqlFlow.Delivery/Documents/DeliveryFlowKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/InventoryFlowKind.cs
  - osdu/src/SqlFlow.Delivery/Documents/RemovalFlowKind.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Configuration/DeliveryAssistantAccess.cs
  - osdu/hosts/osdu-delivery-mcp/src/instructions.rs
  - sqlflow/src/SqlFlow.ControlPlane/Security/DestructiveOperations.cs
  - sqlflow/src/SqlFlow.ControlPlane/Background/ScheduleFire.cs
referenceRefs:
  - delivery-guide-mcp
  - delivery-flow-removal
  - delivery-flow-removal-guard
  - concept-authentication-and-identity
related:
  - delivery-wiki-0022-removal-flows
---
# 0064: An AI client starts no removal, reversal or ledger deletion of its own, and a scheduled removal still fires

Status: accepted. SQLFlow's side, the marker every MCP call carries and the refusal of a destructive run or route, is
SQLFlow's decision `wiki-ai-clients-start-nothing-destructive`; this page records what OSDU Delivery marks and why.
Documented in [what an AI client cannot start](../../reference/guides/mcp.md#what-an-ai-client-cannot-start).

## Why

An OSDU delivery's destructive operations take records out of OSDU, put OSDU back as it was before a run, or delete a
ledger that is the only record of what was delivered. A coding assistant connected to the MCP server acts with a person's
token, and a model steered by something it read (a source file, a record, a page) could start one. The person's role
cannot stop that, because the call carries the person's role either way, so what is refused is the operation, to any
caller the MCP server marked as an AI client.

## What is marked

- **Flow kinds' operations** (`Destructive: true`): a delivery flow's reverse, undo, remove and delete-ledger; an
  inventory's remove and restore; a removal flow's remove, which is its default operation, so a removal flow run with no
  operation named is refused too.
- **Delivery routes** (`DeliveryAssistantAccess.Destructive`): removing records from OSDU, one or a selection; purging
  records from a ledger; reversing a run or a submission; deleting a ledger, and the ledgers a missing document left; an
  inventory's removal and restore; approving a removal flow's held removals; pruning a cache's history; and removing a
  dimension with what was kept of it.

Restoring records counts as destructive: it reverses what an earlier run, the removal, did. Approving held removals counts
because it is the step that lets through what a removal flow's guard held: refused to an AI client, the guard stays a
person's decision ([the guard](../../reference/flow/removal-guard.md)).

## A scheduled removal fires

The first version refused an AI client a schedule's run-now when a member would remove. The human's words: "removing
records from osdu using a schedule should be available for all developers. Its a general operation." So a schedule's
fire is never refused, and `run_schedule` fires a schedule whatever its members do, a removal flow and an inventory's
removal included.

What makes that safe enough is what a run-now cannot do. The operation each member runs, and its run values, are the
schedule's definition, reviewed where the repository is; a run-now chooses only when it runs, which batches, a backfill
window and whether chained schedules follow. It cannot give a removal a guard of its own (`guardPercent`,
`guardRecords`), so a removal larger than its guard waits for an approval, and the approval is refused to an AI client.
A steered model can make a schedule remove what it was already defined to remove, sooner, and no more.

## Rejected

- **Fencing every schedule with a destructive member.** It was built first and reversed at the human's word above:
  removing on a schedule is a general operation, and the fence sent every such fire an assistant was asked for back to
  the GUI.

## Limits

A model that can run the `sqlflow` command line reaches the same routes with the person's token and no marker. The MCP
server's instructions tell it never to go round a refusal that way; that is an instruction to the model, not a fence.
