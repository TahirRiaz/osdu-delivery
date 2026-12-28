---
id: delivery-concept-user-rights
title: "Reading OSDU with your own rights: the explorer and a record's OSDU view as your entitlements allow"
type: concept
summary: "How a person's reads of OSDU in the GUI use their own Entra token instead of the partition's client, what to set up, and what each refusal means."
keywords:
  - user rights
  - own rights
  - own entitlements
  - personal token
  - delegated token
  - user token
  - adme user token
  - access_as_user
  - energy.azure.com
  - on behalf of
  - sign in to read osdu
  - X-Osdu-Authorization
  - Osdu:UserRights
  - osdu_user_rights
  - who sees what in the explorer
  - entitlements
related:
  - delivery-concept-explorer
  - delivery-concept-authentication-and-identity
  - delivery-concept-partitions
  - delivery-concept-control-plane
  - delivery-guide-deployment
  - delivery-guide-vscode
  - concept-authentication-and-identity
sourceRefs:
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/OsduUserRights.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DeliveryExplorerEndpoints.UserRights.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DirectOperationRunner.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Configuration/DeliveryModuleOptions.cs
  - osdu/src/SqlFlow.Delivery/Http/OsduPersonToken.cs
  - osdu/src/SqlFlow.Delivery/Http/HttpRuntime.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/OsduHttpClient.cs
  - osdu/src/SqlFlow.Delivery/Engine/Protocols/Etp/EtpConnection.cs
  - osdu/src/SqlFlow.Delivery/Engine/Operations/OsduPersonReads.cs
  - osdu/src/SqlFlow.Delivery/Engine/Operations/TargetClients.cs
  - osdu/src/SqlFlow.Delivery/Engine/Operations/ExploreOperation.cs
  - osdu/gui/src/api/osduRights.ts
  - osdu/gui/src/api/osduRightsModel.ts
  - osdu/gui/src/features/delivery/OsduSignIn.tsx
  - osdu/deploy/terraform/variables.tf
  - osdu/deploy/terraform/modules/entra-app/main.tf
  - osdu/deploy/bicep/main.bicep
  - osdu/deploy/bicep/entra-app.bicep
---

# Reading OSDU with your own rights

By default the GUI reads OSDU with each partition's own client, the service principal the deployment names for it, so
everyone who may sign in sees everything that client may read. With **`Osdu:UserRights:Enabled`** on, what a person
reads of OSDU in the GUI is read with a token Microsoft Entra gives the GUI for that person, so they see what their own
entitlements in the platform let them see, and someone else may see more or less. Nothing else changes: writes, operator
actions, runs and schedules keep the partition's client. It is off by default and needs the setup below first.

## What is read with your own rights

| Read | With your own rights | Why |
| --- | --- | --- |
| The explorer: types, search, a record and its versions, properties, checks, Referenced by's answer, a kind's schema | Yes | What OSDU holds, as you are allowed to see it. |
| A file or curves downloaded from the explorer | Yes | OSDU signs the link, and gives the curves, only where your entitlements let you read them. The link itself then opens with no token. |
| The dimension and cache builders' previews and keys | Yes | They show records' values. A preview may then show fewer records than the build, which reads with the client. |
| A record page's OSDU tab, its check, and a record a document refers to | Yes | Read through the record's own flow, its route and endpoint, with your token in place of the flow's credentials. |
| The partition's schema listing behind the type list and Referenced by | No | It is the partition's, kept for every reader after you and read in the background, so it is read with the client; it holds schemas, never records. |
| Probes, value checks, removals, restrictions, redeliveries, runs, schedules | No | Operator actions and the delivery itself keep the partition's client and its audit trail. |

A read made with your rights is never tried again with the client: OSDU refusing your token, or your entitlements not
letting you read something, is the answer. The control plane's log line for the read says it was made "with their own
OSDU rights".

## Setting it up

1. **The permission.** The app registration people sign in with lists the platform's delegated scope. For Azure Data
   Manager for Energy that is `access_as_user` of Microsoft's ADME application, `bd0c9d90-89ad-4bb3-97bc-d787b9f69cdc`,
   which owns `https://energy.azure.com`. The templates add it with `osdu_user_rights.delegated_permission` (Terraform)
   or `osduUserRights.delegatedPermission` (Bicep); an externally managed registration gets it from whoever manages it.
   It changes nothing on its own and can be deployed before anything else here.
2. **Consent.** Entra issues no token for the scope until consent is given: an Entra administrator uses **Grant admin
   consent** on the registration's API permissions (the `osdu_user_rights_consent_reminder` output says so), or the
   templates grant it with `grant_admin_consent` (`grantAdminConsent`), which needs the deploying identity to hold
   `DelegatedPermissionGrant.ReadWrite.All`.
3. **Entitlements.** Each person is a member of the partition's `users@<partition>.<domain>` group and of the data
   groups the records' ACLs name, by their Entra object id; where the platform takes Entra groups as members, a group
   does for everyone in it. Until then they read nothing.
4. **The switch.** `Osdu:UserRights:Enabled` = `true` (`osdu_user_rights.enabled`, `osduUserRights.enabled`). The
   control plane refuses to start with it where nobody signs in with Microsoft (no `ControlPlane:AzureAd`), and the
   templates refuse it on a registration they provision that does not list the permission.

