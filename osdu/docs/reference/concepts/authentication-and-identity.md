---
id: delivery-concept-authentication-and-identity
title: "Who may operate OSDU Delivery: scopes on the delivery routes, and how the ledger names people"
type: concept
summary: "Which delivery actions a viewer, an operator and an admin may take, where an Entra user's role comes from, and how the ledger names who acted."
keywords:
  - authentication
  - authorization
  - permissions
  - roles
  - scopes
  - admin scope
  - who can deliver
  - who can delete records
  - actor
  - audit trail
  - entra app role
  - sqlflow.admin
  - sqlflow.operator
  - sqlflow.viewer
  - break-glass
  - viewer
  - operator
  - node token
  - requested by
related:
  - concept-authentication-and-identity
  - concept-control-plane
  - delivery-concept-api
  - delivery-concept-ledger
  - delivery-guide-deployment
  - delivery-guide-mcp
  - delivery-concept-user-rights
  - cli-auth
sourceRefs:
  - osdu/src/SqlFlow.Delivery.ControlPlane/DeliveryControlPlaneModule.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryEndpoints.Interventions.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryConfigEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryPartitionEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryDimensionEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryDimensionViewEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryCachePruneEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryTemplateEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliverySearchTermEndpoints.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DirectOperationRunner.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Background/ScheduledTargetProbeService.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Configuration/DeliveryAssistantAccess.cs
  - osdu/src/SqlFlow.Delivery/Engine/DeliveryExecutor.cs
  - osdu/src/SqlFlow.Delivery/Engine/Operations/DeliveryOperations.cs
  - osdu/deploy/bicep/entra-app.bicep
  - osdu/deploy/bicep/main.bicep
  - osdu/src/SqlFlow.Delivery.Setup/DevSetupWizard.cs
  - dev.env.example
  - sqlflow/src/SqlFlow.ControlPlane/Hosting/ControlPlanePolicies.cs
  - sqlflow/src/SqlFlow.ControlPlane/Hosting/ControlPlaneHost.cs
  - sqlflow/src/SqlFlow.ControlPlane/Api/RequestActor.cs
  - sqlflow/src/SqlFlow.Core/Runs/RunActors.cs
  - sqlflow/src/SqlFlow.Node/RunWorker.cs
---

# Who may operate OSDU Delivery, and how the ledger names people

