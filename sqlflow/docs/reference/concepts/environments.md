---
id: concept-environments
title: "Environments: the estate's separate deployments, which flows each takes, and the title bar menu"
type: concept
summary: How a deployment names its environment and the estate's others (ControlPlane:Environments), which flows it takes by their lifecycle, and the title bar menu.
keywords:
  - environments
  - environment switcher
  - switch environment
  - dev test prod
  - several environments
  - separate deployments
  - lifecycle
  - lifecycle development
  - lifecycle test
  - lifecycle production
  - ignored pipelines
  - keep a flow out of production
  - promote a flow
  - flow missing in production
  - instance
  - ControlPlane:Environments
  - ControlPlane:Environments:Current
  - ControlPlane:Environments:Lifecycle
  - ControlPlane:Environments:Links
  - ControlPlane__Environments__Links__0__Url
  - GET /environments
  - GET /repos/{id}/ignored-pipelines
  - title bar
related:
  - concept-control-plane
  - concept-repository-auto-sync
  - flow-overview
  - cli-db
  - guide-notifications
  - guide-deployment
sourceRefs:
  - src/SqlFlow.ControlPlane/Configuration/EnvironmentsOptions.cs
  - src/SqlFlow.ControlPlane/Configuration/ControlPlaneOptions.cs
  - src/SqlFlow.ControlPlane/Api/EnvironmentEndpoints.cs
  - src/SqlFlow.ControlPlane/Hosting/ControlPlaneHost.cs
  - src/SqlFlow.ControlPlane/Background/RepoSyncService.cs
  - src/SqlFlow.ControlPlane/Api/CatalogEndpoints.cs
  - src/SqlFlow.Core/Runs/FlowLifecycle.cs
  - src/SqlFlow.Lineage/Collection/FlowSetCollector.cs
  - src/SqlFlow.Catalog/LifecycleGate.cs
  - src/SqlFlow.Catalog/CatalogSync.cs
  - gui/src/features/repos/IgnoredPipelines.tsx
  - gui/src/layout/workbench/EnvironmentSwitcher.tsx
  - gui/src/layout/workbench/environmentMenu.ts
  - gui/src/layout/workbench/TitleBar.tsx
---

# Environments

An estate that runs dev, test and prod runs each as a deployment of its own: its own control plane, catalog, nodes and
sign-in, each moving to a new commit of the repository only when that environment syncs it
([Automatic sync of a repository](repository-auto-sync.md)). The environments setting tells each deployment which one it
is and where the others are, so the GUI's title bar names the environment a person is working in and opens another one's
GUI from a menu, rather than from bookmarks. The menu only links: each environment keeps its own data and signs a person
in itself.

It also tells the deployment which flows to take. The environments read one repository, where a flow being built sits
beside the ones that are live, and each takes the flows that have come far enough for it.

## The setting

`ControlPlane:Environments`, in the control plane's configuration. `Current` names the environment this control plane is;
`Links` lists every environment of the estate, this one among them, in the order the menu shows them. Every deployment
can be given the same list, so they differ only in `Current`.

