---
id: delivery-wiki-0070-a-flows-lifecycle-decides-which-environments-take-it
title: "Decision 0070: a flow's lifecycle decides which environments take it, and the sync is where it is decided"
type: decision
summary: "Why the lifecycle a flow declares, not a branch or a list per environment, keeps it out of test and prod, and why the repository sync applies it."
keywords:
  - lifecycle
  - keep a flow out of production
  - ignored pipelines
  - promote a flow
  - one repository for dev test prod
  - environment gate
  - branches per environment
  - ControlPlane:Environments:Lifecycle
updated: 2026-12-25
sourceRefs:
  - sqlflow/src/SqlFlow.Core/Runs/FlowLifecycle.cs
  - sqlflow/src/SqlFlow.ControlPlane/Configuration/EnvironmentsOptions.cs
  - sqlflow/src/SqlFlow.Lineage/Collection/FlowSetCollector.cs
  - sqlflow/src/SqlFlow.Catalog/LifecycleGate.cs
  - sqlflow/src/SqlFlow.Catalog/CatalogSync.cs
  - sqlflow/gui/src/features/repos/IgnoredPipelines.tsx
  - osdu/src/SqlFlow.Delivery/Catalog/DeliveryCatalogSync.cs
referenceRefs:
  - concept-environments
  - flow-overview
  - delivery-flow-overview
  - delivery-guide-deployment
  - delivery-guide-notifications
related:
  - delivery-wiki-0061-environments-are-deployments
---
# 0070: A flow's lifecycle decides which environments take it, and the sync is where it is decided

Status: accepted. Documented in
[which flows an environment takes](../../../../sqlflow/docs/reference/concepts/environments.md#which-flows-an-environment-takes)
and, for the OSDU flows, [the platform envelope](../../reference/flow/overview.md#the-platform-envelope).

The human's words: "Maybe we should have lifecyle attribute on the pipline/flow. online piplines with lifecyle prod can be
deployed to prod. the issue is that the same code base works against, dev, test and prod. while working in dev we dont want
to sync up aginst prod. So piplines that are in lifecyle dev, should be ignored in prod." And of the GUI: "GUI should list
the ignored piplines under repo, saying not reached majority for current enviroment." Of the order: "prod can handel all,
test can handel dev and dev can handel dev." And of a flow that does not say: "if life cycle is missing on the pipeline we
should assume dev as default."

## The problem

[Decision 0061](0061-environments-are-deployments.md) made dev, test and prod deployments of their own that read one
repository, each moving to a commit when it is told to. That says when an environment moves, not what it takes: a commit
that holds a finished flow and a half-built one brought both to prod, where the half-built one was scheduled and delivered.

## The decision

- **The key that was there.** A flow already declared `lifecycle: development` to keep from alerting anyone. The same
  key now also says which environments take it, rather than a second key that would have to agree with it. It gained
  `test`, since there are three environments, and the short words `dev` and `prod`.
- **An order, not a list.** An environment takes what has come at least as far as itself. A flow says one thing about
  itself, and promoting it is a one-line change.
- **A flow that says nothing is development.** What reaches production is then what somebody wrote down as ready, and
  forgetting the line holds a flow back instead of letting it through. It was production before, so an estate that never
  used the key has to write `lifecycle: production` in its live flows before its environments ask for a lifecycle, and
  before it upgrades one that is named `test` or `prod`: until then they are ignored there, and they alert nobody
  anywhere. The change log and the environments page say so, and setting `Lifecycle` to `development` puts it off.
- **The environment's name says its lifecycle** when it is `dev`, `test` or `prod`, so a deployment configured under
  decision 0061 needs nothing more. `ControlPlane:Environments:Lifecycle` says it for any other name.
- **The sync decides.** An ignored flow becomes no pipeline, so no schedule, batch, wave, lineage or page has to know of
  it. An ignored flow that had been taken is deactivated as an excluded one is, with its history and, for a delivery flow,
  its ledger kept: a flow lowered by mistake loses nothing.
- **What is ignored is listed.** A flow missing from prod is otherwise a riddle, so the repository's page names each with
  its lifecycle and says what brings it in.
- **What cannot be told is not guessed.** A name that is no lifecycle takes every flow, as it did, and each sync that takes
  one below production says so. A `Lifecycle` that is misspelt refuses the syncs, and only them: guessing would put flows
  into production or take them out of it, and decision 0061 holds that a mistake in this setting never stops a deployment.
- **The catalog remembers what was asked for,** so a sync from the command line, which knows no environment, does not
  bring back what prod's own sync leaves out.

## Rejected

- **A branch per environment.** It keeps unfinished flows out, at the price of three histories to merge between, and a
  mapping or a shared table fixed in one of them only. One repository was the premise.
- **Excluding files on each environment's source.** That exists and stays, for a flow one environment never wants. As the
  way to keep unfinished flows out it lives in three catalogs rather than in the file, and is forgotten at promotion.
- **Refusing to run an ignored flow, but showing it.** It would sit in prod's lists, waves and lineage as a pipeline that
  never runs, and every place that starts a run would need the check.
- **A lifecycle on mappings.** A mapping is pinned by its version, so an unfinished one is a new version that only the
  unfinished flow pins.
- **A flow that says nothing taken as production.** It spares an existing estate the work above, and leaves the original
  problem in place for every new flow whose author forgets the line.
- **No lifecycle as a value of its own,** taken everywhere as before with a warning, or alerting while being ignored. A
  fourth answer to explain on every page, for a state an estate should leave.

## What stays open

A production flow may read what only a `development` flow writes. Lineage in dev shows the dependency and prod's cannot,
and nothing warns before the merge. The reference tells people to promote a chain together.