The partition's own values say what the browser asks for: the scope is its `OSDU_SCOPE` (as `https://energy.azure.com/.default`,
the same value its client signs in with), and the tenant is the one its `OSDU_TOKEN_URL` names
(`https://login.microsoftonline.com/<tenant>/oauth2/v2.0/token`). A read through a flow takes the flow's own token
endpoint and scope. The token endpoint must be at the host people sign in to the deployment at, name one tenant (not
`common` or `organizations`), and, where the tenant is given by its id, be one of `ControlPlane:AzureAd:AllowedTenantIds`.
A partition that does not meet that is read by nobody's token, and its reads say why.

## How a read is made

The explorer's connection (`GET /api/v1/delivery/explorer/connection`) answers `userRights` with the scopes and the
authority to ask, or why it cannot. The GUI asks Microsoft for the token with the sign-in it already holds (silently, from
the tab's tokens or the browser's Microsoft session), and sends it with every call that reads OSDU, in its own header:

```http
X-Osdu-Authorization: Bearer <the person's token>
```

The control plane lets it through only for a person who signed in with Microsoft, when it is theirs (its `oid` is their
account's object id), from the platform's tenant, and with more than 30 seconds left. It does not check the token's
signature or audience: OSDU does, and a token whose claims were not Entra's reads nothing. The token goes beside the read,
never into its payload, a log line, a queued task or an answer; the read shares the partition's kept connections, never
their client or their token, and is gone with the request.

A call that carries no token is refused for one (below); the GUI asks Microsoft and sends it once more. When Microsoft
needs you in a page of its own (to sign in again, or to consent), the title bar shows **Sign in to read OSDU**, and so
does the refusal on the page. It leaves for Microsoft in the same tab and comes back to the page you were on, still
signed in.

## When a read is refused

Every refusal is a problem typed `urn:osdu-delivery:osdu-rights:<reason>` with an `osduRights` member naming the reason,
the scopes and the authority. None is a 401, which the GUI reads as its own session ending.

| Reason | Status | What it means | What the GUI does |
| --- | --- | --- | --- |
| `token-required` | 403 | The call carried no token. | Asks Microsoft and sends the call once more. |
| `token-invalid`, `token-expired`, `refused`, `other-tenant` | 403 | The token sent was no token, had no time left, came from another tenant, or OSDU answered it 401: a token it does not accept, or, as its search answers, a person its entitlements do not let make the call at all. | Asks Microsoft for a fresh one and sends the call once more; a second refusal stands, in OSDU's own words. |
| `local-account` | 403 | You signed in without Microsoft (a local account, the bootstrap secret). | Shows it: sign in with Microsoft. |
| `deactivated` | 403 | Your account is deactivated here. | Shows it. |
| `other-account` | 403 | The token is another Microsoft account's than the one signed in. | Shows it: sign out of Microsoft in the browser and sign in again. |
| `forbidden` | 403 | OSDU accepted you, and your entitlements do not let you read this (403). | Shows OSDU's answer. |
| `unavailable` | 409 | No person's token can reach this platform as the deployment configures it. | Shows why. |
| `sign-in-needed`, `consent-refused`, `sign-in-unavailable`, `sign-in-failed` | 403 | The browser's own: Microsoft wants you in a page of its own, will not issue the token (the registration lacks the permission or consent), this page has no Microsoft sign-in, or anything else. | Offers **Sign in to read OSDU** for the first, shows the others. |

## Where it is not available

Only a browser signed in with Microsoft can read OSDU with your rights. A page in the VS Code extension has no Microsoft
sign-in of its own, and says to open the page in a browser; the command line, the MCP server and the chat assistant
carry no OSDU token and are refused for one (none of their tools reads OSDU content). A local account is refused, as
above.

## Settings

| Where | Setting |
| --- | --- |
| Control plane | `Osdu:UserRights:Enabled` (`Osdu__UserRights__Enabled`), default `false` ([the control plane](control-plane.md#configuration)). |
| Terraform | `osdu_user_rights = { enabled, delegated_permission, api_application_id, scope_name, scope_id, grant_admin_consent }` ([deployment](../guides/deployment.md)). |
| Bicep | `osduUserRights = { enabled, delegatedPermission, apiApplicationId, scopeName, scopeId, grantAdminConsent }`. |
| Kubernetes, Radix | `Osdu__UserRights__Enabled`, commented beside the Entra settings in `osdu/deploy/k8s/controlplane.yaml` and `osdu/deploy/radix/radixconfig.yaml`. |

The GUI's origin, the redirect URI the registration already names, answers Microsoft's silent requests in a hidden
frame of its own, so it must never be served with a header that refuses a frame of its own origin; nothing new is
registered ([SQLFlow: tokens a GUI module asks for](../../../../sqlflow/docs/reference/concepts/authentication-and-identity.md#tokens-a-gui-module-asks-for-on-the-persons-behalf)).

## See also

- [The explorer](explorer.md)
- [Who may operate OSDU Delivery](authentication-and-identity.md)
- [Configured partitions](partitions.md#configured-partitions)
- [Decision 0063](../../wiki/decisions/0063-reads-with-each-persons-own-rights.md)