| Key | Meaning |
| --- | --- |
| `Environments:Current` | The name of the environment this control plane is: one of the names `Links` gives when it lists any (case does not matter; the list's spelling is shown). Set alone, the title bar names the environment and offers no other. A name that is a lifecycle's (`dev`, `test`, `prod`, or the words in full) also says [which flows the environment takes](#which-flows-an-environment-takes). |
| `Environments:Lifecycle` | The lifecycle a flow has to have reached for this environment to take it: `development`, `test` or `production`. Needed only where `Current` is not a lifecycle's name (`staging`, `emea-prod`); set, it wins over `Current`. |
| `Environments:Links:<n>:Name` | An environment's name, as the title bar shows it: `dev`, `test`, `prod`. |
| `Environments:Links:<n>:Url` | The address of that environment's GUI, which the menu opens. |
| `Environments:Links:<n>:Description` | What the environment is for, in one line, shown under its name. Optional. |

Nothing is set by default: the title bar then shows no environment, and every flow is taken.

As environment variables, the form deployments set (`__` for each `:`), the test deployment of an estate of three:

```text
ControlPlane__Environments__Current=test
ControlPlane__Environments__Links__0__Name=dev
ControlPlane__Environments__Links__0__Url=https://sqlflow-dev.example.com
ControlPlane__Environments__Links__0__Description=Development
ControlPlane__Environments__Links__1__Name=test
ControlPlane__Environments__Links__1__Url=https://sqlflow-test.example.com
ControlPlane__Environments__Links__1__Description=Acceptance testing
ControlPlane__Environments__Links__2__Name=prod
ControlPlane__Environments__Links__2__Url=https://sqlflow.example.com
ControlPlane__Environments__Links__2__Description=Production
```

The dev and prod deployments carry the same lines with `Current` set to `dev` and to `prod`.

## Which flows an environment takes

A flow says how far it has come with `lifecycle:` in its document
([the lifecycle declaration](../flow/overview.md#the-lifecycle-declaration)), and an environment takes the flows that have
reached its own lifecycle:

| `lifecycle:` | dev | test | prod | Notifies when it fails |
| --- | --- | --- | --- | --- |
| `development` (or `dev`), or no `lifecycle:` | taken | ignored | ignored | no |
| `test` | taken | taken | ignored | no |
| `production` (or `prod`) | taken | taken | taken | yes |

So a flow being built can be merged while the same repository serves production: it goes no further than dev until its
file says so, and promoting it is a one-line change, reviewed and merged like any other. In dev it runs as it always did.

The environment's lifecycle is `Environments:Lifecycle` when it is set, else the one `Environments:Current` names:

| The environment's setting | What its syncs take |
| --- | --- |
| `Current` is `dev` or `development` | Every flow. |
| `Current` is `test` | Flows of lifecycle `test` and `production`. |
| `Current` is `prod` or `production` | Production flows only. |
| `Lifecycle` is set | Flows that have reached it, whatever `Current` is. |
| `Current` is another name (`staging`), or `Links` is set without `Current`, and `Lifecycle` is not set | Every flow, with a warning on each sync that takes one below production. |
| No environment is configured | Every flow. |

**Before an environment first asks for a lifecycle,** write `lifecycle: production` in the flows that run there. Naming an
environment `test` or `prod`, or upgrading one that has such a name to the version that reads it, makes its next sync
ignore every flow whose file names no lifecycle, the ones that run there today included. If that has happened, nothing is
lost: the first sync after the line is added takes them again, as the same pipelines. Until then,
`Environments:Lifecycle` set to `development` takes every flow.

### What ignored means

- **It is no pipeline there.** The sync adds none, no schedule fires it, a batch or a wave does not hold it, lineage does
  not show it, and it cannot be triggered. A schedule written in its document is left out with it, unless a flow the
  environment takes joins that schedule by name or one in the schedule library runs after it. A schedule of the library
  that only ignored flows join is there without members, and starts nothing until one is taken.
- **One the environment had already taken is deactivated**, when its lifecycle is lowered or the environment starts to ask
  for a later one. Its run history stays, and it comes back as the same pipeline once it has reached the lifecycle again.
- **The first sync after the lifecycle in its file is raised takes it**, with its schedules and its lineage. Nothing has to
  be done in the environment itself.
- **The files are still read.** An ignored flow's document has to load as any other does: one with a mistake is reported by
  every environment's sync.
- **What only ignored flows write is not there either.** A production flow that reads a table a development flow builds is
  taken, and fails or reads old rows in production until the other is promoted. Promote a chain together.

A flow is ignored by its own document alone. A batch document has no lifecycle of its own that counts: it is no pipeline,
and it holds the members the environment takes. To leave a flow out of one environment whatever its lifecycle, exclude its
file on the source there
([preview-first selective scan](control-plane.md#preview-first-selective-scan)).

### Seeing what is ignored

The repository's page says which pipelines the environment takes, and lists the ones it ignores under **Ignored
pipelines**: each with its kind, its lifecycle, its file, which a click opens, and since when it has been ignored. The
page's search finds them too. The sync's trace says how many there were, and the API answers the list at
`GET /api/v1/repos/{id}/ignored-pipelines` (policy `read`), with the lifecycle asked for and the count on
`GET /api/v1/repos/{id}` (`requiredLifecycle`, null when every flow is taken, and `ignoredPipelines`).

The Pipelines page lists the pipelines the environment has taken: an ignored one is there only when it was taken before,
as inactive. Its lifecycle filter, which a link sets with `?lifecycle=`, shows the flows of exactly one lifecycle, so in dev
it answers which ones have not been promoted yet. The API filters the same way:
`GET /api/v1/pipelines?lifecycle=development|test|production`, where another word answers 400.

### The command line

`sqlflow db sync` writes a catalog directly and knows no environment. It keeps to the lifecycle the repository's last sync
asked for, which is recorded on the repository, so it does not bring back what the control plane ignores; `--lifecycle`
says another ([sqlflow db](../cli/db.md#sync)). A flow run with `sqlflow run` always runs, whatever its lifecycle; its run
is recorded, and its pipeline is not brought into a catalog that ignores it.

## A mistake in the setting

A mistake in the setting never stops a control plane, whatever else it is running. The control plane reads the setting once
when it starts, leaves out what the title bar cannot show, and logs a warning for each mistake, naming the setting and what
was left out:

| A mistake | What the title bar does |
| --- | --- |
| A name that is not one (letters, digits, `-`, `_` and `.`, starting with a letter or a digit, at most 64 characters), or an environment listed again, ignoring case | Leaves that entry out of the menu; an environment listed again keeps its first entry. |
| An address that is not an absolute `http` or `https` address of at most 2,000 characters, or that carries a user name, password, query or fragment | Leaves that environment out of the menu. The warning never repeats the address, since a mistyped one could carry a credential. |
| A description over 400 characters, or on more than one line | Shows the environment without it. |
| More than 20 environments | Shows the first 20. |
| `Links` lists environments and `Current` names none of them, or is not a name | Shows no environment at all, rather than a label that could be wrong. |

A `Lifecycle` that is not a lifecycle is the exception, since a guess either way would put flows into an environment or
take them out of it: the control plane starts and runs what it has, and refuses to sync any repository until the setting is
corrected. Its log says so at the start, and so does each sync that fails:
`ControlPlane:Environments:Lifecycle 'live' is not a lifecycle, so which flows this environment takes cannot be told and no repository is synced: set ControlPlane:Environments:Lifecycle to the lifecycle a flow has to have reached here: development (or dev), test, production (or prod).`

Leaving the setting out entirely shows nothing and logs nothing. A warning reads, for example:
`The title bar's environments: ControlPlane:Environments:Current is 'stage', which ControlPlane:Environments:Links does not list (dev, test, prod), so the title bar shows no environment: name one of them, or add this environment to the list with its address.`
and
`The title bar's environments: ControlPlane:Environments:Links:2:Url carries a user name or a password, which the address of an environment's GUI never holds, so the title bar's menu leaves 'prod' out.`

A deployment template may check the setting earlier still, as a Terraform variable's validation does at plan, before
anything changes.

## The API

`GET /api/v1/environments` (policy `read`) answers the setting as the title bar shows it, what a mistake left out already
left out: `current`, the name of the environment this control plane is (null when none is configured, or when the setting
does not say which it is), and `environments`, each with `name`, `description`, `url` and `current`, in the configured
order (empty when only the current one is named). It answers a signed-in caller
only, since the list names the estate's other addresses, and is closed to an assistant run's delegated token.

```json
{
  "current": "test",
  "environments": [
    { "name": "dev", "description": "Development", "url": "https://sqlflow-dev.example.com", "current": false },
    { "name": "test", "description": "Acceptance testing", "url": "https://sqlflow-test.example.com", "current": true },
    { "name": "prod", "description": "Production", "url": "https://sqlflow.example.com", "current": false }
  ]
}
```

## In the GUI

The title bar shows **Environment** and the current environment's name, just before the controls modules add. With
other environments listed, it opens a menu of every environment in order: the current one checked, each other one a link
to its GUI with its description and address. Following one opens that environment's start page, in the same tab (or a new
one, as any link can), where it signs the person in. With no other environment it names this one without a menu, and with
none configured it shows nothing. The title bar is on every page, so nothing in the answer may break it: the GUI links
only an `http` or `https` address, leaves out an entry it cannot read, and shows nothing when the answer is not one it
can read or the request fails.

## See also

- [The control plane](control-plane.md#configuration): the `ControlPlane` settings beside this one.
- [Automatic sync of a repository](repository-auto-sync.md): an environment that moves to a new commit only when it is
  synced.
- [The lifecycle declaration](../flow/overview.md#the-lifecycle-declaration): the key a flow declares it with.
- [Notifications](../guides/notifications.md#lifecycle-gating-only-production-pipelines-alert): the other thing a
  lifecycle decides.
- [Deploying](../guides/deployment.md): giving a deployment its configuration.