How the control plane signs people in and issues tokens is SQLFlow's, unchanged: local login, Microsoft Entra single
sign-on, the device grant the CLI and the MCP server use, personal access tokens, rolling sessions, roles and scopes. All
of it is documented in
[SQLFlow's authentication and identity page](../../../../sqlflow/docs/reference/concepts/authentication-and-identity.md).
This page says what that model means for the delivery surface, and how the ledger records who did what.

## What a viewer, an operator and an admin may do

The delivery routes are mapped into SQLFlow's policy groups, and each group checks its scope on the token
([SQLFlow's policies](../../../../sqlflow/docs/reference/concepts/control-plane.md#authentication-and-scopes)).
A role grants its scopes: a `viewer` holds `read`, an `operator` `read operate author`, and an `admin` all of them. So a
viewer reads the ledger and everything around it, an operator also acts on OSDU (triggers and cancels delivery runs,
releases and redelivers records, brings records up to date, reverses a run, removes records from OSDU, deletes a flow's
ledger, approves cache changes, probes a target, uses the explorer) and refines search terms, and an admin also keeps the
estate's settings.

| Policy | Delivery routes behind it |
| --- | --- |
| `admin` (the `admin` scope: admin) | Setting and removing central configuration properties (`PUT`, `DELETE /config/{name}`); registering, describing, defaulting and removing partitions; registering, describing and removing access restrictions; removing a dimension (`DELETE /dimensions/{id}`) or a view (`DELETE /dimensions/views/{name}`); purging a partition cache's history (`POST /cache/prune`) and setting how many versions it keeps (`PUT /cache/retention`); the compute usage report. |
| `author` (the `author` scope: operator, admin) | Refining, resetting, deleting and restoring search terms. |
| `operate` (the `operate` scope: operator, admin) | Every intervention, every removal, every in-process read of OSDU or the source, the explorer, value checks, reversals, ledger deletion, the data definitions sync, building a release's order. |
| `read` (the `read` scope: every role) | Every listing and detail of the ledger, mappings, templates, caches, partitions, configuration, assertions, dimensions and inventories. |

A caller without the scope a route needs is refused with 403 `Scope required`, naming the scope, and the GUI leaves out
an action the session's role does not hold ([the GUI](gui.md#who-may-use-what)). The full list is in
[the delivery API](api.md).

### Where an Entra user's role comes from

With Entra sign-on, an Entra user's role is the app role Entra assigns them on the app registration's enterprise
application: `SqlFlow.Admin` gives `admin`, `SqlFlow.Operator` `operator` and `SqlFlow.Viewer` `viewer`, the highest one
wins, and a user with none of them holds `ControlPlane:AzureAd:DefaultRole` (`azureAdDefaultRole` in the Bicep, `viewer`
by default). It is applied at every sign-in and at a GUI session's roll, and it is not edited on the Users page
([SQLFlow: roles from Entra app roles](../../../../sqlflow/docs/reference/concepts/authentication-and-identity.md#roles-from-entra-app-roles)).
The bundled Bicep (`entra-app.bicep`, on by default through `provisionEntraApp`) and its Terraform mirror
(`modules/entra-app`, through `provision_entra_app`) create the app registration with assignment required, so nobody
signs in until a group or a user is assigned one of its app roles
([assigning the roles](#assigning-the-entra-app-roles)).

While Entra signs people in, password sign-in is the administrator's break-glass account alone: the first admin the
deployment configures (`Bootstrap:AdminUsername`), which the deployment scripts sign in as. Everyone else signs in with
Microsoft, and no other account is given a password
([SQLFlow: password sign-in is break-glass only with Entra](../../../../sqlflow/docs/reference/concepts/authentication-and-identity.md#password-sign-in-is-break-glass-only-with-entra)).

## Assigning the Entra app roles

The registration the deployment provisions carries four app roles. Entra puts the ones a person holds in the token's
`roles` claim, and assignment is required, so a person holding none gets no token at all.

| App role | Product role | What its holder may do |
| --- | --- | --- |
| `SqlFlow.Viewer` | `viewer` | Read pipelines, runs, lineage, the ledger and its records, mappings, templates, caches and the explorer. Starts, changes and removes nothing. |
| `SqlFlow.Operator` | `operator` | Also start and cancel runs, deliver, release, redeliver, reverse and remove records in OSDU, decide cache changes, and author pipelines and schedules. |
| `SqlFlow.Admin` | `admin` | Also administer users and roles, the central configuration, the partitions, dimensions and cache retention. |
| `SqlFlow.User` | `ControlPlane:AzureAd:DefaultRole` | Sign in, with the default role. The role every estate signed people in with before the three above; it keeps its id, so the assignments made to it hold. |

A customer assigns them one of two ways, and both can be used together:

- **In the deployment**, by security group: `azureAdRoleGroupObjectIds` in the Bicep, `azure_ad_role_group_object_ids` in
  the Terraform, `{ viewer, operator, admin }`, each a list of group object ids; `azureAdAllowedGroupObjectId`
  (`azure_ad_allowed_group_object_id`) still assigns `SqlFlow.User`. Each deployment makes the assignments it names, and
  the `entraAppRoles` output (`entra_app_roles`) lists the role values. Adding a person to a group, or taking them out,
  changes their role at their next sign-in with no deployment.
- **By hand**, in the Entra admin center: Enterprise applications, the registration's display name, Users and groups,
  Add user/group, pick the users or groups and the role, Assign. This needs an Entra role that manages the application
  (Cloud Application Administrator, or an owner of it).

Assigning a group needs Microsoft Entra ID P1; without it, assign users one by one. A person in several groups holds each of their
roles. A tenant named in `azureAdAdditionalAllowedTenantIds` assigns the roles to its own users in its own enterprise
application, once its administrator has consented. Removing a person's assignment stops their next sign-in; a token
already issued lasts until it expires.

### A registration the deployment does not create

With `provisionEntraApp` off in the Bicep (`provision_entra_app = false` in the Terraform), the deployment signs people
in with the registration `azureAdClientId` (`azure_ad_client_id`) names and leaves it as it is: it adds no app role to
it, assigns none, and `azureAdRoleGroupObjectIds` (`azure_ad_role_group_object_ids`) assigns nothing. Until the
registration carries the roles and people hold them, every Entra user signs in with `ControlPlane:AzureAd:DefaultRole`
(`viewer`), and only the break-glass account administers. So before deploying, someone who manages that registration
(Cloud Application Administrator, or an owner of it), in the Entra admin center:

1. Opens App registrations, the registration, App roles, and creates one app role for each of `SqlFlow.Viewer`,
   `SqlFlow.Operator` and `SqlFlow.Admin`: that text as its **Value**, a display name and description of their choosing,
   **Allowed member types** Users/Groups, enabled. A registration that already has roles for these purposes under
   other values keeps them, and the control plane maps those values instead
   (`ControlPlane:AzureAd:RoleMapping:<value>`: `viewer`, `operator` or `admin`,
   [roles from Entra app roles](../../../../sqlflow/docs/reference/concepts/authentication-and-identity.md#roles-from-entra-app-roles)).
2. Assigns them in its enterprise application, as above: Users and groups, Add user/group.
3. Sets the enterprise application's Properties, **Assignment required?** to Yes, so a person holding no role gets no
   token, as on a registration the deployment creates.

## Reading OSDU with your own rights

By default the GUI reads OSDU with each partition's own client, so a signed-in person sees everything that client may
read. With `Osdu:UserRights:Enabled` on, what a person reads of OSDU in the GUI (the explorer, its builders' previews, a
record page's view of the record in OSDU) is read with a token Microsoft Entra gives the GUI for that person, checked to
be theirs, and their own entitlements decide what they see; writes, operator actions, runs and schedules keep the
client. A local account, a page in the VS Code extension, the command line and the assistants have no such token and are
refused those reads ([reading OSDU with your own rights](user-rights.md)).

## Nodes, assistants and automation

- **Nodes** are not people. A worker authenticates with a personal access token minted with the `node` scope, as any
  SQLFlow node does ([sqlflow worker](../../../../sqlflow/docs/reference/cli/worker.md)); OSDU Delivery adds nothing to it.
  Mint it from an account whose own scopes cover it, and keep it in a secret store. A token carrying `node` alone (the
  deployment's configured node token among them) reaches the node protocol and nothing else, whatever its owner may do.
- **The MCP server** holds the session of the person who approved its sign-in, in the browser and through the GUI's sign-in, so
  an Entra account approves one as it signs in anywhere ([signing in](../guides/vscode.md#signing-in)), and renews it as the GUI renews its own,
  or, run as a service, forwards each request's own bearer token after checking it with `GET /api/v1/me`. Its tools can
  do what that token can do, except start what destroys or reverses what earlier runs wrote: it marks every call it makes,
  and the control plane refuses a marked call a removal, a reversal, an undo, a ledger's deletion or an inventory's
  restore ([what an AI client cannot start](../guides/mcp.md#what-an-ai-client-cannot-start)).
- **The GUI chat assistant** runs each question under a token delegated from the signed-in user, issued for that one
  run, never renewable and without `admin` or `node` ([SQLFlow's assistant run tokens](../../../../sqlflow/docs/reference/concepts/authentication-and-identity.md#assistant-run-tokens)).
  The control plane refuses that token on every route not opened to it. Of the delivery routes, the module opens
  exactly the ones its assistant tools read, and the four mapping-builder previews they post a draft to
  (`DeliveryAssistantAccess`); an operator action, a record's content and a dimension's values stay closed. The six
  operator tools (probe, verify, sync, release, redeliver, decide cache changes) are listed to the chat as to any
  client of the MCP server, and the control plane refuses them to a chat run, and to a viewer's token anywhere. A call the MCP server marks as the
  assistant's (the Slack bot's, made with a personal access token) is held to the same routes.
- **An external scheduler** triggers OSDU runs with a service account's personal access token
  ([deployment](../guides/deployment.md#triggering-from-an-external-scheduler)).

## How the ledger names who acted

Every activity in the ledger's audit trail carries an actor, written as text when the activity is recorded, so revoking
or renaming an account later does not rewrite what it did.

| Actor | Recorded for |
| --- | --- |
| `user:<subject>` | What the control plane does itself on a person's request: a release, the records a redelivery or a rerender names, a purge from the ledger, an issue released, a dimension removed, a probe of a flow's target; and the removals and value checks it queues for a node. `<subject>` is the token's `sub` claim. |
| `<subject>` | A run a person queued through the API (the GUI, `sqlflow trigger`, an MCP tool, an external scheduler): the run's requester, which the delivery run records its activities under. |
| `schedule:<name>` | A run a SQLFlow schedule fired. |
| `cli:<user>@<machine>` | Every change a command line verb records: a run executed directly with `sqlflow run` on a workstation, and a release, reversal, dimension removal, cache import, configuration property or partition set from the command line. |
| `service:schedule` | A probe made by the scheduled target probe. |
| `unknown` | A run with no requester recorded. |

The run row itself carries the requester and the trigger source (`schedule`, `chain`, `manual` or `cli`) as SQLFlow
records them, so a delivery run's activities and its run agree on who asked, and every run says what started it in one
sentence on the runs board, its page and `sqlflow runs show`
([SQLFlow: what started a run](../../../../sqlflow/docs/reference/concepts/what-started-a-run.md)). Outside the audit trail, a cache change records who
approved or rejected it, and a configuration property, a partition and a refined search term record
who last set them, each as `user:<subject>` (or `cli:<user>@<machine>` when a command line verb set it) except the cache
decision, which records the subject alone.

A read a person waits on (a record read back, a preview, a source read, an explorer search) changes nothing and writes no
activity. The control plane logs it as `<actor> ran <operation> on <flow> in process.` A probe of a flow's target is the
exception: asked for or scheduled, it is recorded as a `probe` activity under who asked
([watching the targets](run-trace-and-metrics.md#watching-the-targets)).

## Local development

A local run (`dev.bat`, `./dev.sh`) signs its own session tokens: the setup generates a signing key for this machine
alone into the git-ignored `.sqlflow/env`, so a token a local control plane issues is valid there and nowhere else, and
configures a first admin, created at the first start when the catalog has no user of that name and never reset after
([osdu-delivery-setup](../cli/dev.md)). That admin is the break-glass account the tour signs in as, so it keeps signing in
with its password when the local control plane also signs people in with Microsoft. A local control plane started against a catalog that already has users needs no first
admin, and signs in with those users' accounts and roles.

## See also

- [SQLFlow: authentication and identity](../../../../sqlflow/docs/reference/concepts/authentication-and-identity.md)
- [The delivery API](api.md)
- [The ledger](ledger.md)
- [sqlflow auth in OSDU Delivery](../cli/auth.md)
- [The threat model](../../../../SECURITY.md#threat-model): what OSDU Delivery trusts, what it does not, and what counts as a vulnerability.
